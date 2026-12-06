using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using HarmonyLib;
using Localyssation.LanguageModule;
using Localyssation.LangAdjutable;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace VNRevival.Atlyss
{
    [BepInPlugin(Id, "VN Revival ATLYSS Static Text", "1.0.0")]
    [BepInDependency("org.sallys-workshop.localyssation", "2.4.4")]
    [BepInDependency("Homebrewery", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class StaticTextPlugin : BaseUnityPlugin
    {
        private const string Id = "fun.vnrevival.atlyss.static-text";
        private const string GameSha = "f7bac6d658923c85908fd207ba83665659c727fe6e43aa8b1037521089e72d52";
        private const string LoaderId = "org.sallys-workshop.localyssation";
        internal static bool UsesPackLocale(Language language) =>
            language?.info.code?.EndsWith("-vnrevival", StringComparison.Ordinal) == true;

        private static StaticTextPlugin instance;
        private Harmony harmony;
        private FieldInfo[] cameraCounters;
        private Dictionary<string, Dictionary<string, string>> bindings;
        private readonly Dictionary<(Component, int), AppliedText> applied =
            new Dictionary<(Component, int), AppliedText>();

        [Serializable]
        private sealed class BindingDocument
        {
            public int build = 0;
            public Row[] bindings = null;
            public LoaderUiVariants.Row[] loaderUiVariants = null;
            public LoaderUiVariants.Row[] resourceLabelVariants = null;
            public LocalDisplayLiterals.MethodBinding[] managed = null;
            public LocalDisplayFields.DisplayRow[] displayFields = null;
            public LocalDisplayFields.MethodBinding[] displayFieldMethods = null;
            public TriggerMessages.ExactMessage[] triggerMessages = null;
            public TriggerMessages.Format[] receiverFormats = null;
            public TriggerMessages.Format[] directSystemFormats = null;
            public TriggerMessages.Format[] gameLogicFormats = null;
            public TriggerMessages.Format[] localLogicFormats = null;
            public TriggerMessages.Format[] chatEmoteFormats = null;
            public TutorialMessages.Format[] tutorialFormats = null;
            public QuestTriggerLabels.Row[] questTriggerLabels = null;
            public EquipmentBonusText.Row[] equipmentBonusText = null;
            public bool preserveCameraCounters = false;
            public SkillTooltipFormats.Row[] skillTooltipFormats = null;
            public bool currencyDropFormats = false;
            public bool modifiedNameFormats = false;
            public PartyQuestShare.Row[] partyQuestFormats = null;
            public bool creepCounterFormats = false;
            public PortalDialogText.Row[] portalDialogFormats = null;
            public QuestRowCaptions.Row[] questRowFormats = null;
            public bool questDetailsFormats = false;
            public bool tooltipLabels = false;
            public Dictionary<string, string> thaiCreationBreaks = null;
        }

        [Serializable]
        private sealed class Row
        {
            public string kind = null;
            public string scene = null;
            public string path = null;
            public string stock = null;
            public string key = null;
        }

        private sealed class AppliedText
        {
            public readonly string Stock;
            public readonly string Value;

            public AppliedText(string stock, string value)
            {
                Stock = stock;
                Value = value;
            }
        }

        private void Awake()
        {
            if (Config.Bind("Updates", "Automatic", true, "Download verified VN Revival updates and install them after ATLYSS closes.").Value)
                ReleaseUpdater.Start(Info.Location, Logger);
            try
            {
                using (var stream = File.OpenRead(Path.Combine(Application.dataPath, "Managed", "Assembly-CSharp.dll")))
                using (var sha = SHA256.Create())
                {
                    if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() != GameSha)
                    {
                        Logger.LogWarning("Static text bindings require ATLYSS Steam build 21474249.");
                        return;
                    }
                }
                var path = Path.Combine(Path.GetDirectoryName(Info.Location), "static-ui.json");
                var document = JsonConvert.DeserializeObject<BindingDocument>(File.ReadAllText(path));
                if (document == null || document.build != 21474249 || document.bindings == null)
                    throw new InvalidDataException("Invalid static text bindings.");
                bindings = document.bindings.GroupBy(row => StaticTextMatch.Locator(row.kind, row.scene, row.path))
                    .ToDictionary(group => group.Key, group => group.ToDictionary(row => row.stock, row => row.key));
                instance = this;
                harmony = new Harmony(Id);
                var callback = new HarmonyMethod(typeof(StaticTextPlugin), nameof(OnTextEnabled));
                callback.after = new[] { LoaderId };
                foreach (var type in new[] { typeof(Text), typeof(TextMeshProUGUI), typeof(TextMeshPro), typeof(Dropdown) })
                {
                    if (type == typeof(Dropdown) && LocalyssationBuild.IsDesperaskiCompatibility)
                    {
                        harmony.Patch(AccessTools.DeclaredMethod(typeof(Selectable), "OnEnable"),
                            postfix: new HarmonyMethod(typeof(StaticTextPlugin), nameof(OnSelectableEnabled)) { after = callback.after });
                        continue;
                    }
                    harmony.Patch(AccessTools.Method(type, "OnEnable"), postfix: callback);
                }
                if (document.loaderUiVariants != null && document.loaderUiVariants.Length > 0)
                    LoaderUiVariants.Register(harmony, document.loaderUiVariants);
                var fieldTokens = (document.displayFieldMethods ?? Array.Empty<LocalDisplayFields.MethodBinding>())
                    .Select(row => row.token).ToHashSet();
                var managed = document.managed ?? Array.Empty<LocalDisplayLiterals.MethodBinding>();
                LocalDisplayLiterals.Register(harmony, managed.Where(row => !fieldTokens.Contains(row.token)),
                    note => Logger.LogWarning(note));
                if (document.displayFields != null && document.displayFieldMethods != null)
                    LocalDisplayFields.Register(harmony, document.displayFields, document.displayFieldMethods,
                        document.resourceLabelVariants, managed.Where(row => fieldTokens.Contains(row.token)).ToArray(),
                        note => Logger.LogWarning(note));
                if (document.triggerMessages != null && document.receiverFormats != null)
                    TriggerMessages.Register(harmony, document.triggerMessages, document.receiverFormats,
                        document.directSystemFormats, document.gameLogicFormats, document.localLogicFormats,
                        document.chatEmoteFormats);
                if (document.tutorialFormats != null)
                    TutorialMessages.Register(harmony, document.tutorialFormats);
                if (document.questTriggerLabels != null)
                    QuestTriggerLabels.Register(harmony, document.questTriggerLabels);
                if (document.equipmentBonusText != null)
                    EquipmentBonusText.Register(harmony, document.equipmentBonusText, note => Logger.LogWarning(note));
                if (document.skillTooltipFormats != null)
                    SkillTooltipFormats.Register(harmony, document.skillTooltipFormats, note => Logger.LogWarning(note));
                if (document.currencyDropFormats)
                    CurrencyDropFormats.Register(harmony);
                if (document.modifiedNameFormats)
                    ModifiedNames.Register(harmony);
                if (document.partyQuestFormats != null)
                    PartyQuestShare.Register(harmony, document.partyQuestFormats);
                if (document.creepCounterFormats)
                    QuestCreepFormats.Register(harmony);
                if (document.portalDialogFormats != null)
                    PortalDialogText.Register(harmony, document.portalDialogFormats);
                if (document.questRowFormats != null)
                    QuestRowCaptions.Register(harmony, document.questRowFormats);
                if (document.questDetailsFormats)
                    QuestDetailsText.Register(harmony);
                if (document.tooltipLabels)
                    TooltipLabels.Register(harmony);
                QuestAcceptanceText.Register(harmony);
                HudClockText.Register(harmony);
                ScreenTextLayout.Register(harmony, ApplyCharacterPlaceholder);
                SettingsTextLayout.Register(harmony);
                SortButtonIcon.Register(harmony);
                GalleryControlLabels.Register(harmony);
                HomebreweryText.Register(Path.GetDirectoryName(path), note => Logger.LogWarning(note));
                RightToLeftText.Register(harmony, Path.GetDirectoryName(path), note => Logger.LogWarning(note));
                ComplexScriptText.Register(harmony, Path.GetDirectoryName(path), document.thaiCreationBreaks,
                    note => Logger.LogWarning(note));
                if (document.preserveCameraCounters)
                {
                    var settings = AccessTools.TypeByName("SettingsManager");
                    cameraCounters = new[] { "_cameraVertText", "_cameraHorizText", "_cameraFieldOfViewText",
                        "_cameraSmoothingText", "_cameraSensitivityText" }
                        .Select(name => AccessTools.Field(settings, name)).ToArray();
                    harmony.Patch(AccessTools.DeclaredMethod(settings, "Start"),
                        postfix: new HarmonyMethod(typeof(StaticTextPlugin), nameof(KeepCameraCountersLive))
                        { after = new[] { LoaderId } });
                }
                Localyssation.Localyssation.instance.OnLanguageChanged += UpdateLanguage;
                SceneManager.sceneLoaded += OnSceneLoaded;
                SceneManager.sceneUnloaded += ForgetDestroyed;
            }
            catch (Exception error)
            {
                Stop();
                Logger.LogError(error);
            }
        }

        private void Start()
        {
            if (instance == this)
                UpdateLanguage(LanguageManager.CurrentLanguage);
        }

        private void OnDestroy() => Stop();

        private void Stop()
        {
            if (instance != this)
                return;
            if (Localyssation.Localyssation.instance != null)
                Localyssation.Localyssation.instance.OnLanguageChanged -= UpdateLanguage;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= ForgetDestroyed;
            harmony?.UnpatchSelf();
            HomebreweryText.Stop();
            LocalDisplayLiterals.Clear();
            LocalDisplayFields.Clear();
            TriggerMessages.Clear();
            TutorialMessages.Clear();
            QuestTriggerLabels.Clear();
            EquipmentBonusText.Clear();
            SkillTooltipFormats.Clear();
            PartyQuestShare.Clear();
            PortalDialogText.Clear();
            LoaderUiVariants.Clear();
            QuestRowCaptions.Clear();
            instance = null;
        }

        private void ForgetDestroyed(Scene scene)
        {
            foreach (var slot in applied.Keys.Where(slot => !slot.Item1).ToArray())
                applied.Remove(slot);
        }

        private static void OnTextEnabled(Component __instance) =>
            instance?.Apply(__instance, LanguageManager.CurrentLanguage);

        private static void OnSelectableEnabled(Selectable __instance)
        {
            if (__instance is Dropdown dropdown)
                OnTextEnabled(dropdown);
        }

        private static void KeepCameraCountersLive(Component __instance)
        {
            var fields = instance?.cameraCounters;
            if (fields == null)
                return;
            foreach (var field in fields)
                if (field?.GetValue(__instance) is Text counter && counter
                    && counter.GetComponent<LangAdjustableUIText>() is LangAdjustableUIText adjustable)
                    adjustable.newTextFunc = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) =>
            UpdateLanguage(LanguageManager.CurrentLanguage);

        private void UpdateLanguage(Language language)
        {
            foreach (var text in Resources.FindObjectsOfTypeAll<Text>())
                Apply(text, language);
            foreach (var text in Resources.FindObjectsOfTypeAll<TMP_Text>())
                Apply(text, language);
            foreach (var text in Resources.FindObjectsOfTypeAll<TextMesh>())
                Apply(text, language);
            foreach (var dropdown in Resources.FindObjectsOfTypeAll<Dropdown>())
                Apply(dropdown, language);
            GalleryControlLabels.RefreshFilters(language);
            HomebreweryText.Refresh();
        }

        private void Apply(Component component, Language language)
        {
            if (!component || language == null || !component.gameObject.scene.isLoaded)
                return;
            if (component is Text screenText)
            {
                ScreenTextLayout.Prepare(screenText);
                SettingsTextLayout.Prepare(screenText);
                GalleryControlLabels.ApplyMods(screenText, language);
                GalleryControlLabels.ApplyShowItem(screenText, language);
                if (IsCharacterPlaceholder(screenText))
                {
                    ApplyCharacterPlaceholder(screenText, language);
                    return;
                }
            }
            var type = component.GetType();
            if (type != typeof(Text) && type != typeof(TextMeshProUGUI) && type != typeof(TextMeshPro)
                && type != typeof(TextMesh) && type != typeof(Dropdown))
                return;
            if (HasUpstreamTranslation(component) || component.GetComponents(type).Length != 1)
                return;
            var segments = new List<string>();
            for (var parent = component.transform; parent != null; parent = parent.parent)
                segments.Add(parent.name);
            segments.Reverse();
            var scene = component.gameObject.scene.name;
            if (scene == "DontDestroyOnLoad" && segments[0] == "_SteamManager"
                && component is Text steamCaption && steamCaption.GetComponentInParent<InputField>() is InputField entry
                && entry.textComponent == steamCaption)
                return;
            if (component is Dropdown dropdown)
            {
                var changed = false;
                for (var index = 0; index < dropdown.options.Count; index++)
                {
                    var option = dropdown.options[index];
                    var kind = $"{type.FullName}/{dropdown.options.Count}/{index}";
                    var next = Translate(component, index, kind, scene, segments, option.text, language);
                    if (next != option.text)
                    {
                        option.text = next;
                        changed = true;
                    }
                }
                if (changed)
                    dropdown.RefreshShownValue();
                return;
            }
            if (component is Text legacy)
            {
                var next = Translate(component, -1, type.FullName, scene, segments, legacy.text, language);
                if (next != legacy.text)
                    legacy.text = next;
            }
            else if (component is TMP_Text tmp)
            {
                var next = Translate(component, -1, type.FullName, scene, segments, tmp.text, language);
                if (next != tmp.text)
                    tmp.text = next;
            }
            else if (component is TextMesh mesh)
            {
                var next = Translate(component, -1, type.FullName, scene, segments, mesh.text, language);
                if (next != mesh.text)
                    mesh.text = next;
            }
        }

        private static bool IsCharacterPlaceholder(Text hint)
        {
            if (hint.name != "Placeholder" || !(hint.transform.parent is Transform field))
                return false;
            return field.name == "_input_characterName" && field.parent?.name == "_dolly_characterNameInput"
                    && field.parent.parent?.name == "Canvas_characterCreation"
                || field.name == "_input_characterDeleteConfirm" && field.parent?.name == "_backdrop_deleteCharacter"
                    && field.parent.parent?.name == "_dolly_characterDeletePrompt"
                    && field.parent.parent.parent?.name == "Canvas_characterSelect";
        }

        private void ApplyCharacterPlaceholder(Text hint, Language language)
        {
            if (language == null || !IsCharacterPlaceholder(hint))
                return;
            var names = new List<string>();
            for (var parent = hint.transform; parent != null; parent = parent.parent)
                names.Add(parent.name);
            names.Reverse();
            var value = Translate(hint, -1, typeof(Text).FullName, hint.gameObject.scene.name, names,
                hint.text, language, true);
            if (value != hint.text)
                hint.text = value;
            if (hint.transform.parent.name == "_input_characterDeleteConfirm")
                ScreenTextLayout.FitControl(hint);
        }

        private string Translate(Component component, int index, string kind, string scene,
                                 List<string> segments, string current, Language language, bool characterPlaceholder = false)
        {
            var slot = (component, index);
            applied.TryGetValue(slot, out var previous);
            var expected = StaticTextMatch.StockForRetry(current, previous?.Stock, previous?.Value);
            var key = StaticTextMatch.Find(bindings, kind, scene, segments, expected);
            if (key == null && characterPlaceholder && scene == "DontDestroyOnLoad")
                key = StaticTextMatch.Find(bindings, kind, "01_rootScene", segments, expected);
            if (key == null && previous == null)
                return current;
            var next = key != null && language.TryGetString(key, out var localized) ? localized : expected;
            if (component is TextMeshPro world && !world.isRightToLeftText
                && (world.name == "_text_npcName" || world.name == "_text_npcSubtitle"))
                next = RightToLeftText.WorldCaption(next, world.richText, language.info.code);
            if (next != expected && expected == "Host Console Log Terminal" && component.name == "_text_consoleTextField")
                next += "\n";
            if (key != null && next != expected)
                applied[slot] = new AppliedText(expected, next);
            else
                applied.Remove(slot);
            return next;
        }

        private static bool HasUpstreamTranslation(Component component)
        {
            if (component is Text text)
                return LangAdjustables.registeredTexts.TryGetValue(text, out var legacy) && legacy.newTextFunc != null;
            if (component is TextMeshProUGUI ui)
                return LangAdjustables.registeredTMProUGUITexts.TryGetValue(ui, out var caption) && caption.newTextFunc != null;
            if (component is TextMeshPro world)
                return LangAdjustables.registeredTextMeshPro.TryGetValue(world, out var label) && label.newTextFunc != null;
            if (component is Dropdown dropdown)
                return LangAdjustables.registeredDropdowns.TryGetValue(dropdown, out var options) && options.newTextFuncs != null;
            return false;
        }
    }
}
