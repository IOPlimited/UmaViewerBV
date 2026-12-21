using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineAudio
    {
        private sealed class LoopLayer
        {
            internal StoryEnvironmentCue.LoopGainCurve Curve;
            internal float Scale;
            internal AudioClip Clip, Intro;
            internal float Gain(float control) => Curve == null || Scale <= 0 ? 1f : Curve.At(control) / Scale;
        }

        private float loopControl;
        private readonly Dictionary<(string, string), List<LoopLayer>> loopCues = new Dictionary<(string, string), List<LoopLayer>>();
        private readonly Dictionary<string, List<LoopLayer>> activeLoopLayers = new Dictionary<string, List<LoopLayer>>();

        private void SampleLoopAisac(float frame)
        {
            var track = soundBlock.LoopSeAisacTrack;
            if (track?.Enable != true) return;
            var key = StoryTimelineActor.Latest<StoryTimelineLoopSeAisacClipData>(track.ClipList, frame);
            if (!key) return;
            float value = key.AisacControlValue;
            if (key.Lerp == 1)
            {
                var next = track.ClipList.OfType<StoryTimelineLoopSeAisacClipData>()
                    .Where(clip => clip && clip.IsEnableClip && clip.StartFrame > key.StartFrame).OrderBy(clip => clip.StartFrame).FirstOrDefault();
                if (next) value = Mathf.Lerp(value, next.AisacControlValue, Mathf.InverseLerp(key.StartFrame, next.StartFrame, frame));
            }
            if (value == loopControl) return;
            loopControl = value;
            foreach (var group in activeLoopLayers)
                for (int index = 0; index < group.Value.Count; index++)
                    sounds[LoopPart(group.Key, index)].DuckVolume = group.Value[index].Gain(value);
        }

        private static string LoopPart(string key, int index) => index == 0 ? key : key + "/" + index;

        private IEnumerable<string> LoopKeys(string key)
        {
            int count = activeLoopLayers.TryGetValue(key, out var active) ? active.Count : 1;
            for (int index = 0; index < count; index++) yield return LoopPart(key, index);
        }

        private List<LoopLayer> ResolveLoopLayers(StoryTimelineLoopSeClipData clip)
        {
            string sheet = string.IsNullOrEmpty(clip.SheetName) ? clip.CueName : clip.SheetName;
            var identity = (sheet, clip.CueName);
            if (!loopCues.TryGetValue(identity, out var layers))
            {
                layers = new List<LoopLayer>();
                try
                {
                    var resolved = StoryEnvironmentCue.Resolve(sheet, clip.CueName, controlId: 7);
                    if (resolved.Any(layer => layer.ControlGain != null))
                        foreach (var layer in resolved) layers.Add(DecodeLoopLayer(layer, clip.CueName, layers.Count));
                }
                catch (NotSupportedException error)
                {
                    Debug.LogWarning("Story loop cue " + clip.CueName + ": " + error.Message);
                    layers.Clear();
                }
                loopCues.Add(identity, layers);
            }
            return layers;
        }

        private void PlayLoop(string key, StoryTimelineLoopSeClipData clip, float volume)
        {
            var layers = ResolveLoopLayers(clip);
            var pitch = new SePitch(clip.IsEditPitchDetail, clip.Pitch, clip.TimeStretch, clip.PitchShift);
            if (activeLoopLayers.ContainsKey(key))
            {
                foreach (string part in LoopKeys(key)) StopSound(part, 0f);
                activeLoopLayers.Remove(key);
            }
            if (layers.Count == 0)
            {
                PlaySound(key, "s", clip.SheetName, clip.CueName, true, volume, clip.SeStartTimeOffset, clip.FadeInTime, panAngle: clip.Pan3dAngle, pitch: pitch);
                return;
            }
            activeLoopLayers.Add(key, layers);
            for (int index = 0; index < layers.Count; index++)
            {
                var layer = layers[index];
                PlaySoundClips(LoopPart(key, index), layer.Clip, layer.Intro, true, volume, clip.SeStartTimeOffset, clip.FadeInTime, layer.Gain(loopControl), clip.Pan3dAngle, pitch);
            }
        }

        private LoopLayer DecodeLoopLayer(StoryEnvironmentCue.Layer source, string cue, int index, int delayMs = 0)
        {
            var layer = new LoopLayer { Curve = source.ControlGain, Scale = source.ControlGain?.Gains.Max() ?? 1f };
            string path = "sound/s/" + source.Sheet.ToLowerInvariant();
            string identity = path + "/loop/" + cue + "/" + index + "/wave/" + source.Wave;
            float gain = source.Volume * layer.Scale;
            if (source.Streaming)
            {
                using var bank = new CriWareFormats.AwbReader(File.OpenRead(UmaViewerMain.Instance.AbList[path + ".awb"].FilePath));
                layer.Clip = GachaPreviewAudio.DecodeWave(bank, source.Wave, identity, intro => layer.Intro = intro, gain, delayMs);
            }
            else
            {
                using var acb = new CriWareFormats.AcbReader(File.OpenRead(UmaViewerMain.Instance.AbList[path + ".acb"].FilePath));
                using var bank = acb.GetAwb();
                layer.Clip = GachaPreviewAudio.DecodeWave(bank, source.Wave, identity, intro => layer.Intro = intro, gain);
            }
            clips.Add(identity, layer.Clip);
            if (layer.Intro) clips.Add(identity + "/intro", layer.Intro);
            return layer;
        }
    }
}
