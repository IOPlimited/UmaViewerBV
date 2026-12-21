using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineAudio
    {
        private readonly HashSet<(string Sheet, string Cue)> selectorMusic = new();
        private readonly Dictionary<string, BgmGain> selectorFades = new();

        // A label can arrive in a later block with both names empty. Load the
        // owning cue as a sequence before it starts, including its initial section.
        private (string CueSheetName, string CueName)[] CollectBgm(StoryTimelineData timeline)
        {
            var cues = new HashSet<(string, string)>();
            var playing = new Dictionary<int, (string Sheet, string Cue)>();
            foreach (var block in timeline.BlockList)
                foreach (var key in BgmKeys(block).OrderBy(item => item.Clip.StartFrame))
                {
                    if (!(key.Clip is StoryTimelineBgmClipDataBase clip)) continue;
                    if (!clip.IsPlay)
                    {
                        playing.Remove(key.Group);
                        continue;
                    }
                    if (!string.IsNullOrEmpty(clip.Sheet) && !string.IsNullOrEmpty(clip.Cue))
                    {
                        playing[key.Group] = (clip.Sheet, clip.Cue);
                        cues.Add((clip.Sheet, clip.Cue));
                    }
                    if (clip.IsChangeSelectorEnabled && playing.TryGetValue(key.Group, out var music))
                        selectorMusic.Add(music);
                }
            return cues.ToArray();
        }

        internal void PrepareBgm(string sheet, string cue)
        {
            if (selectorMusic.Contains((sheet, cue)) && !StoryBgmSequence.IsSelector(sheet, cue))
                selectorMusic.Remove((sheet, cue)); // A retained flag on a normal sequence has no effect.
            if (selectorMusic.Contains((sheet, cue)))
            {
                if (wetMixer != null)
                {
                    PrepareNativeSequenceCue("b", sheet, cue);
                    return;
                }
                Debug.LogWarning($"[Story] {cue} needs the JP CRI mixer for music selector changes. Playing the default waveform.");
            }
            ResolveSound("b", sheet, cue, true, out _);
        }

        private bool PlayingBgm(BgmBus bus) => bus.Key != null &&
            (selectorFades.ContainsKey(bus.Key) ? wetMixer.CueStatus(bus.Key) != 3 :
                sounds.TryGetValue(bus.Key, out var channel) && channel.IsPlaying);

        private void StopBgm(BgmBus bus, float seconds, int curve)
        {
            if (selectorFades.ContainsKey(bus.Key))
                wetMixer.StopCue(bus.Key, seconds, curve);
            else
                StopSound(bus.Key, seconds, curve);
            bus.Stopping = true;
        }

        private void StartBgm(BgmBus bus, StoryTimelineBgmClipDataBase clip, float fade)
        {
            if (selectorFades.Remove(bus.Key)) wetMixer.StopCue(bus.Key);
            if (wetMixer == null || !selectorMusic.Contains((bus.Sheet, bus.Cue)))
            {
                PlaySound(bus.Key, "b", bus.Sheet, bus.Cue, true, 1f, clip.BgmStartTimeOffset,
                    fade, bus.Volume, curve: clip.FadeCurveId);
                return;
            }

            if (sounds.TryGetValue(bus.Key, out var previous)) previous.Stop();
            var envelope = new BgmGain { Volume = 0f };
            envelope.Fade(1f, Mathf.RoundToInt(fade * 1000), clip.FadeCurveId);
            selectorFades.Add(bus.Key, envelope);
            wetMixer.PlaySelectorBgm(bus.Key, "sound/b/" + bus.Sheet.ToLowerInvariant(), bus.Cue,
                clip.BgmStartTimeOffset, envelope.Volume * bus.Volume * busVolumeState.Gain(SoundBus(bus.Key)));
            if (paused) wetMixer.PauseCue(bus.Key, true);
            if (clip is StoryTimelineBgmClipData && bgmControl > 0)
                wetMixer.SetCueControl(bus.Key, bgmControl, bgmValue);
        }
    }
}
