using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaFaceMouthClipData : StoryTimelineClipData
    {
        public AnimationCurve Curve;
        public bool UseTransitionCurve;
        public bool IsImmediate;
        public List<StoryTimelineTypes.FaceInfo> FaceInfoList1;
        public List<StoryTimelineTypes.FaceInfo> FaceInfoList2;
        public bool IsOpenDefault;
        public bool IsUseBlendForCurve;
        public bool IsMatchTransitionCurve;
    }
}
