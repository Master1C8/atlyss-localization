using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 2 || File.Exists(args[1]))
    throw new ArgumentException("Supply the upstream DLL and a new output path.");
const string upstream = "02C65C25229EECC33AFF4C59A0B38FD225CAF08C08B24F7D14AEC0EB8DF89B56";
if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[0]))) != upstream)
    throw new InvalidDataException("Expected the pinned Desperaski Localyssation 2.4.4 DLL.");

using var assembly = AssemblyDefinition.ReadAssembly(args[0]);
var module = assembly.MainModule;
var keys = module.GetType("Localyssation.I18nKeys");
var replacer = module.GetType("Localyssation.Patches.ReplaceText.RTReplacer");

SplitQuestLogFullDefault();
UpdateDefault("ErrorMessages", "ALREADY_ON_THIS_QUEST", "Already on this Quest", "Already on this quest");
UpdateDefault("SteamLobby", "LOBBY_PASSWORD_LOBBY", "Password Lobby", "Passworded");
UpdateDefault("SteamLobby", "LOBBY_JOIN_FRIEND", "Join Lobby (Friend)", "Join (Friend)");
UpdateDefault("SteamLobby", "LOBBY_INVALID", "Invalid Lobby", "Invalid");
UpdateDefault("SkillMenu", "SKILL_TOOLTIP_DESCRIPTOR_CONDITION_CANCEL_ON_HIT",
    " <color=yellow>Cancels if hit.</color>", " <color=yellow>Cancels on hit.</color>");
UpdateDefault("ChatBehaviour", "DISABLE_PARTY_CHANNEL_MESSAGE",
    "<color=yellow>Disabled #Party Chat Channel.</color>", "<color=#B2EC5D>Disabled #Party Chat Channel.</color>");
UpdateDefault("ChatBehaviour", "ENABLE_PARTY_CHANNEL_MESSAGE",
    "<color=yellow>Enabled #Party Chat Channel.</color>", "<color=#B2EC5D>Enabled #Party Chat Channel.</color>");
UpdateDefault("ChatBehaviour", "GLOBAL_CHANNEL_DISABLED", "#Global chat is disabled.", "Global chat is disabled.");
UpdateDefault("ChatBehaviour", "PARTY_CHANNEL_DISABLED", "#Party chat is disabled.", "Party chat is disabled.");
UpdateDefault("ChatBehaviour", "ROOM_CHANNEL_DISABLED", "#Room chat is disabled.", "Zone chat is disabled.");

// The current equipment tooltip has a trinket branch and no ring branch.
var equipment = Body(replacer, "EquipToolTip_Apply_EquipStats_Transpiler");
var ring = equipment.Instructions.Single(i => i.Operand is FieldReference field && field.Name == "TOOLTIP_TYPE_RING");
var array = equipment.Instructions.Single(i => i.OpCode == OpCodes.Newarr);
Require(array.Previous.OpCode == OpCodes.Ldc_I4_7 && ring.Previous.OpCode == OpCodes.Ldc_I4_5
    && ring.Previous.Previous.OpCode == OpCodes.Dup && ring.Next.OpCode == OpCodes.Stelem_Ref
    && ring.Next.Next.Next.OpCode == OpCodes.Ldc_I4_6, "equipment tooltip array");
array.Previous.OpCode = OpCodes.Ldc_I4_6;
ring.Next.Next.Next.OpCode = OpCodes.Ldc_I4_5;
Remove(equipment, ring.Previous.Previous, 4);

// Zone chat has a disabled-channel notice and no separate room-entry hint.
var sendChat = Body(replacer, "ChatBehaviour__Send_ChatMessage__Transpiler");
var roomHint = sendChat.Instructions.Single(i => i.Operand is FieldReference field
    && field.Name == "ENTER_A_ROOM_HINT");
var chatKeys = sendChat.Instructions.Single(i => i.OpCode == OpCodes.Newarr);
Require(chatKeys.Previous.OpCode == OpCodes.Ldc_I4_4 && roomHint.Previous.OpCode == OpCodes.Ldc_I4_3
    && roomHint.Previous.Previous.OpCode == OpCodes.Dup && roomHint.Next.OpCode == OpCodes.Stelem_Ref,
    "legacy chat hint");
chatKeys.Previous.OpCode = OpCodes.Ldc_I4_3;
Remove(sendChat, roomHint.Previous.Previous, 4);

// Apply the rarity spacer in the declared item-tooltip update, where the
// tooltip exists. The original implementation already checks for duplicates.
var itemPostfix = replacer.Methods.Single(method => method.Name == "ItemToolTip_Awake_Postfix");
var patch = itemPostfix.CustomAttributes.Single(attribute => attribute.AttributeType.FullName == "HarmonyLib.HarmonyPatch");
Require((string)patch.ConstructorArguments[1].Value == "Awake", "item tooltip target");
patch.ConstructorArguments[1] = new CustomAttributeArgument(module.TypeSystem.String, "Apply_ItemStats");

// These obsolete settings entries have no matching runtime control. The
// reset binding remains on InputDefaults_button.
var settings = Body(replacer, "SettingsManager_Start");
foreach (var path in new[] { "Image_06", "Image_07", "_cell_keybinding_lexicon", "_cell_defaultChatRoom",
    "Canvas_SettingsMenu/_dolly_settingsMenu/_dolly_videoSettingsTab(Clone)/_backdrop_videoTab/Scroll View_videoTab/Viewport_videoTab/Content_videoTab/EasySettings TabSelector(Clone)/Label" })
    RemoveDictionaryEntry(settings, path);

RemoveDictionaryEntry(Body(replacer, "MainMenuManager_Awake"), "_selector_weaponLoadout");
// The live Recall subtitle uses TMP and is localized by the UI adapter.
RemoveDictionaryEntry(Body(replacer, "SkillsMenuCell_Cell_OnAwake"),
    "_skillContentGroups/Content_generalSkills/_skillsCell_skillListObject_recall/_text_skillRank");
const string LobbyBack = "Canvas_SteamLobbyFinder/_dolly_lobbyFinderWindow/_dolly_finderOptions/_cancelLobbyFinderButton";
String(Body(replacer, "SteamManager__Awake__Postfix"), LobbyBack).Operand = LobbyBack + "/Text (Legacy)";

assembly.Write(args[1], new WriterParameters { DeterministicMvid = true });
Console.WriteLine(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[1]))).ToLowerInvariant());

void UpdateDefault(string group, string key, string previous, string corrected)
{
    var value = String(Body(keys.NestedTypes.Single(type => type.Name == group), ".cctor"), previous);
    Require(value.Previous.OpCode == OpCodes.Ldstr && (string)value.Previous.Operand == key, key);
    value.Operand = corrected;
}

void SplitQuestLogFullDefault()
{
    var errorMessages = keys.NestedTypes.Single(type => type.Name == "ErrorMessages");
    var constructor = Body(errorMessages, ".cctor");
    var original = errorMessages.Fields.Single(field => field.Name == "QUEST_LOG_FULL");
    var stock = String(constructor, "Quest Log Full");
    Require(stock.Next.OpCode == OpCodes.Call && stock.Next.Operand is MethodReference
        && stock.Next.Next.OpCode == OpCodes.Stsfld && ReferenceEquals(stock.Next.Next.Operand, original),
        "quest log full default");
    var accept = new FieldDefinition("QUEST_LOG_FULL_ACCEPT", original.Attributes, original.FieldType);
    errorMessages.Fields.Add(accept);
    var il = constructor.GetILProcessor();
    var end = constructor.Instructions.Single(instruction => instruction.OpCode == OpCodes.Ret);
    il.InsertBefore(end, il.Create(OpCodes.Ldstr, "QUEST_LOG_FULL_ACCEPT"));
    il.InsertBefore(end, il.Create(OpCodes.Ldstr, "Quest log full"));
    il.InsertBefore(end, il.Create(OpCodes.Call, (MethodReference)stock.Next.Operand));
    il.InsertBefore(end, il.Create(OpCodes.Stsfld, accept));
    var playerQuesting = module.GetType("Localyssation.Patches.ReplaceText.PlayerQuesting__Accept_Quest__Transpiler");
    var load = Body(playerQuesting, "Transpiler").Instructions.Single(instruction =>
        instruction.OpCode == OpCodes.Ldsfld && ReferenceEquals(instruction.Operand, original));
    load.Operand = accept;
}

static MethodBody Body(TypeDefinition type, string method) => type.Methods.Single(m => m.Name == method).Body;

static Instruction String(MethodBody body, string value) =>
    body.Instructions.Single(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == value);

static void Remove(MethodBody body, Instruction first, int count)
{
    var il = body.GetILProcessor();
    for (int index = 0; index < count; index++)
    {
        var next = first.Next;
        il.Remove(first);
        first = next;
    }
}

static void RemoveDictionaryEntry(MethodBody body, string path)
{
    var entry = String(body, path);
    Require(entry.Previous.OpCode == OpCodes.Dup && entry.Next.Next.Operand is MethodReference call
        && call.Name == "Add" && call.DeclaringType.Name == "Dictionary`2", path);
    Remove(body, entry.Previous, 4);
}

static void Require(bool condition, string site)
{
    if (!condition)
        throw new InvalidDataException("Unexpected upstream IL at " + site);
}
