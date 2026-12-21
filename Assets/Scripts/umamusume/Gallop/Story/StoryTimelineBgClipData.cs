using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineBgClipData : StoryTimelineClipData
    {
        public int Category;
        public int EnvReferenceId;
        public float RadialBlurPower;
        public List<StoryTimelineTypes.BgInfo> BgInfoList;
        public bool IsEventBgOverride;
        public bool OverrideBgmInfo;
        public StoryTimelineTypes.BgmInfo BgmOverrideInfo;
        public int FloorMaterialId;
        public bool UseEyeLevelOffset;
        public int ResourceLocation;
        public bool UseCommonParticle;
        public bool IsOverrideAdditiveTexture;
        public bool UseAdditiveTexture;
        public int AdditiveId;
        public Color AdditiveTextureColor;
        public bool IsCrossFade;
        public bool IsRaceWeatherOverride;
        public bool UsePastRace;
        public int WeatherPastRaceId;
        public bool IsRaceTrackOverride;
    }
}
