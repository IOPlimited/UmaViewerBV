using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineAudio
    {
        private sealed class PresetFile
        {
            public StoryBusSendState.Preset[] presets;
        }

        private readonly StoryBusSendState busSendState = new StoryBusSendState();
        private readonly StoryBusVolumeState busVolumeState = new StoryBusVolumeState();
        private Dictionary<string, StoryBusSendState.Preset> busPresets;
        private StoryCriWetMixer wetMixer;
        private bool nativeVoice;
        private AudioSource wetSource;
        private AudioClip wetClip;
        private StoryWetReturnOutput wetOutput;
        private int wetOutputRate;
        private double wetFraction;
        private readonly Dictionary<AudioClip, byte[]> wetWaves = new Dictionary<AudioClip, byte[]>();
        private readonly object wetLock = new object();
        private readonly float[] wetQueue = new float[StoryCriWetMixer.Rate * 2];
        private int wetRead, wetCount;
        private double wetTime;
        private bool wetPaused, wetStarted;
        private bool pullKeptAudio;
        private Exception keptAudioError;

        internal void InitializeBusParam(StoryTimelineData timeline, out (string CueSheetName, string CueName)[] music)
        {
            bool voiceAction = timeline.BlockList.Any(block => block.SeTrack?.Enable == true &&
                block.SeTrack.ClipList?.OfType<StoryTimelineSeClipData>().Any(clip =>
                    clip && clip.IsEnableClip && !clip.IsStop && IsVoiceWallover(clip.CueName)) == true);
            bool environmentAction = EnvironmentCues(timeline).Any(item => HasNativeEnvironmentEvents(item.Cue));
            music = CollectBgm(timeline);
            bool nativeCues = selectorMusic.Count != 0 || voiceAction || environmentAction || objectSounds.Values.Any(sound => NeedsObjectSequence(sound.Cue));
            bool needsMixer = nativeCues || timeline.BlockList.Any(block => (block.BusParamTrack?.Enable == true &&
                block.BusParamTrack.ClipList?.Any(clip => clip && clip.IsEnableClip) == true) ||
                block.ScreenEffectTrackList?.Any(track => track.Enable && track.ClipList?.OfType<StoryTimelineScreenEffectClipData>()
                    .Any(clip => clip && clip.IsEnableClip && clip.Type == 0 && clip.ControlDspBusEffect) == true) == true);
            if (!needsMixer && !timeline.BlockList.Any(block => block.StillTrack?.Enable == true &&
                block.StillTrack.ClipList?.OfType<StoryTimelineStillClipData>().Any(key => key && key.IsEnableClip && key.IsVisible) == true))
                return;
            var asset = Resources.Load<TextAsset>("StoryBusParamSets");
            if (!asset)
                throw new InvalidDataException("Story BusParam preset table is missing.");
            busPresets = JsonConvert.DeserializeObject<PresetFile>(asset.text).presets
                .ToDictionary(preset => preset.name, StringComparer.Ordinal);
            Resources.UnloadAsset(asset);
            // Both Still presets affect SE_Environment volume only.
            if (!needsMixer) return;
            if (Application.platform != RuntimePlatform.WindowsEditor &&
                Application.platform != RuntimePlatform.WindowsPlayer)
            {
                Debug.LogWarning("Story BusParam native effects are unavailable on this platform.");
                return;
            }
            string gameData = FindStoryCriData();
            if (gameData == null)
            {
                Debug.LogWarning("Story BusParam native effects require a compatible local JP installation (UMA_STORY_JP_DATA).");
                return;
            }
            try
            {
                wetMixer = StoryCriWetMixer.Open(gameData, nativeCues);
                // Native voice and the action targeting its category must share one ACF.
                // Unity still supplies dry SE, so retain only its effect return here.
                if (nativeCues)
                {
                    wetMixer.SetSend("SE_Common", "SE_Diegetic", 0f);
                    if (!voiceAction) wetMixer.SetSend("VO_Chara", "VO", 0f);
                }
                CreateMixerOutput();
                nativeVoice = voiceAction;
                nativeEnvironment = environmentAction;
            }
            catch (Exception error)
            {
                wetMixer?.Dispose();
                wetMixer = null;
                Debug.LogWarning("Story BusParam native effects: " + error.Message);
            }
        }

        private void CreateMixerOutput()
        {
            var node = new GameObject("Story native CRI output");
            node.transform.SetParent(root, false);
            wetSource = node.AddComponent<AudioSource>();
            wetSource.playOnAwake = false;
            wetSource.spatialBlend = 0f;
            wetSource.loop = true;
            wetOutputRate = AudioSettings.outputSampleRate;
            wetClip = AudioClip.Create("Story native CRI mix", 1024, 2, wetOutputRate, false);
            wetSource.clip = wetClip;
            wetOutput = node.AddComponent<StoryWetReturnOutput>();
            wetOutput.Read = ReadWetSamples;
        }

        private static string FindStoryCriData()
        {
            string explicitData = Environment.GetEnvironmentVariable("UMA_STORY_JP_DATA");
            if (!string.IsNullOrWhiteSpace(explicitData))
                return explicitData;
            foreach (string drive in Directory.GetLogicalDrives())
            {
                foreach (var directory in new[] { "Program Files (x86)", "Program Files", "Games" })
                {
                    string candidate = Path.Combine(drive, directory, "Umamusume", "umamusume_Data");
                    if (File.Exists(Path.Combine(candidate, "Plugins", "x86_64", "cri_ware_unity.dll")) &&
                        File.Exists(Path.Combine(candidate, "StreamingAssets", "sound_proj.acf")))
                        return candidate;
                }
            }
            return null;
        }

        private void SampleBusParam(float frame)
        {
            var track = soundBlock.BusParamTrack;
            if (busPresets == null)
                return;
            if (track?.Enable == true)
                foreach (var clip in Due<StoryTimelineBusParamClipData>(track.ClipList, frame))
                    SetBusParam(clip.ParamName, clip.ParamEnable, clip.ParamPriority);
        }

        private void SetBusParam(string name, bool enable, int priority = -1)
        {
            if (string.IsNullOrEmpty(name) || busPresets == null || !busPresets.TryGetValue(name, out var preset))
                return;
            busSendState.Set(preset, enable, priority);
            busVolumeState.Set(preset, enable);
        }

        private void AdvanceBusVolumes(float seconds)
        {
            if (busPresets == null) return;
            busVolumeState.Advance(seconds);
            if (activeObjectCues.Count != 0)
            {
                float bus = busVolumeState.Gain("SE_Common");
                if (bus != objectCueBus)
                {
                    objectCueBus = bus;
                    foreach (var item in activeObjectCues) wetMixer.SetCueGain(item.Key, item.Value * bus);
                }
            }
            if (nativeEnvironmentActive)
            {
                float environmentBus = busVolumeState.Gain("SE_Environment");
                if (environmentBus != nativeEnvironmentBus)
                {
                    nativeEnvironmentBus = environmentBus;
                    wetMixer.SetCueGain(EnvironmentChannel, nativeEnvironmentVolume * nativeEnvironmentBus);
                }
            }
            float gain = busVolumeState.Gain("VO_Chara");
            if (nativeVoice && VoicePlaying && voice.volume != gain) wetMixer.SetCueGain("voice", gain);
            voice.volume = gain;
            foreach (var item in sounds)
                item.Value.ParamVolume = busVolumeState.Gain(SoundBus(item.Key));
            foreach (var sound in motionSounds)
                sound.Channel.ParamVolume = busVolumeState.Gain("SE_Common");
        }

        private static string SoundBus(string key) => key.StartsWith("env/", StringComparison.Ordinal) ?
            "SE_Environment" : key.StartsWith("bgm", StringComparison.Ordinal) ? "BGM_Scene" : "SE_Common";

        private void SampleMonologue(float frame)
        {
            if (busPresets == null || soundBlock.ScreenEffectTrackList == null) return;
            foreach (var track in soundBlock.ScreenEffectTrackList)
            {
                if (!track.Enable) continue;
                foreach (var fade in Due<StoryTimelineScreenEffectClipData>(track.ClipList, frame))
                {
                    if (fade.Type != 0 || !fade.ControlDspBusEffect) continue;
                    var textTrack = soundBlock.TextTrack;
                    var dialogue = textTrack?.Enable == true ? textTrack.ClipList?.OfType<StoryTimelineTextClipData>()
                        .FirstOrDefault(text => text && text.IsEnableClip) : null;
                    if (fade.IsFadeOut && fade.EffectColor == Color.black && dialogue &&
                        (string.IsNullOrEmpty(dialogue.Name) || dialogue.Name == "モノローグ"))
                        SetBusParam(soundBlock.BlockIndex <= 1 ? "Story_Monologue_NoFadeIn" : "Story_Monologue", true);
                    else if (!fade.IsFadeOut || fade.EffectColor == Color.black)
                    {
                        SetBusParam("Story_Monologue", false);
                        SetBusParam("Story_Monologue_NoFadeIn", false);
                    }
                }
            }
        }

        private void StartWetSound(string key, string bus, AudioClip clip, double offset, float gain, float cents = 0f, float panAngle = 0f)
        {
            if (wetMixer == null || !clip)
                return;
            var wav = PrepareWetWave(clip);
            if (wav != null) wetMixer.Play(key, bus, wav, offset, gain, cents, panAngle);
        }

        private byte[] PrepareWetWave(AudioClip clip)
        {
            if (wetMixer == null || !clip) return null;
            if (!wetWaves.TryGetValue(clip, out var wav))
            {
                if (clip.channels > 2)
                    return null;
                var samples = new float[clip.samples * clip.channels];
                if (!clip.GetData(samples, 0))
                    throw new InvalidDataException("Could not read the decoded Story audio: " + clip.name);
                using var stream = new MemoryStream(44 + samples.Length * 2);
                using var writer = new BinaryWriter(stream);
                writer.Write(0x46464952);
                writer.Write(36 + samples.Length * 2);
                writer.Write(0x45564157);
                writer.Write(0x20746d66);
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)clip.channels);
                writer.Write(clip.frequency);
                writer.Write(clip.frequency * clip.channels * 2);
                writer.Write((short)(clip.channels * 2));
                writer.Write((short)16);
                writer.Write(0x61746164);
                writer.Write(samples.Length * 2);
                foreach (float sample in samples)
                    writer.Write((short)Mathf.Clamp(Mathf.RoundToInt(sample * 32768f), -32768, 32767));
                writer.Flush();
                wav = stream.ToArray();
                wetWaves.Add(clip, wav);
            }
            return wav;
        }

        private void AdvanceBusParam(double deltaTime)
        {
            if (wetMixer == null)
                return;
            if (pullKeptAudio)
            {
                lock (wetLock)
                    if (keptAudioError != null)
                        throw new InvalidOperationException("Story retained audio rendering failed.", keptAudioError);
                return;
            }
            wetTime += deltaTime;
            const double step = 1d / 60d;
            while (wetTime + 1e-10 >= step)
            {
                wetTime -= step;
                busSendState.Advance((float)step, wetMixer.SetSend);
                nativeEnvironmentFade?.FastUpdate((float)step);
                var pcm = wetMixer.Render();
                lock (wetLock) QueueWetSamples(pcm);
                if (!wetStarted)
                {
                    wetStarted = true;
                    wetSource.Play();
                }
            }
        }

        private void QueueWetSamples(float[] pcm)
        {
            int overflow = System.Math.Max(0, wetCount + pcm.Length - wetQueue.Length);
            wetRead = (wetRead + overflow) % wetQueue.Length;
            wetCount -= overflow;
            int tail = (wetRead + wetCount) % wetQueue.Length;
            int first = System.Math.Min(pcm.Length, wetQueue.Length - tail);
            Array.Copy(pcm, 0, wetQueue, tail, first);
            Array.Copy(pcm, first, wetQueue, 0, pcm.Length - first);
            wetCount += pcm.Length;
        }

        private void ReadWetSamples(float[] output, int channels)
        {
            lock (wetLock)
            {
                Array.Clear(output, 0, output.Length);
                if (wetPaused) return;
                double step = (double)StoryCriWetMixer.Rate / wetOutputRate;
                // Only the detached race BGM has no timeline left to drive it.
                // Keep its CRI clock on the DSP while the main thread loads the stage.
                if (pullKeptAudio && keptAudioError == null)
                {
                    int needed = System.Math.Min(wetQueue.Length,
                        2 * (int)System.Math.Ceiling(wetFraction + output.Length / channels * step));
                    try
                    {
                        while (wetCount < needed) QueueWetSamples(wetMixer.Render());
                    }
                    catch (Exception error) { keptAudioError = error; }
                }
                for (int frame = 0; frame < output.Length / channels && wetCount >= 2; frame++)
                {
                    int next = wetCount >= 4 ? (wetRead + 2) % wetQueue.Length : wetRead;
                    float left = Mathf.Lerp(wetQueue[wetRead], wetQueue[next], (float)wetFraction);
                    float right = Mathf.Lerp(wetQueue[(wetRead + 1) % wetQueue.Length], wetQueue[(next + 1) % wetQueue.Length], (float)wetFraction);
                    if (channels == 1) output[frame] = (left + right) * .5f;
                    else
                    {
                        output[frame * channels] = left;
                        output[frame * channels + 1] = right;
                    }
                    wetFraction += step;
                    int consumed = System.Math.Min((int)wetFraction * 2, wetCount);
                    wetRead = (wetRead + consumed) % wetQueue.Length;
                    wetCount -= consumed;
                    wetFraction -= consumed / 2;
                    if (wetCount == 0) wetFraction = 0d;
                }
            }
        }

        private void PauseBusParam(bool value)
        {
            lock (wetLock) wetPaused = value;
            if (!wetSource || !wetStarted) return;
            if (value) wetSource.Pause();
            else wetSource.UnPause();
        }

        private void DisposeBusParam()
        {
            if (wetOutput) wetOutput.Read = null;
            if (wetSource)
            {
                wetSource.Stop();
                UnityEngine.Object.Destroy(wetSource.gameObject);
            }
            if (wetClip) UnityEngine.Object.Destroy(wetClip);
            nativeEnvironmentFade?.Dispose();
            nativeEnvironmentFade = null;
            nativeEnvironmentActive = nativeEnvironment = false;
            nativeVoice = false;
            wetMixer?.Dispose();
            wetMixer = null;
            wetWaves.Clear();
            busSendState.Clear();
            busVolumeState.Clear();
            lock (wetLock)
            {
                wetPaused = true;
                wetCount = wetRead = 0;
            }
        }
    }
}
