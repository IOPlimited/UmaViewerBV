using System;
using System.Collections.Generic;
using Gallop.Live.Cutt;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineStillCharaAlphaClipData : StoryTimelineClipData
    {
        [Serializable]
        public sealed class AlphaInfo
        {
            public string StillSpineName;
            public float StartAlpha, EndAlpha;
            public bool IsEnable;
            public int InterpolationType;

            internal float At(int elapsed, int length)
            {
                if (elapsed >= length) return EndAlpha;
                var ease = InterpolationType == 1 ? LiveTimelineEasing.Type.CubicEaseIn :
                    InterpolationType == 2 ? LiveTimelineEasing.Type.CubicEaseOut :
                    InterpolationType == 3 ? LiveTimelineEasing.Type.CubicEaseInOut : LiveTimelineEasing.Type.Linear;
                return LiveTimelineEasing.GetValue(ease, Mathf.Max(0, elapsed), StartAlpha, EndAlpha - StartAlpha, length);
            }
        }
        public List<AlphaInfo> AlphaInfoList;
        public int RefCharaTrackIndex = -1;
    }
}
