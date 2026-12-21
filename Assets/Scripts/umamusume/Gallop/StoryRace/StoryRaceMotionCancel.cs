using System;
using System.Linq;
using Gallop.Live;
using UnityEngine;

namespace Gallop
{
    internal sealed class StoryRaceMotionCancel
    {
        private readonly LiveTransformCanceler cancel;
        private readonly Func<int, Transform> resolve;
        private Vector3 basePosition;

        internal StoryRaceMotionCancel(UmaContainerCharacter model)
        {
            // JP calcType 0 uses the same two parent point conversions as the Live
            // calculation, with scale averaging off and a parented race model.
            cancel = new LiveTransformCanceler(model.transform, null);
            // Model assembly destroys temporary children before later keys resolve their bones.
            var bones = model.GetComponentsInChildren<Transform>(true);
            resolve = target => target switch
            {
                1 => bones.FirstOrDefault(t => t && t.name == "Hip"),
                2 => model.Body.GetComponent<AssetHolder>()?.Get<GameObject>("waist")?.transform,
                3 => model.HeadBone ? model.HeadBone.transform : null,
                4 => bones.FirstOrDefault(t => t && t.name == "Neck"),
                5 => bones.FirstOrDefault(t => t && t.name == "Chest"),
                _ => null
            };
        }

        // The view has already restored the race position, even on a backwards seek.
        internal void Sample(StoryRaceMotionSample motion)
        {
            var key = motion.Current;
            cancel.Enabled = key != null && key.CancelOffsetCheckTarget != 0 &&
                (key.IsCancelX || key.IsCancelY || key.IsCancelZ);
            if (!cancel.Enabled) return;
            basePosition = cancel.CancelTarget.localPosition;
            var next = motion.Next;
            float rate = key.CancelRate;
            Vector3 fix = key.CancelFixPos;
            if (next != null && next.IsInterpCancel &&
                key.CancelOffsetCheckTarget == next.CancelOffsetCheckTarget)
            {
                rate = Mathf.Lerp(rate, next.CancelRate, motion.Weight);
                fix = Vector3.Lerp(fix, next.CancelFixPos, motion.Weight);
            }
            cancel.UpdateParameters(key.CancelOffsetCheckTarget, resolve, key.IsCancelX, key.IsCancelY,
                key.IsCancelZ, rate, fix, false);
        }

        internal void Apply()
        {
            if (!cancel.Enabled) return;
            // A held frame may run LateUpdate multiple times without another sample.
            cancel.CancelTarget.localPosition = basePosition;
            cancel.ApplyPosition();
        }
    }
}
