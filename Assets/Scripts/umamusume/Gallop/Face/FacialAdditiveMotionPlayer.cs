using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Experimental.Animations;
using UnityEngine.Playables;

namespace Gallop
{
    internal sealed class FacialAdditiveMotionPlayer : IDisposable
    {
        private readonly Transform head, parent;
        public FacialAdditiveMotionPlayer(Transform head, Transform parent)
        {
            this.head = head;
            this.parent = parent;
        }
        private PlayableGraph additiveFaceGraph;
        private AnimationLayerMixerPlayable additiveFaceMixer;
        private GameObject additiveFaceRoot;
        private (Transform Model, Transform Sample)[] additiveFaceBones;
        private readonly List<(Transform Bone, FacePose Base, FacePose Applied)> additiveFaceWrites =
            new List<(Transform, FacePose, FacePose)>();
        private NativeArray<FacePoseBinding> additiveFacePose;
        private AnimationClipPlayable additiveFacePlayable;
        private AnimationClip additiveFaceClip;

        public void Sample(FacialAdditiveMotionAsset asset, float elapsed, float weight = 1f)
        {
            var clip = asset != null ? asset.AnimationClip : null;
            if (!clip)
            {
                if (additiveFaceGraph.IsValid())
                    additiveFaceGraph.Stop();
                return;
            }
            if (!additiveFaceGraph.IsValid())
                CreateAdditiveFaceGraph();
            if (clip != additiveFaceClip)
            {
                if (additiveFacePlayable.IsValid())
                {
                    additiveFaceMixer.DisconnectInput(1);
                    additiveFaceGraph.DestroyPlayable(additiveFacePlayable);
                }
                additiveFacePlayable = AnimationClipPlayable.Create(additiveFaceGraph, clip);
                additiveFacePlayable.SetApplyFootIK(false);
                additiveFacePlayable.SetSpeed(0d);
                additiveFaceMixer.ConnectInput(1, additiveFacePlayable, 0, 1f);
                additiveFaceClip = clip;
            }
            if (!additiveFaceGraph.IsPlaying())
                additiveFaceGraph.Play();
            additiveFacePlayable.SetTime(clip.isLooping && clip.length > 0f
                ? Mathf.Repeat(elapsed, clip.length) : Mathf.Clamp(elapsed, 0f, clip.length));
            additiveFaceMixer.SetInputWeight(1, weight);
            additiveFaceGraph.Evaluate(0f);
            foreach (var (model, sample) in additiveFaceBones)
            {
                var basePose = new FacePose(model);
                var result = new FacePose(sample);
                if (!result.Position.Equals(basePose.Position) || !result.Rotation.Equals(basePose.Rotation))
                    model.SetLocalPositionAndRotation(result.Position, result.Rotation);
                if (!result.Scale.Equals(basePose.Scale))
                    model.localScale = result.Scale;
                var applied = new FacePose(model);
                if (!applied.Position.Equals(basePose.Position) || !applied.Rotation.Equals(basePose.Rotation) ||
                    !applied.Scale.Equals(basePose.Scale))
                    additiveFaceWrites.Add((model, basePose, applied));
            }
        }

        public void Restore()
        {
            foreach (var (bone, basePose, applied) in additiveFaceWrites)
            {
                var position = bone.localPosition;
                var rotation = bone.localRotation;
                if (!basePose.Position.Equals(applied.Position) && position.Equals(applied.Position))
                    bone.localPosition = basePose.Position;
                if (!basePose.Rotation.Equals(applied.Rotation) && rotation.Equals(applied.Rotation))
                    bone.localRotation = basePose.Rotation;
                if (!basePose.Scale.Equals(applied.Scale) && bone.localScale.Equals(applied.Scale))
                    bone.localScale = basePose.Scale;
            }
            additiveFaceWrites.Clear();
        }

        private readonly struct FacePose
        {
            public readonly Vector3 Position;
            public readonly Quaternion Rotation;
            public readonly Vector3 Scale;

            public FacePose(Transform bone)
            {
                Position = bone.localPosition;
                Rotation = bone.localRotation;
                Scale = bone.localScale;
            }
        }

        private void CreateAdditiveFaceGraph()
        {
            additiveFaceRoot = new GameObject("Facial sample rig");
            additiveFaceRoot.transform.SetParent(parent, false);
            var bones = new List<(Transform Model, Transform Sample)>();
            CopyFaceChildren(head, additiveFaceRoot.transform, bones);
            additiveFaceBones = bones.ToArray();
            var animator = additiveFaceRoot.AddComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            additiveFaceGraph = PlayableGraph.Create("Facial additive");
            additiveFaceGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            additiveFacePose = new NativeArray<FacePoseBinding>(additiveFaceBones.Length, Allocator.Persistent);
            for (int index = 0; index < additiveFaceBones.Length; index++)
            {
                var (model, sample) = additiveFaceBones[index];
                additiveFacePose[index] = new FacePoseBinding
                {
                    Scene = animator.BindSceneTransform(model),
                    Stream = animator.BindStreamTransform(sample)
                };
            }
            var basePose = AnimationScriptPlayable.Create(additiveFaceGraph,
                new ReadFacePose { Bindings = additiveFacePose });
            additiveFaceMixer = AnimationLayerMixerPlayable.Create(additiveFaceGraph, 2);
            additiveFaceMixer.ConnectInput(0, basePose, 0, 1f);
            additiveFaceMixer.SetLayerAdditive(1, true);
            var output = AnimationPlayableOutput.Create(additiveFaceGraph, "Face", animator);
            output.SetSourcePlayable(additiveFaceMixer);
        }

        private static void CopyFaceChildren(Transform model, Transform sample, List<(Transform, Transform)> bones)
        {
            foreach (Transform child in model)
            {
                var copy = new GameObject(child.name).transform;
                copy.SetParent(sample, false);
                copy.SetLocalPositionAndRotation(child.localPosition, child.localRotation);
                copy.localScale = child.localScale;
                bones.Add((child, copy));
                CopyFaceChildren(child, copy, bones);
            }
        }

        public void Dispose()
        {
            if (additiveFaceGraph.IsValid())
                additiveFaceGraph.Destroy();
            if (additiveFacePose.IsCreated)
                additiveFacePose.Dispose();
            if (additiveFaceRoot)
                UnityEngine.Object.Destroy(additiveFaceRoot);
        }

        private struct FacePoseBinding
        {
            public TransformSceneHandle Scene;
            public TransformStreamHandle Stream;
        }

        private struct ReadFacePose : IAnimationJob
        {
            [ReadOnly] public NativeArray<FacePoseBinding> Bindings;

            public void ProcessAnimation(AnimationStream stream)
            {
                foreach (var binding in Bindings)
                {
                    var scene = binding.Scene;
                    var target = binding.Stream;
                    if (!scene.IsValid(stream) || !target.IsValid(stream))
                        continue;
                    scene.GetLocalTRS(stream, out var position, out var rotation, out var scale);
                    target.SetLocalTRS(stream, position, rotation, scale, false);
                }
            }

            public void ProcessRootMotion(AnimationStream stream) { }
        }
    }
}
