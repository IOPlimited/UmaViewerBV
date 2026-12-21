using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed class BitmapTextCommon : Text
    {
        [SerializeField] private float m_charaSpacing;

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            base.OnPopulateMesh(vertices);
            if (!font || font.lineHeight <= 0 || vertices.currentVertCount == 0) return;
            int glyphs = vertices.currentVertCount / 4;
            float anchor = GetTextAnchorPivot(alignment).x * (glyphs - 1);
            float spacing = m_charaSpacing * fontSize / font.lineHeight;
            var vertex = new UIVertex();
            for (int index = 0; index < vertices.currentVertCount; index++)
            {
                vertices.PopulateUIVertex(ref vertex, index);
                vertex.position.x += (index / 4 - anchor) * spacing;
                vertices.SetUIVertex(vertex, index);
            }
        }
    }
}
