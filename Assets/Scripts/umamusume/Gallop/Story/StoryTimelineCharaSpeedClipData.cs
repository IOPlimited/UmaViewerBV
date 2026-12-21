using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineCharaSpeedClipData : StoryTimelineClipData
    {
        public float OriginalModelSpeed = 1f;
        public bool UseDefaultRandomWaitTime;

        internal static StoryTimelineCharaSpeedClipData At(StoryTimelineTypes.StoryTimelineCharaSpeedTrackData track, float frame)
        {
            if (track?.Enable != true || track.ClipList == null) return null;
            StoryTimelineCharaSpeedClipData result = null;
            foreach (var item in track.ClipList)
                if (item is StoryTimelineCharaSpeedClipData clip && clip && clip.IsEnableClip &&
                    clip.StartFrame <= frame && frame < clip.StartFrame + clip.ClipLength &&
                    (!result || clip.StartFrame >= result.StartFrame))
                    result = clip;
            return result;
        }
    }
}
