using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaFaceEyebrowClipData : StoryTimelineClipData
    {
        public AnimationCurve Curve;
        public bool UseTransitionCurve;
        public bool IsImmediate;
        public List<StoryTimelineTypes.FaceInfo> FaceInfoList1;
        public List<StoryTimelineTypes.FaceInfo> FaceInfoList2;
        public bool UsePartsScale = true;
    }
}
