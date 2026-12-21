using System;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineSingleImageOffsetClipData : StoryTimelineClipData
    {
        [Serializable]
        public sealed class OffsetTransform
        {
            public Vector2 from, to;
        }

        [SerializeField] private OffsetTransform _offsetTransform = new OffsetTransform();
        [SerializeField] private AnimationCurve _easeCurve = AnimationCurve.Linear(0, 0, 1, 1);

        internal Vector2 Evaluate(float age)
        {
            float progress = ClipLength > 0 ? Mathf.Clamp01(age / ClipLength) : 1f;
            return Vector2.Lerp(_offsetTransform.from, _offsetTransform.to,
                _easeCurve != null && _easeCurve.length > 0 ? _easeCurve.Evaluate(progress) : progress);
        }
    }
}
