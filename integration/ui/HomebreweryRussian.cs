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
    internal static class HomebreweryRussian
    {
        private const string PluginId = "Homebrewery";
        private const string HarmonyId = "fun.vnrevival.atlyss.homebrewery-ru";
        private const string Locale = "ru-vnrevival";
        private const string Pack = "Catman-Homebrewery";
        private static bool Russian => LanguageManager.CurrentLanguage?.info.code == Locale;

        private sealed class Document
        {
            public string locale, version, sha256, mvid, pack;
            public Item[] items;
            public Dictionary<string, Translation[]> strings;
            public LiteralMethod[] methods;
        }

        private sealed class Item
        {
            public string id, name, description, nameRu, descriptionRu;
        }

        private sealed class Translation
        {
            public string source, ru;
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
        private static Dictionary<string, Item> items;
        private static Dictionary<string, string> ui, phone, config, help;
        private static FieldInfo stockItemName, phoneInstance, shopInstance, mainConfig, jiggleConfig;
        private static readonly ConditionalWeakTable<object, Dictionary<FieldInfo, string>> Originals =
            new ConditionalWeakTable<object, Dictionary<FieldInfo, string>>();
        private sealed class BoundCaption
        {
            public readonly string source, translated;
            public BoundCaption(string source, string translated)
            {
                this.source = source;
                this.translated = translated;
            }
        }
        private static readonly ConditionalWeakTable<Text, BoundCaption> ShopCaptions =
            new ConditionalWeakTable<Text, BoundCaption>();
        private static readonly ConditionalWeakTable<ConfigDescription, ConfigDescription> ConfigDescriptions =
            new ConditionalWeakTable<ConfigDescription, ConfigDescription>();

        internal static void Register(string directory, Action<string> warn)
        {
            var path = Path.Combine(directory, "homebrewery-ru.json");
            if (!File.Exists(path) || !Chainloader.PluginInfos.TryGetValue(PluginId, out var plugin) || !plugin.Instance)
                return;
            try
            {
                var data = JsonConvert.DeserializeObject<Document>(File.ReadAllText(path));
                if (data.locale != Locale || data.pack != Pack || data.version != plugin.Metadata.Version.ToString())
                    return;
                using (var hash = SHA256.Create())
                using (var file = File.OpenRead(plugin.Location))
                    if (!string.Equals(BitConverter.ToString(hash.ComputeHash(file)).Replace("-", ""), data.sha256,
                        StringComparison.OrdinalIgnoreCase))
                        return;
                assembly = plugin.Instance.GetType().Assembly;
                if (assembly.ManifestModule.ModuleVersionId != Guid.Parse(data.mvid))
                    return;

                items = data.items.ToDictionary(row => row.name, StringComparer.Ordinal);
                ui = Map(data, "ui");
                phone = Map(data, "phone", "ui");
                config = Map(data, "config");
                help = Map(data, "help");
                stockItemName = AccessTools.Field(AccessTools.TypeByName("ScriptableItem"), "_itemName");
                phoneInstance = AccessTools.Field(assembly.GetType("Homebrewery.Code.Component.Phone"), "_current");
                shopInstance = AccessTools.Field(assembly.GetType("Homebrewery.Code.Shop"), "_current");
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
                Postfix(AccessTools.DeclaredMethod(assembly.GetType("Homebrewery.Code.Shop"), "ShopText"),
                    nameof(ShopContents));
                harmony.Patch(AccessTools.DeclaredMethod(AccessTools.TypeByName("DialogTrigger"), "BeginDialog"),
                    prefix: Callback(nameof(BeginPhoneDialog)));
                Postfix(AccessTools.PropertyGetter(typeof(ConfigEntryBase), nameof(ConfigEntryBase.Description)),
                    nameof(ConfigHelp));
                Refresh();
            }
            catch (Exception error)
            {
                Stop();
                warn("Homebrewery Russian text could not be registered: " + error.Message);
            }
        }

        private static Dictionary<string, string> Map(Document data, params string[] categories) =>
            categories.SelectMany(category => data.strings[category])
                .GroupBy(entry => entry.source, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().ru, StringComparer.Ordinal);

        private static HarmonyMethod Callback(string method) =>
            new HarmonyMethod(typeof(HomebreweryRussian), method);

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
            var additions = method.bindings.ToDictionary(binding => sites[binding.index].index, binding => binding.target);
            var resolve = AccessTools.DeclaredMethod(typeof(HomebreweryRussian), nameof(ResolveLiteral));
            var output = new List<CodeInstruction>(original.Length + additions.Count * 2);
            for (int i = 0; i < original.Length; i++)
            {
                output.Add(original[i]);
                if (!additions.TryGetValue(i, out var translation))
                    continue;
                output.Add(new CodeInstruction(OpCodes.Ldstr, translation));
                output.Add(new CodeInstruction(OpCodes.Call, resolve));
            }
            return output;
        }

        private static string ResolveLiteral(string stock, string translation) => Russian ? translation : stock;

        private static Item FindItem(object item)
        {
            if (!Russian || item == null || items == null || !(stockItemName.GetValue(item) is string name)
                || !name.StartsWith("#HB#", StringComparison.Ordinal))
                return null;
            int separator = name.IndexOf('`', 4);
            if (separator < 0 || !items.TryGetValue(name.Substring(4, separator - 4), out var row)
                || !name.Substring(separator + 1).StartsWith(Pack + "-", StringComparison.Ordinal))
                return null;
            string folder = row.id.Substring(row.id.LastIndexOf('/') + 1);
            return name.EndsWith("-" + folder + "#HB#", StringComparison.Ordinal) ? row : null;
        }

        private static void ItemName(object __0, ref string __result)
        {
            var row = FindItem(__0);
            if (row != null && __result == row.name)
                __result = row.nameRu;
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
            ReplaceSuffix(title, encodedName, row.nameRu);
            ReplaceSuffix(title, row.name, row.nameRu);
            ApplyItemDescription(description, row, encodedName);
            return true;
        }

        private static void ApplyItemDescription(Text label, Item row, string encodedName)
        {
            if (!label)
                return;
            const string credit = "\n<color=yellow>[Catman-Homebrewery]</color>";
            var current = label.text ?? string.Empty;
            if (current.Contains(row.descriptionRu))
                return;
            int source = current.LastIndexOf(row.description, StringComparison.Ordinal);
            if (source >= 0)
            {
                label.text = current.Substring(0, source) + row.descriptionRu
                    + current.Substring(source + row.description.Length);
            }
            else
            {
                // The compatible loader can show the lookup key before the appended stat text.
                var missingKey = "ITEM_" + KeyUtil.Normalize(encodedName) + "_DESCRIPTION";
                if (current.StartsWith(missingKey, StringComparison.Ordinal))
                    label.text = row.descriptionRu + credit + current.Substring(missingKey.Length);
                else if (string.IsNullOrWhiteSpace(current))
                    label.text = row.descriptionRu + credit;
                else
                    label.text = current + "\n\n" + row.descriptionRu + credit;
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
            foreach (var branch in branches)
            {
                if (!(Field(branch, "dialogs") is IEnumerable lines))
                    continue;
                foreach (var line in lines)
                {
                    LocalizeField(line, "_dialogInput", phone);
                    if (Field(line, "_dialogSelections") is IEnumerable choices)
                        foreach (var choice in choices)
                            LocalizeField(choice, "_selectionCaption", phone);
                }
            }
        }

        private static void DialogName(object __instance)
        {
            var data = Field(__instance, "_scriptableDialog");
            if (data == null)
                return;
            bool basedContact = ReferenceEquals(data, PhoneData("_basedDep"));
            if ((basedContact || ReferenceEquals(data, PhoneData("_hbPhone")))
                && Field(data, "_nameTag") is string stock && Equals(Field(__instance, "_isDialogEnabled"), true)
                && Field(__instance, "_characterNameText") is Text name && name)
            {
                // The bundled JSON uses "name", but the phone's serialized field is "Name".
                var source = basedContact ? "The Based Department" : stock;
                Assign(name, Russian && phone.TryGetValue(source, out var translated) ? translated : stock);
            }
            if (!Equals(Field(Field(__instance, "_currentDialog"), "_dialogKey"), "#HB")
                || !(Field(__instance, "_selectionButtons") is IEnumerable buttons))
                return;
            foreach (var entry in buttons)
                if (entry is Button button)
                    TranslateBoundText(button.GetComponentInChildren<Text>(), ui);
        }

        private static void ShopHeader(object __instance)
        {
            var shop = shopInstance?.GetValue(null);
            var activeShop = Field(__instance, "_scriptShopkeep");
            if (activeShop == null || !ReferenceEquals(activeShop, Field(shop, "_shopkeep"))
                || !(Field(__instance, "_shopkeepHeaderText") is Text label) || !label)
                return;
            var stock = Field(activeShop, "_shopName") as string;
            if (stock == null || !ui.TryGetValue(stock, out var translated))
                return;
            var missingKey = "SHOP_KEEP_" + KeyUtil.Normalize(stock) + "_SHOP_NAME";
            if (label.text == stock || label.text == translated)
                Assign(label, Russian ? translated : stock);
            else if (label.text == "- " + stock + " -" || label.text == "- " + translated + " -"
                || label.text == "- " + missingKey + " -")
                Assign(label, "- " + (Russian ? translated : stock) + " -");
        }

        private static void ShopContents(ref string __result)
        {
            if (!Russian || string.IsNullOrEmpty(__result))
                return;
            // Catalog names are also used as lookup keys. Substitute only the displayed list.
            foreach (var label in new[] { "All Items", "Small Mods", "Vanilla Items" })
                if (ui.TryGetValue(label, out var translation))
                    __result = __result.Replace(": " + label + ".", ": " + translation + ".");
        }

        private static void Assign(Text label, string value)
        {
            if (label.text != value)
                label.text = value;
        }

        private static void TranslateBoundText(Text label, Dictionary<string, string> values)
        {
            if (!label)
                return;
            var current = label.text;
            if (values.TryGetValue(current, out var translated))
            {
                ShopCaptions.Remove(label);
                ShopCaptions.Add(label, new BoundCaption(current, translated));
                if (Russian)
                    Assign(label, translated);
            }
            else if (!Russian && ShopCaptions.TryGetValue(label, out var binding) && current == binding.translated)
            {
                Assign(label, binding.source);
            }
        }

        private static void LocalizeField(object owner, string name, Dictionary<string, string> values)
        {
            if (owner == null)
                return;
            var field = AccessTools.Field(owner.GetType(), name);
            if (!(field?.GetValue(owner) is string value))
                return;
            var original = Originals.GetOrCreateValue(owner);
            if (!original.TryGetValue(field, out var stock))
            {
                if (!values.ContainsKey(value))
                    return;
                original.Add(field, stock = value);
            }
            if (!values.TryGetValue(stock, out var translation) || (value != stock && value != translation))
                return;
            var replacement = Russian ? translation : stock;
            if (replacement != value)
                field.SetValue(owner, replacement);
        }

        private static void ConfigHelp(ConfigEntryBase __instance, ref ConfigDescription __result)
        {
            if (!Russian || __result == null || !config.TryGetValue(__result.Description, out var translated)
                || (!ReferenceEquals(__instance.ConfigFile, mainConfig?.GetValue(null))
                    && !ReferenceEquals(__instance.ConfigFile, jiggleConfig?.GetValue(null))))
                return;
            __result = ConfigDescriptions.GetValue(__result, original =>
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
            foreach (var command in commands.Values)
            {
                if (!(Field(command, "Callback") is Delegate callback) || callback.Method.DeclaringType?.Assembly != assembly)
                    continue;
                LocalizeField(command, "HelpMessage", help);
                LocalizeField(command, "DetailedHelpMessage", help);
            }
            if (Equals(Field(hb, "helpHeader"), "Homebrewery Commands") ||
                Equals(Field(hb, "helpHeader"), "Команды Homebrewery"))
                LocalizeField(hb, "helpHeader", help);
        }

        internal static void Stop()
        {
            if (harmony != null)
                harmony.UnpatchSelf();
            harmony = null;
            assembly = null;
        }
    }
}
