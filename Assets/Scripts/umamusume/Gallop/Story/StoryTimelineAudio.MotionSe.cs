using System;
using System.Collections.Generic;
using System.IO;
using Gallop.Live;
using CriWareFormats;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineAudio
    {
        private sealed class MotionSound
        {
            public GachaPreviewAudio.Channel Channel;
            public int Owner;
            public string Path;
        }

        private readonly Dictionary<string, AudioClip> linkedMotionSounds = new Dictionary<string, AudioClip>();
        private readonly List<MotionSound> motionSounds = new List<MotionSound>();
        private readonly HashSet<int> commonMotionSeDresses = new HashSet<int>();
        private readonly HashSet<string> missingMotionSeCues = new HashSet<string>();

        internal void InitializeMotionSe(MotionSeCommonDressId data)
        {
            if (data && data.IdArray != null)
                commonMotionSeDresses.UnionWith(data.IdArray);
        }

        internal void PlayMotionSound(int owner, string path, int character, int dress, int material,
            SoundEffectTimeline.Keyframe key, float gain, float angle)
        {
            var clip = PrepareMotionSound(character, dress, material, key);
            if (!clip)
                return;

            int slot = motionSounds.FindIndex(sound => !sound.Channel.IsPlaying);
            if (slot < 0)
            {
                var node = new GameObject("Story motion sound");
                node.transform.SetParent(root, false);
                var source = node.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                slot = motionSounds.Count;
                motionSounds.Add(new MotionSound { Channel = new GachaPreviewAudio.Channel(source) });
            }
            var playback = motionSounds[slot];
            playback.Owner = owner;
            playback.Path = path;
            playback.Channel.SetPaused(paused);
            playback.Channel.DuckVolume = gain;
            playback.Channel.ParamVolume = busVolumeState.Gain("SE_Common");
            playback.Channel.SetPan(Mathf.Sin(angle * Mathf.Deg2Rad));
            playback.Channel.Play(clip, false, 1f);
            StartWetSound("motion/" + slot, "SE_Common", clip, 0, gain);
            SoundStarted?.Invoke($"motion-se-{owner}-{slot}", clip, null, false, gain, 0f);
        }

        internal AudioClip PrepareMotionSound(int character, int dress, int material, SoundEffectTimeline.Keyframe key)
        {
            const string common = StoryMotionSe.CommonSheet;
            string defaultSheet = commonMotionSeDresses.Contains(dress) ? common : StoryMotionSe.CharacterSheet(character);
            string cue = StoryMotionSe.DynamicCueName(key.Type, dress, material);
            var clip = ResolveMotionSound(defaultSheet, cue);
            if (!clip && defaultSheet != common)
                clip = ResolveMotionSound(common, cue);
            if (!clip && !string.IsNullOrEmpty(key.DefaultCueName))
            {
                cue = key.DefaultCueName;
                string sheet = cue.StartsWith("snd_sfx_mo_", StringComparison.Ordinal) ? common :
                    key.UseCueNameAsSheetName ? cue : defaultSheet;
                clip = ResolveMotionSound(sheet, cue);
            }
            return clip;
        }

        private AudioClip ResolveMotionSound(string sheet, string cue)
        {
            if (string.IsNullOrEmpty(cue))
                return null;
            string path = "sound/s/" + sheet.ToLowerInvariant();
            string identity = path + "/" + cue + "/once";
            if (clips.TryGetValue(identity, out var cached))
                return cached;
            if (missingMotionSeCues.Contains(identity))
                return null;
            if (!UmaViewerMain.Instance.AbList.TryGetValue(path + ".acb", out var bank))
            {
                missingMotionSeCues.Add(identity);
                return null;
            }
            if (linkedMotionSounds.TryGetValue(identity, out var linked)) return linked;
            try
            {
                using var stream = File.OpenRead(bank.FilePath);
                if (!LiveVoiceCueResolver.TryResolveCueId(stream, cue, out int cueId, out _))
                {
                    missingMotionSeCues.Add(identity);
                    return null;
                }
                if (LiveVoiceCueResolver.TryGetOutsideCue(stream, cueId, out string target, out int targetId))
                {
                    var clip = ResolveLinkedMotionSound(target, targetId);
                    linkedMotionSounds.Add(identity, clip);
                    return clip;
                }
                return ResolveSound("s", sheet, cue, false, out _);
            }
            catch (InvalidDataException exception)
            {
                missingMotionSeCues.Add(identity);
                Debug.LogWarning($"Story motion cue {identity}: {exception.Message}");
                return null;
            }
        }

        private AudioClip ResolveLinkedMotionSound(string sheet, int cueId)
        {
            for (int depth = 0; depth < 8; depth++)
            {
                string path = "sound/s/" + sheet.ToLowerInvariant();
                string key = path + "/id/" + cueId;
                if (clips.TryGetValue(key, out var cached)) return cached;
                if (!UmaViewerMain.Instance.AbList.TryGetValue(path + ".acb", out var entry))
                    throw new InvalidDataException("Missing linked motion bank: " + path);
                using var stream = File.OpenRead(entry.FilePath);
                if (!LiveVoiceCueResolver.TryResolveWaveId(stream, cueId, out int waveId, out bool streaming, out string error))
                {
                    if (LiveVoiceCueResolver.TryGetOutsideCue(stream, cueId, out sheet, out cueId)) continue;
                    throw new InvalidDataException(key + ": " + error);
                }
                stream.Position = 0;
                if (!LiveVoiceCueResolver.TryResolveCueVolume(stream, cueId, out float gain, out error))
                    throw new InvalidDataException(key + ": " + error);
                stream.Position = 0;
                using var acb = new AcbReader(stream);
                using var bank = streaming
                    ? new AwbReader(File.OpenRead(UmaViewerMain.Instance.AbList[path + ".awb"].FilePath))
                    : acb.GetAwb();
                var clip = GachaPreviewAudio.DecodeWave(bank, waveId, key, null, gain);
                clips.Add(key, clip);
                PrepareWetWave(clip);
                return clip;
            }
            throw new InvalidDataException("Cyclic motion sound reference: " + sheet);
        }

        internal void UpdateMotionSounds(int owner, string path, float gain, float angle)
        {
            foreach (var playback in motionSounds)
                if (playback.Owner == owner && (path == null || playback.Path == path) && playback.Channel.IsPlaying)
                {
                    playback.Channel.DuckVolume = gain;
                    playback.Channel.SetPan(Mathf.Sin(angle * Mathf.Deg2Rad));
                }
        }

        internal void StopMotionSounds()
        {
            for (int slot = 0; slot < motionSounds.Count; slot++)
            {
                motionSounds[slot].Channel.Stop();
                wetMixer?.Stop("motion/" + slot);
            }
        }
    }
}
