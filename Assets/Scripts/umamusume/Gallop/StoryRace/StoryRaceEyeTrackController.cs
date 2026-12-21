using Gallop.Live;
using UnityEngine;

namespace Gallop
{
    // CourseCharacterFacialParamEyeTrack has only Ratio (2) and RatioDouble
    // (3). Native RaceModelController applies these through EyeTraceController.
    internal sealed class StoryRaceEyeTrackController
    {
        private readonly StoryRaceTrack<StoryRaceTypes.CourseCharacterFacialParamEyeTrack> track;
        private readonly LiveEyeTraceController trace;
        private bool enabled;
        private int type;
        private Vector2 left, right;
        private float range = 1f;

        internal StoryRaceEyeTrackController(EpisodeCourseEventTable table, int slot, LiveEyeTraceController trace)
        {
            this.trace = trace;
            var groups = table.CharacterFacialEyeTrackArray;
            var keys = slot >= 0 && slot < (groups?.Length ?? 0) ? groups[slot]?.EyeTrackParamArray : null;
            track = new StoryRaceTrack<StoryRaceTypes.CourseCharacterFacialParamEyeTrack>(keys, key => key._startDistance);
        }

        internal void Sample(float frame)
        {
            int index = track.LastIndex(frame);
            var key = track.At(index);
            enabled = key?.IsEnableEyeTarget == true;
            if (!enabled) return;
            type = key.Type;
            left = key.EyeLeftWeight; right = key.EyeRightWeight; range = key.EyeRange;
            var next = track.At(index + 1);
            // Shared native predicate 0x417B620 reads InterpolationType > 0.
            // It does not read the destination eye-target enable flag.
            if (next == null || next.InterpolationType <= 0) return;
            float ratio = StoryRaceInterpolation.Evaluate(frame, key._startDistance, next._startDistance,
                next.InterpolationType, next.InterpolationCurve);
            if (type == 2 || type == 3)
            {
                left = Vector2.Lerp(left, next.EyeLeftWeight, ratio);
                right = Vector2.Lerp(right, next.EyeRightWeight, ratio);
            }
            range = Mathf.Lerp(range, next.EyeRange, ratio);
        }

        internal void Apply()
        {
            trace.IsValid = enabled;
            if (enabled)
            {
                if (type == 2 || type == 3)
                {
                    trace.SetDefault(true);
                    trace.SetDurationZero();
                    trace.SetRate(0, left.x, left.y); trace.SetRate(1, right.x, right.y);
                    trace.Left.TargetObject = trace.Right.TargetObject = null;
                }
                trace.SetEyeRange(range);
                // Ratio/RatioDouble explicitly request native zero duration.
                // They apply to the final DrivenKey pose, including held frames.
                trace.ApplyAfterDrivenKey(0f);
            }
            else
            {
                trace.SetDefault(false); trace.SetDelayRate(.85f);
                trace.SetRate(0, 0f, 0f); trace.SetRate(1, 0f, 0f);
                trace.ResetTargetObject(); trace.SetEyeRange(1f);
                trace.ResetOffsetImmediately();
            }
        }
    }
}
