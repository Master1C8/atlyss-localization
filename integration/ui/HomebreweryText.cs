using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.Util;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    internal static class HomebreweryText
    {
        private const string PluginId = "Homebrewery";
        private const string HarmonyId = "fun.vnrevival.atlyss.homebrewery-ru";
        private const string Pack = "Catman-Homebrewery";

        private static Profile Current
        {
            get
            {
                var code = LanguageManager.CurrentLanguage?.info.code;
                return code != null && profiles.TryGetValue(code, out var profile) ? profile : null;
            }
        }

        private sealed class Document
        {
            public string locale, version, sha256, mvid, pack;
            public Item[] items;
            public Dictionary<string, Translation[]> strings;
            public LiteralMethod[] methods;
        }

        private sealed class Item
        {
            public string id, sha256, name, description, nameRu, descriptionRu, targetName, targetDescription;
            public string LocalizedName => targetName ?? nameRu;
            public string LocalizedDescription => targetDescription ?? descriptionRu;
        }

        private sealed class Translation
        {
            public string source, ru, target;
            public string Localized => target ?? ru;
        }

        private sealed class LiteralMethod
        {
            public int token;
            public string[] stock;
            public Literal[] bindings;
        }

        private sealed class Literal
        {
            public int index;
            public string target;
        }

        private static Harmony harmony;
        private static Assembly assembly;
        private static Dictionary<MethodBase, LiteralMethod> patched;
        private static readonly Dictionary<string, Profile> profiles = new Dictionary<string, Profile>(StringComparer.Ordinal);
        private static FieldInfo stockItemName, phoneInstance, shopInstance, mainConfig, jiggleConfig;
        private static PropertyInfo[] shopSources;
        private static readonly ConditionalWeakTable<object, Dictionary<FieldInfo, BoundCaption>> Originals =
            new ConditionalWeakTable<object, Dictionary<FieldInfo, BoundCaption>>();

        private sealed class Profile
        {
            internal readonly Dictionary<string, Item> Items;
            internal readonly Dictionary<string, string> Ui, Phone, Config, Help;
            internal readonly Dictionary<(int, int), string> Literals;
            internal readonly ConditionalWeakTable<ConfigDescription, ConfigDescription> Descriptions =
                new ConditionalWeakTable<ConfigDescription, ConfigDescription>();

            internal Profile(Document document)
            {
                Items = document.items.ToDictionary(row => row.name, StringComparer.Ordinal);
                Ui = Map(document, "ui");
                Phone = Map(document, "phone", "ui");
                Config = Map(document, "config");
                Help = Map(document, "help");
                Literals = document.methods.SelectMany(method => method.bindings.Select(binding =>
                    (key: (method.token, binding.index), value: binding.target)))
                    .ToDictionary(pair => pair.key, pair => pair.value);
            }
        }

        private sealed class BoundCaption
        {
            public readonly string source;
            public string translated;
            public BoundCaption(string source, string translated)
            {
                this.source = source;
                this.translated = translated;
            }
        }
        private static readonly ConditionalWeakTable<Text, BoundCaption> ShopCaptions =
            new ConditionalWeakTable<Text, BoundCaption>();
        private static readonly ConditionalWeakTable<Text, Font> PhoneChoiceFonts =
            new ConditionalWeakTable<Text, Font>();

        internal static void Register(string directory, Action<string> warn)
        {
            var path = Path.Combine(directory, "homebrewery-ru.json");
            if (!File.Exists(path) || !Chainloader.PluginInfos.TryGetValue(PluginId, out var plugin) || !plugin.Instance)
                return;
            try
            {
                var data = JsonConvert.DeserializeObject<Document>(File.ReadAllText(path));
                if (data.locale != "ru-vnrevival" || data.pack != Pack || data.version != plugin.Metadata.Version.ToString())
                    return;
                using (var hash = SHA256.Create())
                using (var file = File.OpenRead(plugin.Location))
                    if (!string.Equals(BitConverter.ToString(hash.ComputeHash(file)).Replace("-", ""), data.sha256,
                        StringComparison.OrdinalIgnoreCase))
                        return;
                assembly = plugin.Instance.GetType().Assembly;
                if (assembly.ManifestModule.ModuleVersionId != Guid.Parse(data.mvid))
                    return;

                profiles.Add(data.locale, new Profile(data));
                foreach (var catalog in Directory.EnumerateFiles(directory, "homebrewery-*.json"))
                {
                    if (Path.GetFileName(catalog) == "homebrewery-ru.json")
                        continue;
                    try
                    {
                        var localized = JsonConvert.DeserializeObject<Document>(File.ReadAllText(catalog));
                        if (!SameSource(data, localized, Path.GetFileNameWithoutExtension(catalog)))
                            throw new InvalidDataException("Catalog source inventory differs from Homebrewery 4.7.13.");
                        profiles.Add(localized.locale, new Profile(localized));
                    }
                    catch (Exception error)
                    {
                        warn(Path.GetFileName(catalog) + ": " + error.Message);
                    }
                }
                stockItemName = AccessTools.Field(AccessTools.TypeByName("ScriptableItem"), "_itemName");
                phoneInstance = AccessTools.Field(assembly.GetType("Homebrewery.Code.Component.Phone"), "_current");
                var shop = assembly.GetType("Homebrewery.Code.Shop");
                shopInstance = AccessTools.Field(shop, "_current");
                shopSources = new[] { "ModShopPrev", "ModShopNow", "ModShopNext" }
                    .Select(property => AccessTools.Property(shop, property)).ToArray();
                var configType = assembly.GetType("Homebrewery.Code.Config.ConfigManager");
                mainConfig = AccessTools.Field(configType, "_mainCfg");
                jiggleConfig = AccessTools.Field(configType, "_jiggleCfg");

                patched = data.methods.ToDictionary(row => assembly.ManifestModule.ResolveMethod(row.token));
                harmony = new Harmony(HarmonyId);
                foreach (var method in patched.Keys)
                    harmony.Patch(method, transpiler: Callback(nameof(Transpile)));

                var names = assembly.GetType("Homebrewery.Patches.ScriptableItemDisplayNames");
                Postfix(AccessTools.DeclaredMethod(names, "SwapToDisplayName"), nameof(ItemName));
                Postfix(AccessTools.DeclaredMethod(AccessTools.TypeByName("ItemToolTip"), "Apply_ItemStats"),
                    nameof(ItemTip));
                Postfix(AccessTools.DeclaredMethod(AccessTools.TypeByName("EquipToolTip"), "Apply_EquipStats"),
                    nameof(EquipmentTip));
                Postfix(AccessTools.DeclaredMethod(AccessTools.TypeByName("DialogManager"), "Update"),
                    nameof(DialogName));
                Postfix(AccessTools.DeclaredMethod(AccessTools.TypeByName("ShopkeepManager"), "Update"),
                    nameof(ShopHeader));
                Postfix(AccessTools.DeclaredMethod(shop, "ShopText"), nameof(ShopContents));
                harmony.Patch(AccessTools.DeclaredMethod(AccessTools.TypeByName("DialogTrigger"), "BeginDialog"),
                    prefix: Callback(nameof(BeginPhoneDialog)));
                Postfix(AccessTools.PropertyGetter(typeof(ConfigEntryBase), nameof(ConfigEntryBase.Description)),
                    nameof(ConfigHelp));
                Refresh();
            }
            catch (Exception error)
            {
                Stop();
                warn("Homebrewery text could not be registered: " + error.Message);
            }
        }

        private static Dictionary<string, string> Map(Document data, params string[] categories) =>
            categories.SelectMany(category => data.strings[category])
                .GroupBy(entry => entry.source, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().Localized, StringComparer.Ordinal);

        private static bool SameSource(Document stock, Document target, string filename) =>
            target?.locale == filename.Substring("homebrewery-".Length) + "-vnrevival"
            && target.pack == stock.pack && target.version == stock.version && target.sha256 == stock.sha256
            && target.mvid == stock.mvid
            && stock.items.Select(row => (row.id, row.sha256, row.name, row.description)).SequenceEqual(
                target.items.Select(row => (row.id, row.sha256, row.name, row.description)))
            && target.items.All(row => !string.IsNullOrWhiteSpace(row.targetName)
                && !string.IsNullOrWhiteSpace(row.targetDescription))
            && target.strings.Count == stock.strings.Count
            && stock.strings.All(category => target.strings.TryGetValue(category.Key, out var rows)
                && category.Value.Select(row => row.source).SequenceEqual(rows.Select(row => row.source))
                && rows.All(row => !string.IsNullOrWhiteSpace(row.target)))
            && stock.methods.Length == target.methods.Length
            && stock.methods.Zip(target.methods, (source, destination) => source.token == destination.token
                && source.stock.SequenceEqual(destination.stock)
                && source.bindings.Select(binding => binding.index).SequenceEqual(destination.bindings.Select(binding => binding.index))
                && destination.bindings.All(binding => binding.target != null)).All(matches => matches);

        private static HarmonyMethod Callback(string method) =>
            new HarmonyMethod(typeof(HomebreweryText), method);

        private static void Postfix(MethodBase method, string callback)
        {
            if (method == null)
                throw new MissingMethodException(callback);
            var patch = Callback(callback);
            patch.priority = Priority.Last;
            harmony.Patch(method, postfix: patch);
        }

        private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions,
            MethodBase __originalMethod)
        {
            var original = instructions.ToArray();
            var method = patched[__originalMethod];
            var sites = original.Select((instruction, index) => (instruction, index))
                .Where(pair => pair.instruction.opcode == OpCodes.Ldstr).ToArray();
            if (!method.stock.SequenceEqual(sites.Select(site => site.instruction.operand as string)))
                return original;
            var additions = method.bindings.ToDictionary(binding => sites[binding.index].index, binding => binding.index);
            var resolve = AccessTools.DeclaredMethod(typeof(HomebreweryText), nameof(ResolveLiteral));
            var output = new List<CodeInstruction>(original.Length + additions.Count * 3);
            for (int i = 0; i < original.Length; i++)
            {
                output.Add(original[i]);
                if (!additions.TryGetValue(i, out var index))
                    continue;
                output.Add(new CodeInstruction(OpCodes.Ldc_I4, method.token));
                output.Add(new CodeInstruction(OpCodes.Ldc_I4, index));
                output.Add(new CodeInstruction(OpCodes.Call, resolve));
            }
            return output;
        }

        private static string ResolveLiteral(string stock, int token, int index) =>
            Current?.Literals.TryGetValue((token, index), out var translation) == true ? translation : stock;

        private static Item FindItem(object item)
        {
            var profile = Current;
            if (profile == null || item == null || !(stockItemName.GetValue(item) is string name)
                || !name.StartsWith("#HB#", StringComparison.Ordinal))
                return null;
            int separator = name.IndexOf('`', 4);
            if (separator < 0 || !profile.Items.TryGetValue(name.Substring(4, separator - 4), out var row)
                || !name.Substring(separator + 1).StartsWith(Pack + "-", StringComparison.Ordinal))
                return null;
            string folder = row.id.Substring(row.id.LastIndexOf('/') + 1);
            return name.EndsWith("-" + folder + "#HB#", StringComparison.Ordinal) ? row : null;
        }

        private static void ItemName(object __0, ref string __result)
        {
            var row = FindItem(__0);
            if (row != null && __result == row.name)
                __result = row.LocalizedName;
        }

        private static void ItemTip(Component __instance, object ____scriptItem, bool ____isGambleItem,
            Text ____toolTipName, Text ____toolTipDescription)
        {
            if (ApplyItemTip(____scriptItem, ____isGambleItem, ____toolTipName, ____toolTipDescription)
                && __instance.transform is RectTransform panel && ____toolTipName && ____toolTipDescription)
                ScreenTextLayout.FitItemTooltipTitle(____toolTipName, ____toolTipDescription.rectTransform, panel);
        }

        private static void EquipmentTip(object __0, bool ____isGambleItem, Text ____toolTipName,
            Text ____toolTipDescription) =>
            ApplyItemTip(__0, ____isGambleItem, ____toolTipName, ____toolTipDescription);

        private static bool ApplyItemTip(object item, bool hidden, Text title, Text description)
        {
            var row = hidden ? null : FindItem(item);
            if (row == null)
                return false;
            var encodedName = (string)stockItemName.GetValue(item);
            ReplaceSuffix(title, encodedName, row.LocalizedName);
            ReplaceSuffix(title, row.name, row.LocalizedName);
            ApplyItemDescription(description, row, encodedName);
            return true;
        }

        private static void ApplyItemDescription(Text label, Item row, string encodedName)
        {
            if (!label)
                return;
            const string credit = "\n<color=yellow>[Catman-Homebrewery]</color>";
            var current = label.text ?? string.Empty;
            var localized = row.LocalizedDescription;
            if (current.Contains(localized))
                return;
            int source = current.LastIndexOf(row.description, StringComparison.Ordinal);
            if (source >= 0)
            {
                label.text = current.Substring(0, source) + localized
                    + current.Substring(source + row.description.Length);
            }
            else
            {
                // The compatible loader can show the lookup key before the appended stat text.
                var missingKey = "ITEM_" + KeyUtil.Normalize(encodedName) + "_DESCRIPTION";
                if (current.StartsWith(missingKey, StringComparison.Ordinal))
                    label.text = localized + credit + current.Substring(missingKey.Length);
                else if (string.IsNullOrWhiteSpace(current))
                    label.text = localized + credit;
                else
                    label.text = current + "\n\n" + localized + credit;
            }
            label.gameObject.SetActive(true);
        }

        private static void ReplaceSuffix(Text label, string source, string target)
        {
            if (label && !string.IsNullOrEmpty(source) && label.text != target
                && label.text.EndsWith(source, StringComparison.Ordinal))
                label.text = label.text.Substring(0, label.text.Length - source.Length) + target;
        }

        private static object Field(object instance, string name) =>
            instance == null ? null : AccessTools.Field(instance.GetType(), name)?.GetValue(instance);

        private static object PhoneData(string fieldName)
        {
            var current = phoneInstance?.GetValue(null);
            if (current == null)
                return null;
            // Read the backing field because the number's property can throw during initialization.
            return Field(Field(current, fieldName), "DialogData");
        }

        private static IEnumerable<object> Phones()
        {
            foreach (var fieldName in new[] { "_hbPhone", "_basedDep" })
            {
                var data = PhoneData(fieldName);
                if (data != null)
                    yield return data;
            }
        }

        private static void BeginPhoneDialog(object __0)
        {
            if (!Phones().Any(data => ReferenceEquals(data, __0)))
                return;
            var introductions = AccessTools.Field(__0.GetType(), "_introductionBranches");
            // The compatible loader indexes both branch collections. Homebrewery's phone
            // has no introduction branches, so normalize it to the game's empty array.
            if (introductions?.GetValue(__0) == null && introductions?.FieldType.IsArray == true)
                introductions.SetValue(__0, Array.CreateInstance(introductions.FieldType.GetElementType(), 0));
            ApplyPhone(__0);
        }

        private static void ApplyPhone(object data)
        {
            if (!(Field(data, "_dialogBranches") is IEnumerable branches))
                return;
            var values = Current?.Phone;
            foreach (var branch in branches)
            {
                if (!(Field(branch, "dialogs") is IEnumerable lines))
                    continue;
                foreach (var line in lines)
                {
                    LocalizeField(line, "_dialogInput", values);
                    if (Field(line, "_dialogSelections") is IEnumerable choices)
                        foreach (var choice in choices)
                            LocalizeField(choice, "_selectionCaption", values);
                }
            }
        }

        private static void DialogName(object __instance)
        {
            var data = Field(__instance, "_scriptableDialog");
            if (data == null)
                return;
            bool basedContact = ReferenceEquals(data, PhoneData("_basedDep"));
            bool phone = basedContact || ReferenceEquals(data, PhoneData("_hbPhone"));
            bool open = Equals(Field(__instance, "_isDialogEnabled"), true);
            if (phone && open && Field(data, "_nameTag") is string stock
                && Field(__instance, "_characterNameText") is Text name && name)
            {
                // The bundled JSON uses "name", but the phone's serialized field is "Name".
                var source = basedContact ? "The Based Department" : stock;
                Assign(name, Translate(Current?.Phone, source, stock));
            }
            if (!(Field(__instance, "_selectionButtons") is IEnumerable buttons))
                return;
            bool shop = Equals(Field(Field(__instance, "_currentDialog"), "_dialogKey"), "#HB");
            var phoneFont = phone && open && LanguageManager.CurrentLanguage?.info.code == "fa-vnrevival"
                ? ScreenTextLayout.PreferBundledFont(null) : null;
            foreach (var entry in buttons)
            {
                if (!(entry is Button button) || !(button.GetComponentInChildren<Text>() is Text label) || !label)
                    continue;
                if (phoneFont && label.font && label.font != phoneFont)
                {
                    PhoneChoiceFonts.GetValue(label, item => item.font);
                    label.font = phoneFont;
                    ScreenTextLayout.FitControl(label);
                }
                else if (!phoneFont && PhoneChoiceFonts.TryGetValue(label, out var original))
                {
                    label.font = original;
                    PhoneChoiceFonts.Remove(label);
                    ScreenTextLayout.FitControl(label);
                }
                if (shop)
                    TranslateBoundText(label, Current?.Ui);
            }
        }

        private static void ShopHeader(object __instance)
        {
            var shop = shopInstance?.GetValue(null);
            var activeShop = Field(__instance, "_scriptShopkeep");
            if (activeShop == null || !ReferenceEquals(activeShop, Field(shop, "_shopkeep"))
                || !(Field(__instance, "_shopkeepHeaderText") is Text label) || !label)
                return;
            var stock = Field(activeShop, "_shopName") as string;
            var values = Current?.Ui;
            if (stock == null || (values?.ContainsKey(stock) != true && !ShopCaptions.TryGetValue(label, out _)))
                return;
            var missingKey = "SHOP_KEEP_" + KeyUtil.Normalize(stock) + "_SHOP_NAME";
            var translated = Translate(values, stock, stock);
            if (label.text == stock || label.text == missingKey)
                SetBoundText(label, stock, translated);
            else if (label.text == "- " + stock + " -" || label.text == "- " + missingKey + " -")
                SetBoundText(label, "- " + stock + " -", "- " + translated + " -");
            else if (ShopCaptions.TryGetValue(label, out var binding) && label.text == binding.translated)
            {
                if (binding.source == stock)
                    SetBoundText(label, stock, translated);
                else if (binding.source == "- " + stock + " -")
                    SetBoundText(label, binding.source, "- " + translated + " -");
            }
        }

        private static void ShopContents(object __instance, MethodBase __originalMethod, ref string __result)
        {
            var values = Current?.Ui;
            if (values == null || !patched.TryGetValue(__originalMethod, out var method) || method.stock.Length != 4)
                return;
            var names = shopSources.Select(p => Field(p?.GetValue(__instance), "_name") as string).ToArray();
            if (names.Any(string.IsNullOrEmpty))
                return;
            var fragments = method.stock.Select((stock, index) => ResolveLiteral(stock, method.token, index)).ToArray();
            // Preserve content-pack IDs and other modifications to the presentation itself.
            string Format(string[] entries) => fragments[0] + entries[0] + fragments[1] + entries[1]
                + fragments[2] + entries[2] + fragments[3];
            if (__result == Format(names))
                __result = Format(names.Select(name => Translate(values, name, name)).ToArray());
        }

        private static void Assign(Text label, string value)
        {
            if (label.text != value)
                label.text = value;
        }

        private static string Translate(Dictionary<string, string> values, string source, string fallback) =>
            values?.TryGetValue(source, out var translated) == true ? translated : fallback;

        private static void SetBoundText(Text label, string source, string translated)
        {
            if (ShopCaptions.TryGetValue(label, out var current) && current.source == source)
                current.translated = translated;
            else
            {
                ShopCaptions.Remove(label);
                ShopCaptions.Add(label, new BoundCaption(source, translated));
            }
            Assign(label, translated);
        }

        private static void TranslateBoundText(Text label, Dictionary<string, string> values)
        {
            if (!label)
                return;
            var current = label.text;
            if (values?.TryGetValue(current, out var translated) == true)
                SetBoundText(label, current, translated);
            else if (ShopCaptions.TryGetValue(label, out var binding) && current == binding.translated)
                SetBoundText(label, binding.source, Translate(values, binding.source, binding.source));
        }

        private static void LocalizeField(object owner, string name, Dictionary<string, string> values)
        {
            if (owner == null)
                return;
            var field = AccessTools.Field(owner.GetType(), name);
            if (!(field?.GetValue(owner) is string value))
                return;
            var original = Originals.GetOrCreateValue(owner);
            if (!original.TryGetValue(field, out var binding))
            {
                if (values?.ContainsKey(value) != true)
                    return;
                original.Add(field, binding = new BoundCaption(value, value));
            }
            if (value != binding.source && value != binding.translated)
                return;
            binding.translated = Translate(values, binding.source, binding.source);
            if (binding.translated != value)
                field.SetValue(owner, binding.translated);
        }

        private static void ConfigHelp(ConfigEntryBase __instance, ref ConfigDescription __result)
        {
            var profile = Current;
            if (profile == null || __result == null || !profile.Config.TryGetValue(__result.Description, out var translated)
                || (!ReferenceEquals(__instance.ConfigFile, mainConfig?.GetValue(null))
                    && !ReferenceEquals(__instance.ConfigFile, jiggleConfig?.GetValue(null))))
                return;
            __result = profile.Descriptions.GetValue(__result, original =>
                new ConfigDescription(translated, original.AcceptableValues, original.Tags));
        }

        internal static void Refresh()
        {
            if (assembly == null)
                return;
            foreach (var data in Phones())
                ApplyPhone(data);
            var provider = AccessTools.TypeByName("AtlyssCommandLib.API.CommandProvider");
            var root = provider == null ? null : AccessTools.Property(provider, "Root")?.GetValue(null, null);
            if (!(Field(root, "childProviders") is IDictionary children) || !children.Contains("hb"))
                return;
            var hb = children["hb"];
            if (!(Field(hb, "commands") is IDictionary commands))
                return;
            var values = Current?.Help;
            foreach (var command in commands.Values)
            {
                if (!(Field(command, "Callback") is Delegate callback) || callback.Method.DeclaringType?.Assembly != assembly)
                    continue;
                LocalizeField(command, "HelpMessage", values);
                LocalizeField(command, "DetailedHelpMessage", values);
            }
            LocalizeField(hb, "helpHeader", values);
        }

        internal static void Stop()
        {
            if (harmony != null)
                harmony.UnpatchSelf();
            harmony = null;
            assembly = null;
            profiles.Clear();
        }
    }
}
