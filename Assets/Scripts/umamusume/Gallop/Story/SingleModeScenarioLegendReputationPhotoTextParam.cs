using System;
using UnityEngine;
using static Gallop.SingleModeScenarioLegendReputationPosterTextParam;

namespace Gallop
{
    public sealed class SingleModeScenarioLegendReputationPhotoTextParam : ScriptableObject
    {
        public RectTransformInfo NameRectInfo, TitleRectInfo, BgRectInfo, ObiTextRectInfo, ObiIconRectInfo;
        public TextCommonInfo NameTextCommonInfo, TitleTextCommonInfo;
        public Vector2 TextShadowOffset, TitleShadowOffset;
        public int NameTextLengthThreshold, NameTextSizeShort, NameTextSizeLong;
    }
}
