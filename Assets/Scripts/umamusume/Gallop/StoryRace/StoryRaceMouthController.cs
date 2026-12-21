using System;
using System.Collections.Generic;
using Gallop.Live;
using Gallop.Live.Cutt;
using UnityEngine;

namespace Gallop
{
    // Native race model parameter cache submits into the same mouth group as
    // Live and direct LipSync. It is independent of that group's current owner.
    internal sealed class StoryRaceMouthController
    {
        private readonly StoryRaceTrack<StoryRaceTypes.CourseCharacterFacialMouthParam> track;
        private readonly StoryRacePlayback playback;
        private readonly FaceDrivenKeyTarget face;
        private readonly Dictionary<StoryRaceTypes.CourseCharacterFacialMouthParam, FaceParts[]> parts
            = new Dictionary<StoryRaceTypes.CourseCharacterFacialMouthParam, FaceParts[]>();
        private FaceParts[] submitted;
        private float duration;
        private DrivenKeyComponent.InterpolateType interpolation;

        internal StoryRaceMouthController(EpisodeCourseEventTable table, int slot, StoryRacePlayback playback,
            FaceDrivenKeyTarget face)
        {
            this.playback = playback; this.face = face;
            var groups = table.CharacterFacialMouthArray;
            var keys = slot >= 0 && slot < (groups?.Length ?? 0) ? groups[slot]?.FacialMouthParamArray : null;
            track = new StoryRaceTrack<StoryRaceTypes.CourseCharacterFacialMouthParam>(keys, k => k._startDistance);
            foreach (var key in keys ?? Array.Empty<StoryRaceTypes.CourseCharacterFacialMouthParam>())
                if (key?.IsEnableMouth == true) parts[key] = Resolve(key.FacePartsStringSet?._mouth);
        }

        private static FaceParts[] Resolve(StoryRaceTypes.FacePartsString[] source)
        {
            var result = new FaceParts[source?.Length ?? 0];
            for (int i = 0; i < result.Length; ++i)
            {
                if (!Enum.TryParse(source[i]._faceParts, out LiveTimelineDefine.FacialMouthId id) ||
                    !Enum.IsDefined(typeof(LiveTimelineDefine.FacialMouthId), id))
                    throw new KeyNotFoundException("Original mouth part: " + source[i]._faceParts);
                result[i] = new FaceParts { _faceParts = (int)id, _weight = source[i]._weight };
            }
            return result;
        }

        private bool SameParts(FaceParts[] value)
        {
            if (submitted == null || submitted.Length != value.Length) return false;
            for (int i = 0; i < value.Length; ++i)
                if (submitted[i]._faceParts != value[i]._faceParts ||
                    !Gallop.Math.IsFloatEqualLight(submitted[i]._weight, value[i]._weight)) return false;
            return true;
        }

        private void Submit(StoryRaceTypes.CourseCharacterFacialMouthParam key)
        {
            // Disabled context retains the cached programmable pose while a
            // different explicit facial group owns the native face context.
            if (key?.IsEnableMouth != true) return;
            var value = parts[key];
            float nextDuration = Mathf.Max(0f, key.DurationFrame / 30f);
            var nextInterpolation = (DrivenKeyComponent.InterpolateType)key.InterpolationType;
            if (SameParts(value) && Gallop.Math.IsFloatEqualLight(duration, nextDuration) && interpolation == nextInterpolation) return;
            submitted = value; duration = nextDuration; interpolation = nextInterpolation;
            face.SubmitFacialGroupParts(LiveFacialPartGroup.Mouth, value, null, duration, interpolation, key._startDistance);
        }

        private void ResetPose() { submitted = null; face.ResetFacialMouth(); }

        internal void Sample(float previousFrame, float frame, bool seek)
        {
            if (playback.CameraStart.HasValue)
            {
                if (track.Count > 0) playback.SampleCameraFace(track, previousFrame, frame, ResetPose, Submit, Advance);
                return;
            }
            if (seek || previousFrame < 0f || frame < previousFrame)
            {
                ResetPose();
                float cursor = 0f;
                foreach (var (tick, key) in track.WholeFrameHistory(frame))
                {
                    Advance(playback.FacialSeconds(cursor, tick));
                    Submit(key); cursor = tick;
                }
                Advance(playback.FacialSeconds(cursor, frame));
                return;
            }
            Submit(track.Current(Mathf.Floor(frame)));
            Advance(playback.FacialSeconds(previousFrame, frame));
        }

        internal void Advance(float delta) => face.AdvanceStoryLipSync(delta);
    }
}
