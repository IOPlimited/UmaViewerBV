using System;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineSingleImageScaleClipData : StoryTimelineClipData
    {
        [Serializable]
        public sealed class ScaleTransform
        {
            public float from = 1f, to = 1f;
        }

        [SerializeField] private ScaleTransform _scaleTransform = new ScaleTransform();

        internal float Evaluate(float age) => Mathf.Lerp(_scaleTransform.from, _scaleTransform.to,
            ClipLength > 0 ? age / ClipLength : 1f);
    }
}
