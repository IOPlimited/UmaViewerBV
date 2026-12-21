using System;
using System.Collections.Generic;
using UnityEngine;
using NodeKey = Gallop.StoryRaceTypes.CourseCharacterNodeParam;
using NamedNode = Gallop.StoryRaceTypes.NameNodeParam;

namespace Gallop
{
    internal sealed class StoryRaceNodeController
    {
        private static readonly string[] FixedNames = { "Head", "Neck", "Chest", "Spine", "Waist" };
        private readonly StoryRaceTrack<NodeKey> track;
        private readonly Transform[] fixedNodes = new Transform[FixedNames.Length];
        private readonly Dictionary<string, Transform> namedNodes = new(StringComparer.Ordinal);
        private readonly Dictionary<Transform, (Vector3 position, Quaternion rotation, Vector3 scale)> initial = new();
        private readonly Dictionary<Transform, (Vector3 position, Quaternion rotation, Vector3 scale)> animated = new();
        private readonly Live.LiveModelScaleSink scaleSink;
        private readonly Renderer[] renderers;
        private readonly MaterialPropertyBlock block;
        private readonly Transform hip;
        private readonly float hipOffsetY;
        private Transform positionNode;
        private Quaternion positionRotation;
        private bool zeroPosition;

        internal void SetPositionNode(Transform node, Quaternion rotation, bool zero)
        {
            positionNode = node;
            positionRotation = rotation;
            zeroPosition = zero;
        }

        internal StoryRaceNodeController(NodeKey[] keys, UmaContainerCharacter model, Renderer[] renderers)
        {
            track = new StoryRaceTrack<NodeKey>(keys, key => key._startDistance);
            var holder = model.Body ? model.Body.GetComponent<AssetHolder>() : null;
            if (CharacterRig.TryGetLoadedHipOffsetY(holder, out hipOffsetY) && model.Position)
                hip = model.Position.Find("Hip");
            if (track.Count == 0) return;
            foreach (var key in keys)
                foreach (var node in key.NameNodeParamArray ?? Array.Empty<NamedNode>())
                    if (!string.IsNullOrEmpty(node?.Name)) namedNodes[node.Name] = null;

            foreach (var bone in model.GetComponentsInChildren<Transform>(true))
            {
                string name = bone.name;
                int index = Array.IndexOf(FixedNames, name);
                if (index >= 0 && !fixedNodes[index]) fixedNodes[index] = bone;
                if (!namedNodes.TryGetValue(name, out var bound) || bound) continue;
                namedNodes[name] = bone;
                initial[bone] = model.InitBoneTransform != null && model.InitBoneTransform.TryGetValue(bone, out var pose)
                    ? pose : (bone.localPosition, bone.localRotation, bone.localScale);
            }
            if (namedNodes.TryGetValue("Position", out var position) && position && position == model.Position)
            {
                scaleSink = new Live.LiveModelScaleSink(model);
                this.renderers = renderers;
                block = new MaterialPropertyBlock();
            }
        }

        private void Save(Transform bone)
        {
            if (!animated.ContainsKey(bone))
                animated.Add(bone, (bone.localPosition, bone.localRotation, bone.localScale));
        }

        // Clear only the previous node overlay before Animator evaluation.
        // Some clips leave bones untouched, including on held frames.
        internal void Restore()
        {
            foreach (var pair in animated)
            {
                if (!pair.Key) continue;
                var pose = pair.Value;
                pair.Key.SetLocalPositionAndRotation(pose.position, pose.rotation);
                pair.Key.localScale = pose.scale;
            }
            animated.Clear();
        }

        internal void Apply(float frame)
        {
            Restore();
            // UpdateNodeFromStoryRace (0x3B33D80) runs after animation, before
            // the fixed and named node tracks. Restore also undoes this write.
            if (positionNode)
            {
                Save(positionNode);
                if (zeroPosition) positionNode.localPosition = Vector3.zero;
                positionNode.localRotation = positionRotation;
            }
            int index = track.LastIndex(frame);
            var key = track.At(index);
            var next = track.At(index + 1);
            float factor = 1f;
            if (key != null)
            {
                if (next?.InterpolationType <= 0) next = null;
                float t = next == null ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                    next._startDistance, next.InterpolationType, next.InterpolationCurve);
                for (int i = 0; i < fixedNodes.Length; ++i)
                {
                    var bone = fixedNodes[i];
                    if (!bone || !Enabled(key, i)) continue;
                    Save(bone);
                    var rotation = key.addLocalRotation[i];
                    if (Enabled(next, i)) rotation = Quaternion.Lerp(rotation, next.addLocalRotation[i], t);
                    bone.localRotation = rotation * bone.localRotation;
                }
                foreach (var node in key.NameNodeParamArray ?? Array.Empty<NamedNode>())
                {
                    if (string.IsNullOrEmpty(node?.Name) || !namedNodes.TryGetValue(node.Name, out var bone) || !bone) continue;
                    Save(bone);
                    var pose = initial[bone];
                    var position = node.Position;
                    var rotation = node.Rotation;
                    var scale = node.Scale;
                    if (next?.NameNodeParamArray != null)
                        foreach (var to in next.NameNodeParamArray)
                        {
                            if (to?.NameHash != node.NameHash) continue;
                            position = Vector3.Lerp(position, to.Position, t);
                            rotation = Quaternion.Lerp(rotation, to.Rotation, t);
                            scale = Vector3.Lerp(scale, to.Scale, t);
                            break;
                        }
                    // JP selects the current or initial basis per channel.
                    bone.localPosition = (node.AddTransformPosition ? bone.localPosition : pose.position) + position;
                    bone.localRotation = rotation * (node.AddTransformRotation ? bone.localRotation : pose.rotation);
                    if (scaleSink != null && bone == scaleSink.Owner.Position)
                        factor = scale.x;
                    else
                        bone.localScale = Vector3.Scale(scale, node.AddTransformScale ? bone.localScale : pose.scale);
                }
            }
            // JP HipTransformOffset.PreLateUpdate (58956D0) adds the body
            // asset's local offset. Restore the sampled pose before the next evaluation.
            if (hip)
            {
                Save(hip);
                hip.localPosition += Vector3.up * hipOffsetY;
            }
            if (scaleSink == null) return;
            if (!Mathf.Approximately(scaleSink.Factor, factor))
            {
                scaleSink.Apply(factor);
                foreach (var renderer in renderers)
                {
                    if (!renderer) continue;
                    renderer.GetPropertyBlock(block);
                    block.SetFloat("_NormalizeNormal", 1f);
                    renderer.SetPropertyBlock(block);
                }
            }
            else if (factor != 1f) scaleSink.Owner.Position.localScale = Vector3.one * scaleSink.TotalScale;
        }

        private static bool Enabled(NodeKey key, int index) =>
            key != null && (key.addLocalRotationFlag & (1 << index)) != 0 && index < (key.addLocalRotation?.Length ?? 0);
    }
}
