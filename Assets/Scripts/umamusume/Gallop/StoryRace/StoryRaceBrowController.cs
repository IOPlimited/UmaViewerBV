using System;
using System.Collections.Generic;
using System.Linq;
using Gallop.Live;
using Gallop.Live.Cutt;
using UnityEngine;

namespace Gallop
{
    // RaceEpisodeCameraEvent.UpdateCharacterFacialEyebrow -> native ordered parts
    // cache -> the same DrivenKey groups used by Live and CutIn.
    internal sealed class StoryRaceBrowController
    {
        private readonly StoryRaceTrack<StoryRaceTypes.CourseCharacterFacialParamEyebrow> track;
        private readonly StoryRacePlayback playback;
        private readonly FaceDrivenKeyTarget face;
        private readonly Renderer[] renderers;
        private readonly LiveFacePartsScaleController scale;
        private readonly Dictionary<StoryRaceTypes.CourseCharacterFacialParamEyebrow, (FaceParts[] Left, FaceParts[] Right)> parts
            = new Dictionary<StoryRaceTypes.CourseCharacterFacialParamEyebrow, (FaceParts[], FaceParts[])>();

        internal static bool IsMayuRenderer(Renderer renderer) =>
            renderer.name is "M_Mayu" or "M_Mayu_L" or "M_Mayu_R";

        internal StoryRaceBrowController(EpisodeCourseEventTable table, int slot, StoryRacePlayback playback,
            UmaContainerCharacter model)
        {
            this.playback = playback; face = model.FaceDrivenKeyTarget;
            model.LiveFacePartsScale ??= LiveFacePartsScaleController.Create(model);
            scale = model.LiveFacePartsScale;
            renderers = model.GetComponentsInChildren<Renderer>(true)
                .Where(IsMayuRenderer).ToArray();
            var groups = table.CharacterFacialEyebrowArray;
            var keys = slot >= 0 && slot < (groups?.Length ?? 0) ? groups[slot]?.FacialEyebrowParamArray : null;
            track = new StoryRaceTrack<StoryRaceTypes.CourseCharacterFacialParamEyebrow>(keys, k => k._startDistance);
            foreach (var key in keys ?? Array.Empty<StoryRaceTypes.CourseCharacterFacialParamEyebrow>())
                if (key?.IsEnableEyeBlow == true)
                    parts[key] = (Resolve(key.FacePartsStringSet?._eyebrowL), Resolve(key.FacePartsStringSet?._eyebrowR));
        }

        private static FaceParts[] Resolve(StoryRaceTypes.FacePartsString[] source)
        {
            var result = new FaceParts[source?.Length ?? 0];
            for (int i = 0; i < result.Length; ++i)
            {
                if (!Enum.TryParse(source[i]._faceParts, out LiveTimelineDefine.FacialEyebrowId id) ||
                    !Enum.IsDefined(typeof(LiveTimelineDefine.FacialEyebrowId), id))
                    throw new KeyNotFoundException("Original eyebrow part: " + source[i]._faceParts);
                result[i] = new FaceParts { _faceParts = (int)id, _weight = source[i]._weight };
            }
            return result;
        }

        private bool mayuVisible = true;
        private bool colorAllowsMayu = true;

        internal void SetColorAllowsMayu(bool allowed)
        {
            colorAllowsMayu = allowed;
            foreach (var renderer in renderers) if (renderer) renderer.enabled = mayuVisible && colorAllowsMayu;
        }

        private void SetFlags(bool visible, bool useScale)
        {
            mayuVisible = visible;
            SetColorAllowsMayu(colorAllowsMayu);
            if (scale != null) scale.Enabled = useScale;
        }

        private void Submit(StoryRaceTypes.CourseCharacterFacialParamEyebrow key)
        {
            if (key == null) return;
            SetFlags(key.IsMayuVisible, key.UsePartsScale);
            // Native context retains cached programmable eyebrow parts when this
            // group is disabled while another facial group is active.
            if (!key.IsEnableEyeBlow) return;
            var value = parts[key];
            face.SubmitFacialGroupParts(LiveFacialPartGroup.Eyebrow, value.Left, value.Right,
                Mathf.Max(0f, key.DurationFrame / 30f), (DrivenKeyComponent.InterpolateType)key.InterpolationType,
                key._startDistance);
        }

        private void ResetPose() { face.ResetFacialEyebrows(); SetFlags(true, true); }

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

        internal void Advance(float delta) => face.AdvanceFacialEyebrows(delta);
    }
}
