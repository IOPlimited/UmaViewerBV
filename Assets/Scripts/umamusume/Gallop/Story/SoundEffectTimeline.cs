using System;
using UnityEngine;

namespace Gallop
{
    public sealed class SoundEffectTimeline : ScriptableObject
    {
        [Serializable]
        public struct Keyframe
        {
            public float TimeMs;
            public int Type;
            public string DefaultCueName;
            public bool UseCueNameAsSheetName;
        }

        public Keyframe[] KeyframeArray;
    }
}
