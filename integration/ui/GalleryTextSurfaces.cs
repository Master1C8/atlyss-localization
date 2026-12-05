using UnityEngine;

namespace VNRevival.Atlyss
{
    internal static class GalleryTextSurfaces
    {
        internal static bool Contains(Transform parent)
        {
            for (; parent != null; parent = parent.parent)
            {
                switch (parent.name)
                {
                    case "Canvas_MainMenu":
                    case "_dolly_multiplayerMenu":
                    case "_dolly_hostWindow":
                    case "_dolly_netplayDisclaimer":
                    case "_dolly_lobbyFinderWindow":
                    case "_dolly_lobbyPasswordWindow":
                    case "Canvas_tutorialPanel":
                    case "Canvas_SettingsMenu":
                    case "Canvas_characterCreation":
                    case "Canvas_characterSelect":
                    case "Dolly_deathPromptWindow":
                    case "dolly_mapNameTitle":
                    case "Canvas_Tooltips":
                    case "_dolly_dialogBox":
                    case "_dialogSelectionText":
                    case "_cell_questMenu":
                    case "_cell_skillsMenu":
                    case "_cell_optionsMenu":
                    case "_cell_statsMenu":
                    case "_cell_whoMenu":
                    case "_backdrop_invitePrompt":
                    case "_channelButton_global":
                    case "_channelButton_party":
                    case "_channelButton_zone":
                    case "_chatbox_inputField":
                    case "Canvas_ServerConsole":
                    case "_dolly_storageBox":
                    case "dolly_errorPrompt":
                    case "_dolly_storeBox":
                    case "_sellPromptWindow":
                    case "_dolly_questBox":
                    case "_dolly_enchanterBox":
                    case "_dolly_dungeonPortal":
                    case "_dolly_worldPortal":
                    case "_dolly_vanityMirrorBox_00":
                    case "_dolly_vanityMirrorBox_01":
                        return true;
                    case "_mapNameCard_text":
                    case "_contextPromptText":
                    case "_text_exp":
                    case "_text_fpsPingCounter":
                    case "dolly_arenaPvPFlagCounter":
                    case "VNRevival Game Feed":
                    case "VNRevival Chat Transcript":
                        return true;
                }
            }
            return false;
        }

        internal static bool IsDialogue(Transform parent)
        {
            for (; parent != null; parent = parent.parent)
                if (parent.name == "_dolly_dialogBox")
                    return true;
            return false;
        }

        internal static bool IsTooltip(Transform parent)
        {
            for (; parent != null; parent = parent.parent)
                if (parent.name == "Canvas_Tooltips")
                    return true;
            return false;
        }

        internal static bool IsParagraph(Transform label)
        {
            if (IsDialogue(label))
                return true;
            string root = label.name switch
            {
                "_text_questSummary" => "_cell_questMenu",
                "_text_tutorial" => "Canvas_tutorialPanel",
                _ => null
            };
            if (root == null)
                return false;
            for (var parent = label.parent; parent != null; parent = parent.parent)
                if (parent.name == root)
                    return true;
            return false;
        }
    }
}
