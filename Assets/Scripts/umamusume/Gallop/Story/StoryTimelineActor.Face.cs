using System;
using System.Collections.Generic;
using System.Linq;
using Gallop.Live;
using Gallop.Live.Cutt;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private sealed class FaceState
        {
            public StoryTimelineClipData Clip;
            public float Age;
            public bool Immediate;
            public StoryTimelineCharaFaceEyeClipData NextEye;
            public float[] Start;
            public float[] Target;
        }

        private readonly Dictionary<int, FaceState> faceStates = new Dictionary<int, FaceState>();
        private LiveEarAnimationPlayer earPlayer;
        private GameObject earLocator;
        private StoryTimelineCharaFaceEarClipData previousEar;
        private StoryTimelineCharaFaceEyeClipData previousEye;
        private bool usePartsScale = true;

        private LiveSystemTextDrivenKeyPlayer storyFacePlayer;
        private StoryTimelineCharaFaceMotionClipData activeFaceMotion;
        private StoryTimelineCharaFaceEyeClipData heldEye;
        private StoryTimelineCharaFaceEyebrowClipData heldBrow;

        private (FacialMorph Morph, float Weight)[] drivenStart;
        private FacialAdditiveMotionPlayer additiveFace;
        private StoryTimelineCharaFaceAddMotionClipData previousAddMotion;
        private float additiveOffset, additiveElapsed, drivenOffset, drivenElapsed;
        private int activeMotionBlock, activeAddBlock;
        private StoryTimelineCharaFaceMouthClipData heldMouth;

        private void ClearFaceAnimation()
        {
            additiveFace?.Restore();
            additiveFace?.Dispose();
            additiveFace = null;
            previousAddMotion = null;
            storyFacePlayer?.Dispose();
            storyFacePlayer = null;
            activeFaceMotion = null;
            drivenStart = null;
            faceStates.Clear();
            heldBrow = null;
            heldEye = previousEye = null;
            heldMouth = lipMouth = null;
            previousEar = null;
            usePartsScale = true;
        }

        private void ResetFaceForReplay()
        {
            ResetHeadRigsForReplay();
            lipOwner = null;
            lipPlayer = null;
            lipFile = null;
            lipText = null;
            lipShape = null;
            lipOverride = false;
            earPlayer?.Dispose();
            earPlayer = null;
            if (earLocator) UnityEngine.Object.Destroy(earLocator);
            earLocator = null;
            randomEarEnabled = true;
            randomEarIndex = -1;
            randomEarType = 0;
        }

        private bool ContinuesFace(StoryTimelineClipData previous, int previousBlock, StoryTimelineClipData next)
        {
            if (!previous) return false;
            int end = previous.StartFrame + previous.ClipLength;
            return previousBlock == blockIndex ? next.StartFrame <= end + 1 :
                next.StartFrame == 0 && end >= resources.Timeline.BlockList.First(block => block.BlockIndex == previousBlock).BlockLength - 1;
        }

        private void SampleAdditiveFace(float frame, float presentationFrame, float waitingFrames)
        {
            var layer = track?.StoryTimelineCharaFaceAddMotionTrackData;
            var key = track?.Enable == true && layer?.Enable == true ? Latest<StoryTimelineCharaFaceAddMotionClipData>(layer.ClipList, frame) : null;
            if (!key || frame >= key.StartFrame + key.ClipLength)
            {
                if (previousAddMotion) additiveFace?.Sample(null, 0f);
                previousAddMotion = null;
                return;
            }
            var asset = key._facialAdditiveMotionAsset;
            if (!asset || !asset.AnimationClip)
                throw new InvalidOperationException("Missing Story additive face animation: " + blockIndex + ":" + key.StartFrame);
            if (key != previousAddMotion)
            {
                additiveOffset = previousAddMotion && asset.AnimationClip.isLooping && previousAddMotion._facialAdditiveMotionAsset.AnimationClip == asset.AnimationClip &&
                    ContinuesFace(previousAddMotion, activeAddBlock, key) ? additiveElapsed : 0f;
                previousAddMotion = key;
                activeAddBlock = blockIndex;
            }
            float endFrames = key._endBlendTime * StoryTimelinePlayback.FramesPerSecond;
            float remaining = key.StartFrame + key.ClipLength - frame;
            float clock = presentationFrame + (remaining <= endFrames ? 0f : waitingFrames);
            additiveElapsed = additiveOffset + Mathf.Max(0f, clock - key.StartFrame) / StoryTimelinePlayback.FramesPerSecond;
            if (additiveFace == null)
                additiveFace = new FacialAdditiveMotionPlayer(Model.HeadBone.transform, TimelineParent);
            additiveFace.Sample(asset, additiveElapsed * key._motionSpeed, endFrames > 0f ? Mathf.Clamp01(remaining / endFrames) : 1f);
        }

        private void SampleFace(float frame, float presentationFrame, float deltaTime, float modelDelta, float randomDelta, bool waitingForInput)
        {
            var target = Model.FaceDrivenKeyTarget;
            if (!target)
                return;
            var motionTrack = track.StoryTimelineCharaFaceMotionTrackData;
            var motion = motionTrack?.Enable == true ? Latest<StoryTimelineCharaFaceMotionClipData>(motionTrack.ClipList, frame) : null;
            if (motion && frame >= motion.StartFrame + motion.ClipLength)
                motion = null;
            var brow = Latest<StoryTimelineCharaFaceEyebrowClipData>(track.StoryTimelineCharaFaceEyebrowTrackData?.ClipList, frame);
            var eye = Latest<StoryTimelineCharaFaceEyeClipData>(track.StoryTimelineCharaFaceEyeTrackData?.ClipList, frame);
            var mouth = Latest<StoryTimelineCharaFaceMouthClipData>(track.StoryTimelineCharaFaceMouthTrackData?.ClipList, frame);
            bool restoring = false;
            if (activeFaceMotion && !motion)
            {
                storyFacePlayer?.Stop();
                bool restore = activeMotionBlock == blockIndex && activeFaceMotion._endClipAction == 0;
                heldMouth = restore || activeMotionBlock != blockIndex || mouth && mouth.StartFrame >= activeFaceMotion.StartFrame + activeFaceMotion.ClipLength ? null : mouth;
                heldEye = restore || activeMotionBlock != blockIndex || eye && eye.StartFrame >= activeFaceMotion.StartFrame + activeFaceMotion.ClipLength ? null : eye;
                heldBrow = restore || activeMotionBlock != blockIndex || brow && brow.StartFrame >= activeFaceMotion.StartFrame + activeFaceMotion.ClipLength ? null : brow;
                if (restore)
                {
                    restoring = true;
                    faceStates.Clear();
                    lipMouth = null;
                }
            }
            if (motion && (!motion._drivenKeyAnimation || !motion._drivenKeyAnimation.clip))
                throw new InvalidOperationException("Missing Story driven face animation: " + blockIndex + ":" + motion.StartFrame);
            if (motion && motion != activeFaceMotion)
            {
                if (storyFacePlayer == null)
                    storyFacePlayer = new LiveSystemTextDrivenKeyPlayer(UnityEngine.Object.Instantiate(
                        resources.Load<GameObject>("3d/animator/drivenkeylocator"), Model.transform));
                drivenOffset = activeFaceMotion && activeFaceMotion._drivenKeyAnimation.clip == motion._drivenKeyAnimation.clip &&
                    motion._drivenKeyAnimation.clip.isLooping && ContinuesFace(activeFaceMotion, activeMotionBlock, motion) ? drivenElapsed : 0f;
                drivenStart = target.EyeMorphs.Concat(target.EyeBrowMorphs).Concat(target.MouthMorphs).Select(morph => (morph, morph.weight)).ToArray();
                activeMotionBlock = blockIndex;
                storyFacePlayer.Play(motion._drivenKeyAnimation);
                heldMouth = null;
                heldEye = null;
                heldBrow = null;
            }
            activeFaceMotion = motion;
            if (brow) usePartsScale = brow.UsePartsScale;
            if (brow && !motion && brow != heldBrow)
            {
                ApplyFaceGroup(4, brow, target.EyeBrowMorphs, true, brow.FaceInfoList1, brow.IsImmediate && !restoring, modelDelta);
                ApplyFaceGroup(5, brow, target.EyeBrowMorphs, false, brow.FaceInfoList2, brow.IsImmediate && !restoring, modelDelta);
            }
            if (eye)
                previousEye = eye;
            if (Model.LiveEyeBlink == null)
                Model.LiveEyeBlink = LiveEyeBlinkController.Create(Model);
            var blink = Model.LiveEyeBlink;
            if (blink != null)
            {
                // A disabled eye key also blocks gaze-triggered requests while waiting.
                blink.Owner.Enabled = previousEye?.IsEyeBlinkEnabled != false;
                if (!blink.Owner.Enabled && blink.IsBlinking) blink.Owner.Clear();
            }
            if (motion)
            {
                drivenElapsed = drivenOffset + Mathf.Max(0f, presentationFrame - motion.StartFrame) / StoryTimelinePlayback.FramesPerSecond;
                storyFacePlayer.Sample(drivenElapsed * motion._speed, target);
                if (drivenStart != null)
                {
                    float weight = Mathf.Clamp01((drivenElapsed - drivenOffset) / .2f);
                    foreach (var (morph, initial) in drivenStart) morph.weight = Mathf.Lerp(initial, morph.weight, weight);
                    if (weight >= 1f) drivenStart = null;
                }
            }
            if (eye && (!motion || eye.IsOverrideFromDrivenKey) && eye != heldEye && Model.LiveEyeBlink?.IsBlinking != true)
            {
                ApplyFaceGroup(2, eye, target.EyeMorphs, true, eye.FaceInfoList1, eye.IsImmediate && !restoring, modelDelta, frame);
                ApplyFaceGroup(3, eye, target.EyeMorphs, false, eye.FaceInfoList2, eye.IsImmediate && !restoring, modelDelta, frame);
            }
            if (mouth && !motion && mouth != heldMouth)
                SetStoryMouth(mouth, restoring);
            var ear = Latest<StoryTimelineCharaFaceEarClipData>(track.StoryTimelineCharaFaceEarTrackData?.ClipList, frame);
            PresentEars(ear, modelDelta, randomDelta);
            target.ChangeMorph();
            if (blink != null)
            {
                blink.Owner.Clock.AutoBlink = previousEye?.UseTransitionCurve != true && (!motion || motion._isEyeBlinkEnabled) && previousEye?.KeepBlinkDisabled != true &&
                    (waitingForInput || previousEye?.AutoBlink == true);
                if (!blink.IsBlinking)
                {
                    blink.Owner.StoredLeft = EyeParts(true);
                    blink.Owner.StoredRight = EyeParts(false);
                }
                target.AdvanceStoryBlink(modelDelta);
            }
            // The eyebrow key controls the eyelid folds and eye sockets after the driven pose.
            var scale = Model.LiveFacePartsScale ??= LiveFacePartsScaleController.Create(Model);
            if (scale != null)
            {
                scale.Enabled = usePartsScale;
                scale.IsPlayingFaceAnimation = motion;
                scale.AfterApplyDrivenKey(BaseEye(previousEye?.FaceInfoList1), BaseEye(previousEye?.FaceInfoList2));
            }
            SampleLipSync(frame, deltaTime, motion || heldMouth);
            target.ChangeMorphEar(target.LiveEarState.Weights);

            // JP IsBaseEye checks the submitted IDs even when their weights are zero.
            static bool BaseEye(List<StoryTimelineTypes.FaceInfo> parts) =>
                parts == null || parts.TrueForAll(part => part.Name == "Base");

            FaceParts[] EyeParts(bool left) => target.EyeMorphs.Where(morph => morph.direction == left && morph.weight > 0f)
                .Select(morph => new FaceParts { _faceParts = morph.index, _weight = morph.weight }).ToArray();
        }

        private void ApplyFaceGroup(int group, StoryTimelineClipData clip, List<FacialMorph> morphs, bool? side,
            List<StoryTimelineTypes.FaceInfo> values, bool immediate, float deltaTime, float frame = 0f)
        {
            if (values == null || values.Count == 0)
                return;
            var selected = morphs.Where(morph => side == null || morph.direction == side).ToArray();
            if (!faceStates.TryGetValue(group, out var state) || state.Clip != clip)
            {
                state = new FaceState { Clip = clip, Immediate = immediate, Start = selected.Select(morph => morph.weight).ToArray(), Target = new float[selected.Length] };
                if (clip is StoryTimelineCharaFaceEyeClipData eye && eye.UseTransitionCurve)
                {
                    state.NextEye = track.StoryTimelineCharaFaceEyeTrackData.ClipList
                        .OfType<StoryTimelineCharaFaceEyeClipData>()
                        .Where(key => key && key.IsEnableClip && key.StartFrame > eye.StartFrame)
                        .OrderBy(key => key.StartFrame).FirstOrDefault();
                    state.Immediate = true;
                }
                ReadWeights(values, state.Target);
                if (state.NextEye)
                {
                    // JP UpdateClipDataWithAnimationCurve blends authored poses, independent of prior samples.
                    state.Start = state.Target;
                    state.Target = new float[selected.Length];
                    ReadWeights(side == true ? state.NextEye.FaceInfoList1 : state.NextEye.FaceInfoList2, state.Target);
                    for (int i = 0; i < selected.Length; i++)
                        if (state.Start[i] != 0f && state.Target[i] != 0f) state.Target[i] = state.Start[i];
                }
                faceStates[group] = state;
            }
            state.Age += deltaTime;
            float blend = state.Immediate ? 1f : Mathf.Clamp01(state.Age / 0.2f);
            if (state.NextEye)
            {
                float progress = (frame - clip.StartFrame) / (state.NextEye.StartFrame - clip.StartFrame);
                blend = Mathf.Abs(((StoryTimelineCharaFaceEyeClipData)clip).Curve.Evaluate(progress));
            }
            for (int index = 0; index < selected.Length; index++)
                selected[index].weight = Mathf.Lerp(state.Start[index], state.Target[index], blend);

            void ReadWeights(List<StoryTimelineTypes.FaceInfo> parts, float[] weights)
            {
                if (parts == null) return;
                foreach (var value in parts)
                {
                    if (value.Name == "Base")
                        continue;
                    int index = Array.FindIndex(selected, morph => morph.tag == value.Name);
                    if (index < 0)
                        throw new InvalidOperationException("Story facial part is not mapped: " + group + "/" + value.Name);
                    weights[index] += value.Weight;
                }
            }
        }
    }
}
