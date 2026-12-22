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
        public SingleModeScenarioRamenSettingParam _defaultParam;
        public int[] _propDataArray;

        internal string ReplaceProp(string name)
        {
            if (!_defaultParam || _defaultParam._propDataArray == null || _propDataArray == null) return name;
            var match = System.Text.RegularExpressions.Regex.Match(name, @"prop([0-9]{4})_([0-9]{2})");
            if (!match.Success) return name;
            int id = int.Parse(match.Groups[1].Value) * 100 + int.Parse(match.Groups[2].Value);
            int index = Array.IndexOf(_defaultParam._propDataArray, id);
            if ((uint)index >= _propDataArray.Length || _propDataArray[index] <= 0) return name;
            int replacement = _propDataArray[index];
            return name.Replace(match.Value, $"prop{replacement / 100:D4}_{replacement % 100:D2}");
        }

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
