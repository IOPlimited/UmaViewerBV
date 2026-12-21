using System;
using UnityEngine;

namespace Gallop
{
    public sealed class SingleModeScenarioRamenSettingParam : ScriptableObject
    {
        [Serializable] public class BackgroundTextureReplaceData
        {
            public string _targetMaterialName, _changeTexturePath;
        }

        public BackgroundTextureReplaceData[] _backgroundReplaceTextureDataArray;

        public static string Path(int command, int choice)
        {
            string id = command == 1 ? (choice + 1).ToString("D2") : "final_" + "abc"[choice];
            return $"single/scenarioramen/ramensettings/ast_single_mode_scenario_ramen_{id}_ramen_setting";
        }

        public string TexturePath(string material)
        {
            // The festival stall uses the set20058 soup texture on its set20059
            // inside mesh. Prefer a direct setting if the asset supplies one.
            var replacement = Array.Find(_backgroundReplaceTextureDataArray, item => item._targetMaterialName == material);
            if (replacement == null && material == "mtl_env_set20059_main000_000_insidesoup00")
                replacement = Array.Find(_backgroundReplaceTextureDataArray,
                    item => item._targetMaterialName == "mtl_env_set20058_main000_000_soup00");
            if (string.IsNullOrWhiteSpace(replacement?._changeTexturePath))
                throw new InvalidOperationException($"Missing ramen texture mapping: {name} / {material}");
            return replacement._changeTexturePath.ToLowerInvariant();
        }
    }
}
