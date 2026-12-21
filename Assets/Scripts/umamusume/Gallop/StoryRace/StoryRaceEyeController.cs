using System;
using System.Collections.Generic;
using Gallop.Live;
using Gallop.Live.Cutt;
using UnityEngine;

namespace Gallop
{
    // RaceEpisodeCameraEvent.UpdateCharacterFacialEye -> native ordered parts
    // cache -> the same DrivenKey groups used by Live and CutIn.
    internal sealed class StoryRaceEyeController
    {
        private readonly StoryRaceTrack<StoryRaceTypes.CourseCharacterFacialParamEye> track;
        private readonly StoryRacePlayback playback;
        private readonly FaceDrivenKeyTarget face;
        private readonly Action<bool> setPupil;
        private readonly Dictionary<StoryRaceTypes.CourseCharacterFacialParamEye, (FaceParts[] Left, FaceParts[] Right)> parts
            = new Dictionary<StoryRaceTypes.CourseCharacterFacialParamEye, (FaceParts[], FaceParts[])>();

        internal StoryRaceEyeController(EpisodeCourseEventTable table, int slot, StoryRacePlayback playback,
            FaceDrivenKeyTarget face, Action<bool> setPupil)
        {
            this.playback = playback; this.face = face; this.setPupil = setPupil;
            var groups = table.CharacterFacialEyeArray;
            var keys = slot >= 0 && slot < (groups?.Length ?? 0) ? groups[slot]?.FacialEyeParamArray : null;
            track = new StoryRaceTrack<StoryRaceTypes.CourseCharacterFacialParamEye>(keys, k => k._startDistance);
            foreach (var key in keys ?? Array.Empty<StoryRaceTypes.CourseCharacterFacialParamEye>())
                if (key?.IsEnableEye == true)
                    parts[key] = (Resolve(key.FacePartsStringSet?._eyeL), Resolve(key.FacePartsStringSet?._eyeR));
        }

        private static FaceParts[] Resolve(StoryRaceTypes.FacePartsString[] source)
        {
            var result = new FaceParts[source?.Length ?? 0];
            for (int i = 0; i < result.Length; ++i)
            {
                if (!Enum.TryParse(source[i]._faceParts, out LiveTimelineDefine.FacialEyeId id) ||
                    !Enum.IsDefined(typeof(LiveTimelineDefine.FacialEyeId), id))
                    throw new KeyNotFoundException("Original eye part: " + source[i]._faceParts);
                result[i] = new FaceParts { _faceParts = (int)id, _weight = source[i]._weight };
            }
            return result;
        }

        private void Submit(StoryRaceTypes.CourseCharacterFacialParamEye key)
        {
            if (key == null) return;
            setPupil?.Invoke(key.IsEyePupli);
            // Native context retains cached programmable eye parts when this
            // group is disabled while another facial group is active.
            if (!key.IsEnableEye) return;
            var value = parts[key];
            face.SubmitFacialGroupParts(LiveFacialPartGroup.Eye, value.Left, value.Right,
                Mathf.Max(0f, key.DurationFrame / 30f), (DrivenKeyComponent.InterpolateType)key.InterpolationType,
                key._startDistance);
        }

        private void ResetPose() { face.ResetFacialEyes(); setPupil?.Invoke(true); }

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

        internal void Advance(float delta) => face.AdvanceFacialEyes(delta);
    }
}
