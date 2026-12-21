using System.Linq;
using Gallop.Live;
using IK;
using UnityEngine;
using IKKey = Gallop.StoryTimelineTypes.StoryTimelineIKData;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        internal const string FKGroupPath = "3d/animator/ast_event_fk_group";
        private readonly EventCharaFKAnimationGroup.Runtime fkGroup;

        private void SetMotionFK(int layer, MotionInput input, MotionInput previous)
        {
            var data = input.Data;
            input.IsFK = fkGroup.IsFKMotion(data.MotionName);
            input.ForceIK = input.IsFK && data.AllowFKApplyIK &&
                (previous != null && previous.ForceIK && previous.Data.MotionName == data.MotionName ||
                    HasLinkedIK(layer, data));
        }

        private static StoryTimelineTypes.StoryTimelineCharaAddMotionTrackData AddTrack(
            StoryTimelineTypes.StoryTimelineCharaTrackData member, int group) => group switch
        {
            1 => member.StoryTimelineCharaAddSubMotionTrackData,
            2 => member.StoryTimelineCharaAddSub2MotionTrackData,
            3 => member.StoryTimelineCharaAddSub3MotionTrackData,
            _ => member.StoryTimelineCharaAddMotionTrackData
        };

        private bool HasLinkedIK(int layer, StoryTimelineMotionClipDataBase motion)
        {
            int group = layer == 0 ? track.StoryTimelineCharaMotionTrackData.GroupIndex :
                track.StoryTimelineCharaUpperMotionTrackData.GroupIndex;
            var source = AddTrack(track, group);
            if (source?.Enable != true) return false;
            var add = Latest<StoryTimelineCharaAddMotionClipData>(source.ClipList, motion.StartFrame);
            if (motion.StartFrame == 0)
            {
                // At a block boundary JP looks for the owner in the preceding motion
                // track. An additive key in this block cannot belong to that track.
                if (add || playback == null) return false;
                foreach (var block in playback.PreviousBlocks())
                {
                    var member = block.RuntimeCharacterTracks.FirstOrDefault(t => t.GroupIndex == GroupIndex);
                    if (member?.Enable != true) continue;
                    var prior = AddTrack(member, group);
                    add = prior?.Enable == true ? Latest<StoryTimelineCharaAddMotionClipData>(prior.ClipList, float.MaxValue) : null;
                    var keys = layer == 0 ? member.StoryTimelineCharaMotionTrackData?.ClipList :
                        member.StoryTimelineCharaUpperMotionTrackData?.ClipList;
                    // The two nearest non-empty tracks must belong to the same block.
                    int checkedKeys = 0;
                    for (int i = (keys?.Count ?? 0) - 1; i >= 0 && checkedKeys < 10; i--)
                    {
                        if (keys[i] is not StoryTimelineMotionClipDataBase key || !key || !key.IsEnableClip) continue;
                        if (!add || !(HasWristIK(add) || HasAnkleIK(add))) return false;
                        if (checkedKeys++ == 0 && key.MotionName != motion.MotionName) return false;
                        if (ContainsEndpoint(key, add)) return key.MotionName == motion.MotionName;
                    }
                    if (add) return false;
                }
                return false;
            }
            if (!add || !(HasWristIK(add) || HasAnkleIK(add))) return false;
            if (ContainsEndpoint(motion, add)) return true;
            var owner = Latest<StoryTimelineMotionClipDataBase>(motionLayers[layer], add.StartFrame - 1);
            return owner && owner.MotionName == motion.MotionName && ContainsEndpoint(owner, add);

            static bool ContainsEndpoint(StoryTimelineMotionClipDataBase key, StoryTimelineCharaAddMotionClipData additive)
            {
                int end = key.StartFrame + key.ClipLength;
                int last = additive.StartFrame + additive.ClipLength - 1;
                return additive.StartFrame >= key.StartFrame && additive.StartFrame < end ||
                    last >= key.StartFrame && last < end;
            }
        }

        // EventTimelineModelController.OnUpdateIK only derives wrist weights from
        // the base or upper layer. Explicit limb keys are applied afterwards.
        private static float WristBlend(MotionInput current, MotionInput previous, float weight)
        {
            if (current.ForceIK) return 1f;
            bool priorFK = previous?.IsFK == true;
            if (current.IsFK == priorFK) return current.IsFK ? 0f : 1f;
            return current.IsFK ? 1f - weight : weight;
        }

        internal static bool HasAnkleIK(StoryTimelineMotionClipDataBase clip) => clip switch
        {
            StoryTimelineCharaLowerMotionClipData lower => lower.LeftAnkle?.IsEnable == true || lower.RightAnkle?.IsEnable == true,
            StoryTimelineCharaAddMotionClipData add => add.LeftAnkle?.IsEnable == true || add.RightAnkle?.IsEnable == true,
            _ => false
        };

        internal static bool HasWristIK(StoryTimelineMotionClipDataBase clip) => clip switch
        {
            StoryTimelineCharaUpperMotionClipData upper => upper.LeftWrist?.IsEnable == true || upper.RightWrist?.IsEnable == true,
            StoryTimelineCharaAddMotionClipData add => add.LeftWrist?.IsEnable == true || add.RightWrist?.IsEnable == true,
            _ => false
        };

        private sealed partial class ActorRig
        {
            internal Transform[] FootNodes, WristNodes;
            internal Transform IkWaist;
            internal LiveGallopTwoBoneIKRuntime LeftAnkle, RightAnkle, LeftWrist, RightWrist;
            internal LiveIKCollisionRuntime LimbCollision;

            // JP InitAnimController adds foot nodes. The merged body already has wrist nodes.
            private void InitializeLimbIK(bool ankles, bool wrists)
            {
                if (!Model.Position) return;
                var bones = CharacterRig.Index(Model.transform);
                Transform Find(string name) => bones.TryGetValue(name, out var node) ? node : null;
                IkWaist = Find("Waist");
                if (ankles && Find("Ankle_L") && Find("Ankle_R"))
                {
                    FootNodes = CharacterRig.AddFootNodes(Model.Position, bones);
                    LeftAnkle = CharacterRig.BindLeftAnkle(Find);
                    RightAnkle = CharacterRig.BindRightAnkle(Find);
                }
                if (wrists)
                {
                    WristNodes = new[] { Find("Wrist_L_Pole"), Find("Wrist_R_Pole"), Find("Wrist_L_Target"), Find("Wrist_R_Target") };
                    if (Find("Wrist_L")) LeftWrist = CharacterRig.BindLimb(Find("Wrist_L"), WristNodes[0], WristNodes[2]);
                    if (Find("Wrist_R")) RightWrist = CharacterRig.BindLimb(Find("Wrist_R"), WristNodes[1], WristNodes[3]);
                }
                LimbCollision = LiveIKCollisionRuntime.Create(CharacterRig.CollisionData(Model.Body), CharacterRig.CollisionData(Model.Head),
                    Model.LiveTotalScale, Model.BodyScale, IKCollisionData.Parameter.Scene.Event, Find);
            }
        }

        // StoryTimelineIKData.UpdateIK. Each enabled additive key overrides only its own limb.
        private void SolveLimbs(float frame, float bodyBlend, float wristBlend)
        {
            (IKKey Key, float Rate) leftHand = default, rightHand = default, leftFoot = default, rightFoot = default;
            void Read(StoryTimelineMotionClipDataBase clip, IKKey lh, IKKey rh, IKKey lf, IKKey rf)
            {
                if (lh?.IsEnable != true && rh?.IsEnable != true && lf?.IsEnable != true && rf?.IsEnable != true) return;
                float progress = Mathf.Clamp01((frame - clip.StartFrame) / Mathf.Max(1, clip.ClipLength));
                float rate = clip.Curve.Evaluate(progress);
                if (lh?.IsEnable == true) leftHand = (lh, rate);
                if (rh?.IsEnable == true) rightHand = (rh, rate);
                if (lf?.IsEnable == true) leftFoot = (lf, rate);
                if (rf?.IsEnable == true) rightFoot = (rf, rate);
            }

            if (inputs[3, 0]?.Data is StoryTimelineCharaUpperMotionClipData upper)
                Read(upper, upper.LeftWrist, upper.RightWrist, null, null);
            if (inputs[5, 0]?.Data is StoryTimelineCharaLowerMotionClipData lower)
                Read(lower, null, null, lower.LeftAnkle, lower.RightAnkle);
            for (int layer = 8; layer <= 11; layer++)
                if (inputs[layer, 0]?.Data is StoryTimelineCharaAddMotionClipData add)
                    Read(add, add.LeftWrist, add.RightWrist, add.LeftAnkle, add.RightAnkle);
            if (wristBlend <= 0f && leftHand.Key == null && rightHand.Key == null && leftFoot.Key == null && rightFoot.Key == null) return;
            rig.LimbCollision?.UpdatePosture();
            Solve(rig.LeftWrist, leftHand, true);
            Solve(rig.RightWrist, rightHand, true);
            Solve(rig.LeftAnkle, leftFoot, false);
            Solve(rig.RightAnkle, rightFoot, false);

            void Solve(LiveGallopTwoBoneIKRuntime limb, (IKKey Key, float Rate) sample, bool wrist)
            {
                var key = sample.Key;
                bool local = key?.IsLocal ?? true;
                if (key == null && (!wrist || wristBlend <= 0f)) return;
                if (limb == null || !limb.TargetTransform || (local && !rig.IkWaist) ||
                    limb.TargetTransform.localPosition == Vector3.zero) return;
                if (wrist)
                {
                    // EventTimelineModelController.SetWristRotationMode uses world rotation for pair motions.
                    bool pair = inputs[0, 0]?.Data.Category == 2;
                    bool previousPair = inputs[0, 1]?.Data.Category == 2;
                    limb.Solver.RotationType = pair || previousPair ? LiveTwoBoneIKRuntime.EffectorRotationType.World :
                        LiveTwoBoneIKRuntime.EffectorRotationType.None;
                    limb.Solver.RotationBlendValue = pair == previousPair ? 1f : pair ? bodyBlend : 1f - bodyBlend;
                }
                limb.BlendValue = key == null ? wristBlend : Mathf.Lerp(key.StartValue, key.EndValue, sample.Rate);
                limb.IsUseAnimationBlendAlpha = key?.IsUseAnimationBlendAlpha == true;
                limb.SetTargetSpace(local, rig.IkWaist);
                limb.Solve(rig.LimbCollision);
            }
        }
    }
}
