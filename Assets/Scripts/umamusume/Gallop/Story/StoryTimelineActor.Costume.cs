using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using CharaTrack = Gallop.StoryTimelineTypes.StoryTimelineCharaTrackData;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private CharaTrack costumeTrack;
        private int suitColor;
        private Dictionary<(string, bool), Texture2D> bibNames;

        internal void PrepareCostume(CharaTrack member)
        {
            costumeTrack = member;
            if (member.DressId != 1) return;
            suitColor = member.TrackSuitColor;
            bibNames = new();
            PrepareName(member.IsShowZekkenText, member.ZekkenName, member.IsBoldFont);
            foreach (var block in resources.Timeline.BlockList)
            {
                var group = block.RuntimeCharacterTracks.FirstOrDefault(t => t.Enable && t.GroupIndex == GroupIndex);
                if (group?.ClipList == null) continue;
                foreach (var key in group.ClipList.OfType<StoryTimelineCharaClipData>())
                    if (key && key.IsEnableClip && key.IsOverrideZekken)
                        PrepareName(key.IsShowZekkenText, key.ZekkenName, key.IsBoldFont);
            }
            ApplyCostume(null);
        }

        private void PrepareName(bool visible, string name, bool bold)
        {
            if (!visible || string.IsNullOrEmpty(name) || bibNames.ContainsKey((name, bold))) return;
            bibNames.Add((name, bold), DrawBibName(name, bold));
        }

        // ModelLoader.CreateNameTexture uses the same Dynamic01 font as Story dialogue.
        private static Texture2D DrawBibName(string name, bool bold)
        {
            var font = Resources.Load<Font>("Fonts/LiveTitle-Dynamic01");
            var textObject = new GameObject("Story bib", typeof(TextMesh));
            var material = new Material(ShaderManager.GetShader(ShaderManager.ShaderKinds.ZekkenFontDraw));
            var target = RenderTexture.GetTemporary(256, 32, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            try
            {
                var text = textObject.GetComponent<TextMesh>();
                text.font = font;
                text.fontSize = 30;
                text.anchor = TextAnchor.MiddleCenter;
                text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
                text.text = name;
                var renderer = text.GetComponent<MeshRenderer>();
                material.mainTexture = font.material.mainTexture;
                renderer.sharedMaterial = material;
                using var commands = new CommandBuffer();
                commands.SetRenderTarget(target);
                commands.ClearRenderTarget(false, true, Color.clear);
                commands.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(-16, 16, -2, 2, -1, 1));
                commands.DrawRenderer(renderer, material, 0, 0);
                Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active = target;
                var result = new Texture2D(256, 32, TextureFormat.RGBA32, false)
                    { name = "Story bib " + name, wrapMode = TextureWrapMode.Clamp };
                result.ReadPixels(new Rect(0, 0, 256, 32), 0, 0);
                result.Apply(false);
                return result;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                textObject.SetActive(false);
                Object.Destroy(textObject);
                Object.Destroy(material);
            }
        }

        private void ApplyCostume(StoryTimelineCharaClipData key)
        {
            if (key && key.IsColorSetIdOverride && Model.StoryDressColorSetId != key.CharaDressColorSetIdOverride)
            {
                Model.StoryDressColorSetId = key.CharaDressColorSetIdOverride;
                Model.RefreshDressColor();
            }
            if (bibNames == null) return;
            // JP SetupZekkenParameterAndReloadZekken only changes suit color inside
            // a bib override. A regular key restores the entire head track.
            bool change = key && key.IsOverrideZekken;
            var head = costumeTrack;
            if (!change) suitColor = head.TrackSuitColor;
            else if (key.IsOverrideTrackSuitColor) suitColor = key.TrackSuitColor;
            int color = change ? key.ZekkenColor : head.ZekkenColor;
            int ink = change ? key.ZekkenFontColor : head.ZekkenFontColor;
            int number = change ? key.ZekkenNumber : head.ZekkenNumber;
            string name = change ? key.ZekkenName : head.ZekkenName;
            bool bold = change ? key.IsBoldFont : head.IsBoldFont;
            bool printNumber = change ? key.IsShowZekkenNumber : head.IsShowZekkenNumber;
            bool printName = change ? key.IsShowZekkenText : head.IsShowZekkenText;
            bibNames.TryGetValue((name, bold), out var lettering);
            var digits = printNumber ? FindTexture($"tex_bdy0001_00_num{number:D2}") : null;
            foreach (var item in Model.Materials)
            {
                var mat = item.Mat;
                if (!mat) continue;
                if (mat.name == "mtl_bdy0001_00_0")
                    SetColors(mat, $"tex_bdy0001_00_00_waku{suitColor}");
                else if (mat.name == "mtl_bdy0001_00_2")
                {
                    SetColors(mat, $"tex_bdy0001_00_zekken{color}_{Model.VarBust}");
                    mat.SetTexture("_ZekkenNumberTex", digits);
                    mat.SetTexture("_ZekkenNameTex", printName ? lettering : null);
                    // ast_zekken_color is black, white, yellow (opaque).
                    mat.SetColor("_ZekkenFontColor", ink == 1 ? Color.white : ink == 2 ? new Color(1, 1, 0) : Color.black);
                }
            }

            Texture2D FindTexture(string id) => Model.GenericBodyTextures.Load(texture => texture.name == id);
            void SetColors(Material mat, string prefix)
            {
                string suffix = (wetParts & 2) != 0 ? "_wet" : "";
                mat.SetTexture("_MainTex", FindTexture(prefix + "_diff" + suffix));
                mat.SetTexture("_ToonMap", FindTexture(prefix + "_shad_c" + suffix));
            }
        }

        private void DisposeCostume()
        {
            if (bibNames == null) return;
            foreach (var texture in bibNames.Values) Object.Destroy(texture);
            bibNames.Clear();
        }
    }
}
