using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaEnvClipData : StoryTimelineClipData
    {
        public bool IsControl;
        public StoryTimelineTypes.TimelineKeyCharacterColorData CharacterColorData;
        public bool OverwriteDirectionalLight;
        public StoryTimelineTypes.DirectionalLightParam DirectionalLightParam;
    }
}
