using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        // JP EventTimelineModelController pairs the upper and lower layers (3, 5)
        // with their own hip mixers (4, 6). Keep both copies of each mask private.
        private sealed class BodyMasks
        {
            private readonly AvatarMask body, hip;
            private readonly int hipIndex = -1, controlIndex = -1;
            private readonly int layer;
            private bool? split;

            public BodyMasks(StoryTimelineActor actor, int layer, string path)
            {
                this.layer = layer;
                var source = actor.resources.Load<AvatarMask>(path);
                body = Object.Instantiate(source);
                actor.masks.Add(body);
                if (layer == 5)
                    actor.layers.SetLayerMaskFromAvatarMask(TurnLayer, source);
                var targets = layer == 5 ? actor.rig.FootNodes : actor.rig.WristNodes;
                if (targets != null)
                {
                    // Both copies need the animated poles and targets, relative to the Animator.
                    foreach (var node in targets)
                    {
                        if (!node) continue;
                        int index = body.transformCount;
                        body.transformCount = index + 1;
                        body.SetTransformPath(index, "Position/" + node.name);
                        body.SetTransformActive(index, true);
                    }
                }
                hip = Object.Instantiate(body);
                actor.masks.Add(hip);
                for (int i = 0; i < body.transformCount; i++)
                {
                    string bone = body.GetTransformPath(i);
                    if (bone == "Position/Hip") hipIndex = i;
                    if (bone == "Position/Hip/UpBody_Ctrl") controlIndex = i;
                }
            }

            public void SetSplit(AnimationLayerMixerPlayable layers, bool enabled)
            {
                if (split == enabled) return;
                split = enabled;
                // SetHipMask routes UpBody_Ctrl differently for upper and lower.
                if (hipIndex >= 0)
                {
                    body.SetTransformActive(hipIndex, !enabled);
                    hip.SetTransformActive(hipIndex, enabled);
                }
                if (controlIndex >= 0)
                {
                    body.SetTransformActive(controlIndex, !enabled && layer == 5);
                    hip.SetTransformActive(controlIndex, enabled && layer == 3);
                }
                layers.SetLayerMaskFromAvatarMask((uint)layer, body);
                layers.SetLayerMaskFromAvatarMask((uint)(layer + 1), hip);
            }
        }

        private readonly BodyMasks upperMasks, lowerMasks;

        private static float HipRate(StoryTimelineMotionClipDataBase clip) => clip switch
        {
            StoryTimelineCharaUpperMotionClipData upper when upper.HipBlend => upper.HipBlendRate,
            StoryTimelineCharaLowerMotionClipData lower when lower.HipBlend => lower.HipBlendRate,
            _ => 0f
        };

        private float SetBodyWeights(int layer, bool split, float start, float end, float seconds, float weight)
        {
            var current = inputs[layer, 0].Data;
            (layer == 3 ? upperMasks : lowerMasks).SetSplit(layers, split);
            float rate = 0f;
            if (split)
            {
                // Both mixers use the same clips, clocks and crossfade. The hip
                // layer weight follows the two hip rates independently of the body fade.
                rate = Mathf.LerpUnclamped(HipRate(inputs[layer, 1]?.Data), HipRate(current), weight);
                for (int port = 0; port < 6; port++)
                {
                    var input = inputs[layer, port];
                    if (input == null) continue;
                    if (!input.HipPlayable.IsValid())
                    {
                        input.HipPlayable = CreateClip(input.Clip);
                        graph.Connect(input.HipPlayable, 0, mixers[layer + 1], port);
                    }
                    mixers[layer + 1].SetInputWeight(port, mixers[layer].GetInputWeight(port));
                }
            }
            layers.SetInputWeight(layer + 1, rate);
            float remaining = current.ClipLength / (float)StoryTimelinePlayback.FramesPerSecond - seconds;
            if (start > 0f && seconds < start) return Mathf.Clamp01(seconds / start);
            return end > 0f && remaining < end ? Mathf.Clamp01(remaining / end) : 1f;
        }
    }
}
