using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaMotionClipData : StoryTimelineMotionClipDataBase
    {
        public string MixMotionName;
        public AnimationCurve MixMotionWeightCurve;
        public int PairPosition;
        public int PairMotionFrame;
        public int MixMotionType;
        public string OutGameMixMotionPath;
        public bool IsUseSystemVoiceMotion;
        public int SystemVoiceId;
        public bool IsSystemVoiceMotionStartClip;
        public bool IsSystemVoiceMotionEndClip;
        public bool IsSystemVoice2ndMotionIgnore;
    }
}
