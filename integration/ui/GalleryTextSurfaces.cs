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
                    case "Canvas_SettingsMenu":
                    case "Canvas_characterCreation":
                    case "Canvas_characterSelect":
                    case "_dolly_dialogBox":
                    case "_cell_questMenu":
                    case "_cell_skillsMenu":
                    case "_cell_optionsMenu":
                    case "_cell_statsMenu":
                    case "_dolly_storageBox":
                    case "_dolly_storeBox":
                    case "_dolly_questBox":
                    case "_dolly_enchanterBox":
                    case "_dolly_worldPortal":
                    case "_dolly_vanityMirrorBox_00":
                        return true;
                    case "_mapNameCard_text":
                    case "_text_exp":
                    case "_text_fpsPingCounter":
                    case "VNRevival Game Feed":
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
    }
}
