using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineStillClipData : StoryTimelineClipData
    {
        public bool IsVisible;
        public bool UseCommonParticle;
        public int StoryStillId;
        public int StoryStillGroupId;
        public StoryTimelineTypes.BgmInfo BgmInfo;
    }
}
