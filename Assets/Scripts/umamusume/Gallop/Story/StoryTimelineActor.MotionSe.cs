using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private sealed class MotionSeInput
        {
            public SoundEffectTimeline Timeline;
            public readonly Dictionary<int, float> LastTimesMs = new Dictionary<int, float>();
        }

        private readonly Dictionary<string, MotionSeInput> motionSeInputs = new Dictionary<string, MotionSeInput>();
        private float motionSeVolume = 1f;
        private Vector2 motionSeRange = new Vector2(15f, 40f);
        private string turnMotionSePath;

        internal void PresentMotionSe(StoryTimelineAudio audio, int frame, float motionOffset, bool enabled)
        {
            if (track?.Enable == true)
            {
                var volumes = track.StoryTimelineMotionSeVolumeTrackData;
                var volume = volumes?.Enable == true ? Latest<StoryTimelineMotionSeVolumeClipData>(volumes.ClipList, frame) : null;
                if (volume)
                {
                    float weight = StoryMotionSe.Interpolation(volumes.ClipList, volume, frame, out var next);
                    motionSeVolume = next ? Mathf.Lerp(volume.Volume, next.Volume, weight) : volume.Volume;
                }
                var ranges = track.StoryTimelineMotionSeCameraRangeTrackData;
                var range = ranges?.Enable == true ? Latest<StoryTimelineMotionSeCameraRangeClipData>(ranges.ClipList, frame) : null;
                if (range)
                {
                    float weight = StoryMotionSe.Interpolation(ranges.ClipList, range, frame, out var next);
                    var minimum = next ? Mathf.Lerp(range.MinEndFadeRange, next.MinEndFadeRange, weight) : range.MinEndFadeRange;
                    var maximum = next ? Mathf.Lerp(range.MaxEndFadeRange, next.MaxEndFadeRange, weight) : range.MaxEndFadeRange;
                    motionSeRange = new Vector2(minimum, maximum);
                }
            }
            if (!Model.gameObject.activeSelf || !scene.Camera)
            {
                audio.UpdateMotionSounds(GroupIndex, null, 0f, 0f);
                return;
            }

            float angle = StoryMotionSe.PanAngle(scene.Camera, Model.transform.position);
            float gain = motionSeVolume * StoryMotionSe.CameraGain(angle, scene.Camera.fieldOfView, motionSeRange);
            for (int layer = 0; layer < mixers.Length; layer++)
            {
                if (layer == 4 || layer == 6 || layer == TurnLayer)
                    continue;
                for (int port = 0; port < 6; port++)
                {
                    var input = inputs[layer, port];
                    if (input?.MotionSePath == null)
                        continue;
                    double time = PresentationTime(port < 2 ? input : inputs[layer, port % 2], motionOffset);
                    SampleMotionSe(audio, input.MotionSePath, layer, time, input.Clip.length,
                        input.StateType == 1, gain * mixers[layer].GetInputWeight(port), angle, enabled);
                }
            }
            if (turnMotion.IsValid() && turnMotionSePath != null && layers.GetInputWeight(TurnLayer) > 0f)
                SampleMotionSe(audio, turnMotionSePath, TurnLayer, turnMotion.GetTime(), turnMotion.GetAnimationClip().length,
                    false, gain * layers.GetInputWeight(TurnLayer), angle, enabled);
        }

        private void SampleMotionSe(StoryTimelineAudio audio, string path, int layer, double time, float length,
            bool loop, float gain, float angle, bool enabled)
        {
            if (!motionSeInputs.TryGetValue(path, out var input))
            {
                input = new MotionSeInput { Timeline = resources.Load<SoundEffectTimeline>(path) };
                motionSeInputs.Add(path, input);
            }
            audio.UpdateMotionSounds(GroupIndex, path, gain, angle);
            var keys = input.Timeline.KeyframeArray;
            if (gain < 0.000001f || keys == null || keys.Length == 0)
                return;
            if (!input.LastTimesMs.TryGetValue(layer, out float previous))
                previous = -1f;
            int index = StoryMotionSe.CheckKeyframe(keys, (float)time * 1000f, length * 1000f, loop, ref previous);
            input.LastTimesMs[layer] = previous;
            // Consume muted keys so they cannot fire late when the screen clears.
            if (enabled && index >= 0)
                audio.PlayMotionSound(GroupIndex, path, CharacterId, motionDressId,
                    scene.MotionSeFloorMaterial, keys[index], gain, angle);
        }
    }
}
