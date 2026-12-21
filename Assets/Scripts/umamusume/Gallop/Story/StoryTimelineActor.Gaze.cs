using Gallop.Live;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private StoryTimelineCharaMoveEyeClipData gaze;
        private Transform gazeObject;
        private int gazeBlockIndex;
        private bool refreshGaze;
        private Transform lastEyeTarget;

        private void ResetHeadRigsForReplay()
        {
            gaze = null;
            gazeObject = null;
            gazeBlockIndex = 0;
            lastEyeTarget = null;
            refreshGaze = false;
            if (headRigs == null) Reset(rig);
            else foreach (var head in headRigs.Values) Reset(head);

            // A later head switch must not revive a pose or gaze from the previous run.
            static void Reset(ActorRig binding)
            {
                var face = binding.Model.FaceDrivenKeyTarget;
                face.ClearAllWeights();
                binding.Model.LiveEyeBlink?.Dispose();
                binding.Model.LiveEyeBlink = null;
                if (face.LiveEyeTrace == null) return;
                face.LiveEyeTrace.ResetOffsetImmediately();
                face.LiveEyeTrace.Dispose();
                face.LiveEyeTrace = null;
            }
        }

        internal Transform Nose => rig.Nose;

        internal void PresentGaze(float frame, float deltaTime)
        {
            if (!Model.gameObject.activeSelf || !Model.HeadBone || !Model.FaceDrivenKeyTarget)
                return;
            var sequence = track?.StoryTimelineCharaMoveEyeTrackData;
            var current = sequence?.Enable == true ? Latest<StoryTimelineCharaMoveEyeClipData>(sequence.ClipList, frame) : null;
            bool changed = current && (current != gaze || gazeBlockIndex != blockIndex);
            if (changed)
            {
                gaze = current;
                gazeBlockIndex = blockIndex;
                refreshGaze = true;
            }
            if (!gaze)
                return;
            var head = Model.HeadBone.transform;
            var face = Model.FaceDrivenKeyTarget;
            if (face.LiveEyeTrace == null)
                face.LiveEyeTrace = LiveEyeTraceController.Create(Model);
            if (face.LiveEyeTrace == null)
                return;
            var eyeTarget = face.LiveEyeTrace.DefaultTargetObject.transform;
            // Reissue the key on head changes and requested offset updates.
            // Direction and follow modes also have independent late updates.
            bool issue = refreshGaze || lastEyeTarget != eyeTarget;
            var previous = eyeTarget.position;
            Vector3 position;
            bool isDefault = false;
            float vertical = 0f, horizontal = 0f;
            switch (gaze.Type)
            {
                case 0:
                    if (string.IsNullOrEmpty(gaze.Target) ||
                        int.TryParse(gaze.Target, out int id) && (id == -1 || id == CharacterId))
                        position = head.TransformPoint(LiveEyeTraceController.DefaultTargetPosition);
                    else if (!issue)
                        position = previous;
                    else
                    {
                        var target = scene.GazeTarget(gaze.Target);
                        if (!target)
                            return;
                        position = target.position + gaze.EyeTargetOffset;
                    }
                    break;
                case 1:
                    int direction = gaze.Direction;
                    Vector3 local = direction < 0 || direction > 8 ? Vector3.forward :
                        new Vector3(direction % 3 - 1, 1 - direction / 3, 1f);
                    position = head.TransformPoint((local + gaze.DirectionOffset).normalized *
                        LiveEyeTraceController.DefaultTargetPosition.magnitude);
                    break;
                case 2:
                    if (!gaze.IsLocalEyeTarget && (issue || !gazeObject))
                        gazeObject = scene.FindObjectTarget(gaze.EyeTargetName);
                    if (gaze.IsLocalEyeTarget)
                        position = Model.transform.TransformPoint(gaze.EyeTargetPosition);
                    else if (gazeObject)
                        position = gazeObject.position;
                    else
                        return;
                    break;
                case 3:
                    position = previous;
                    isDefault = true;
                    vertical = gaze.VerticalRate;
                    horizontal = gaze.HorizontalRate;
                    break;
                case 4:
                    position = issue ? gaze.TargetPosition : previous;
                    break;
                default:
                    return;
            }
            // JP EyeController.RequestBlink compares the two world targets in XZ.
            // Rate-only keys leave the target in place. Local targets are assigned
            // before the comparison, so they cannot trigger a blink.
            if (!isDefault)
            {
                if (issue && gazeBlockIndex != 0 && !(gaze.IsImmediate && gaze.IsImmediateSkipBlink) &&
                    !(gaze.Type == 2 && gaze.IsLocalEyeTarget) &&
                    (resources.Timeline.SceneType != 1 || gaze.IsUseRequestBlinkOverRidePaddock) &&
                    Vector2.Angle(new Vector2(previous.x, previous.z), new Vector2(position.x, position.z)) > 30f)
                    Model.LiveEyeBlink?.Owner.RequestBlink(false);
                eyeTarget.position = position;
            }
            lastEyeTarget = eyeTarget;
            refreshGaze = false;
            face.LiveEyeTrace.ApplyStoryTarget(position, isDefault, vertical, horizontal, deltaTime,
                issue && (gazeBlockIndex == 0 || gaze.IsImmediate));
        }
    }
}
