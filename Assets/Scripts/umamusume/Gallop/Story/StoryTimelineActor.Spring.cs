using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private StoryTimelineCySpringResetClipData[] springKeys;
        private int nextSpringKey;

        private sealed partial class ActorRig
        {
            internal SpringMotionBlend HairBlend, BodyBlend;
        }

        // JP Hair/BodyMotionBlendController saves the animated pose before simulation
        // and interpolates from the simulated bones back to that pose afterwards.
        private sealed class SpringMotionBlend
        {
            private readonly Transform[] nodes;
            private readonly Pose[] poses;
            private float weight;

            public SpringMotionBlend(CySpringController spring, CySpringController.Parts part)
            {
                var bones = new List<CySpringBoneBase>();
                spring.FindSpring(bones, _ => true, part, false);
                nodes = bones.Select(bone => bone.Transform).Where(node => node).Distinct().ToArray();
                poses = new Pose[nodes.Length];
            }

            public void Capture(float rate)
            {
                weight = rate;
                for (int i = 0; i < nodes.Length; i++)
                    poses[i] = new Pose(nodes[i].localPosition, nodes[i].localRotation);
            }

            public void Apply()
            {
                if (weight <= 0f) return;
                for (int i = 0; i < nodes.Length; i++)
                {
                    var node = nodes[i];
                    node.localPosition = Vector3.Lerp(node.localPosition, poses[i].position, weight);
                    node.localRotation = Quaternion.Lerp(node.localRotation, poses[i].rotation, weight);
                }
                weight = 0f;
            }
        }

        private void EnterSpringBlock(StoryTimelineTypes.StoryTimelineCharaTrackData value)
        {
            nextSpringKey = 0;
            var sequence = value?.Enable == true ? value.StoryTimelineCySpringResetTrackData : null;
            springKeys = sequence?.Enable == true && sequence.ClipList?.Count > 0
                ? sequence.ClipList.OfType<StoryTimelineCySpringResetClipData>()
                    .Where(clip => clip && clip.IsEnableClip).OrderBy(clip => clip.StartFrame).ToArray()
                : null;
        }

        private void SampleSpring(float frame)
        {
            var spring = Model.LiveCySpringController;
            if (springKeys == null || !spring) return;
            while (nextSpringKey < springKeys.Length && springKeys[nextSpringKey].StartFrame <= frame)
            {
                var clip = springKeys[nextSpringKey++];
                if (clip.IsControlCySpringBone)
                {
                    int count = System.Math.Min(clip.TargetBoneNameArray?.Count ?? 0, clip.TargetBoneEnabledArray?.Count ?? 0);
                    for (int index = 0; index < count; index++)
                        spring.SetEnableCySpringBone(clip.TargetBoneEnabledArray[index], clip.TargetBoneNameArray[index], false);
                    if (clip.IsHeadCySptingBoneControl)
                    {
                        spring.SetEnableCySpringBone(clip.EnableHeadCySpringBone, CySpringController.Parts.Head);
                        spring.SetNonResetParts(CySpringController.Parts.Head, !clip.EnableHeadCySpringBone);
                    }
                }
                else if (clip.IsResetSpring)
                    spring.Reset();
                else
                    spring.SpringRate = clip.CySpringRate;
            }
        }

        private void CaptureSpringMotion(CySpringController spring, float frame)
        {
            if (nextSpringKey == 0 || nextSpringKey == springKeys.Length || !Model.EnablePhysics) return;
            var current = springKeys[nextSpringKey - 1];
            var next = springKeys[nextSpringKey];
            if (current.Lerp != 1 || !current.IsControlCySpringBone || !next.IsControlCySpringBone) return;

            // JP UpdateClipData uses the distance between keys, not ClipLength.
            float progress = Mathf.InverseLerp(current.StartFrame, next.StartFrame, frame);
            if (current.IsHeadCySptingBoneControl && next.IsHeadCySptingBoneControl &&
                current.EnableHeadCySpringBone != next.EnableHeadCySpringBone)
            {
                if (!current.EnableHeadCySpringBone)
                    spring.SetEnableCySpringBone(true, CySpringController.Parts.Head);
                rig.HairBlend ??= new SpringMotionBlend(spring, CySpringController.Parts.Head);
                rig.HairBlend.Capture(current.EnableHeadCySpringBone ? progress : 1f - progress);
            }
            if (current.IsBodyOverrideCySptingBoneControl != next.IsBodyOverrideCySptingBoneControl)
            {
                rig.BodyBlend ??= new SpringMotionBlend(spring, CySpringController.Parts.Body);
                rig.BodyBlend.Capture(current.IsBodyOverrideCySptingBoneControl ? progress : 1f - progress);
            }
        }
    }
}
