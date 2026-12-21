using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed class StoryTimelineTextOutline : Shadow
    {
        private readonly List<UIVertex> vertices = new List<UIVertex>();

        private Vector2 offset = new Vector2(.5f, -2f);
        private (Color32 Top, Color32 Bottom) gradient;
        private readonly List<(int Start, int End, Color32 Top, Color32 Bottom)> spans = new();

        // ColorPreset.VERTICAL_GRADIENT_COLOR_DIC entries used by Story text keys.
        private static (Color32 Top, Color32 Bottom) Gradient(int type) => type switch
        {
            39 => (new Color32(255, 162, 28, 255), new Color32(255, 125, 38, 255)),
            40 => (new Color32(127, 205, 18, 255), new Color32(98, 180, 1, 255)),
            41 => (new Color32(255, 134, 188, 255), new Color32(255, 109, 191, 255)),
            42 => (new Color32(255, 210, 0, 255), new Color32(230, 162, 0, 255)),
            _ => default
        };

        internal void SetStyle(StoryTimelineTextClipData clip, string text, StoryTimelineTranslation translation)
        {
            bool custom = clip.IsCustomFontStyle;
            bool white = custom && clip.OutlineColorType == 1;
            effectColor = white ? Color.white : new Color32(51, 51, 51, 255);
            offset = white ? Vector2.zero : new Vector2(.5f, -2f);
            effectDistance = Vector2.one * (custom ? clip.OutlineSizeType switch { 2 => 4f, 3 => 5f, _ => 1f } : 1f);
            gradient = custom ? Gradient(clip.GradientColorType) : default;
            spans.Clear();
            if (custom && clip.AdditionalGradientList != null)
                for (int i = 0; i < clip.AdditionalGradientList.Count; i++)
                {
                    string part = translation.GradientText(clip, i);
                    if (string.IsNullOrEmpty(part)) continue;
                    int start = text.IndexOf(part, System.StringComparison.Ordinal);
                    if (start < 0) continue;
                    var colors = Gradient(clip.AdditionalGradientList[i].GradientColorColorType);
                    if (colors.Top.a != 0) spans.Add((start, start + part.Length, colors.Top, colors.Bottom));
                }
            graphic.SetVerticesDirty();
        }

        private void ApplyGradient(int first, int end, Color32 top, Color32 bottom)
        {
            // The triangle stream contains six vertices per glyph. A partially typed
            // line may not have reached the authored span yet.
            end = Mathf.Min(end, vertices.Count);
            for (int i = first; i < end; i++)
            {
                var vertex = vertices[i];
                var color = i % 6 is 0 or 1 or 5 ? top : bottom;
                color.a = vertex.color.a;
                vertex.color = color;
                vertices[i] = vertex;
            }
        }

        public override void ModifyMesh(VertexHelper mesh)
        {
            if (!IsActive()) return;
            vertices.Clear();
            mesh.GetUIVertexStream(vertices);
            int count = vertices.Count;
            if (gradient.Top.a != 0) ApplyGradient(0, count, gradient.Top, gradient.Bottom);
            foreach (var span in spans) ApplyGradient(span.Start * 6, span.End * 6, span.Top, span.Bottom);
            for (int direction = 0; direction < 8; direction++)
            {
                float angle = direction * Mathf.PI * .25f;
                ApplyShadowZeroAlloc(vertices, effectColor, direction * count, (direction + 1) * count,
                    Mathf.Cos(angle) * effectDistance.x + offset.x,
                    Mathf.Sin(angle) * effectDistance.y + offset.y);
            }
            mesh.Clear();
            mesh.AddUIVertexTriangleStream(vertices);
            vertices.Clear();
        }
    }
}
