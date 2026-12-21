using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed class TrainingEnvParam : ScriptableObject
    {
        [Serializable]
        public struct ResourceIdxSet
        {
            public int category, swtId, kindId;
        }

        public int trainingResourceBaseId;
        public ResourceIdxSet[] trainingResourceSet;
        [Serializable]
        public struct MaterialTexturePairWithCategory
        {
            public string materialName, textureName;
            public int category;
        }
        public MaterialTexturePairWithCategory[] swapTextures;
        public string[] showObjName_OnCuttView, hideObjeName_OnCuttView;
        public float skydomeRotationAngle;
        public string trainingEffectName;
        public Vector3 trainingEffectOffset;
        public StoryTimelineTypes.DirectionalLightParam DirectionalLightParam;
        public LightmapSettings GlobalLightMapParam;
        public WetSettings WetParam;
        public DirtSettings GlobalDirtParam;

        [Serializable]
        public sealed class WetSettings
        {
            public bool IsWet;
        }

        [Serializable]
        public sealed class DirtSettings
        {
            public bool IsDirt;
            public Color DirtColor, DirtRimSpecularColor, DirtToonColor;
        }

        [Serializable]
        public sealed class LightmapSettings
        {
            public Color LightmapColor, LightmapDensityColor, LightmapShadowColor;
            public float LightmapDensity, LightmapMinDensity;
        }

        internal string MainPrefabPath() => PrefabPath(1, "main");
        internal string SkyPrefabPath() => PrefabPath(2, "sky");
        internal string MiddlePrefabPath() => PrefabPath(3, "middle", "mid");
        internal string RichWeatherPath(int weather)
        {
            if (string.IsNullOrEmpty(trainingEffectName)) return null;
            var effect = weather == 4 ? trainingEffectName.Replace("_01", "_02") : trainingEffectName;
            return "3d/effect/env/pfb_eff_env_" + effect.ToLowerInvariant() + "_3d";
        }

        internal string TexturePath(MaterialTexturePairWithCategory swap)
        {
            string folder = swap.category switch {
                1 => "main", 2 => "sky", 3 => "middle",
                _ => throw new InvalidOperationException($"Unknown training texture category {swap.category}: {swap.textureName}")
            };
            return $"3d/env/set/set{trainingResourceBaseId:D5}/{folder}/textures/{swap.textureName}";
        }

        // TrainingBg.TextureSwap matches the AssetHolder key, including every
        // submesh that shares the source material. Never modify the bundle.
        internal void BindStage(GameObject part, StoryTimelineResources assets, List<Material> owned)
        {
            if (part.TryGetComponent<AssetHolder>(out var holder) && swapTextures != null)
            {
                var replacements = new Dictionary<Material, Material>();
                foreach (var swap in swapTextures)
                {
                    var source = holder.Get<Material>(swap.materialName);
                    if (!source || string.IsNullOrEmpty(swap.textureName)) continue;
                    var texture = assets.Load<Texture2D>(TexturePath(swap));
                    var copy = new Material(source) { name = source.name };
                    owned.Add(copy);
                    copy.SetTexture("_MainTex", texture);
                    replacements[source] = copy;
                }
                foreach (var renderer in part.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var slots = renderer.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < slots.Length; i++)
                        if (slots[i] && replacements.TryGetValue(slots[i], out var replacement))
                        {
                            slots[i] = replacement;
                            changed = true;
                        }
                    if (changed) renderer.sharedMaterials = slots;
                }
            }
            var children = part.GetComponentsInChildren<Transform>(true);
            void SetVisible(string[] names, bool active)
            {
                if (names == null) return;
                foreach (var name in names)
                    children.FirstOrDefault(t => t.name == name)?.gameObject.SetActive(active);
            }
            SetVisible(showObjName_OnCuttView, true);
            SetVisible(hideObjeName_OnCuttView, false);
        }

        private string PrefabPath(int category, string folder, string prefix = null)
        {
            var part = trainingResourceSet?.FirstOrDefault(item => item.category == category);
            if (!part.HasValue || part.Value.category != category) return null;
            string set = $"set{trainingResourceBaseId:D5}";
            return $"3d/env/set/{set}/{folder}/pfb_env_{set}_{prefix ?? folder}{part.Value.kindId:D3}_{part.Value.swtId:D3}";
        }

        internal static string Prefix(int command, int sub)
        {
            string stem = $"training_{command:D6}_{sub:D3}";
            return $"3d/envparam/training/{stem}/ast_prm_{stem}_";
        }

        internal static string PathFor(StoryTimelineTrainingCuttClipData clip)
        {
            var context = clip.CutInContextList?.FirstOrDefault();
            if (context == null || clip.PlayCuttType != 0 || clip.IsPrologueCutt || context.IsPrologueCutt ||
                clip.IsStoryLandScapeCutt || context.IsStoryLandScapeCutt ||
                (context.GroupId != 0 && context.GroupId != -1)) return null;
            string prefix = Prefix(context.CommandId, context.SubId);
            string path = prefix + (100 * context.Season + 10 * context.Weather + context.Time).ToString("D3");
            var index = UmaViewerMain.Instance.AbList;
            if (index.ContainsKey(path)) return path;
            return index.ContainsKey(prefix + "211") ? prefix + "211" : null;
        }
    }
}
