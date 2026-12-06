using System;
using System.Globalization;
using System.Linq;
using Mirror;
using Steamworks;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class Capture
{
    private const string AuditLobbyName = "VNRevival QA";
    private ulong auditLobby;
    private bool auditHosting;
    private PartyObjectBehavior auditParty;

    private string AuditPrivateNetworkSession(string command, MainMenuManager menu)
    {
        var lobby = LobbyListManager._current;
        var manager = AtlyssNetworkManager._current;
        Require(lobby && manager && manager._steamworksMode && SteamManager.Initialized,
            "The private Steam lobby requires a connected Steam game");
        if (command == "network-session-prepare")
        {
            Require(!auditHosting && !testPlayer && !NetworkServer.active && !NetworkClient.active
                && SteamLobby._current && SteamLobby._current._currentLobbyID == 0
                && menu._mainMenuCondition == MainMenuCondition.ServerMenu
                && lobby._lobbyHostWindow_element.isEnabled && lobby._hostLobbyButton.IsInteractable(),
                "Expected the idle stock host window");
            var emptySlot = Array.FindIndex(ProfileDataManager._current._characterFiles, file => file._isEmptySlot);
            Require(emptySlot >= 0, "No verified empty profile slot for the private session");
            lobby._lobbyNameInput.text = AuditLobbyName;
            lobby._lobbyPasswordInput.text = string.Empty;
            lobby._lobbyMotdInput.text = string.Empty;
            lobby._lobbyTypeDropdown.value = 2;
            // CharacterSelect reloads the host settings. Mirror the fixture's choices in
            // memory because the capture bridge suppresses the stock disk write.
            ProfileDataManager._current._hostSettingsProfile = new ServerHostSettings_Profile
            {
                _serverName = AuditLobbyName,
                _globalNickname = "VNReview",
                _serverPassword = string.Empty,
                _serverMotd = string.Empty,
                _maxAllowedConnections = 2
            };
            lobby._hostLobbyButton.onClick.Invoke();
            Require(menu._mainMenuCondition == MainMenuCondition.CharacterSelect
                && menu._networkInitCondition == NetworkInitCondition.Host_Multiplayer
                && lobby._lobbyTypeDropdown.value == 2, "The stock private host route did not open character selection");
            ProfileDataManager._current.Set_FileIndex(emptySlot);
            auditHosting = true;
            return "private host selected and disposable slot ready";
        }
        if (command == "network-session-selection-frame")
        {
            Require(auditHosting && !testPlayer && menu._mainMenuCondition == MainMenuCondition.CharacterSelect
                && menu._networkInitCondition == NetworkInitCondition.Host_Multiplayer
                && lobby._lobbyTypeDropdown.value == 2, "Expected the stock private-host character picker");
            var picker = menu._characterSelectManager;
            var mode = Field<Text>(picker, "_gameModeTypeHeader");
            var nickname = picker._globalNickanmeInput;
            Require(mode.text == SceneText("CHARACTER_SELECT_HEADER_GAME_MODE_HOST_MULTIPLAYER_PRIVATE")
                && nickname.isActiveAndEnabled && nickname.text == "VNReview",
                "Expected the localized private-host mode and disposable nickname");
            CheckSelectedSlotNumber(picker._characterSelectCanvasObject.transform);
            return AuditSurface("network-host-selection", picker._characterSelectCanvasObject.transform);
        }

        if (command == "network-session-arena-location")
        {
            Require(auditHosting && auditLobby != 0 && NetworkServer.active && NetworkClient.isConnected,
                "Expected the verified private host while loading the arena");
            var local = Player._mainPlayer;
            return local && !local._bufferingStatus ? local.gameObject.scene.name : "loading";
        }

        Require(auditHosting && testPlayer && Player._mainPlayer && Player._mainPlayer.isLocalPlayer
            && !Player._mainPlayer._bufferingStatus && NetworkServer.active && NetworkClient.isConnected
            && !manager._soloMode && SteamLobby._current, "Expected the disposable private multiplayer host");
        var id = SteamLobby._current._currentLobbyID;
        var steamId = new CSteamID(id);
        Require(id != 0 && (auditLobby == 0 || auditLobby == id), "The active audit lobby was lost or replaced");
        Require(SteamMatchmaking.GetLobbyOwner(steamId) == SteamUser.GetSteamID(),
            "Steam no longer identifies the local account as the audit lobby owner");
        Require(SteamMatchmaking.GetNumLobbyMembers(steamId) == 1,
            "The audit lobby no longer has exactly one Steam member");
        Require(SteamMatchmaking.GetLobbyData(steamId, "lobbyType") == "2"
            && SteamMatchmaking.GetLobbyData(steamId, "name") == AuditLobbyName,
            "The audit lobby no longer has the expected name and private visibility");
        auditLobby = id;
        var who = TabMenu._current._whoCell;
        var chat = Player._mainPlayer._chatBehaviour;
        var player = Player._mainPlayer;
        switch (command)
        {
            case "network-session-check":
                return "private Steam host verified, one local member";
            case "network-session-players":
                OpenTab(5);
                return "opened the real multiplayer player list";
            case "network-session-players-state":
                return !Field<bool>(who, "_locatingPeers")
                    && Field<Text>(who, "_serverNameText").text.Contains(AuditLobbyName)
                    && Field<Text>(who, "_refreshProgressText").text
                        == SceneText("VNREVIVAL_LITERAL_100665907_316") ? "visible" : "pending";
            case "network-session-players-frame":
                Require(TabMenu._current._isOpen && TabMenu._current.CurrentCellSelection == 5
                    && Field<Text>(who, "_serverNameText").text.Contains(AuditLobbyName)
                    && Field<Text>(who, "_refreshProgressText").text == SceneText("VNREVIVAL_LITERAL_100665907_316"),
                    "Expected the actual private host in the player list");
                CheckPlayerColumns(who.transform);
                return AuditSurface("network-hosted-players", who.transform, "verified one-member private Steam lobby");
            case "network-session-chat":
                Require(chat && chat._chatAssets && !TabMenu._current._isOpen, "Expected the stock gameplay chat");
                chat._focusedInChat = true;
                ToggleAuditChannels(chat);
                chat._chatAssets._chatInput.ActivateInputField();
                return "opened the stock chat dock";
            case "network-session-chat-state":
                return chat._chatAssets._chatChannelDockObject.activeInHierarchy ? "visible" : "pending";
            case "network-session-chat-frame":
                Require(chat._focusedInChat && chat._chatAssets._chatChannelDockObject.activeInHierarchy,
                    "Expected the stock channel dock while chat is focused");
                CheckNetworkChatRenderer(chat, SceneText("VNREVIVAL_LITERAL_100666468_9"));
                CheckNetworkChatTabs(chat);
                return AuditSurface("network-chat", chat._chatAssets.transform, "verified private session and stock chat dock");
            case "network-session-chat-enable":
                ToggleAuditChannels(chat);
                return "enabled the three stock chat channels";
            case "network-session-chat-enabled-frame":
                CheckNetworkChatRenderer(chat, SceneText("VNREVIVAL_LITERAL_100666468_22"));
                CheckNetworkChatTabs(chat);
                return AuditSurface("network-chat-enabled", chat._chatAssets.transform, "stock party channel enabled notice");
            case "network-session-chat-close":
                chat._chatAssets._chatInput.DeactivateInputField();
                chat._focusedInChat = false;
                return "closed chat without sending an external message";
            case "network-session-party-preview":
                Require(!player.Network_partyObject && player.Network_partyInviteStatus == PartyInviteStatus.NULL,
                    "Expected a private host without a pending invite");
                // Reuse the disposable player's identity to render the incoming-invite UI.
                // No invitation RPC or accept action is needed for this layout fixture.
                player.Network_invitedByPlayer = player;
                player.Network_partyInviteStatus = PartyInviteStatus.INVITED;
                return "seeded the disposable party-invite display state";
            case "network-session-party-preview-state":
                var invite = PartyUIManager._current;
                return invite._partyInviteElement.isEnabled && invite._invitedByPrompt.text
                    == player._nickname + SceneText("VNREVIVAL_LITERAL_100666768_117") ? "visible" : "pending";
            case "network-session-party-preview-frame":
                var party = PartyUIManager._current;
                Require(party._partyInviteElement.isEnabled && player.Network_invitedByPlayer == player
                    && party._invitedByPrompt.text == player._nickname + SceneText("VNREVIVAL_LITERAL_100666768_117"),
                    "Expected the localized stock party invitation and fixture sender name");
                CheckPartyInviteLayout(party);
                return AuditSurface("network-peer-invite", party._partyInviteElement.transform,
                    "incoming party UI state seeded locally; one real Steam member");
            case "network-session-party-preview-close":
                player.Network_partyInviteStatus = PartyInviteStatus.NULL;
                player.Network_invitedByPlayer = null;
                return "cleared the fixture invitation without a network response";
            case "network-session-party-controls":
                Require(!auditParty && !player.Network_partyObject && player._isHostPlayer,
                    "Expected the disposable host without an existing party");
                var partyPrefab = Field<GameObject>(Field<NetworkObjectLibrary>(manager, "_networkObjectLibrary"),
                    "_partyObject");
                Require(partyPrefab && partyPrefab.GetComponent<PartyObjectBehavior>(),
                    "Expected the stock party prefab");
                auditParty = Instantiate(partyPrefab).GetComponent<PartyObjectBehavior>();
                // The stock update immediately disbands groups smaller than two. Stop only
                // this test object's update so its one-member UI can be inspected.
                auditParty.enabled = false;
                NetworkServer.Spawn(auditParty.gameObject);
                Field<System.Collections.Generic.IList<Player>>(auditParty, "_syncPartyPeers").Add(player);
                auditParty.Network_partyLeaderPlayer = player;
                player.Network_partyObject = auditParty;
                OpenTab(5);
                return "opened the stock group controls for a disposable local leader";
            case "network-session-party-controls-state":
                var controls = Field<GameObject>(who, "_whoTab_partySelectionDollyElement");
                return controls.activeInHierarchy && Field<Button>(who, "_leavePartyButton").IsInteractable()
                    ? "visible" : "pending";
            case "network-session-party-controls-frame":
                Require(auditParty && player.Network_partyObject == auditParty
                    && auditParty.Network_partyLeaderPlayer == player
                    && Field<System.Collections.Generic.IList<Player>>(auditParty, "_syncPartyPeers").Count == 1
                    && Field<Button>(who, "_leavePartyButton").IsInteractable()
                    && Field<Button>(who, "_giveLeaderButton").gameObject.activeInHierarchy
                    && Field<Button>(who, "_teleportToLeaderButton").gameObject.activeInHierarchy,
                    "Expected local leader controls without a peer");
                return AuditSurface("network-party-controls", who.transform,
                    "locally seeded one-member party; no remote invite, teleport, or leadership action");
            case "network-session-party-controls-close":
                Require(auditParty && player.Network_partyObject == auditParty,
                    "Expected the disposable audit party before cleanup");
                player.Network_partyObject = null;
                NetworkServer.Destroy(auditParty.gameObject);
                auditParty = null;
                who.Disable_ToolTip();
                TabMenu._current.Close_TabMenu();
                return "removed the disposable local party";
            case "network-session-party-tooltip-leader":
            case "network-session-party-tooltip-teleport":
            case "network-session-party-tooltip-leave":
                Require(auditParty && player.Network_partyObject == auditParty, "Expected the disposable local group");
                ShowPartyTooltip(who, command.EndsWith("-leader", StringComparison.Ordinal) ? 3
                    : command.EndsWith("-teleport", StringComparison.Ordinal) ? 4 : 5);
                return "opened the stock party tooltip without activating its control";
            case "network-session-party-tooltip-state":
                return ToolTipManager._current._genericToolTip._tooltipGroup.alpha >= .65f ? "visible" : "pending";
            case "network-session-party-tooltip-leader-frame":
            case "network-session-party-tooltip-teleport-frame":
            case "network-session-party-tooltip-leave-frame":
                var leader = command.EndsWith("-leader-frame", StringComparison.Ordinal);
                var teleport = command.EndsWith("-teleport-frame", StringComparison.Ordinal);
                var action = leader ? "leader" : teleport ? "teleport" : "leave";
                var generic = ToolTipManager._current._genericToolTip;
                var expectedTooltip = SceneText(leader ? "VNREVIVAL_LITERAL_100665898_234"
                    : teleport ? "VNREVIVAL_LITERAL_100665898_272" : "VNREVIVAL_LITERAL_100665898_310");
                Require(generic._toolTipDescription.text == expectedTooltip,
                    $"Party tooltip {action}: {generic._toolTipDescription.text} / {expectedTooltip}");
                var issue = InspectCreationCaption(generic._toolTipDescription);
                Require(issue == null, $"Party tooltip {action} layout: {issue}");
                return AuditSurface("party-tooltip-" + action, generic.transform,
                    "localized stock control caption; no action executed");
            case "network-session-host-console":
                Require(player._isHostPlayer && !chat._focusedInChat && !TabMenu._current._isOpen,
                    "Expected the local host without an open panel");
                Field<MenuElement>(HostConsole._current, "_hostConsoleElement").isEnabled = true;
                return "opened the stock host console";
            case "network-session-host-console-fresh-log":
                Require(player._isHostPlayer && AuditLobbyName == AtlyssNetworkManager._current._serverName
                    && NetworkServer.connections.Count == 1, "Expected the disposable one-member host");
                var freshConsole = HostConsole._current;
                freshConsole.Clear_Log();
                freshConsole.New_InitalizeServerMessage();
                string history = Field<Text>(freshConsole, "_consoleTextField").text;
                string lobbyLine = SceneText("VNREVIVAL_LITERAL_100666625_13") + AuditLobbyName
                    + SceneText("VNREVIVAL_LITERAL_100666625_29");
                Require(history.Contains(lobbyLine) && history.Contains(SceneText("VNREVIVAL_LITERAL_100666625_45")),
                    "New host console history did not use the selected language: " + history);
                return "generated fresh local console startup notices in the selected language";
            case "network-session-host-console-state":
                return Field<MenuElement>(HostConsole._current, "_hostConsoleElement").isEnabled
                    && Field<Text>(HostConsole._current, "_serverNameText").text == AuditLobbyName ? "visible" : "pending";
            case "network-session-host-console-frame":
                var console = HostConsole._current;
                Require(Field<Text>(console, "_serverNameText").text == AuditLobbyName
                    && Field<Text>(console, "_serverPasswordText").text == SceneText("VNREVIVAL_LITERAL_100666621_89")
                    && Field<Text>(console, "_serverPortText").text == SceneText("VNREVIVAL_LITERAL_100666621_151")
                    && Field<Text>(console, "_serverConnectionsText").text ==
                        string.Format(SceneText("VNREVIVAL_LITERAL_100666621_211"), NetworkServer.connections.Count,
                            NetworkServer.maxConnections),
                    "Expected the real private host name, connection count and localized Steam console details");
                var panel = Field<MenuElement>(console, "_hostConsoleElement").transform;
                CheckHostConsoleCaptions(panel);
                return AuditSurface("network-host-console", panel,
                    "real private Steam host and its stock management interface");
            case "network-session-host-console-close":
                HostConsole._current.Close_HostConsole();
                return "closed the host console";
            case "network-session-disconnect-preview":
                // The stock callback only sets a local notice. Keep the verified lobby connected.
                var callback = HarmonyLib.AccessTools.DeclaredMethod(typeof(SteamLobby), "OnLobbyKicked",
                    new[] { typeof(LobbyKicked_t) });
                Require(callback != null, "Expected the stock notification-only Steam callback");
                callback.Invoke(SteamLobby._current, new object[] { default(LobbyKicked_t) });
                return "rendered the stock disconnect notification through its local callback";
            case "network-session-disconnect-preview-state":
                return Field<CanvasGroup>(HostConsole._current, "_networkStatusGroup").alpha >= .65f
                    ? "visible" : "pending";
            case "network-session-disconnect-preview-frame":
                var notice = Field<Text>(HostConsole._current, "_networkStatusMessage");
                Require(notice.text == SceneText("VNREVIVAL_LITERAL_100666710_5"),
                    "The stock disconnect notification did not follow the active locale: " + notice.text);
                Canvas.ForceUpdateCanvases();
                RequireTextInside(notice, notice.rectTransform);
                return AuditSurface("network-disconnect", notice.transform.parent,
                    "notification-only callback fixture; verified lobby still connected");
            case "network-session-disconnect-preview-close":
                HarmonyLib.AccessTools.Field(typeof(HostConsole), "_currentNetworkStatusTimer").SetValue(HostConsole._current, 0f);
                Field<CanvasGroup>(HostConsole._current, "_networkStatusGroup").alpha = 0f;
                return "dismissed the local notification fixture";
            case "network-session-arena-enter":
                Require(player.gameObject.scene.name == "_zone00_sanctum", "Expected the arena gate in Sanctum");
                var gate = FindLocalPortals().SingleOrDefault(portal =>
                    portal._scenePortal._portalCaptionTitle == "Sanctum Arena");
                Require(gate && gate._disableIfSoloMode && !gate._netDisablePortal
                    && gate._openPortalIfQuestComplete && gate._scriptQuestOverride
                    && gate._scriptQuestOverride._questName == "A Warm Welcome"
                    && player._pQuest._questProgressData.Count == 0 && player._pQuest._finishedQuests.Count == 0,
                    "Expected the stock network-only arena gate and a fresh disposable quest profile");
                player._pQuest._finishedQuests.Add(gate._scriptQuestOverride._questName, gate._scriptQuestOverride);
                HarmonyLib.AccessTools.DeclaredMethod(typeof(Portal), "Handle_QuestOverrideConditions")
                    .Invoke(gate, new object[] { player });
                Require(gate._isPortalOpen, "The stock arena gate did not open on the private host");
                player._pInteract.Cmd_InteractWithPortal(gate, ZoneDifficulty.NORMAL);
                return "used the stock multiplayer arena portal";
            case "network-session-arena-banner":
            case "network-session-arena-banner-state":
            case "network-session-arena-banner-frame":
                Require(player.gameObject.scene.name == "_zone00_sanctumArena", "Expected the ready private arena scene");
                return AuditMapBanner(command.Replace("network-session-arena-", "travel-map-"), player);
            case "network-session-arena-flag-state":
                return player._pPvp._currentVersusFlag == VersusFlag.PVP ? "active" : "counting down";
            default:
                throw new ArgumentException("Unknown private network audit action");
        }
    }

    private static void ShowPartyTooltip(WhoMenuCell who, int selection)
    {
        var selecting = HarmonyLib.AccessTools.Field(typeof(WhoMenuCell), "_gamepad_selectingTabs");
        var current = HarmonyLib.AccessTools.Field(typeof(WhoMenuCell), "_gamepad_currentTabSelection");
        var previousSelectionMode = selecting.GetValue(who);
        var previousSelection = current.GetValue(who);
        bool cursor = Cursor.visible;
        try
        {
            Cursor.visible = false;
            selecting.SetValue(who, true);
            current.SetValue(who, selection);
            HarmonyLib.AccessTools.DeclaredMethod(typeof(WhoMenuCell), "Init_GamepadToolTip").Invoke(who, null);
        }
        finally
        {
            current.SetValue(who, previousSelection);
            selecting.SetValue(who, previousSelectionMode);
            Cursor.visible = cursor;
        }
    }

    private static void CheckNetworkChatRenderer(ChatBehaviour chat, string expected)
    {
        var transcript = chat._chatAssets._chatText;
        var locale = Localyssation.LanguageModule.LanguageManager.CurrentLanguage.info.code;
        bool shaped = locale == "ar-vnrevival" || locale == "fa-vnrevival" || locale == "he-vnrevival"
            || locale == "hi-vnrevival" || locale == "th-vnrevival";
        var display = transcript.transform.parent.Find("VNRevival Chat Transcript")?.GetComponent<Text>();
        Require(transcript.text.Contains(expected) && (shaped
                    ? display && display.isActiveAndEnabled && !transcript.enabled && display.text.Contains(expected)
                    : transcript.isActiveAndEnabled && (!display || !display.isActiveAndEnabled)),
            "The active chat renderer did not paint the expected localized channel notice");
    }

    private static void CheckHostConsoleCaptions(Transform panel)
    {
        var bindings = new[]
        {
            ("_backdrop/_maskBanner/_bannerBackdrop/_text_header", "589E23347115C2490E10C5B9F0DB8E03E8F10BEFEF320AE9DB21D89A7FEF6EA8"),
            ("_button_banPeer/Text", "DC0FB9A6D281553414363C8A854FE605AFBFD66D5C91A082F61DDA9641F55AE4"),
            ("_button_clearAudit/Text", "CCB3ACB8EF7BB7918213EF89F888C6BC59B12E12E144BC01CA1F3786CA807C8A"),
            ("_button_closeConsole/Text", "D31DE61B702810D699C5F4A09BE5D65B32ECAF7637EC1E0A14777A2E72F4EB35"),
            ("_button_kickPeer/Text", "4EF4F986FFD1F1C08CC11C84BFD6AD34A6C69A76FE5E936742D7E652DD58B0D5"),
            ("_header_connectedClients", "8B3AF51AFC915EF3135A64FFC144BA58B2D63CB139866E21EE45E65D076BDD43"),
            ("_header_maps", "9BD2424940961D6E38FFABABD74F71419F7A3B4459D771AB1538390C03D2F253"),
            ("_infoPanel/_button_stopHost/Text", "6C57E453A5E6A99241A06332B963217ADE6F117BCEC61FE7806397A063FD3A32"),
            ("_input_console/Placeholder", "AAF6BF91687A895398F6AC58CE3D0D7465CC6A828BD2F7B8CBA537B6A14A5396")
        };
        Canvas.ForceUpdateCanvases();
        foreach (var (path, key) in bindings)
        {
            var caption = panel.Find(path)?.GetComponent<Text>();
            Require(caption && caption.text == SceneText("VNREVIVAL_STATIC_" + key),
                "The private host console caption did not follow the active locale: " + path + " " + caption?.text);
            if (caption.name == "Text" || caption.name == "Placeholder")
                RequireTextInside(caption, (RectTransform)caption.transform.parent);
        }
        Require(panel.GetComponentsInChildren<HC_InstanceListEntry>().Any(entry =>
                Field<Text>(entry, "_dataNameText").text == SceneText("MAP_NAME_SANCTUM")),
            "Expected the localized Sanctum entry in the private host console");
        var local = Player._mainPlayer;
        var client = panel.GetComponentsInChildren<HC_PeerListEntry>().Single(entry =>
            Field<Player>(entry, "_peerPlayer") == local);
        string player = string.Format("{0} [{1}ms]", local._nickname, Field<object>(local, "_latency"));
        var format = SceneText("VNREVIVAL_LITERAL_100666611_69");
        Require(!format.Contains("connID"), "Expected an authored host connection-ID caption");
        string expected = string.Format(format, client._dataID, player, "");
        Require(Field<Text>(client, "_dataNameText").text == expected,
            "The local client row did not follow the selected locale");
    }

    private static void ToggleAuditChannels(ChatBehaviour chat)
    {
        chat.OnClick_GlobalChannel();
        chat.OnClick_PartyChannel();
        chat.OnClick_ZoneChannel();
    }

    private static void CheckNetworkChatTabs(ChatBehaviour chat)
    {
        Canvas.ForceUpdateCanvases();
        var pairs = new[] { ("_text_globalButton", chat._chatAssets._globalButton_highlight),
            ("_text_partyButton", chat._chatAssets._partyButton_highlight),
            ("_text_roomButton", chat._chatAssets._roomButton_highlight) };
        var tabs = chat._chatAssets._chatChannelDockObject.GetComponentsInChildren<Text>();
        foreach (var (name, marker) in pairs)
        {
            var label = tabs.Single(candidate => candidate.name == name);
            var ink = RequireTextInside(label, (RectTransform)label.transform.parent);
            var canvas = marker.canvas.rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var box = marker.rectTransform;
            var icon = ScreenBounds(box, box.rect.min, box.rect.max, camera);
            Require(ink.xMin > icon.xMax + 1f, $"Chat tab overlaps the disabled marker: {name} {ink} vs {icon}; "
                + $"effects={string.Join(",", label.GetComponents<BaseMeshEffect>().Select(effect => effect.GetType().Name))}");
        }
        var input = chat._chatAssets._chatInput;
        if (input.placeholder is Text hint && hint.isActiveAndEnabled)
        {
            RequireTextInside(hint, input.GetComponent<RectTransform>());
            if (Localyssation.LanguageModule.LanguageManager.CurrentLanguage.info.code == "fa-vnrevival")
            {
                Require(hint.text.Contains("#Global"), "Expected the authored Persian hashtag in the input hint");
                var visual = RenderedRtlCaption(hint);
                Require(visual != null && visual.Contains("#Global") && !visual.Contains("Global#"),
                    "The Persian chat input visually reordered its stock channel hashtag: " + visual);
            }
        }
    }

    private static void CheckPartyInviteLayout(PartyUIManager party)
    {
        Canvas.ForceUpdateCanvases();
        var prompt = party._invitedByPrompt;
        var labels = party._partyInviteElement.GetComponentsInChildren<Text>().Where(label => label != prompt).ToArray();
        Require(labels.Length == 2, "Expected the two stock party invitation actions");
        var accept = labels.Single(label => label.transform.parent.name == "Button_acceptParty");
        var reference = (RectTransform)accept.transform.parent;
        var bounds = RequireTextInside(prompt, reference, horizontalOnly: true);
        var camera = prompt.canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null : prompt.canvas.rootCanvas.worldCamera;
        var button = ScreenBounds(reference, reference.rect.min, reference.rect.max, camera);
        Require(bounds.yMin > button.yMax && bounds.yMax < Screen.height,
            "The party invitation caption overlaps the accept button or viewport edge");
        foreach (var label in labels)
            RequireTextInside(label, (RectTransform)label.transform.parent);
    }

    private static Rect RequireTextInside(Text label, RectTransform reference, bool horizontalOnly = false)
    {
        var mesh = label.canvasRenderer.GetMesh();
        Require(mesh && mesh.vertexCount > 0 && label.canvas, "No painted network label: " + label.name);
        var canvas = label.canvas.rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var ink = ScreenBounds(label.rectTransform, mesh.bounds.min, mesh.bounds.max, camera);
        var limit = ScreenBounds(reference, reference.rect.min, reference.rect.max, camera);
        Require(ink.xMin >= Mathf.Max(0, limit.xMin) + 1f && ink.xMax <= Mathf.Min(Screen.width, limit.xMax) - 1f
            && (horizontalOnly || ink.yMin >= limit.yMin + 1f && ink.yMax <= limit.yMax - 1f),
            $"Network label {label.name} escaped {reference.name}: {ink} / {limit}");
        return ink;
    }

    private void LeaveAuditLobby()
    {
        if (!auditHosting || !SteamLobby._current || !SteamManager.Initialized)
            return;
        var id = SteamLobby._current._currentLobbyID;
        if (id == 0)
            return;
        var steamId = new CSteamID(id);
        if ((auditLobby != 0 && auditLobby != id) || SteamMatchmaking.GetLobbyOwner(steamId) != SteamUser.GetSteamID()
            || SteamMatchmaking.GetLobbyData(steamId, "name") != AuditLobbyName
            || SteamMatchmaking.GetLobbyData(steamId, "lobbyType") != "2")
            return;
        if (NetworkServer.active && NetworkClient.active)
            AtlyssNetworkManager._current.StopHost();
        else
            SteamMatchmaking.LeaveLobby(steamId);
    }

    private string AuditNetworkMenus(string command, MainMenuManager menu)
    {
        Require(!testPlayer && !Player._mainPlayer, "Expected the front end without a player profile");
        var lobby = LobbyListManager._current;
        if (command.StartsWith("network-ui-finder-", StringComparison.Ordinal))
            return AuditLobbyFinder(command, menu, lobby);
        if (command == "network-ui-host-open")
        {
            Require(menu._mainMenuCondition == MainMenuCondition.MainMenu
                && Field<MenuElement>(menu, "_multiplayerSelectionMenu").isEnabled, "Open multiplayer first");
            if (!lobby || !AtlyssNetworkManager._current._steamworksMode)
                return "Steam host form unavailable in this session";
            Field<Button>(menu, "_multiplayer_hostOptionButton").onClick.Invoke();
            Require(menu._mainMenuCondition == MainMenuCondition.ServerMenu, "The stock host form did not open");
            return Field<MenuElement>(lobby, "_disclaimerElement").isEnabled
                ? "disclaimer opened" : "host form opened";
        }

        Require(lobby && menu._mainMenuCondition == MainMenuCondition.ServerMenu,
            "Expected the host form in the stock server menu");
        var disclaimer = Field<MenuElement>(lobby, "_disclaimerElement");
        var host = Field<MenuElement>(lobby, "_lobbyHostWindow_element");
        if (command.StartsWith("network-ui-host-type ", StringComparison.Ordinal))
        {
            int index = int.Parse(command.Substring("network-ui-host-type ".Length), CultureInfo.InvariantCulture);
            Require(host.isEnabled && !disclaimer.isEnabled && index >= 0 && index < 3, "Expected the lobby privacy selector");
            Field<Dropdown>(lobby, "_lobbyTypeDropdown").value = index;
            return "selected local lobby privacy option " + index;
        }
        switch (command)
        {
            case "network-ui-disclaimer-frame":
                Require(disclaimer.isEnabled, "Expected the Steam lobby disclaimer");
                return AuditSurface("multiplayer-disclaimer", disclaimer.transform);
            case "network-ui-disclaimer-continue":
                Require(disclaimer.isEnabled, "Expected the Steam lobby disclaimer");
                Field<Toggle>(lobby, "_toggle_turnOffDisclaimer").isOn = false;
                Field<Button>(lobby, "_disclaimerAcceptButton").onClick.Invoke();
                Require(!disclaimer.isEnabled && host.isEnabled, "The disclaimer did not close");
                return "continued to the local host form for this session";
            case "network-ui-host-frame":
            case "network-ui-host-type-frame":
                Require(host.isEnabled && !disclaimer.isEnabled, "Expected the visible host form");
                CheckGameplayCaptions(host.transform, "STEAM_LOBBY_",
                    "LOBBY_HOST_HEADER", "TAG_LOBBY_NAME", "TAG_LOBBY_PASSWORD", "TAG_MOTD",
                    "TAG_LOBBY_TYPE", "TAG_MAX_PLAYERS", "TAG_STREAM_MODE", "TAG_LOBBY_REALM",
                    "BUTTON_RETURN", "BUTTON_HOST_LOBBY");
                CheckHostRealmClearance(host.transform);
                if (command == "network-ui-host-type-frame")
                {
                    var dropdown = Field<Dropdown>(lobby, "_lobbyTypeDropdown");
                    var optionNames = Enumerable.Range(0, 3)
                        .Select(index => SceneText("STEAM_LOBBY_LOBBY_TYPE_OPTION_" + index)).ToArray();
                    Require(optionNames.SequenceEqual(dropdown.options.Select(option => option.text))
                        && dropdown.captionText.text == optionNames[dropdown.value],
                        "Lobby privacy captions do not match their stock option indices");
                    var descriptions = new[] { "PUBLIC", "FRIENDS", "PRIVATE" };
                    Require(Field<Text>(lobby, "_lobbyTypeTooltipText").text
                        == SceneText("STEAM_LOBBY_LOBBY_TYPE_DESCRIPTION_" + descriptions[dropdown.value]),
                        "The privacy description does not match the selected option");
                    return AuditSurface("multiplayer-host-form-" + dropdown.value, host.transform);
                }
                return AuditSurface("multiplayer-host-form", host.transform);
            case "network-ui-host-close":
                lobby.Disable_LobbyHostWindow();
                return "returned from the host form";
            default:
                throw new ArgumentException("Unknown front-end network audit action");
        }
    }

    private static void CheckHostRealmClearance(Transform window)
    {
        var settings = window.Find("_dolly_serverSettings/_backdrop_hostLobbySettings");
        var realms = settings.Find("_dolly_hostLobbySettings/_dropdown_lobbyFocusType");
        var tag = settings.Find("_dolly_hostLobbyTags/_tag_lobbyFocusType").GetComponent<Text>();
        Canvas.ForceUpdateCanvases();
        var rectangle = (RectTransform)settings;
        var first = (RectTransform)realms.Find("_channelButton_gaia");
        var tagInk = tag.canvasRenderer.GetMesh();
        Require(tagInk && tagInk.vertexCount > 0, "The host realm tag was not painted");
        var tagStart = rectangle.InverseTransformPoint(tag.transform.TransformPoint(tagInk.bounds.min)).x;
        var tagEnd = rectangle.InverseTransformPoint(tag.transform.TransformPoint(tagInk.bounds.max)).x;
        var firstEdge = rectangle.InverseTransformPoint(first.TransformPoint(first.rect.min)).x;
        if (tagStart < rectangle.rect.xMin + 4f || tagEnd + 2f > firstEdge)
        {
            var effect = tag.GetComponents<BaseMeshEffect>().SingleOrDefault(item => item.GetType().Name == "HostRealmInk");
            float applied = float.NaN;
            if (effect)
            {
                // Exercise the final effect against an in-memory copy of the failing mesh.
                using var vertices = new VertexHelper(tagInk);
                effect.ModifyMesh(vertices);
                var vertex = default(UIVertex);
                applied = float.NegativeInfinity;
                for (int index = 0; index < vertices.currentVertCount; index++)
                {
                    vertices.PopulateUIVertex(ref vertex, index);
                    applied = Mathf.Max(applied,
                        rectangle.InverseTransformPoint(tag.transform.TransformPoint(vertex.position)).x);
                }
            }
            tag.SetVerticesDirty();
            Canvas.ForceUpdateCanvases();
            var rebuilt = tag.canvasRenderer.GetMesh();
            var paintedRight = rectangle.InverseTransformPoint(tag.transform.TransformPoint(rebuilt.bounds.max)).x;
            throw new InvalidOperationException(
                $"Host realm tag escapes its lane: {tag.text}; ink {tagStart:0.0}–{tagEnd:0.0}, "
                + $"lane {rectangle.rect.xMin:0.0}–{firstEdge:0.0}; effect active {effect && effect.IsActive()}, "
                + $"right edge after copied mesh effect {applied:0.0}, after rebuilding the canvas {paintedRight:0.0}");
        }
        foreach (var button in realms.Cast<Transform>().OfType<RectTransform>().Where(child =>
            child.name.StartsWith("_channelButton_", StringComparison.Ordinal)))
        {
            var caption = button.Find("Text (Legacy)").GetComponent<Text>();
            CheckAppearanceCaptionInk(caption, button, "host realm " + button.name, 2f);
            var mesh = caption.canvasRenderer.GetMesh();
            var left = button.InverseTransformPoint(caption.transform.TransformPoint(mesh.bounds.min)).x;
            foreach (var icon in button.Cast<Transform>().OfType<RectTransform>().Where(child =>
                child.name.StartsWith("_channelico_", StringComparison.OrdinalIgnoreCase)))
            {
                var right = button.InverseTransformPoint(icon.TransformPoint(icon.rect.max)).x;
                Require(left >= right + 2f, "Host realm caption overlaps its icon: " + caption.text);
            }
        }
    }

    private string AuditLobbyFinder(string command, MainMenuManager menu, LobbyListManager lobby)
    {
        Require(lobby && AtlyssNetworkManager._current._steamworksMode && !NetworkClient.active && !NetworkServer.active,
            "Expected the idle Steam lobby interface");
        var finder = lobby.lobbyListWindow_element;
        if (command == "network-ui-finder-open")
        {
            Require(menu._mainMenuCondition == MainMenuCondition.MainMenu
                && lobby._lobbyListEntries.Count == 0 && !lobby._selectedLobby,
                "Expected the stock empty lobby list");
            menu.Set_MenuCondition(3);
            finder.isEnabled = true;
            return "opened the stock list with no Steam query";
        }
        Require(menu._mainMenuCondition == MainMenuCondition.ServerMenu && !lobby._selectedLobby,
            "Expected the local lobby finder state");
        var filter = Field<Dropdown>(lobby, "dropDown_lobbyListFilter");
        if (command.StartsWith("network-ui-finder-filter ", StringComparison.Ordinal))
        {
            int index = int.Parse(command.Substring("network-ui-finder-filter ".Length), CultureInfo.InvariantCulture);
            Require(finder.isEnabled && index >= 0 && index < 3, "Expected a stock distance filter");
            filter.SetValueWithoutNotify(index);
            return "selected distance filter " + index;
        }
        switch (command)
        {
            case "network-ui-finder-frame":
                var options = Enumerable.Range(0, 3)
                    .Select(index => SceneText("STEAM_LOBBY_LOBBY_LIST_FILTER_OPTION_" + index));
                Require(finder.isEnabled && options.SequenceEqual(filter.options.Select(option => option.text))
                    && filter.captionText.text == filter.options[filter.value].text,
                    "Distance filter captions do not match the stock indices");
                Canvas.ForceUpdateCanvases();
                var label = filter.captionText;
                var labelMesh = label.canvasRenderer.GetMesh();
                var arrow = (RectTransform)filter.transform.Find("Arrow");
                Require(labelMesh && labelMesh.vertexCount > 0 && arrow, "Expected the painted distance filter and its arrow");
                var labelRight = filter.transform.InverseTransformPoint(label.transform.TransformPoint(labelMesh.bounds.max)).x;
                var arrowLeft = filter.transform.InverseTransformPoint(arrow.TransformPoint(arrow.rect.min)).x;
                Require(labelRight + 2f <= arrowLeft, "The distance caption touches its dropdown arrow: " + label.text);
                var hint = Field<InputField>(lobby, "_input_lobbyNameSearch").placeholder as Text;
                Require(hint && hint.text == SceneText("STEAM_LOBBY_PLACEHOLDER_LOBBY_NAME_SEARCH"),
                    "The finder does not display the authored search hint: " + hint?.text);
                var finderControls = finder.GetComponentsInChildren<Text>().Where(value =>
                    value.isActiveAndEnabled && (value == hint || value.name == "_realmButton_text"
                        || value.transform.parent.name == "_cancelLobbyFinderButton"));
                foreach (var control in finderControls)
                {
                    var issue = InspectCreationCaption(control);
                    Require(issue == null, "Finder caption layout: " + issue);
                }
                return AuditSurface("multiplayer-lobby-filter-" + filter.value, finder.transform,
                    "caption clears arrow; search hint, return button and realms fit");
            case "network-ui-finder-password":
                Require(finder.isEnabled && lobby._joinLobbyPasswordInput.text == string.Empty,
                    "Expected the empty test password field");
                finder.isEnabled = false;
                lobby._isPasswordInput = true;
                return "opened the local password entry";
            case "network-ui-finder-password-frame":
                Require(lobby.passwordWindow_element.isEnabled && lobby._isPasswordInput
                    && lobby._joinLobbyPasswordInput.text == string.Empty, "Expected the visible empty password entry");
                var passwordWindow = lobby.passwordWindow_element.transform;
                Canvas.ForceUpdateCanvases();
                var captions = passwordWindow.GetComponentsInChildren<Text>().Where(value =>
                    value.isActiveAndEnabled && !string.IsNullOrWhiteSpace(value.text)).ToArray();
                Require(captions.Length >= 4, "Expected the password heading, placeholder and two button labels");
                foreach (var caption in captions)
                {
                    var ink = caption.canvasRenderer.GetMesh();
                    Require(ink && ink.vertexCount > 0 && ink.bounds.size.y >= 9f,
                        "The stock password form caption is not readable: " + caption.name + " " + caption.text);
                }
                return AuditSurface("multiplayer-lobby-password", passwordWindow, "four captions have readable ink height");
            case "network-ui-finder-password-close":
                lobby._isPasswordInput = false;
                finder.isEnabled = true;
                return "returned to the local lobby list";
            case "network-ui-finder-close":
                finder.isEnabled = false;
                menu.Set_MenuCondition(0);
                return "returned to the main menu";
            default:
                throw new ArgumentException("Unknown lobby finder audit action");
        }
    }
}
