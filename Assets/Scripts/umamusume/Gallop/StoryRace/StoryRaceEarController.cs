using System;
using Gallop.Live;

namespace Gallop
{
    // RaceEpisodeCameraEvent.UpdateCharacterFacialEar -> RaceModelController
    // SetFaceFromContext -> shared DrivenKey programmable ear transition.
    internal sealed class StoryRaceEarController
    {
        private readonly StoryRaceTrack<StoryRaceTypes.CourseCharacterFacialParamEar> track;
        private readonly StoryRacePlayback playback;
        private readonly Action<LiveEarWeightTransition> apply;
        private readonly bool resetDisable;
        internal LiveEarWeightTransition Weights { get; private set; }
        internal int Submissions { get; private set; }
        private DrivenKeyComponent.InterpolateType interpolation;
        private int type;
        private float duration;
        private bool initialized, enabled, latched;

        internal StoryRaceEarController(EpisodeCourseEventTable table, int slot, StoryRacePlayback playback,
            Action<LiveEarWeightTransition> apply)
        {
            this.playback = playback; this.apply = apply;
            var groups = table.CharacterFacialEarArray;
            var keys = slot >= 0 && slot < (groups?.Length ?? 0) ? groups[slot]?.FacialEarParamArray : null;
            track = new StoryRaceTrack<StoryRaceTypes.CourseCharacterFacialParamEar>(keys, key => key._startDistance);
            resetDisable = table.runtimeSetting?.IsResetDisableKeyEar == true;
            Reset();
        }

        private void Reset()
        {
            Weights = new LiveEarWeightTransition();
            initialized = enabled = latched = false; type = 0; duration = 0f;
            interpolation = DrivenKeyComponent.InterpolateType.Linear; Submissions = 0;
        }

        private void Submit(StoryRaceTypes.CourseCharacterFacialParamEar key)
        {
            bool active = key?.IsEnableEar == true;
            latched |= active;
            if (resetDisable && latched) active = true;
            int nextType = active ? key.EarType : 0;
            float nextDuration = active ? UnityEngine.Mathf.Max(0f, key.DurationFrame / 30f) : .15f;
            var nextInterpolation = active ? (DrivenKeyComponent.InterpolateType)key.InterpolationType : DrivenKeyComponent.InterpolateType.Linear;
            if (!active && !initialized) return;
            if (initialized && enabled == active && type == nextType &&
                Gallop.Math.IsFloatEqualLight(duration, nextDuration) && interpolation == nextInterpolation) return;
            if ((uint)nextType > 16) throw new ArgumentOutOfRangeException(nameof(key.EarType));
            // Both sides are submitted together, left first, with native force.
            Weights.Set(nextType, 1, 1f, nextDuration);
            Weights.Set(nextType, 0, 1f, nextDuration);
            initialized = true; enabled = active; type = nextType;
            duration = nextDuration; interpolation = nextInterpolation; ++Submissions;
        }

        internal void Sample(float previousFrame, float frame, bool seek)
        {
            if (seek || previousFrame < 0f || frame < previousFrame)
            {
                Reset();
                float cursor = 0f;
                foreach (var (tick, key) in track.WholeFrameHistory(frame))
                {
                    Weights.Advance(playback.FacialSeconds(cursor, tick), interpolation);
                    Submit(key); cursor = tick;
                }
                Weights.Advance(playback.FacialSeconds(cursor, frame), interpolation);
                apply?.Invoke(Weights); return;
            }
            Submit(track.Current(UnityEngine.Mathf.Floor(frame)));
            Advance(playback.FacialSeconds(previousFrame, frame));
        }

        internal void Advance(float delta)
        {
            Weights.Advance(delta, interpolation);
            apply?.Invoke(Weights);
        }
    }
}
