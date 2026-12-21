using System;
using System.Linq;
using Gallop.Live;
using UnityEngine;
using static Gallop.StoryRaceTypes;

namespace Gallop
{
    internal sealed class StoryRaceEyeReflection
    {
        private readonly StoryRaceTrack<CourseCharacterEyeCameraPositionParam> positions;
        private readonly StoryRaceTrack<CourseCharacterEyeCameraRotationParam> rotations;
        private readonly StoryRaceTrack<CourseCharacterEyeCameraFovParam> fovs;
        private readonly LiveEyeReflectionController controller;
        private readonly Transform eye;
        private readonly RenderTexture capture;
        private readonly Func<int, Transform> resolveTarget;

        internal StoryRaceEyeReflection(CourseCharacterEyeCameraGroup group, Transform model,
            RenderTexture capture, Func<int, Transform> resolveTarget)
        {
            positions = new(group.EyeCameraPositionParamArray, k => k._startDistance);
            rotations = new(group.EyeCameraRotationParamArray, k => k._startDistance);
            fovs = new(group.EyeCameraFovParamArray, k => k._startDistance);
            this.capture = capture;
            this.resolveTarget = resolveTarget;
            eye = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Eye_L");
            controller = model.gameObject.AddComponent<LiveEyeReflectionController>();
            var context = LiveEyeReflectionContext.Default();
            context.Enabled = false;
            controller.Initialize(context, model);
            controller.UpdateFromContext(context);
        }

        internal void Hide()
        {
            var context = controller.Context;
            if (!context.Enabled) return;
            context.Enabled = false;
            controller.UpdateFromContext(context);
            if (controller.Texture == capture) controller.ReturnTexture();
        }

        // Sample after morphs and eye tracking. Seek and target changes use the current pose directly.
        internal void Apply(float frame)
        {
            frame = Mathf.Floor(frame);
            int i = positions.LastIndex(frame);
            var key = positions.At(i);
            if (key?.IsEnable != true) { Hide(); return; }
            var next = positions.At(i + 1);
            float t = next == null ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            next ??= key;
            float power = Mathf.Lerp(key.Power, next.Power, t);
            if (power <= 0f) { Hide(); return; }

            var position = Vector3.Lerp(key.Position, next.Position, t);
            var rotation = Rotation(frame);
            if (key.IsShakeReduction && key.CurrentReductionMode == 2)
            {
                var target = resolveTarget(key.TargetIndex);
                if (!target) { Hide(); return; }
                position = target.TransformPoint(position);
                rotation = target.rotation * rotation;
            }
            else if (!key.IsWorldSpace)
            {
                if (!eye) { Hide(); return; }
                // RaceModelController.UpdateEyeReflection uses different spaces for offset and orientation.
                position = eye.position + eye.localRotation * position;
                rotation = eye.rotation * rotation;
            }

            controller.Camera.transform.SetPositionAndRotation(position, rotation);
            if (key.IsHighReso && capture && controller.Texture != capture) controller.ChangeTexture(capture);
            else if (!key.IsHighReso && controller.Texture == capture) controller.ReturnTexture();
            var context = controller.Context;
            context.Enabled = true;
            context.ReflectionPower = power;
            context.FieldOfView = Fov(frame);
            context.NearClipPlane = Mathf.Lerp(key.NearClip, next.NearClip, t);
            context.FarClipPlane = Mathf.Lerp(key.FarClip, next.FarClip, t);
            context.CullingMask = key.CullingMask;
            context.MaskTexture = key.MaskTexture;
            controller.UpdateFromContext(context);
        }

        private Quaternion Rotation(float frame)
        {
            int i = rotations.LastIndex(frame);
            var key = rotations.At(i);
            if (key == null) return Quaternion.identity;
            var next = rotations.At(i + 1);
            var value = Quaternion.Euler(key._angle);
            return next == null ? value : Quaternion.Lerp(value, Quaternion.Euler(next._angle),
                StoryRaceInterpolation.Evaluate(frame, key._startDistance, next._startDistance,
                    next.InterpolationType, next.InterpolationCurve));
        }

        private float Fov(float frame)
        {
            int i = fovs.LastIndex(frame);
            var key = fovs.At(i);
            if (key == null) return 35f;
            var next = fovs.At(i + 1);
            return next == null ? key.Fov : Mathf.Lerp(key.Fov, next.Fov,
                StoryRaceInterpolation.Evaluate(frame, key._startDistance, next._startDistance,
                    next.InterpolationType, next.InterpolationCurve));
        }
    }
}
