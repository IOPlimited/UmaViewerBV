using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineAudio
    {
        // These two action banks target the Voice category and have no waveform.
        private static bool IsVoiceWallover(string cue) =>
            string.Equals(cue, "snd_sfx_story_Actioncue_VoiceWallover_play", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(cue, "snd_sfx_story_Actioncue_VoiceWallover_stop", StringComparison.OrdinalIgnoreCase);

        private sealed class BgmBus : BgmGain
        {
            public string Key;
            public string Sheet;
            public string Cue;
            public bool Stopping;
            public int Slot;
        }

        private class BgmGain
        {
            public float Volume = 1f;
            public float From = 1f;
            public float Target = 1f;
            public float Remaining;
            public float Duration;

            private int curve;

            public void Fade(float target, int milliseconds, int fadeCurve)
            {
                curve = fadeCurve;
                From = Volume;
                Target = target;
                Duration = Remaining = milliseconds / 1000f;
                if (Remaining <= 0f)
                    Volume = target;
            }

            public void Advance(float deltaTime)
            {
                if (Remaining <= 0f)
                    return;
                Remaining = Mathf.Max(0f, Remaining - deltaTime);
                Volume = Mathf.Lerp(From, Target, Cute.Cri.FaderCore.EvaluateCurve(1f - Remaining / Duration, curve));
            }
        }

        private readonly Dictionary<string, GachaPreviewAudio.Channel> sounds = new Dictionary<string, GachaPreviewAudio.Channel>();
        private readonly Dictionary<int, BgmBus> bgmBuses = new Dictionary<int, BgmBus>();
        private readonly List<(int Group, StoryTimelineClipData Clip)> bgmKeys = new List<(int, StoryTimelineClipData)>();
        private int nextBgmKey;
        private readonly List<(int Group, StoryTimelineClipData Clip)> loopSeKeys = new List<(int, StoryTimelineClipData)>();
        private readonly Dictionary<int, float> loopSeVolumes = new Dictionary<int, float>();
        private readonly HashSet<int> stoppingLoopSe = new HashSet<int>();
        private int nextLoopSeKey;
        private const int StandardBgm = -1;
        private uint bgmControl;
        private float bgmValue;
        private readonly Dictionary<(string, string, uint), AnimationCurve> bgmPitchCurves = new Dictionary<(string, string, uint), AnimationCurve>();
        private readonly HashSet<StoryTimelineClipData> startedSounds = new HashSet<StoryTimelineClipData>();
        private StoryTimelineTypes.StoryTimelineBlockData soundBlock;
        private int soundBlockStart, wipeStopFrame = -1;
        private readonly Dictionary<StoryTimelineObjectControlClipData, (string Sheet, string Cue, bool Loop)> objectSounds =
            new Dictionary<StoryTimelineObjectControlClipData, (string, string, bool)>();

        internal IEnumerable<string> ObjectSoundPaths(StoryTimelineData timeline)
        {
            Dictionary<string, (string Sheet, string Cue, bool Loop)> effects = null;
            var index = UmaViewerMain.Instance.AbList;
            foreach (var key in StoryTimelineScene.ObjectKeys(timeline))
            {
                if (!key.Clip.IsAutoPlaySe || !index.ContainsKey(key.Path)) continue;
                effects ??= UmaDatabaseController.Instance.ReadStoryObjectSounds();
                if (!effects.TryGetValue(Path.GetFileName(key.Path), out var sound)) continue;
                objectSounds[key.Clip] = sound;
                string path = "sound/s/" + sound.Sheet.ToLowerInvariant();
                yield return path + ".acb";
                if (index.ContainsKey(path + ".awb")) yield return path + ".awb";
            }
        }

        private readonly Dictionary<string, List<LoopLayer>> objectLayers = new Dictionary<string, List<LoopLayer>>();
        private readonly Dictionary<string, float> activeObjectCues = new Dictionary<string, float>();
        private float objectCueBus = 1f;
        private static bool NeedsObjectSequence(string cue) =>
            cue == "snd_sfx_story_Rain_Effect" || cue == "snd_sfx_story_Arrow";

        internal void PrepareObjectSounds()
        {
            foreach (var sound in objectSounds.Values.Distinct())
            {
                if (wetMixer != null && NeedsObjectSequence(sound.Cue))
                    PrepareNativeSequenceCue("s", sound.Sheet, sound.Cue);
                else if (sound.Cue == "snd_sfx_story_Arrow")
                {
                    // The two streaming notes loop independently despite loop_set=0.
                    var layers = new List<LoopLayer>();
                    string path = "sound/s/" + sound.Sheet.ToLowerInvariant();
                    using var acb = File.OpenRead(UmaViewerMain.Instance.AbList[path + ".acb"].FilePath);
                    float gain = ReadCueGain(acb, sound.Cue, path);
                    acb.Position = 0;
                    foreach (var note in GachaPreviewAudio.ReadParallelNotes(acb, sound.Cue, true))
                    {
                        var layer = new StoryEnvironmentCue.Layer(sound.Sheet, note.WaveId, true, gain);
                        layers.Add(DecodeLoopLayer(layer, sound.Cue, layers.Count, note.Delay));
                    }
                    objectLayers.Add(sound.Cue, layers);
                }
                else if (sound.Cue == "snd_sfx_story_Rain_Effect")
                {
                    var rainLayers = new List<LoopLayer>();
                    foreach (var layer in StoryEnvironmentCue.Resolve(sound.Sheet, sound.Cue, controlId: 1006))
                        rainLayers.Add(DecodeLoopLayer(layer, sound.Cue, rainLayers.Count));
                    if (rainLayers.Count == 0 || rainLayers.Any(layer => layer.Curve == null))
                        throw new InvalidDataException("Missing RainEffect AISAC layers in " + sound.Sheet);
                    objectLayers.Add(sound.Cue, rainLayers);
                }
                else if (!sound.Loop)
                    ResolveSound("s", sound.Sheet, sound.Cue, false, out _, parallelEffect: true);
            }
        }

        internal bool PlayObjectSound(StoryTimelineTypes.StoryTimelineObjectControlTrackData head, StoryTimelineObjectControlClipData clip)
        {
            if (!objectSounds.TryGetValue(clip, out var sound)) return false;
            string key = "object/" + head.GroupIndex;
            float? control = null;
            if (head.Category == 2 && head.IsRain && sound.Cue == "snd_sfx_story_Rain_Effect")
            {
                // JP PlaySe sets RainEffect once, independent of Story_Loop_SE.
                int id = head.RefType == 0 ? head.ObjectId : clip.ObjectId;
                control = id == 1 ? .6f : id == 2 ? .3f : id == 3 ? 1f :
                    throw new InvalidDataException("Unknown Story rain effect " + id);
            }
            if (wetMixer != null && NeedsObjectSequence(sound.Cue))
            {
                wetMixer.PlayCue(key, "sound/s/" + sound.Sheet.ToLowerInvariant(), sound.Cue, 0,
                    clip.Volume * busVolumeState.Gain("SE_Common"), control);
                activeObjectCues[key] = clip.Volume;
            }
            else if (objectLayers.TryGetValue(sound.Cue, out var layers))
            {
                for (int i = 0; i < layers.Count; i++)
                {
                    var layer = layers[i];
                    PlaySoundClips(LoopPart(key, i), layer.Clip, layer.Intro, true, clip.Volume,
                        0f, 0f, layer.Gain(control ?? 0f), clip.Pan3dAngle);
                }
            }
            else
                PlaySound(key, "s", sound.Sheet, sound.Cue, sound.Loop, clip.Volume, 0f, 0f, panAngle: clip.Pan3dAngle);
            return true;
        }

        internal void StopObjectSound(int group, StoryTimelineObjectControlClipData clip)
        {
            string key = "object/" + group;
            if (activeObjectCues.Remove(key))
            {
                wetMixer?.StopCue(key, .4f);
                return;
            }
            int count = objectLayers.TryGetValue(objectSounds[clip].Cue, out var layers) ? layers.Count : 1;
            for (int i = 0; i < count; i++) StopSound(LoopPart(key, i), .4f);
        }

        public event Action<string, AudioClip, AudioClip, bool, float, float> SoundStarted;
        public event Action<string, float> SoundStopped;

        public void EnterBlock(StoryTimelineTypes.StoryTimelineBlockData block, int startFrame = 0)
        {
            if (startFrame <= soundBlockStart || startFrame >= wipeStopFrame)
                StopTimedWipe();
            soundBlockStart = startFrame;
            soundBlock = block;
            startedSounds.Clear();
            bgmKeys.Clear();
            bgmKeys.AddRange(BgmKeys(block).OrderBy(key => key.Clip.StartFrame));
            nextBgmKey = 0;
            loopSeKeys.Clear();
            if (block.LoopSeTrackList != null)
                foreach (var track in block.LoopSeTrackList.Where(track => track.Enable && track.ClipList != null))
                    foreach (var clip in track.ClipList.OfType<StoryTimelineLoopSeClipData>().Where(clip => clip && clip.IsEnableClip))
                        loopSeKeys.Add((track.GroupIndex, clip));
            if (block.LoopSeVolumeTrackList != null)
                foreach (var track in block.LoopSeVolumeTrackList.Where(track => track.Enable && track.ClipList != null))
                    foreach (var clip in track.ClipList.OfType<StoryTimelineLoopSeVolumeClipData>().Where(clip => clip && clip.IsEnableClip))
                        loopSeKeys.Add((track.GroupIndex, clip));
            var ordered = loopSeKeys.OrderBy(key => key.Clip.StartFrame).ToArray();
            loopSeKeys.Clear();
            loopSeKeys.AddRange(ordered);
            nextLoopSeKey = 0;
        }

        internal static IEnumerable<(int Group, StoryTimelineClipData Clip)> BgmKeys(StoryTimelineTypes.StoryTimelineBlockData block)
        {
            if (block.BgmTrack?.Enable == true && block.BgmTrack.ClipList != null)
                foreach (var clip in block.BgmTrack.ClipList.OfType<StoryTimelineBgmClipData>())
                    if (clip && clip.IsEnableClip)
                        yield return (StandardBgm, clip);
            if (block.DspBgmTrackList != null)
                foreach (var track in block.DspBgmTrackList)
                    if (track.Enable && track.ClipList != null)
                        foreach (var clip in track.ClipList.OfType<StoryTimelineDspBgmClipData>())
                            if (clip && clip.IsEnableClip)
                                yield return (track.GroupIndex, clip);
            if (block.DspBgmVolumeTrackList != null)
                foreach (var track in block.DspBgmVolumeTrackList)
                    if (track.Enable && track.ClipList != null)
                        foreach (var clip in track.ClipList.OfType<StoryTimelineDspBgmVolumeClipData>())
                            if (clip && clip.IsEnableClip)
                                yield return (track.GroupIndex, clip);
        }

        private static bool HasWipeSound(StoryTimelineWipeClipData clip) =>
            clip && clip.IsEnableClip && clip.PlaySe && !string.IsNullOrEmpty(clip.SheetName) && !string.IsNullOrEmpty(clip.SeName);

        internal void StopTimedWipe()
        {
            if (wipeStopFrame < 0) return;
            wipeStopFrame = -1;
            wetMixer?.Stop("wipe");
            StopSound("wipe", 0f);
        }

        public void SampleSounds(float frame, bool autoPlay = false, bool highSpeed = false)
        {
            SampleBusParam(frame);
            SampleMonologue(frame);
            SampleEnvironment(frame);
            SampleLoopAisac(frame);
            SampleBgmAisac(frame);
            while (nextBgmKey < bgmKeys.Count && bgmKeys[nextBgmKey].Clip.StartFrame <= frame)
            {
                var key = bgmKeys[nextBgmKey++];
                if (!bgmBuses.TryGetValue(key.Group, out var bus))
                    bgmBuses.Add(key.Group, bus = new BgmBus());
                if (key.Clip is StoryTimelineDspBgmVolumeClipData volume)
                {
                    bus.Fade(volume.Volume, volume.FadeDurationMilliseconds, volume.FadeCurveId);
                    ApplyBgmVolume(key.Group, bus);
                }
                else
                {
                    var music = (StoryTimelineBgmClipDataBase)key.Clip;
                    SampleBgm(key.Group, bus, music, autoPlay, highSpeed);
                    // JP applies the selector even when the start was skipped (same cue or no name).
                    if (music.IsPlay && music.IsChangeSelectorEnabled && !bus.Stopping &&
                        bus.Key != null && selectorFades.ContainsKey(bus.Key))
                        wetMixer.SetBgmSelector(bus.Key, music.SelectorLabel);
                }
            }
            var seTrack = soundBlock.SeTrack;
            var selectedSe = seTrack?.Enable == true
                ? StoryTimelineActor.Latest<StoryTimelineSeClipData>(seTrack.ClipList, frame) : null;
            if (selectedSe && startedSounds.Add(selectedSe))
            {
                string key = "se/" + selectedSe.CueName;
                if (IsVoiceWallover(selectedSe.CueName))
                {
                    if (!nativeVoice)
                        Debug.LogWarning($"[Story] {selectedSe.CueName} CRI Voice action 未实现，已跳过");
                    else if (selectedSe.IsStop)
                        wetMixer.StopCue(key, selectedSe.FadeOutTime);
                    else
                    {
                        string sheet = string.IsNullOrEmpty(selectedSe.SheetName) ? selectedSe.CueName : selectedSe.SheetName;
                        wetMixer.PlayCue(key, "sound/s/" + sheet.ToLowerInvariant(), selectedSe.CueName,
                            selectedSe.SeStartTimeOffset, selectedSe.Volume);
                    }
                }
                else if (selectedSe.IsStop)
                    StopSound(key, selectedSe.FadeOutTime, selectedSe.FadeCurveId);
                else if (!string.IsNullOrEmpty(selectedSe.CueName))
                    PlaySound(key, "s", selectedSe.SheetName, selectedSe.CueName, false, selectedSe.Volume, selectedSe.SeStartTimeOffset,
                        selectedSe.FadeInTime, panAngle: selectedSe.Pan3dAngle,
                        pitch: new SePitch(selectedSe.IsEditPitchDetail, selectedSe.Pitch, selectedSe.TimeStretch, selectedSe.PitchShift));
            }
            if (wipeStopFrame >= 0 && soundBlockStart + frame >= wipeStopFrame)
                StopTimedWipe();
            if (soundBlock.WipeTrack?.Enable == true)
                foreach (var clip in Due<StoryTimelineWipeClipData>(soundBlock.WipeTrack.ClipList, frame))
                {
                    if (!HasWipeSound(clip)) continue;
                    int end = clip.StartFrame + clip.ClipLength;
                    if (clip.AutoStopSe && frame >= end) continue;
                    // Only the current cue owns the shared wipe channel and its deadline.
                    wipeStopFrame = clip.AutoStopSe ? soundBlockStart + end : -1;
                    PlaySound("wipe", "s", clip.SheetName, clip.SeName, false, 1f, 0f, 0f);
                }
            while (nextLoopSeKey < loopSeKeys.Count && loopSeKeys[nextLoopSeKey].Clip.StartFrame <= frame)
            {
                var item = loopSeKeys[nextLoopSeKey++];
                string key = "loop/" + item.Group;
                if (item.Clip is StoryTimelineLoopSeVolumeClipData volume)
                {
                    loopSeVolumes[item.Group] = volume.Volume;
                    if (!stoppingLoopSe.Contains(item.Group))
                        foreach (string part in LoopKeys(key))
                            if (sounds.TryGetValue(part, out var channel) && channel.IsPlaying)
                                channel.Fade(volume.Volume, volume.FadeDurationMilliseconds, false, volume.FadeCurveId);
                }
                else
                {
                    var clip = (StoryTimelineLoopSeClipData)item.Clip;
                    if (clip.IsStop)
                    {
                        foreach (string part in LoopKeys(key)) StopSound(part, clip.FadeOutTime, clip.FadeCurveId);
                        stoppingLoopSe.Add(item.Group);
                    }
                    else if (!string.IsNullOrEmpty(clip.CueName))
                    {
                        stoppingLoopSe.Remove(item.Group);
                        PlayLoop(key, clip, loopSeVolumes.TryGetValue(item.Group, out float saved) ? saved : clip.Volume);
                    }
                }
            }
            if (soundBlock.BgmVolumeTrack?.Enable == true && bgmBuses.TryGetValue(StandardBgm, out var standard))
                foreach (var clip in Due<StoryTimelineBgmVolumeClipData>(soundBlock.BgmVolumeTrack.ClipList, frame))
                {
                    standard.Fade(clip.Volume, clip.FadeDurationMilliseconds, clip.FadeCurveId);
                    ApplyBgmVolume(StandardBgm, standard);
                }
        }

        private void SampleBgmAisac(float frame)
        {
            var track = soundBlock.BgmAisacTrack;
            if (track?.Enable != true || track.ClipList == null) return;
            var current = StoryTimelineActor.Latest<StoryTimelineBgmAisacClipData>(track.ClipList, frame);
            if (!current) return;
            bgmControl = current.AisacControlId;
            bgmValue = current.AisacControlValue;
            if (current.Lerp == 1)
            {
                StoryTimelineBgmAisacClipData next = null;
                foreach (var item in track.ClipList)
                    if (item is StoryTimelineBgmAisacClipData candidate && candidate.IsEnableClip && candidate.StartFrame > current.StartFrame &&
                        (!next || candidate.StartFrame < next.StartFrame)) next = candidate;
                if (next) bgmValue = Mathf.Lerp(bgmValue, next.AisacControlValue, Mathf.InverseLerp(current.StartFrame, next.StartFrame, frame));
            }
            if (!bgmBuses.TryGetValue(StandardBgm, out var standard) || standard.Stopping || standard.Key == null) return;
            if (selectorFades.ContainsKey(standard.Key))
                wetMixer.SetCueControl(standard.Key, bgmControl, bgmValue);
            else if (sounds.TryGetValue(standard.Key, out var channel) && channel.IsPlaying)
                ApplyBgmPitch(channel);
        }

        private void ApplyBgmPitch(GachaPreviewAudio.Channel channel)
        {
            AnimationCurve curve = null;
            if (!bgmBuses.TryGetValue(StandardBgm, out var bus)) return;
            var bgmSheet = bus.Sheet;
            var bgmCue = bus.Cue;
            var identity = (bgmSheet, bgmCue, bgmControl);
            if (bgmControl > 0 && !string.IsNullOrEmpty(bgmCue) && !bgmPitchCurves.TryGetValue(identity, out curve))
                bgmPitchCurves.Add(identity, curve = StoryBgmPitch.Load(bgmSheet, bgmCue, bgmControl));
            channel.SetRate(curve == null ? 1f : Mathf.Pow(2f, curve.Evaluate(bgmValue) / 1200f));
        }

        private static string BgmKey(int group, int slot) => group == StandardBgm
            ? (slot == 0 ? "bgm" : "bgm/alternate") : $"bgm/dsp/{group}/{slot}";

        private void ApplyBgmVolume(int group, BgmBus bus, float deltaTime = 0f)
        {
            for (int slot = 0; slot < 2; slot++)
            {
                string key = BgmKey(group, slot);
                if (selectorFades.TryGetValue(key, out var fade))
                {
                    if (wetMixer.CueFading(key) || wetMixer.CueStatus(key) == 3) continue;
                    fade.Advance(deltaTime);
                    wetMixer.SetCueGain(key, fade.Volume * bus.Volume * busVolumeState.Gain(SoundBus(key)));
                }
                else if (sounds.TryGetValue(key, out var channel))
                    channel.DuckVolume = bus.Volume;
            }
        }

        private const float FastBgmFade = 2f / StoryTimelinePlayback.FramesPerSecond;

        private void SampleBgm(int group, BgmBus bus, StoryTimelineBgmClipDataBase clip, bool autoPlay, bool highSpeed)
        {
            if (!clip.IsPlay)
            {
                if (bus.Key != null && !bus.Stopping)
                    StopBgm(bus, highSpeed ? FastBgmFade : clip.FadeOutTime, clip.FadeCurveId);
                return;
            }
            if (string.IsNullOrEmpty(clip.Cue) || string.IsNullOrEmpty(clip.Sheet))
                return;
            if (!bus.Stopping && bus.Sheet == clip.Sheet && bus.Cue == clip.Cue && PlayingBgm(bus))
                return;

            bool single = clip.IsPlaySingleModeBgm;
            bool crossfade = (single || !clip.ForceIgnoreAutoCrossFade && !(autoPlay && clip.IgnoreAutoCrossFade)) &&
                bgmBuses.Values.Any(PlayingBgm);
            if (crossfade)
            {
                foreach (var other in bgmBuses.Values)
                    if (PlayingBgm(other))
                        StopBgm(other, single ? .5f : highSpeed ? FastBgmFade : 3f, clip.FadeCurveId);
            }
            if (bus.Stopping && PlayingBgm(bus))
                bus.Slot = 1 - bus.Slot;
            bus.Key = BgmKey(group, bus.Slot);
            bus.Sheet = clip.Sheet;
            bus.Cue = clip.Cue;
            bus.Stopping = false;
            StartBgm(bus, clip, single ? 0f : highSpeed ? FastBgmFade : crossfade ? 3f : clip.FadeInTime);
        }

        private IEnumerable<T> Due<T>(List<StoryTimelineClipData> sequence, float frame) where T : StoryTimelineClipData =>
            sequence?.OfType<T>().Where(clip => clip && clip.IsEnableClip && clip.StartFrame <= frame && startedSounds.Add(clip))
                .OrderBy(clip => clip.StartFrame) ?? Enumerable.Empty<T>();

        internal System.Collections.IEnumerator PrepareTimelineSounds(StoryTimelineData timeline, Action<int, int, string> progress = null)
        {
            var cues = new HashSet<(string Folder, string Sheet, string Cue, bool Loop)>();
            foreach (var block in timeline.BlockList)
            {
                foreach (var clip in block.SeTrack?.ClipList?.OfType<StoryTimelineSeClipData>() ?? Enumerable.Empty<StoryTimelineSeClipData>())
                    if (clip && clip.IsEnableClip && !clip.IsStop && !string.IsNullOrEmpty(clip.CueName)) cues.Add(("s", clip.SheetName, clip.CueName, false));
                if (block.WipeTrack?.Enable == true && block.WipeTrack.ClipList != null)
                    foreach (var clip in block.WipeTrack.ClipList.OfType<StoryTimelineWipeClipData>())
                        if (HasWipeSound(clip)) cues.Add(("s", clip.SheetName, clip.SeName, false));
            }
            int done = 0;
            foreach (var cue in cues)
            {
                progress?.Invoke(done++, cues.Count, cue.Cue);
                if (cue.Folder != "s" || !IsVoiceWallover(cue.Cue))
                    ResolveSound(cue.Folder, cue.Sheet, cue.Cue, cue.Loop, out _);
                else if (nativeVoice)
                    PrepareNativeSequenceCue(cue.Folder, cue.Sheet, cue.Cue);
                yield return null;
            }

            // Build the few stretched variants during loading, never on a timeline tick.
            foreach (var block in timeline.BlockList)
            {
                if (block.SeTrack?.Enable == true && block.SeTrack.ClipList != null)
                    foreach (var key in block.SeTrack.ClipList.OfType<StoryTimelineSeClipData>())
                    {
                        if (!key || !key.IsEnableClip || key.IsStop || string.IsNullOrEmpty(key.CueName) || IsVoiceWallover(key.CueName)) continue;
                        var pitch = new SePitch(key.IsEditPitchDetail, key.Pitch, key.TimeStretch, key.PitchShift);
                        if (!pitch.NeedsPcm) continue;
                        TuneSound(ResolveSound("s", key.SheetName, key.CueName, false, out _), pitch);
                        yield return null;
                    }
                if (block.LoopSeTrackList == null) continue;
                foreach (var track in block.LoopSeTrackList)
                {
                    if (!track.Enable || track.ClipList == null) continue;
                    foreach (var key in track.ClipList.OfType<StoryTimelineLoopSeClipData>())
                    {
                        if (!key || !key.IsEnableClip || key.IsStop || string.IsNullOrEmpty(key.CueName)) continue;
                        var pitch = new SePitch(key.IsEditPitchDetail, key.Pitch, key.TimeStretch, key.PitchShift);
                        if (!pitch.NeedsPcm) continue;
                        var layers = ResolveLoopLayers(key);
                        if (layers.Count == 0)
                        {
                            TuneSound(ResolveSound("s", key.SheetName, key.CueName, true, out var intro), pitch);
                            TuneSound(intro, pitch);
                        }
                        foreach (var layer in layers)
                        {
                            TuneSound(layer.Clip, pitch);
                            TuneSound(layer.Intro, pitch);
                        }
                        yield return null;
                    }
                }
            }
        }

        internal void PlayBgm(string sheet, string cue)
        {
            bgmBuses[StandardBgm] = new BgmBus { Key = "bgm", Sheet = sheet, Cue = cue };
            PlaySound("bgm", "b", sheet, cue, true, 1f, 0f, 0f);
        }

        // JP StoryChoiceButton.Open: 200000461; StoryChoiceController.ChoiceButton: 200000002.
        internal void PrepareChoiceSounds()
        {
            ResolveSound("s", "snd_sfx_story_000", "snd_sfx_talk_Choose_01", false, out _);
            var source = Resources.Load<AudioClip>("Story/ChoiceConfirm");
            if (!source) throw new InvalidDataException("Native Story choice confirmation audio is unavailable.");
            var clip = UnityEngine.Object.Instantiate(source);
            clip.name = "snd_sfx_UI_decide_m_01";
            clips.Add("choice/confirmation", clip);
        }

        internal void PlayChoiceSound(bool selected, int row = 0)
        {
            if (selected)
                PlaySoundClips("choice/select", clips["choice/confirmation"], null, false, 1f, 0f, 0f, 1f, 0f);
            else
                PlaySound("choice/open/" + row, "s", "snd_sfx_story_000", "snd_sfx_talk_Choose_01", false, 1f, 0f, 0f);
        }

        private AudioClip ResolveSound(string folder, string sheet, string cue, bool loop, out AudioClip introduction, bool parallelEffect = false)
        {
            string bank = string.IsNullOrEmpty(sheet) ? cue : sheet;
            string path = "sound/" + folder + "/" + bank.ToLowerInvariant();
            string identity = path + "/" + cue + (loop ? "/loop" : "/once");
            if (!clips.TryGetValue(identity, out var clip))
            {
                if (parallelEffect)
                {
                    var index = UmaViewerMain.Instance.AbList;
                    using var acb = File.OpenRead(index[path + ".acb"].FilePath);
                    clip = GachaPreviewAudio.DecodeParallelEffect(acb, cue,
                        index.TryGetValue(path + ".awb", out var awb) ? awb.FilePath : null);
                }
                else
                    clip = GachaPreviewAudio.Decode(path, cue, loop ? intro => clips[identity + "/intro"] = intro : (Action<AudioClip>)null);
                if (!clip)
                    throw new InvalidDataException("Story sound cue could not be decoded: " + identity);
                // CRI cue gain is authored separately from the timeline clip volume.
                if (UmaViewerMain.Instance.AbList.TryGetValue(path + ".acb", out var entry))
                {
                    using var stream = File.OpenRead(entry.FilePath);
                    float gain = ReadCueGain(stream, cue, identity);
                    ApplyCueGain(clip, gain);
                    if (clips.TryGetValue(identity + "/intro", out var intro)) ApplyCueGain(intro, gain);
                }
                clips.Add(identity, clip);
            }
            clips.TryGetValue(identity + "/intro", out introduction);
            PrepareWetWave(clip);
            return clip;
        }

        private static float ReadCueGain(Stream stream, string cue, string identity)
        {
            if (!Gallop.Live.LiveVoiceCueResolver.TryResolveCueId(stream, cue, out int cueId, out string error))
                throw new InvalidDataException("Story cue gain " + identity + ": " + error);
            stream.Position = 0;
            if (!Gallop.Live.LiveVoiceCueResolver.TryResolveCueVolume(stream, cueId, out float gain, out error))
                throw new InvalidDataException("Story cue gain " + identity + ": " + error);
            return gain;
        }

        private static void ApplyCueGain(AudioClip clip, float gain)
        {
            if (gain == 1f) return;
            var samples = new float[clip.samples * clip.channels];
            clip.GetData(samples, 0);
            for (int i = 0; i < samples.Length; i++) samples[i] *= gain;
            clip.SetData(samples, 0);
        }

        private void PlaySound(string key, string folder, string sheet, string cue, bool loop, float volume, float offset, float fade,
            float busVolume = 1f, float panAngle = 0f, SePitch pitch = default, int curve = 0)
        {
            var clip = ResolveSound(folder, sheet, cue, loop, out var introduction);
            PlaySoundClips(key, clip, introduction, loop, volume, offset, fade, busVolume, panAngle, pitch, curve);
        }

        private void PlaySoundClips(string key, AudioClip clip, AudioClip introduction, bool loop, float volume, float offset, float fade, float busVolume, float panAngle, SePitch pitch = default, int curve = 0)
        {
            if (!sounds.TryGetValue(key, out var channel))
            {
                var node = new GameObject("Story " + key);
                node.transform.SetParent(root, false);
                var source = node.AddComponent<AudioSource>();
                var introSource = node.AddComponent<AudioSource>();
                source.playOnAwake = introSource.playOnAwake = false;
                source.spatialBlend = introSource.spatialBlend = 0f;
                channel = new GachaPreviewAudio.Channel(source, introSource);
                channel.SetPaused(paused);
                sounds.Add(key, channel);
            }
            if (channel.IsPlaying)
                SoundStopped?.Invoke(key, 0f);
            channel.DuckVolume = busVolume;
            channel.ParamVolume = busVolumeState.Gain(SoundBus(key));
            channel.SetPan(Mathf.Sin(panAngle * Mathf.Deg2Rad));
            if (key == "bgm" || key == "bgm/alternate") ApplyBgmPitch(channel);
            else channel.SetRate(Mathf.Pow(2f, pitch.Cents / 1200f));
            if (pitch.NeedsPcm)
            {
                clip = TuneSound(clip, pitch);
                introduction = TuneSound(introduction, pitch);
                offset *= pitch.PcmRatio;
            }
            channel.Play(clip, loop, fade > 0f ? 0f : volume, introduction);
            if (offset > 0f)
                channel.Seek(offset);
            if (fade > 0f)
                channel.Fade(volume, Mathf.RoundToInt(fade * 1000), false, curve);
            if (!key.StartsWith("bgm", StringComparison.Ordinal) && !key.StartsWith("env/", StringComparison.Ordinal))
                StartWetSound(key, "SE_Common", clip, offset, channel.Source.volume, pitch.Cents);
            SoundStarted?.Invoke(key, clip, introduction, loop, volume * busVolume, offset);
        }

        private void StopSound(string key, float fade, int curve = 0)
        {
            if (sounds.TryGetValue(key, out var channel))
            {
                channel.Fade(0f, Mathf.RoundToInt(fade * 1000), true, curve);
                SoundStopped?.Invoke(key, fade);
            }
        }

        private void AdvanceSounds(float deltaTime)
        {
            foreach (var pair in bgmBuses)
            {
                pair.Value.Advance(deltaTime);
                ApplyBgmVolume(pair.Key, pair.Value, deltaTime);
            }
            foreach (var channel in sounds.Values)
                channel.Tick(deltaTime);
            if (wetMixer != null)
                foreach (var item in sounds)
                    if (!item.Value.IsPlaying)
                        wetMixer.Stop(item.Key);
                    else
                        wetMixer.SetGain(item.Key, item.Value.Source.volume);
            foreach (var sound in motionSounds)
                sound.Channel.Tick(deltaTime);
        }

        private void SynchronizeSounds()
        {
            foreach (var channel in sounds.Values)
                channel.Synchronize();
            foreach (var sound in motionSounds)
                sound.Channel.Synchronize();
        }

        private void PauseSounds(bool value)
        {
            foreach (var key in selectorFades.Keys)
                wetMixer.PauseCue(key, value);
            foreach (var channel in sounds.Values)
                channel.SetPaused(value);
            foreach (var sound in motionSounds)
                sound.Channel.SetPaused(value);
        }

        private void DisposeSounds()
        {
            foreach (var channel in sounds.Values)
            {
                channel.Stop();
                UnityEngine.Object.Destroy(channel.Source.gameObject);
            }
            sounds.Clear();
            foreach (var clip in tunedClips.Values) UnityEngine.Object.Destroy(clip);
            tunedClips.Clear();
            StopMotionSounds();
            foreach (var sound in motionSounds)
                UnityEngine.Object.Destroy(sound.Channel.Source.gameObject);
            motionSounds.Clear();
        }
    }
}
