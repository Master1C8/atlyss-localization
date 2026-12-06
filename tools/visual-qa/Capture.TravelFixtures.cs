using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Localyssation.LanguageModule;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed partial class Capture
{
    private Creep auditCombatTarget;

    private string AuditTravelFixture(string command, MainMenuManager menu)
    {
        var player = Player._mainPlayer;
        Require(testPlayer && menu._mainMenuCondition == MainMenuCondition.In_Game
            && AtlyssNetworkManager._current && AtlyssNetworkManager._current._soloMode
            && player && player.isServer && player.isLocalPlayer,
            "Expected the local disposable host profile");
        if (command == "travel-ready-location")
            return player._bufferingStatus ? "loading" : player.gameObject.scene.path;
        Require(!player._bufferingStatus, "Wait for the disposable host to arrive");
        switch (command)
        {
            case "travel-fixture-unlock-outer-gate":
            case "travel-fixture-unlock-arena-gate":
                Require(player.gameObject.scene.name == "_zone00_sanctum", "The starting scene has changed");
                var questing = player._pQuest;
                bool arena = command == "travel-fixture-unlock-arena-gate";
                string destination = arena ? "Sanctum Arena" : "Outer Sanctum";
                string expectedQuest = arena ? "A Warm Welcome" : "Communing Catacombs";
                var gate = FindLocalPortals().SingleOrDefault(value => value._scenePortal._portalCaptionTitle == destination);
                Require(gate && !gate._netDisablePortal && !gate._disableIfSoloMode
                    && gate._openPortalIfQuestComplete && gate._scriptQuestOverride,
                    "Expected the stock quest-gated exit for " + destination);
                var prerequisite = gate._scriptQuestOverride;
                Require(prerequisite._questName == expectedQuest,
                    "Actual prerequisite for " + destination + ": " + prerequisite._questName);
                Require(questing._questProgressData.Count == 0 && questing._finishedQuests.Count == 0,
                    "Expected an unused in-memory quest profile");
                // Seed the stock gate's prerequisite without invoking quest completion or achievements.
                questing._finishedQuests.Add(prerequisite._questName, prerequisite);
                AccessTools.DeclaredMethod(typeof(Portal), "Handle_QuestOverrideConditions")
                    .Invoke(gate, new object[] { player });
                Require(gate._isPortalOpen, "The stock quest gate stayed closed after applying its exact prerequisite");
                return "the stock gate accepted the in-memory " + expectedQuest + " prerequisite";
            case "travel-portal-approach":
                var portal = FindLocalPortals().FirstOrDefault(value => value._isPortalOpen
                    && value._scenePortal._portalCaptionTitle == "Outer Sanctum");
                Require(portal && InGameUI._current, "Expected the open Outer Sanctum gate");
                var approach = portal.transform.position + Vector3.up;
                player._netTransform.RpcTeleport(approach, player.transform.rotation);
                return "placed disposable character next to the stock Outer Sanctum gate";
            case "travel-portal-caption-state":
                ShowAuditPortalCaption(player);
                var panelGroup = Field<CanvasGroup>(InGameUI._current, "_portalCaptionGroup");
                return panelGroup.alpha > 0.65f ? "visible" : "waiting for the stock interaction";
            case "travel-portal-caption-check":
                ShowAuditPortalCaption(player);
                var caption = Field<Text>(InGameUI._current, "_portalCaptionText");
                Require(caption && caption.isActiveAndEnabled && caption.text.Contains(SceneText("MAP_NAME_OUTER_SANCTUM")),
                    "Expected the localized Outer Sanctum caption");
                var interaction = Field<Text>(InGameUI._current, "_contextPromptText");
                Require(interaction.text == SceneText("INTERACT_TELEPORT"),
                    "The portal still uses the untranslated interaction caption: " + interaction.text);
                return AuditSurface("portal-caption", InGameUI._current.transform);
            case "travel-dungeon-dialog":
                var dungeonGate = FindLocalPortals().SingleOrDefault(value => value._isPortalOpen
                    && value._scenePortal._portalCaptionTitle == "Sanctum Catacombs"
                    && value._scenePortal._portalType == PortalType.DUNGEON);
                Require(dungeonGate && dungeonGate._scenePortal._portalDialogTrigger,
                    "Expected the open Sanctum Catacombs dialogue");
                var dungeonTrigger = dungeonGate._scenePortal._portalDialogTrigger;
                var dungeonData = dungeonTrigger._scriptDialogData;
                Require(dungeonData && dungeonData.name == "dialogData_dungeonPortal", "Expected the stock dungeon script");
                DialogManager._current._dialogIntroductionTags.Remove(dungeonData._nameTag);
                gameplayService = DialogUIPrompt.DUNGEON_PORTAL;
                dungeonTrigger.BeginDialog(dungeonData);
                return "opened the stock Sanctum Catacombs dialogue";
            case "travel-dungeon-intro-state":
            case "travel-dungeon-intro-frame":
                var dungeonDialogue = DialogManager._current;
                var intro = Field<Text>(dungeonDialogue, "_dialogTextField");
                bool introReady = dungeonDialogue._isDialogEnabled && intro
                    && intro.text == SceneText("DIALOGDATA_DUNGEONPORTAL_INTRODUCTION_BRANCH_0_DIALOG_0_INPUT");
                if (command == "travel-dungeon-intro-state")
                    return introReady ? "intro visible" : "revealing introduction";
                Require(introReady, "Expected the localized first visit introduction");
                return AuditSurface("catacombs-intro", dungeonDialogue.transform);
            case "travel-dungeon-state":
                var dungeonManager = DungeonPortalManager._current;
                return dungeonManager._isOpen && dungeonManager._setPortal ? "open" : "waiting";
            case "travel-dungeon-check":
                var dungeon = DungeonPortalManager._current;
                Require(dungeon._isOpen && dungeon._setPortal && dungeon._setPortal._scenePortal._portalCaptionTitle == "Sanctum Catacombs",
                    "Expected the Sanctum Catacombs difficulty screen");
                var dungeonName = dungeon.GetComponentsInChildren<Text>()
                    .SingleOrDefault(text => text.isActiveAndEnabled && text.name == "_text_dungeonName");
                Require(dungeonName && dungeonName.text == "- " + SceneText("MAP_NAME_SANCTUM_CATACOMBS") + " -",
                    "Expected the localized Catacombs title in the difficulty picker");
                Canvas.ForceUpdateCanvases();
                var dungeonMesh = dungeonName.canvasRenderer.GetMesh();
                Require(dungeonMesh && dungeonMesh.vertexCount > 0, "The difficulty title is not painted");
                var dungeonCanvas = dungeonName.canvas.rootCanvas;
                var dungeonCamera = dungeonCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : dungeonCanvas.worldCamera;
                var dungeonInk = ScreenBounds(dungeonName.rectTransform, dungeonMesh.bounds.min, dungeonMesh.bounds.max, dungeonCamera);
                Require(dungeonInk.xMin >= 4f && dungeonInk.xMax <= Screen.width - 4f,
                    "The difficulty title exceeds the screen bounds: " + dungeonInk);
                var zone = dungeon._scenePortal;
                var format = SceneText("DUNGEON_PORTAL_ENTER_LEVELED_FORMAT");
                foreach (var (suffix, iconName, minimum, maximum) in new[]
                {
                    ("easy", "_ico_easyDungeon_bk", zone._easyLevelRequirement, zone._maxEasyLevel),
                    ("normal", "_ico_normalDungeon_bk", zone._normalLevelRequirement, zone._maxNormalLevel),
                    ("hard", "_icon_hardlDungeon_bk", zone._hardLevelRequirement, zone._maxHardLevel)
                })
                {
                    var difficultyCaption = Field<Text>(dungeon, "_dungeonButtonText_" + suffix);
                    Require(difficultyCaption && difficultyCaption.isActiveAndEnabled
                        && difficultyCaption.text == string.Format(format, minimum, maximum),
                        "The difficulty option is stale: " + difficultyCaption?.text);
                    CheckCaptionIconGap(difficultyCaption,
                        difficultyCaption.transform.parent.Find(iconName) as RectTransform, true);
                }
                return AuditSurface("catacombs-difficulty", dungeon.transform, "localized title and all three difficulty options; icon clearance verified");
            case "travel-dungeon-enter-easy":
                var picker = DungeonPortalManager._current;
                Require(picker && picker._isOpen && picker._setPortal
                    && picker._setPortal._scenePortal._portalCaptionTitle == "Sanctum Catacombs",
                    "Expected the stock Sanctum Catacombs difficulty picker");
                var easy = Field<Button>(picker, "_enterDungeonButton_easy");
                Require(easy.isActiveAndEnabled && easy.IsInteractable(),
                    "Expected an available Easy difficulty for the disposable character");
                easy.onClick.Invoke();
                return "activated stock Easy difficulty";
            case "travel-shrine-tutorial":
            case "travel-shrine-tutorial-state":
            case "travel-shrine-tutorial-frame":
                return AuditShrineTutorial(command, player);
            case "travel-combat-target":
            case "travel-combat-target-ready":
            case "travel-combat-target-approach":
            case "travel-combat-target-in-range":
            case "travel-combat-target-close":
            case "travel-combat-target-frame":
                return AuditCombatTarget(command, player);
            case "travel-map-banner":
            case "travel-map-banner-state":
            case "travel-map-banner-frame":
                return AuditMapBanner(command, player);
            case "travel-map-banner-death":
                Require(player._currentPlayerCondition == PlayerCondition.DEAD
                    && !InGameUI._current._mapInstanceTitleGroup.gameObject.activeSelf,
                    "The map title is competing with the death prompt");
                return "map title hidden while the death prompt is active";
            case "travel-vanity-dialog":
                var trigger = UnityEngine.Object.FindObjectsOfType<DialogTrigger>().FirstOrDefault(candidate =>
                    candidate._scriptDialogData && candidate._scriptDialogData.name == "dialogData_vanityMirror");
                Require(trigger, "Missing the stock vanity mirror interaction");
                var dialogue = DialogManager._current;
                if (dialogue._isDialogEnabled)
                    dialogue.End_Dialog();
                var data = trigger._scriptDialogData;
                if (!dialogue._dialogIntroductionTags.Contains(data._nameTag))
                    dialogue._dialogIntroductionTags.Add(data._nameTag);
                trigger.BeginDialog(data);
                Require(dialogue._isDialogEnabled, "The vanity dialogue did not open");
                return "opened the repeat visit dialogue";
            case "travel-vanity-state":
                var dialogueState = DialogManager._current;
                if (!dialogueState._isDialogEnabled)
                    return "closed";
                var shownLine = Field<Text>(dialogueState, "_dialogTextField");
                var targetLine = Field<string>(dialogueState, "_dialogReference");
                if (string.IsNullOrWhiteSpace(targetLine) || shownLine.text != targetLine)
                    return "revealing dialogue";
                if (VanityMirrorManager._current && VanityMirrorManager._current._isOpen
                    && dialogueState._currentDialogUIPrompt == DialogUIPrompt.VANITY_MIRROR)
                    return "mirror open";
                return Field<MenuElement>(dialogueState, "_dialogSelectionElement").isEnabled
                    ? "choices open" : "revealing dialogue";
            case "travel-vanity-choices-frame":
                var choicesPanel = Field<MenuElement>(DialogManager._current, "_dialogSelectionElement");
                Require(choicesPanel.isEnabled, "Expected visible stock choices");
                return AuditSurface("vanity-choices", choicesPanel.transform);
            case "travel-vanity-choice":
                var manager = DialogManager._current;
                Require(manager._isDialogEnabled && Field<MenuElement>(manager, "_dialogSelectionElement").isEnabled,
                    "Expected the stock dialogue choices");
                var choices = Field<Dialog>(manager, "_currentDialog")._dialogSelections;
                int index = Array.FindIndex(choices, choice => choice._setDialogIndex == 1);
                var buttons = Field<List<Button>>(manager, "_selectionButtons");
                Require(index >= 0, "The repeat dialogue has no mirror branch");
                var mirrorChoice = SceneText("DIALOGDATA_VANITYMIRROR_BRANCH_0_DIALOG_0_SELECTION_" + index);
                var choiceButton = buttons.LastOrDefault(button => button && button.IsInteractable()
                    && button.GetComponentInChildren<Text>()?.text == mirrorChoice);
                Require(choiceButton,
                    "Missing the vanity mirror choice");
                choiceButton.onClick.Invoke();
                return "selected the stock vanity mirror branch";
            case "travel-vanity-language":
                var openDialogue = DialogManager._current;
                var currentLine = Field<Text>(openDialogue, "_dialogTextField");
                var captions = Enumerable.Range(0, 4).Select(i =>
                    SceneText("DIALOGDATA_VANITYMIRROR_BRANCH_1_DIALOG_0_INPUT_ALT_" + i)).ToArray();
                Require(openDialogue._currentDialogUIPrompt == DialogUIPrompt.VANITY_MIRROR
                    && currentLine && captions.Contains(currentLine.text.Trim()),
                    "Mirror is not showing a complete localized stock service line: " + currentLine?.text);
                return "stock mirror service line verified";
            case "travel-fixture-death":
                Require(player._currentPlayerCondition == PlayerCondition.ACTIVE
                    && player._playerZoneType != ZoneType.Safe && player._statusEntity._currentHealth > 0,
                    "Expected an active test character in a combat zone");
                player._statusEntity.Subtract_Health(player._statusEntity._currentHealth);
                return "applied stock damage to the disposable profile";
            case "travel-death-state":
                var death = Find<DeathPromptManager>();
                return player._currentPlayerCondition == PlayerCondition.DEAD && death
                    && Field<MenuElement>(death, "_deathPromptElement").isEnabled
                    ? "prompt open" : player._currentPlayerCondition.ToString();
            case "travel-death-check":
            case "travel-death-tear-check":
                var deathPrompt = Find<DeathPromptManager>();
                Require(deathPrompt && player._currentPlayerCondition == PlayerCondition.DEAD, "Expected the stock death prompt");
                var panel = Field<MenuElement>(deathPrompt, "_deathPromptElement");
                Require(panel.isEnabled, "Death prompt has not opened");
                var deathLayout = CheckGameplayCaptions(panel.transform, "DEATH_PROMPT_", "HEADER", "RELEASE_SOUL_BUTTON");
                Require(deathLayout.EndsWith("bounds-ok", StringComparison.Ordinal), "Death prompt layout: " + deathLayout);
                if (command == "travel-death-tear-check")
                {
                    var tear = Field<Text>(deathPrompt, "_useTearButtonText");
                    Require(tear.isActiveAndEnabled && tear.text == string.Format(SceneText("USER_TIER_PROMPT_FORMAT"), 1),
                        "Expected the localized revival item caption: " + tear.text);
                    var issue = InspectCreationCaption(tear);
                    Require(issue == null, "Revival item caption layout: " + issue);
                    var tearIcon = tear.transform.parent.Find("_useTearIcon").GetComponent<Image>();
                    Canvas.ForceUpdateCanvases();
                    var canvas = tear.canvas.rootCanvas;
                    var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                    var mesh = tear.canvasRenderer.GetMesh();
                    Require(tearIcon.isActiveAndEnabled && mesh && mesh.vertexCount > 0, "Expected the painted revival button and its item icon");
                    var labelBounds = ScreenBounds(tear.rectTransform, mesh.bounds.min, mesh.bounds.max, camera);
                    var iconBounds = ScreenBounds(tearIcon.rectTransform, tearIcon.rectTransform.rect.min,
                        tearIcon.rectTransform.rect.max, camera);
                    Require(labelBounds.xMax + 3f <= iconBounds.xMin,
                        "Revival text overlaps the stock item icon: " + labelBounds + " vs " + iconBounds);
                    return AuditSurface("death-prompt-with-tear", panel.transform, deathLayout);
                }
                return AuditSurface("death-prompt", panel.transform, deathLayout);
            case "travel-fixture-tear":
            case "travel-fixture-remove-tear":
                const string tearName = "Angela's Tear";
                var carried = player._pInventory._heldItems;
                Require(player._currentPlayerCondition == PlayerCondition.DEAD && GameManager._current.Locate_Item(tearName),
                    "Expected the dead disposable character and the stock revival item");
                if (command == "travel-fixture-tear")
                {
                    Require(!carried.Any(item => item._itemName == tearName), "The fixture already has a revival item");
                    carried.Add(new ItemData { _itemName = tearName });
                    return "placed one stock revival item in the disposable inventory";
                }
                Require(carried.RemoveAll(item => item._itemName == tearName) == 1,
                    "Expected to remove exactly one disposable revival item");
                return "cleared the disposable revival item";
            case "travel-fixture-respawn":
                var prompt = Find<DeathPromptManager>();
                Require(prompt && player._currentPlayerCondition == PlayerCondition.DEAD, "Expected the stock death prompt");
                prompt.Init_ReleaseSoul();
                return "requested stock respawn from the death prompt";
            default:
                throw new ArgumentException("Unknown travel audit action");
        }
    }

    private string AuditMapBanner(string command, Player player)
    {
        var hud = InGameUI._current;
        Require(hud && player._currentPlayerCondition == PlayerCondition.ACTIVE,
            "Expected the stock map title for an active disposable player");
        if (command == "travel-map-banner")
        {
            hud.Init_MapTitleDisplay(string.Empty);
            return "replayed the stock location banner";
        }
        var banner = hud._mapInstanceTitleGroup;
        if (command == "travel-map-banner-state")
            return banner.gameObject.activeInHierarchy && banner.alpha >= .75f ? "visible" : "waiting";
        string key;
        switch (player.gameObject.scene.name)
        {
            case "_zone00_sanctum": key = "SANCTUM"; break;
            case "_zone00_outerSanctum": key = "OUTER_SANCTUM"; break;
            case "map_dungeon00_sanctumCatacombs": key = "SANCTUM_CATACOMBS"; break;
            case "_zone00_sanctumArena": key = "SANCTUM_ARENA"; break;
            default: throw new InvalidOperationException("Unexpected test location " + player.gameObject.scene.name);
        }
        var name = Field<Text>(hud, "_mapNameText");
        var subtitle = Field<Text>(hud, "_mapZoneTypeText");
        var zone = player._playerZoneType.ToString().ToUpperInvariant();
        Require(name.text == SceneText("MAP_NAME_" + key)
            && subtitle.text == "- " + SceneText("VNREVIVAL_MAP_ZONE_" + zone) + " -",
            "Unexpected banner for the active locale: " + name.text + " / " + subtitle.text);
        Canvas.ForceUpdateCanvases();
        var issue = InspectCreationCaption(name) ?? InspectCreationCaption(subtitle);
        Require(issue == null, "Map banner layout: " + issue);
        var minimap = Field<TMP_Text>(hud, "_text_sceneCardName");
        var clock = (RectTransform)minimap.transform.parent.Find("_dayNightPendulum");
        var display = minimap.enabled ? (Graphic)minimap : minimap.GetComponentInChildren<Text>();
        Require(display && display.isActiveAndEnabled && clock && minimap.text == name.text,
            "Expected the active localized minimap title: " + minimap.text);
        Bounds painted;
        if (display == minimap)
        {
            minimap.ForceMeshUpdate();
            var characters = minimap.textInfo.characterInfo;
            var visible = characters.Take(minimap.textInfo.characterCount).Where(character => character.isVisible).ToArray();
            Require(visible.Length > 0, "The stock minimap title did not paint visible glyphs: " + minimap.text);
            painted = new Bounds(visible[0].bottomLeft, Vector3.zero);
            foreach (var character in visible)
            {
                painted.Encapsulate(character.bottomLeft);
                painted.Encapsulate(character.topRight);
            }
        }
        else
        {
            var mesh = display.canvasRenderer.GetMesh();
            Require(mesh && mesh.vertexCount > 0, "The minimap caption did not paint visible glyphs: " + minimap.text);
            painted = mesh.bounds;
        }
        Require(painted.size.x > 6f && painted.size.y > 8f,
            $"Minimap title is too small: {minimap.text} ({painted.size.x:0.#} × {painted.size.y:0.#})");
        var root = display.canvas.rootCanvas;
        var camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
        var ink = ScreenBounds(display.rectTransform, painted.min, painted.max, camera);
        var iconBounds = ScreenBounds(clock, clock.rect.min, clock.rect.max, camera);
        Require(ink.xMin >= 4f && ink.xMax + 2f <= iconBounds.xMin && ink.yMax <= Screen.height,
            "The minimap title is outside the safe area: " + ink + " vs " + iconBounds);
        if (key == "SANCTUM_ARENA")
        {
            var flag = hud._autoPVPFlagCounter;
            var state = player._pPvp._arena_autoFlagTimer;
            Require(flag && flag.isActiveAndEnabled
                && flag.text == (state > 0 ? state.ToString() : SceneText("VNREVIVAL_LITERAL_100665281_83")),
                "Expected the stock countdown or the localized active PvP status");
            var field = (RectTransform)flag.transform.parent;
            var flagIcon = (RectTransform)field.Find("_arenaPvpIcon");
            CheckAppearanceCaptionInk(flag, field, "arena PvP status", 1f);
            var flagInk = flag.canvasRenderer.GetMesh().bounds;
            var flagStart = field.InverseTransformPoint(flag.rectTransform.TransformPoint(flagInk.min)).x;
            var flagIconEnd = field.InverseTransformPoint(flagIcon.TransformPoint(flagIcon.rect.max)).x;
            Require(flagStart >= flagIconEnd + 2f, "The arena PvP caption overlaps its icon");
        }
        return AuditSurface("map-banner-" + key.ToLowerInvariant().Replace('_', '-'), hud.transform,
            "two localized banner captions and minimap title; bounds-ok");
    }

    private string AuditShrineTutorial(string command, Player player)
    {
        const string key = "VNREVIVAL_FIELD_05B722C240A805DDBCC7D0EF29CA8E3025467393DE2B44C83B842C35704B37FB";
        const string stock = "This is a Resurrection Shrine. In dungeons, you will respawn to one if you die.";
        var manager = TutorialManager._current;
        var translated = SceneText(key);
        Require(manager && player.gameObject.scene.name == "map_dungeon00_sanctumCatacombs",
            "Expected the stock Catacombs tutorial canvas");
        if (command == "travel-shrine-tutorial")
        {
            var trigger = UnityEngine.Object.FindObjectsOfType<TutorialTrigger>().FirstOrDefault(value =>
                value.gameObject.scene == player.gameObject.scene && !value._isGamepadTutorial
                && !value._isKeyboardTutorial && !string.IsNullOrEmpty(value._tutorialTag)
                && (value._tutorialPrompt == translated || value._tutorialPrompt == stock));
            var collider = player.GetComponentInChildren<Collider>();
            Require(trigger && collider, "Expected a stock resurrection shrine trigger and a disposable player collider");
            var profile = ProfileDataManager._current._tutorialProfile;
            var originalTags = profile._tutorialTags;
            try
            {
                profile._tutorialTags = originalTags.Where(tag => tag != trigger._tutorialTag).ToArray();
                manager._finishedTutorialTags.Remove(trigger._tutorialTag);
                AccessTools.DeclaredMethod(typeof(TutorialTrigger), "OnTriggerEnter")
                    .Invoke(trigger, new object[] { collider });
                manager.CancelInvoke("Init_ChatMessageRelay");
            }
            finally
            {
                profile._tutorialTags = originalTags;
            }
            Require(manager._tutorialText.text == translated,
                "The shrine tutorial did not display the authored caption: " + manager._tutorialText.text);
            return "activated the stock shrine tutorial";
        }
        bool ready = manager._tutorialCanvasGroup.alpha > .65f && manager._tutorialText.text == translated;
        if (command == "travel-shrine-tutorial-state")
            return ready ? "visible" : "waiting";
        Require(ready, "Expected the visible localized shrine tutorial");
        Canvas.ForceUpdateCanvases();
        var caption = manager._tutorialText;
        var mesh = caption.canvasRenderer.GetMesh();
        var backdrop = caption.transform.parent as RectTransform;
        Require(mesh && mesh.vertexCount > 0 && backdrop, "Expected painted tutorial text inside its stock backdrop");
        var locale = LanguageManager.CurrentLanguage.info.code;
        if (locale == "th-vnrevival" || locale == "hi-vnrevival")
        {
            var vectorCoordinates = mesh.uv;
            Require(caption.mainTexture == Texture2D.whiteTexture && vectorCoordinates.Length == mesh.vertexCount
                && vectorCoordinates.All(uv => (uv - new Vector2(.5f, .5f)).sqrMagnitude < .0001f),
                "The visible tutorial still has legacy font-atlas vertices: " + locale);
        }
        var canvas = caption.canvas.rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var ink = ScreenBounds(caption.rectTransform, mesh.bounds.min, mesh.bounds.max, camera);
        var bounds = ScreenBounds(backdrop, backdrop.rect.min, backdrop.rect.max, camera);
        bool fits = ink.xMin >= bounds.xMin - 1f && ink.yMin >= bounds.yMin - 1f
            && ink.xMax <= bounds.xMax + 1f && ink.yMax <= bounds.yMax + 1f;
        Require(fits, $"Tutorial ink outside backdrop: {ink} vs {bounds}");
        return AuditSurface("shrine-tutorial", manager.transform, "authored caption; bounds-ok");
    }

    private string AuditCombatTarget(string command, Player player)
    {
        var display = TargetInfoDisplayManager._current;
        Require(display && player._currentPlayerCondition == PlayerCondition.ACTIVE,
            $"Expected an active disposable character; target display={display != null}; "
                + $"condition={player._currentPlayerCondition}; health={player._statusEntity._currentHealth}");
        if (command == "travel-combat-target-close")
        {
            AccessTools.DeclaredMethod(typeof(PlayerTargeting), "Client_EndTarget").Invoke(player._pTargeting, null);
            display._setStatusEntityTarget = null;
            auditCombatTarget = null;
            player._statusEntity.Add_Health(player._pStats._statStruct._maxHealth);
            return "cleared the disposable stock target";
        }
        var targeting = player._pTargeting;
        float range = Field<float>(targeting, "_targeterCastLength");
        if (command == "travel-combat-target-ready" || command == "travel-combat-target-approach")
        {
            Require(player.gameObject.scene.name == "_zone00_outerSanctum", "Expected the Outer Sanctum field");
            var spawners = UnityEngine.Object.FindObjectsOfType<CreepSpawner>()
                .Where(spawner => spawner.gameObject.scene == player.gameObject.scene && !spawner._creepArena
                    && spawner._creepToSpawn && !spawner._disableSpawner).ToArray();
            var target = spawners.SelectMany(spawner => spawner._spawnedCreeps)
                .Where(creep => creep && creep._scriptCreep && !creep._scriptStatModifier
                    && creep._isTargetable && creep._currentCreepCondition == CreepCondition.ACTIVE
                    && creep._statusEntity && creep._statusEntity._currentHealth > 0)
                .OrderBy(creep => (creep.transform.position - player.transform.position).sqrMagnitude)
                .FirstOrDefault();
            if (command == "travel-combat-target-ready")
                return target ? "available" : $"waiting for a live unmodified target across {spawners.Length} field spawners";
            Require(target, "No live stock unmodified Outer Sanctum target is available");
            player._statusEntity.Add_Health(player._pStats._statStruct._maxHealth);
            auditCombatTarget = target;
            var targetPosition = target._statusEntity.transform.position;
            float distance = Vector3.Distance(player.transform.position, targetPosition);
            if (distance < range * .2f || distance >= range * .85f)
            {
                var direction = Vector3.ProjectOnPlane(player.transform.position - targetPosition, Vector3.up).normalized;
                var probe = targetPosition + direction * (range * .55f) + Vector3.up * 20f;
                Require(player.gameObject.scene.GetPhysicsScene().Raycast(probe, Vector3.down, out var ground,
                    70f, CastLayers.GroundMask), "No stock ground within targeting range");
                player._netTransform.RpcTeleport(ground.point + Vector3.up * 1.5f, player.transform.rotation);
            }
            return $"approached stock target {target._scriptCreep._creepName}; old distance {distance:F1}, range {range:F1}";
        }
        if (command == "travel-combat-target-in-range" || command == "travel-combat-target")
        {
            Require(auditCombatTarget && auditCombatTarget._statusEntity
                && auditCombatTarget._statusEntity._currentHealth > 0, "The approached field target is no longer available");
            var entity = auditCombatTarget._statusEntity;
            float distance = Vector3.Distance(player.transform.position, entity.transform.position);
            if (command == "travel-combat-target-in-range")
                return distance < range * .9f ? "in range" : $"waiting at distance {distance:F1} of {range:F1}";
            Require(distance < range && !targeting._isTargetingEntity && !player._inChat && !player._inUI,
                $"Cannot activate stock lock-on at {distance:F1} of {range:F1}");
            targeting._foundEntity = entity;
            var activate = AccessTools.GetDeclaredMethods(typeof(PlayerTargeting)).SingleOrDefault(method =>
                method.Name.StartsWith("<Client_EntityTargeting>g__Init_TargetAction|", StringComparison.Ordinal));
            Require(activate != null, "Stock lock-on action was not found");
            activate.Invoke(targeting, null);
            Require(targeting._isTargetingEntity && targeting._targetedEntity == entity,
                "The game did not activate lock-on");
            return $"locked on to stock target {auditCombatTarget._scriptCreep._creepName} at {distance:F1} of {range:F1}";
        }
        var selected = display._setStatusEntityTarget;
        var name = Field<Text>(display, "_targetNameField");
        Require(selected && selected == player._pTargeting._targetedEntity && selected._isCreep
            && name && name.isActiveAndEnabled,
            $"Expected the stock target display; locked={targeting._isTargetingEntity}, selected={(bool)selected}, active={name && name.isActiveAndEnabled}");
        var expected = SceneText("CREEP_" + Localyssation.Util.KeyUtil.Normalize(selected._isCreep._scriptCreep._creepName) + "_NAME");
        Require(name.text == expected, "The target name did not match the authored name: " + name.text);
        var issue = InspectCreationCaption(name);
        Require(issue == null, "Combat target name layout: " + issue);
        return AuditSurface("combat-target", display.transform, "authored target name; bounds-ok");
    }

    private static void ShowAuditPortalCaption(Player player)
    {
        var portal = FindLocalPortals().SingleOrDefault(candidate => candidate._isPortalOpen
            && !candidate._netDisablePortal && candidate._scenePortal._portalType == PortalType.NORMAL
            && candidate._scenePortal._portalCaptionTitle == "Outer Sanctum");
        Require(portal && !InputControlManager.current.IsInteractionInput,
            "Expected the stock Outer Sanctum portal without active input");
        // Exercise the stock caption path with the real portal as the selected fixture target.
        AccessTools.DeclaredMethod(typeof(PlayerInteract), "InteractQueue_Portal")
            .Invoke(player._pInteract, new object[] { portal });
    }
}
