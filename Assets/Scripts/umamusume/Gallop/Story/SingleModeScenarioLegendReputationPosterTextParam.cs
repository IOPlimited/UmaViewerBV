using System;
using UnityEngine;

namespace Gallop
{
    public sealed class SingleModeScenarioLegendReputationPosterTextParam : ScriptableObject
    {
        [Serializable] public class RectTransformInfo
        {
            public Vector2 AnchorMin, AnchorMax, AnchorPos, SizeDelta, Scale;
        }

        [Serializable] public class TextCommonInfo
        {
            public int Font, TextSize, Alignment, FontColorType;
        }

        [Serializable] public class VerticalLayout
        {
            public RectTransformInfo CopyTextTopRectInfo, NameTextBottomRectInfo;
            public TextCommonInfo NameTextBottomTextInfo;
            public RectTransformInfo URAIconRectInfo, TextIconRectInfo;
        }

        public VerticalLayout VerticalLayoutParam;
    }
}
