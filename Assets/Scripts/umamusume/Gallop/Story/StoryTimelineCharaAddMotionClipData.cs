using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaAddMotionClipData : StoryTimelineMotionClipDataBase
    {
        public float BlendWeight;
        public StoryTimelineTypes.StoryTimelineIKData LeftWrist;
        public StoryTimelineTypes.StoryTimelineIKData RightWrist;
        public StoryTimelineTypes.StoryTimelineIKData LeftAnkle;
        public StoryTimelineTypes.StoryTimelineIKData RightAnkle;
    }
}
