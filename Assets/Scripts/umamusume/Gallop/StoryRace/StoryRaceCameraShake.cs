using UnityEngine;

namespace Gallop
{
    // RaceEpisodeCameraEvent.UpdateCameraShake and its position/noise helpers.
    // The stateful hand-held algorithm is shared with the restored Live runtime.
    public sealed class StoryRaceCameraShake
    {
        private readonly StoryRaceTrack<StoryRaceTypes.CourseCameraShakeParam> keys;
        private readonly float courseDistance;
        private Live.HandShakeCamera.Work handShake;

        public StoryRaceCameraShake(EpisodeCourseEventTable table) : this(table, table.CameraShakeParamArray) { }

        internal StoryRaceCameraShake(EpisodeCourseEventTable table, StoryRaceTypes.CourseCameraShakeParam[] parameters)
        {
            keys = new StoryRaceTrack<StoryRaceTypes.CourseCameraShakeParam>(
                parameters, key => key._startDistance);
            courseDistance = table.courseDistance;
            Reset();
        }

        public void Reset() => handShake.Initialize();

        public void Evaluate(float previousFrame, float frame, Vector3 cameraPosition, Vector3 target,
            bool paused, out Vector3 positionOffset, out Vector3 targetOffset, out float rollOffset,
            float? decimalFrame = null)
        {
            positionOffset = targetOffset = Vector3.zero;
            rollOffset = 0f;
            int index = keys.LastIndex(frame);
            var current = keys.At(index);
            if (current == null) return;
            var next = keys.At(index + 1);
            float blend = 0f;
            // JP refuses interpolation between the two different action modes.
            if (next != null && next.ActionModeValue == current.ActionModeValue)
                blend = Interpolation(current, next, frame);

            var direction = target - cameraPosition;
            if (current.ActionModeValue == 0)
            {
                Vector3 selfScale = Vector3.Lerp(current.SelfScale, next?.SelfScale ?? current.SelfScale, blend);
                Vector3 targetScale = Vector3.Lerp(current.TargetScale, next?.TargetScale ?? current.TargetScale, blend);
                float selfFrequency = Mathf.Lerp(current.SelfFrequency, next?.SelfFrequency ?? current.SelfFrequency, blend);
                float targetFrequency = Mathf.Lerp(current.TargetFrequency, next?.TargetFrequency ?? current.TargetFrequency, blend);
                float rotScale = Mathf.Lerp(current.SelfRotZScale, next?.SelfRotZScale ?? current.SelfRotZScale, blend);
                float rotFrequency = Mathf.Lerp(current.SelfRotZFrequency, next?.SelfRotZFrequency ?? current.SelfRotZFrequency, blend);
                // JP 43065A9 always normalizes the fractional frame, even when
                // the first story section interpolates on whole frames.
                float phase = (decimalFrame ?? frame) / courseDistance + ((int)frame - current._startDistance);
                Quaternion facing = direction.sqrMagnitude > 1e-10f ? Quaternion.LookRotation(direction) : Quaternion.identity;
                positionOffset = facing * (selfScale * Noise(phase * selfFrequency));
                targetOffset = facing * (targetScale * Noise(phase * targetFrequency));
                rollOffset = Noise(phase * rotFrequency) * rotScale;
            }
            else if (current.ActionModeValue == 1)
            {
                handShake.Power = Mathf.Lerp(current.HandShakePower, next?.HandShakePower ?? current.HandShakePower, blend);
                handShake.Frequency = Mathf.Lerp(current.HandShakeFrequency, next?.HandShakeFrequency ?? current.HandShakeFrequency, blend);
                handShake.CameraRightVector = Vector3.Cross(Vector3.up, direction).normalized;
                handShake.DeltaTime = paused ? 0f : ((int)frame - (int)Mathf.Max(0f, previousFrame)) * .0333333f;
                handShake.TryGetOffsetPosition(out positionOffset);
            }
        }

        private static float Noise(float value) => Mathf.PerlinNoise(value, value) - .5f;

        private static float Interpolation(StoryRaceTypes.CourseCameraShakeParam current,
            StoryRaceTypes.CourseCameraShakeParam next, float frame)
        {
            return StoryRaceInterpolation.Evaluate(frame, current._startDistance, next._startDistance,
                next.InterpolationType, next.InterpolationCurve);
        }
    }
}
