using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineAudio
    {
        private readonly Dictionary<string, bool> sequenceLoops = new Dictionary<string, bool>();
        private bool nativeSequence;

        internal bool InitializeSequenceAudio()
        {
            if (nativeSequence) return true;
            if (Application.platform != RuntimePlatform.WindowsEditor && Application.platform != RuntimePlatform.WindowsPlayer)
                return false;
            string data = FindStoryCriData();
            if (data == null) return false;
            // Initialization failures for an installed native runtime are surfaced
            // to the scene owner; they must not silently switch playback engines.
            wetMixer = StoryCriWetMixer.Open(data, true);
            CreateMixerOutput();
            nativeSequence = true;
            return true;
        }

        private void PrepareNativeSequenceCue(string folder, string sheet, string cue)
        {
            string path = "sound/" + folder + "/" + (string.IsNullOrEmpty(sheet) ? cue : sheet).ToLowerInvariant();
            var index = UmaViewerMain.Instance.AbList;
            if (!index.TryGetValue(path + ".acb", out var acb)) throw new FileNotFoundException("Sequence CueSheet is not indexed: " + path);
            wetMixer.LoadCueSheet(path, acb.FilePath, index.TryGetValue(path + ".awb", out var awb) ? awb.FilePath : null, Config.Instance.GetAudioKey());
            wetMixer.PrepareCue(path, cue);
        }

        private bool SequenceLoop(string folder, string sheet, string cue)
        {
            string path = "sound/" + folder + "/" + (string.IsNullOrEmpty(sheet) ? cue : sheet).ToLowerInvariant();
            string key = path + "/" + cue;
            if (sequenceLoops.TryGetValue(key, out bool loop)) return loop;
            loop = GachaPreviewAudio.CueLoops(path, cue);
            sequenceLoops.Add(key, loop);
            return loop;
        }

        // Frame-sequence consumers share Story's cue resolution, authored gain,
        // playback clock, fades and ownership instead of creating another player.
        internal void PrepareSequenceCue(string folder, string sheet, string cue)
        {
            if (nativeSequence) PrepareNativeSequenceCue(folder, sheet, cue);
            else ResolveSound(folder, sheet, cue, SequenceLoop(folder, sheet, cue), out _);
        }

        internal void PlaySequenceCue(string key, string folder, string sheet, string cue, float offset)
        {
            if (nativeSequence)
            {
                string path = "sound/" + folder + "/" + (string.IsNullOrEmpty(sheet) ? cue : sheet).ToLowerInvariant();
                wetMixer.PlayCue(key, path, cue, offset);
                return;
            }
            PlaySound(key, folder, sheet, cue, SequenceLoop(folder, sheet, cue), 1f, offset, 0f);
            AdvanceSequenceCue(key, 0f);
        }

        internal void StopSequenceCue(string key, float fade = 0f)
        {
            if (nativeSequence) wetMixer.StopCue(key, fade);
            else StopSound(key, fade);
        }

        internal void RetainSequenceAudio()
        {
            if (!nativeSequence) return;
            lock (wetLock) pullKeptAudio = true;
            if (!wetStarted)
            {
                wetStarted = true;
                wetSource.Play();
            }
        }

        internal bool StartSequenceAction(string channel, string sheet, string cue, UmaDatabaseEntry accompaniment)
        {
            if (!nativeSequence) return false;
            string target = Path.ChangeExtension(accompaniment.Name, null).Replace('\\', '/');
            var index = UmaViewerMain.Instance.AbList;
            var acb = index[target + ".acb"].FilePath;
            var awb = index.TryGetValue(target + ".awb", out var wave) ? wave.FilePath : null;
            var key = Config.Instance.GetAudioKey();
            lock (wetLock)
            {
                wetMixer.LoadCueSheet(target, acb, awb, key);
                wetMixer.PlayAction(channel, "sound/s/" + sheet.ToLowerInvariant(), cue + "_action");
            }
            return true;
        }

        internal long SequenceActionTime(string channel)
        {
            lock (wetLock)
            {
                long position = wetMixer.ActionTargetTime(channel);
                if (position <= 0) return position;
                return System.Math.Max(0L, position - wetCount * 500L / StoryCriWetMixer.Rate);
            }
        }

        internal bool SequenceCueEnded(string channel)
        {
            lock (wetLock) return wetMixer.CueStatus(channel) == 3;
        }

        internal void PlaySequenceFade(string key, string folder, string sheet, string cue, float offset, float duration, float elapsed)
        {
            if (nativeSequence)
            {
                PlaySequenceCue(key, folder, sheet, cue, offset + elapsed);
                wetMixer.SetCueGain(key, 1f - elapsed / duration);
                wetMixer.StopCue(key, duration - elapsed);
            }
            else
            {
                PlaySequenceCue(key, folder, sheet, cue, offset);
                StopSequenceCue(key, duration);
                AdvanceSequenceCue(key, elapsed);
            }
        }

        internal bool TryFadeSequenceCue(string source, string target, float duration, float elapsed)
        {
            if (!nativeSequence || duration <= elapsed || !wetMixer.MoveCue(source, target)) return false;
            wetMixer.SetCueGain(target, 1f - elapsed / duration);
            wetMixer.StopCue(target, duration - elapsed);
            return true;
        }

        internal void ResetSequenceClock()
        {
            if (!nativeSequence) return;
            wetTime = 0;
            lock (wetLock)
            {
                wetFraction = 0;
                wetCount = wetRead = 0;
            }
        }

        internal void AdvanceSequenceCue(string key, float seconds)
        {
            if (!sounds.TryGetValue(key, out var channel)) return;
            channel.Tick(seconds);
            channel.Synchronize();
        }
    }
}
