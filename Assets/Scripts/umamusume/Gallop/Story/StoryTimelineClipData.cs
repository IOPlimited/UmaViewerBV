using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public abstract partial class StoryTimelineClipData : ScriptableObject
    {
        public int DataVer;
        public int Lerp;
        public AnimationCurve AnimationCurve;
        public int EasingType;
        public bool IsEnableClip;
        public int StartFrame;
        public int ClipLength;
        public bool IsForceUpdate;
        [SerializeField] public bool _isUpdateOverBlock;
    }
}
