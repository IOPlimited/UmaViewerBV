using System;
using UnityEngine;
using static Gallop.CutIn.Cutt.CutInTimelineWorkSheet;

namespace Gallop
{
    public sealed class StoryTimelineMultiControlClipData : StoryTimelineClipData
    {
        public bool IsEnable;
        public MangaParam MangaEffectParam;

        [Serializable]
        public sealed class MangaParam
        {
            public bool IsStopMove, IsOverwriteLightRotate;
            public ScreenMappingKey CharacterScreenMappingData;
            public StoryTimelineTypes.KeyColor ToonDarkColor;
            public StoryTimelineTypes.KeyFloat OutlineWidthPower;
            public StoryTimelineTypes.DirectionalLightParam DirectionalLightParam;
            public bool IsBgCAdjustToneEnable;
            public float Brightness, Contrast, Gamma;
        }
    }
}
