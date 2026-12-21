using System.Collections.Generic;
using UnityEngine;
using Key = Gallop.StoryRaceTypes.CourseCharacterMotionParam;
using Parts = Gallop.CySpringController.Parts;

namespace Gallop
{
    internal sealed class StoryRaceSpring
    {
        private readonly CySpringController spring;
        private readonly bool initialRotation;
        private readonly bool hasTail;
        private readonly List<(CySpringRootBone root, bool enabled)> initial = new();
        private Key current;
        private float? warmup;
        private float lastWarmup = -1f;

        internal StoryRaceSpring(CySpringController spring)
        {
            this.spring = spring;
            initialRotation = spring.IsAffectOwnerRotation;
            hasTail = spring.FindRootSpring("Sp_Hi_Tail0_B_00", Parts.Tail).Length > 0;
            for (var part = Parts.Head; part <= Parts.Tail; part++)
                foreach (var root in spring.GetRootSpringArray(part))
                    if (root != null) initial.Add((root, root.ShouldReflectCalcResult));
        }

        internal void Sample(Key key, StoryRaceTypes.CourseCharacterTransformParam transform, bool reset)
        {
            // AlterUpdate writes transform first. Only a requesting motion
            // replaces its timestamp, even when that motion started earlier.
            warmup = key?.DoWarmupCyspring == true ? key._startDistance
                : transform?.DoWarmupCyspring == true ? transform._startDistance : (float?)null;
            if (reset) lastWarmup = -1f;
            if (current == key) return;
            current = key;
            if (key == null)
            {
                spring.IsAffectOwnerRotation = initialRotation;
                foreach (var (root, enabled) in initial) root.SetShouldReflectCalcResult(enabled);
                return;
            }

            spring.IsAffectOwnerRotation = !key.IsDisableAffectOwnerRotationCySpring;
            // JP 515cdf0 walks the owning spring's entire root array and children.
            // The local SetRootShouldReflectCalcResult only changes a single bone.
            if (hasTail) spring.SetEnableCySpringBone(key.EnableTailCySpring, Parts.Tail);
            spring.SetEnableCySpringBone(key.EnableHeadCySpring, Parts.Head);
            spring.SetEnableCySpringBone(key.EnableBodyCySpring, Parts.Body);
            if (!key.EnableSpecifyIndividualBone) return;

            var names = key.TargetCySpringBornNameList;
            var flags = key.TargetCySpringBornEnableList;
            int count = System.Math.Min(names?.Length ?? 0, flags?.Length ?? 0);
            for (int i = 0; i < count; i++)
                spring.SetEnableCySpringBone(flags[i], names[i], false);
        }

        // A replay cut can move a runner to another bend in one frame. The solver
        // removes owner translation but retains orientation. Carry both history
        // samples into the new frame so the cut does not impart angular velocity.
        internal void Reorient(Quaternion from, Quaternion to)
        {
            if (!spring.IsAffectOwnerRotation || from == to) return;
            var turn = to * Quaternion.Inverse(from);
            foreach (var (root, _) in initial)
            {
                var bones = root.NativeArray;
                if (bones == null) continue;
                for (int i = 0; i < bones.Length; i++)
                {
                    ref var bone = ref bones[i];
                    bone.TargetPosition = turn * bone.TargetPosition;
                    bone.PrevTargetPosition = turn * bone.PrevTargetPosition;
                    bone.SelfPosition = turn * bone.SelfPosition;
                    bone.Diff = turn * bone.Diff;
                    bone.AimVector = turn * bone.AimVector;
                    bone.FinalRotation = turn * bone.FinalRotation;
                    bone.ParentRotation = turn * bone.ParentRotation;
                }
            }
        }

        internal void BeforeStep(float timeScale)
        {
            // JP UpdateHorseModel -> ModelController.SetTimeScale (0x5AE0B23).
            // GatherSpring advances wind by delta, but native cloth reads this rate separately.
            spring.TimeScale = timeScale;

            // Defer reservation until physics can consume it. A paused seek
            // can replace the requested key several times before that step.
            float time = warmup.GetValueOrDefault();
            if (Math.IsFloatEqualLight(lastWarmup, time)) return;
            lastWarmup = time;
            if (warmup.HasValue) spring.ReserveWarmingUpCySpring(.5f);
            spring.SetSuppression(warmup.HasValue, warmup.HasValue ? 0f : 1f);
        }
    }
}
