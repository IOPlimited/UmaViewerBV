using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineCameraTransitionClipData : StoryTimelineClipData
    {
        public int FadeType;
        public bool IsSkipTransition;

        internal float Rate(int age)
        {
            float progress = IsSkipTransition || ClipLength <= 0 ? 1f : Mathf.Clamp01((float)age / ClipLength);
            return FadeType == 0 ? progress : 1f - progress;
        }
    }
}
