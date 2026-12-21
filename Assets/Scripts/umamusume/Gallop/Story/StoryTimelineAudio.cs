using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CriWareFormats;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineAudio : IDisposable
    {
        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private readonly AudioSource voice;
        private double voiceTime;
        private bool paused;
        private readonly Transform root;

        public bool VoicePlaying { get; private set; }
        public AudioClip VoiceClip => voice.clip;
        public double VoiceTime => voiceTime;

        public StoryTimelineAudio(Transform parent)
        {
            root = parent;
            var node = new GameObject("Story voice");
            node.transform.SetParent(parent, false);
            voice = node.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;
        }

        internal static string VoiceSheetPath(string sheet) =>
            (sheet.StartsWith("snd_", StringComparison.OrdinalIgnoreCase) ? "sound/c/" : "sound/c/snd_voi_story_") + sheet.ToLowerInvariant();

        private static (string Acb, string Awb) VoiceFiles(string path)
        {
            var index = UmaViewerMain.Instance.AbList;
            if (!index.TryGetValue(path + ".acb", out var acb))
                throw new FileNotFoundException("Story voice ACB is not indexed: " + path);
            return (acb.FilePath, index.TryGetValue(path + ".awb", out var awb) ? awb.FilePath : null);
        }

        private static string VoiceKey(string path, int id, (string Name, string Label) selector, float angle)
        {
            string key = path + "/" + id;
            if (selector.Name != null) key += "/" + selector.Name + "/" + selector.Label;
            if (angle != 0f) key += "/" + angle.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            return key;
        }

        private static (float[] Samples, int Rate, int Channels) ReadVoice(
            (string Acb, string Awb) files, string key, int cueId, (string Name, string Label) selector, float angle)
        {
            using var stream = File.OpenRead(files.Acb);
            var layers = StoryEnvironmentCue.ResolveVoice(stream, key, cueId, selector);
            bool streaming = layers[0].Streaming;
            if (streaming && files.Awb == null)
                throw new FileNotFoundException("Story voice AWB is not indexed: " + key);
            stream.Position = 0;
            using var acb = streaming ? null : new AcbReader(stream);
            using var bank = streaming ? new AwbReader(File.OpenRead(files.Awb)) : acb.GetAwb();
            float[] samples = null;
            int rate = 0, channels = 0;
            foreach (var layer in layers)
            {
                if (layer.Streaming != streaming || layer.Sheet != key || layer.Timing.IntervalMs != 0)
                    throw new NotSupportedException("Incompatible story voice layer: " + key);
                var data = GachaPreviewAudio.ReadWave(bank, layer.Wave, out int hz, out int count, out _);
                if (samples == null)
                {
                    samples = data;
                    rate = hz;
                    channels = count;
                    if (layer.Volume != 1f)
                        for (int i = 0; i < samples.Length; i++) samples[i] *= layer.Volume;
                }
                else
                {
                    if (hz != rate || channels != count) throw new InvalidDataException("Story voice format mismatch: " + key);
                    if (data.Length > samples.Length) Array.Resize(ref samples, data.Length);
                    for (int i = 0; i < data.Length; i++) samples[i] += data[i] * layer.Volume;
                }
            }
            if (channels == 2 && angle != 0f) PanStereoVoice(samples, angle);
            return (samples, rate, channels);
        }

        // CRI rotates the two input speakers independently. For an authored turn
        // to the right the left signal crosses the front pair and the right signal
        // rotates towards the surround speaker (folded down at -3 dB).
        private static void PanStereoVoice(float[] samples, float angle)
        {
            double radians = System.Math.Min(30d, System.Math.Abs(angle)) * System.Math.PI / 180d;
            float front = (float)System.Math.Cos(1.5 * radians);
            float cross = (float)System.Math.Sin(1.5 * radians);
            float side = (float)(System.Math.Cos(radians) + System.Math.Sin(radians) / System.Math.Sqrt(2));
            int from = angle > 0 ? 0 : 1;
            for (int i = 0; i < samples.Length; i += 2)
            {
                int a = i + from, b = i + 1 - from;
                samples[b] = samples[b] * side + samples[a] * cross;
                samples[a] *= front;
            }
        }

        internal static IEnumerable<StoryTimelineTextClipData> VoiceCues(StoryTimelineData timeline) =>
            timeline.BlockList.SelectMany(StoryTimelinePlayback.Texts)
                .Where(text => !text.IgnoreTypewrite && text.CueId >= 0 && !string.IsNullOrEmpty(text.VoiceSheetId))
                .GroupBy(text => (text.VoiceSheetId, text.CueId, text.VoiceSelection(StoryTimelinePlayback.TrainerDifference), text.Pan3dAngle)).Select(group => group.First());

        // Decode one cue at a time without constructing the next scene or starting
        // another CRI mixer. Only file I/O and PCM decoding run off the main thread.
        internal static IEnumerator WarmVoices(StoryTimelineResources resources, Func<bool> playing)
        {
            foreach (var text in VoiceCues(resources.Timeline))
            {
                // After a skip let scene preparation decode the rest in batches.
                if (!playing()) yield break;
                string path = VoiceSheetPath(text.VoiceSheetId);
                int id = text.CueId;
                var selector = text.VoiceSelection(StoryTimelinePlayback.TrainerDifference);
                float angle = text.Pan3dAngle;
                string key = VoiceKey(path, id, selector, angle);
                if (resources.WarmedVoices.ContainsKey(key)) continue;
                var files = VoiceFiles(path);
                var pending = Task.Run(() => ReadVoice(files, key, id, selector, angle));
                while (!pending.IsCompleted) yield return null;
                var data = pending.GetAwaiter().GetResult();
                resources.WarmedVoices.Add(key, GachaPreviewAudio.CreateClip(key, data.Samples, data.Rate, data.Channels));
            }
        }

        public AudioClip ResolveVoice(string sheet, int cueId) => ResolveVoice(sheet, cueId, null);

        internal AudioClip ResolveVoice(string sheet, int cueId, StoryTimelineResources resources,
            (string Name, string Label) selector = default, float angle = 0f)
        {
            if (cueId < 0 || string.IsNullOrEmpty(sheet))
                return null;
            string path = VoiceSheetPath(sheet);
            string key = VoiceKey(path, cueId, selector, angle);
            if (clips.TryGetValue(key, out var cached))
                return cached;
            var files = VoiceFiles(path);
            if (nativeVoice)
                wetMixer.LoadCueSheet(path, files.Acb, files.Awb, Config.Instance.GetAudioKey());
            AudioClip clip;
            if (resources == null || !resources.WarmedVoices.Remove(key, out clip))
            {
                var data = ReadVoice(files, key, cueId, selector, angle);
                clip = GachaPreviewAudio.CreateClip(key, data.Samples, data.Rate, data.Channels);
            }
            clips.Add(key, clip);
            PrepareWetWave(clip);
            return clip;
        }

        public void PlayVoice(StoryTimelineTextClipData text) => PlayVoice(text, StoryTimelinePlayback.TrainerDifference);

        internal void PlayVoice(StoryTimelineTextClipData text, int playbackFlags)
        {
            StopVoice();
            var selector = text.VoiceSelection(playbackFlags);
            voice.clip = ResolveVoice(text.VoiceSheetId, text.CueId, null, selector, text.Pan3dAngle);
            if (!voice.clip)
                return;
            VoicePlaying = true;
            if (nativeVoice)
            {
                // Keep decoded duration and lipsync timing, but only CRI renders the voice.
                wetMixer.PlayVoiceCue("voice", VoiceSheetPath(text.VoiceSheetId), text.CueId, voice.volume, selector, text.Pan3dAngle);
                return;
            }
            // Unity panStereo is normalized power difference. The CRI front
            // speakers span -30 to +30 degrees. Stereo PCM was rotated at decode.
            float angle = voice.clip.channels == 1 ? text.Pan3dAngle : 0f;
            voice.panStereo = Mathf.Sin(3f * Mathf.Clamp(angle, -30f, 30f) * Mathf.Deg2Rad);
            voice.Play();
            StartWetSound("voice", "VO_Chara", voice.clip, 0, voice.volume, panAngle: angle);
            if (paused)
                voice.Pause();
        }

        public void Advance(double deltaTime)
        {
            if (double.IsNaN(deltaTime) || double.IsInfinity(deltaTime) || deltaTime < 0)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            if (paused)
                return;
            AdvanceBusVolumes((float)deltaTime);
            AdvanceBusParam(deltaTime);
            AdvanceSounds((float)deltaTime);
            AdvanceEnvironment(deltaTime);
            if (!VoicePlaying)
                return;
            voiceTime += deltaTime;
            if (voiceTime >= (double)voice.clip.samples / voice.clip.frequency)
                StopVoice();
        }

        public void Synchronize()
        {
            SynchronizeSounds();
            if (paused || !VoicePlaying || nativeVoice)
                return;
            int sample = System.Math.Min(voice.clip.samples - 1, (int)(voiceTime * voice.clip.frequency));
            if (!voice.isPlaying)
            {
                voice.timeSamples = sample;
                voice.Play();
            }
            else if (System.Math.Abs(voice.timeSamples - sample) > voice.clip.frequency / 10)
                voice.timeSamples = sample;
        }

        public void SetPaused(bool value)
        {
            if (paused == value)
                return;
            paused = value;
            PauseBusParam(value);
            PauseSounds(value);
            if (value)
                voice.Pause();
            else
                Synchronize();
        }

        public void StopVoice()
        {
            if (nativeVoice) wetMixer.StopCue("voice");
            else wetMixer?.Stop("voice");
            voice.Stop();
            voice.clip = null;
            VoicePlaying = false;
            voiceTime = 0;
        }

        public void Dispose()
        {
            // Drain any in-flight retained BGM render before stopping native players.
            lock (wetLock) pullKeptAudio = false;
            StopVoice();
            environmentRepeats.Clear();
            environmentChannels.Clear();
            environments.Clear();
            DisposeSounds();
            DisposeBusParam();
            foreach (var clip in clips.Values)
                UnityEngine.Object.Destroy(clip);
            clips.Clear();
            sequenceLoops.Clear();
            UnityEngine.Object.Destroy(voice.gameObject);
        }
    }
}
