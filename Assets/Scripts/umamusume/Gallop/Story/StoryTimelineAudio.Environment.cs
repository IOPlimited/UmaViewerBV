using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineAudio
    {
        // These self-contained ACBs use repeating notes, pitch modulation or a
        // sequence loop. Hand the complete cue to CRI so it owns all its layers.
        private static bool HasNativeEnvironmentEvents(string name) =>
            string.Equals(name, "snd_sfx_atmos_ambi_pandrabox", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "snd_sfx_atmos_billiard_mob", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "snd_sfx_story_Effect_Dark_Loop", StringComparison.OrdinalIgnoreCase);

        private const string EnvironmentChannel = "env/sequence";
        private bool nativeEnvironment, nativeEnvironmentActive;
        private float nativeEnvironmentVolume, nativeEnvironmentBus;
        private Cute.Cri.FaderCore nativeEnvironmentFade;
        private string environmentCue;
        private bool reserveEnvironment;
        private (string Sheet, string Cue) reservedEnvironment;
        private float environmentVolume = 1f;

        internal static (string Sheet, string Cue)? BackgroundSound(StoryTimelineBgClipData clip)
        {
            if (clip.OverrideBgmInfo)
            {
                return EnvironmentSound(clip.BgmOverrideInfo) ?? (string.Empty, string.Empty);
            }
            var background = clip.BgInfoList?.FirstOrDefault();
            if (background == null || background.IsVerticalBg)
                return null;
            return UmaDatabaseController.Instance.ReadStoryBackgroundSound(background.MainBgId, background.SubBgId);
        }

        private static (string Sheet, string Cue)? EnvironmentSound(StoryTimelineTypes.BgmInfo info)
        {
            if (info?.PlayEnvBgm != true || string.IsNullOrEmpty(info.CueName)) return null;
            return (info.UseCommonCueSheet ? "snd_sfx_atmos_common" : info.CueName, info.CueName);
        }

        internal static IEnumerable<(string Sheet, string Cue)> EnvironmentCues(StoryTimelineData timeline)
        {
            var stills = timeline.BlockList.Where(block => block.StillTrack?.Enable == true && block.StillTrack.ClipList != null)
                .SelectMany(block => block.StillTrack.ClipList.OfType<StoryTimelineStillClipData>())
                .Where(clip => clip && clip.IsEnableClip).Select(clip => EnvironmentSound(clip.BgmInfo));
            return timeline.BlockList.Where(block => block.BgTrack?.Enable == true && block.BgTrack.ClipList != null)
                .SelectMany(block => block.BgTrack.ClipList.OfType<StoryTimelineBgClipData>())
                .Where(clip => clip && clip.IsEnableClip)
                .Select(BackgroundSound).Concat(stills).Where(cue => cue.HasValue).Select(cue => cue.Value)
                .Where(cue => !string.IsNullOrEmpty(cue.Cue) && cue.Cue != "mute").Distinct();
        }

        internal static IEnumerable<string> EnvironmentPaths(StoryTimelineData timeline)
        {
            foreach (var cue in EnvironmentCues(timeline))
            {
                string path = "sound/s/" + cue.Sheet.ToLowerInvariant();
                yield return path + ".acb";
                if (UmaViewerMain.Instance.AbList.ContainsKey(path + ".awb"))
                    yield return path + ".awb";
            }
        }

        private readonly Dictionary<(string Sheet, string Cue), List<(AudioClip Clip, AudioClip Intro, float Gain, StoryEnvironmentCue.Repeat Timing)>> environments =
            new Dictionary<(string, string), List<(AudioClip, AudioClip, float, StoryEnvironmentCue.Repeat)>>();
        private readonly List<GachaPreviewAudio.Channel> environmentChannels = new List<GachaPreviewAudio.Channel>();

        private readonly List<EnvironmentRepeat> environmentRepeats = new List<EnvironmentRepeat>();
        private double environmentTimeUs;
        private EnvironmentRandom environmentRandom;

        // CRI default generator (0x4EDF4, 0xE4CD0, 0xE4CA0, 0x4EE38).
        // QueryPerformanceCounter supplies the seed. Both integer bounds are inclusive.
        private struct EnvironmentRandom
        {
            private uint x, y, z, w;
            internal EnvironmentRandom(uint seed)
            {
                static uint NextSeed(uint value, uint index) =>
                    unchecked((value ^ (value >> 30)) * 0x6c078965u + index);
                x = NextSeed(seed, 0);
                y = NextSeed(x, 1);
                z = NextSeed(y, 2);
                w = NextSeed(z, 3);
            }

            internal int Delay(int maximum)
            {
                if (maximum == 0) return 0;
                uint t = x ^ (x << 11);
                x = y; y = z; z = w;
                w ^= t ^ (t >> 8) ^ (w >> 19);
                return (int)(w % ((uint)maximum + 1));
            }
        }

        private sealed class EnvironmentRepeat
        {
            internal AudioClip Clip;
            internal float Gain;
            internal StoryEnvironmentCue.Repeat Timing;
            internal long NextUs;
            internal long? DueUs;
        }

        // 0x93EEA: each interval starts a new one-shot. Random delay belongs to
        // that shot alone, and does not move the next interval or cut off earlier audio.
        private void AdvanceEnvironment(double seconds)
        {
            if (environmentRepeats.Count == 0) return;
            environmentTimeUs += seconds * 1000000;
            while (true)
            {
                EnvironmentRepeat next = null;
                long due = long.MaxValue;
                foreach (var item in environmentRepeats)
                {
                    long time = item.DueUs ?? item.NextUs;
                    if (time <= environmentTimeUs && time < due) { next = item; due = time; }
                }
                if (next == null) return;
                if (!next.DueUs.HasValue)
                {
                    next.DueUs = due + environmentRandom.Delay(next.Timing.RandomMs) * 1000L;
                    next.NextUs += next.Timing.IntervalMs * 1000L;
                    continue;
                }
                next.DueUs = null;
                double offset = (environmentTimeUs - due) / 1000000;
                if (offset * next.Clip.frequency >= next.Clip.samples) continue;
                int slot = environmentChannels.FindIndex(channel => !channel.IsPlaying);
                if (slot < 0) slot = environmentChannels.Count;
                string key = "env/" + slot;
                var playing = environmentChannels.FirstOrDefault(channel => channel.IsPlaying);
                PlaySoundClips(key, next.Clip, null, false, playing?.Volume ?? environmentVolume, (float)offset, 0f, next.Gain, 0f);
                if (playing != null && playing.IsFading) sounds[key].CopyFadeState(playing);
                if (slot == environmentChannels.Count) environmentChannels.Add(sounds[key]);
            }
        }

        internal void PrepareEnvironment(string sheet, string cue)
        {
            if (environments.ContainsKey((sheet, cue))) return;
            if (nativeEnvironment && HasNativeEnvironmentEvents(cue))
            {
                PrepareNativeSequenceCue("s", sheet, cue);
                return;
            }
            var layers = new List<(AudioClip, AudioClip, float, StoryEnvironmentCue.Repeat)>();
            List<StoryEnvironmentCue.Layer> resolved;
            try
            {
                resolved = StoryEnvironmentCue.Resolve(sheet, cue);
            }
            catch (NotSupportedException error)
            {
                Debug.LogWarning("[Story] 环境音指令未实现，已跳过 " + error.Message);
                environments.Add((sheet, cue), layers);
                return;
            }
            foreach (var layer in resolved)
            {
                string path = "sound/s/" + layer.Sheet.ToLowerInvariant();
                string identity = path + "/wave/" + layer.Wave;
                AudioClip introduction = null;
                if (!clips.TryGetValue(identity, out var clip))
                {
                    if (layer.Streaming)
                    {
                        using var bank = new CriWareFormats.AwbReader(System.IO.File.OpenRead(UmaViewerMain.Instance.AbList[path + ".awb"].FilePath));
                        clip = GachaPreviewAudio.DecodeWave(bank, layer.Wave, identity, value => introduction = value);
                    }
                    else
                    {
                        using var acb = new CriWareFormats.AcbReader(System.IO.File.OpenRead(UmaViewerMain.Instance.AbList[path + ".acb"].FilePath));
                        using var bank = acb.GetAwb();
                        clip = GachaPreviewAudio.DecodeWave(bank, layer.Wave, identity, value => introduction = value);
                    }
                    clips.Add(identity, clip);
                    if (introduction) clips.Add(identity + "/intro", introduction);
                }
                else clips.TryGetValue(identity + "/intro", out introduction);
                layers.Add((clip, introduction, layer.Volume, layer.Timing));
            }
            environments.Add((sheet, cue), layers);
        }

        // OnShowStill changes the ambience on group transitions, including a hide
        // key with an explicit cue. A disabled/empty BgmInfo leaves it alone.
        internal void ChangeStillSound(StoryTimelineStillClipData key, int blockIndex, bool visible)
        {
            var selected = EnvironmentSound(key.BgmInfo);
            if (selected.HasValue && reserveEnvironment) reservedEnvironment = selected.Value;
            else if (selected.HasValue) PlayEnvironment(selected.Value.Sheet, selected.Value.Cue);
            if (visible)
                SetBusParam(blockIndex <= 1 ? "Story_Still_NoFadeIn" : "Story_Still", true);
            else
            {
                SetBusParam("Story_Still", false);
                SetBusParam("Story_Still_NoFadeIn", false);
            }
        }

        private void SampleEnvironment(float frame)
        {
            if (soundBlock.BgTrack?.Enable == true)
                foreach (var clip in Due<StoryTimelineBgClipData>(soundBlock.BgTrack.ClipList, frame))
                {
                    var selected = BackgroundSound(clip);
                    if (clip.OverrideBgmInfo && clip.BgmOverrideInfo?.PlayEnvBgm != true)
                        StopEnvironment();
                    else if (selected.HasValue && reserveEnvironment)
                        reservedEnvironment = selected.Value;
                    else if (selected.HasValue)
                        PlayEnvironment(selected.Value.Sheet, selected.Value.Cue);
                }
            var track = soundBlock.BgmVolumeTrack;
            if (track?.EnvVolumeTrackData?.Enable == true)
                foreach (var clip in Due<StoryTimelineEnvVolumeClipData>(track.EnvVolumeTrackData.ClipList, frame))
                    SetEnvironmentVolume(clip.Volume, clip.FadeDurationMilliseconds, clip.FadeCurveId);
        }

        private void PlayEnvironment(string sheet, string cue)
        {
            if (string.IsNullOrEmpty(cue) || cue == "mute")
            {
                StopEnvironment();
                return;
            }
            if (environmentCue == cue && nativeEnvironmentActive && wetMixer.CueStatus(EnvironmentChannel) != 3)
                return;
            if (environmentCue == cue && (environmentRepeats.Count != 0 || environmentChannels.Any(channel => channel.IsPlaying)))
                return;
            StopEnvironment();
            PrepareEnvironment(sheet, cue);
            if (nativeEnvironment && HasNativeEnvironmentEvents(cue))
            {
                nativeEnvironmentVolume = environmentVolume;
                nativeEnvironmentBus = busVolumeState.Gain("SE_Environment");
                wetMixer.PlayCue(EnvironmentChannel, "sound/s/" + sheet.ToLowerInvariant(), cue, 0,
                    nativeEnvironmentVolume * nativeEnvironmentBus);
                nativeEnvironmentActive = true;
                environmentCue = cue;
                return;
            }
            var layers = environments[(sheet, cue)];
            for (int index = 0; index < layers.Count; index++)
            {
                var layer = layers[index];
                if (layer.Timing.IntervalMs != 0)
                {
                    environmentRepeats.Add(new EnvironmentRepeat { Clip = layer.Clip, Gain = layer.Gain,
                        Timing = layer.Timing, NextUs = layer.Timing.StartUs });
                    continue;
                }
                string key = "env/" + environmentChannels.Count;
                PlaySoundClips(key, layer.Clip, layer.Intro, true, environmentVolume, 0f, 0f, layer.Gain, 0f);
                environmentChannels.Add(sounds[key]);
            }
            environmentCue = cue;
            if (environmentRepeats.Count > 0)
            {
                environmentRandom = new EnvironmentRandom(unchecked((uint)System.Diagnostics.Stopwatch.GetTimestamp()));
                AdvanceEnvironment(0);
            }
        }

        internal void BeginTrainingEnvironment()
        {
            StopEnvironment(0.5f);
            reserveEnvironment = true;
        }

        internal void EndTrainingEnvironment(bool playReserved)
        {
            reserveEnvironment = false;
            var request = reservedEnvironment;
            reservedEnvironment = default;
            if (playReserved && !string.IsNullOrEmpty(request.Cue))
                PlayEnvironment(request.Sheet, request.Cue);
        }

        private void StopEnvironment(float fade = 0f)
        {
            if (nativeEnvironmentActive)
            {
                nativeEnvironmentFade?.Kill();
                wetMixer.StopCue(EnvironmentChannel, fade);
                nativeEnvironmentActive = false;
            }
            environmentRepeats.Clear();
            environmentTimeUs = 0;
            for (int index = 0; index < environmentChannels.Count; index++)
                if (environmentChannels[index].IsPlaying) StopSound("env/" + index, fade);
            if (fade == 0f) environmentChannels.Clear();
            environmentCue = null;
        }

        private void SetEnvironmentVolume(float volume, int milliseconds, int curve)
        {
            if (nativeEnvironmentActive)
            {
                if (Mathf.Approximately(environmentVolume, volume)) return;
                environmentVolume = volume;
                nativeEnvironmentFade?.Kill();
                void SetVolume(float value)
                {
                    nativeEnvironmentVolume = value;
                    wetMixer.SetCueGain(EnvironmentChannel, value * nativeEnvironmentBus);
                }
                if (milliseconds <= 0) SetVolume(volume);
                else
                {
                    nativeEnvironmentFade ??= new Cute.Cri.FaderCore();
                    nativeEnvironmentFade.Do(nativeEnvironmentVolume, volume, milliseconds / 1000f,
                        () => nativeEnvironmentVolume, SetVolume, curve: curve);
                }
                return;
            }
            var channel = environmentCue == null ? null : environmentChannels.FirstOrDefault(value => value.IsPlaying);
            if (channel == null)
            {
                if (environmentRepeats.Count != 0 || soundBlock.BlockIndex == 0)
                    environmentVolume = volume;
                return;
            }
            if (Mathf.Approximately(channel.Volume, volume) ||
                Mathf.Approximately(environmentVolume, volume) && channel.IsFading)
                return;
            environmentVolume = volume;
            foreach (var layer in environmentChannels)
                layer.Fade(volume, milliseconds, false, curve);
        }
    }
}
