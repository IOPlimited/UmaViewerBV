using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    // RaceEpisodeCameraEvent.AudioIndex: BGM, Voice, SE0, SE1, SE2.
    // Only the track adaptation lives here; Story owns all sound playback.
    internal sealed class StoryRaceAudio : IDisposable
    {
        private static readonly string[] Channels = { "bgm/race", "voice/race/track", "se/race/0", "se/race/1", "se/race/2" };
        private readonly StoryTimelineAudio audio;
        private readonly Transform audioRoot;
        private readonly string keepCue;
        internal bool KeepingSound { get; private set; }
        private readonly StoryRaceTrack<StoryRaceTypes.CourseAudioParam>[] tracks = new StoryRaceTrack<StoryRaceTypes.CourseAudioParam>[5];
        private readonly int[] selected = { -2, -2, -2, -2, -2 };
        private readonly HashSet<string> fades = new HashSet<string>();
        private readonly string sheet;
        private readonly bool hasChoices;
        private readonly float fps;
        private StoryRacePlayback.PlaybackState state;

        internal StoryRaceAudio(Transform parent, EpisodeCourseEventTable table, string sheet, string keepCue = null)
        {
            this.keepCue = keepCue;
            if (!string.IsNullOrEmpty(keepCue))
            {
                audioRoot = new GameObject("StoryRace retained audio").transform;
                audioRoot.SetParent(parent, false);
            }
            audio = new StoryTimelineAudio(audioRoot ? audioRoot : parent);
            this.sheet = sheet;
            hasChoices = table.choiceParam?.Any(k => k?.WordArray?.Length > 0) == true;
            fps = table.framePerSec;
            for (int i = 0; i < tracks.Length; ++i)
                tracks[i] = new StoryRaceTrack<StoryRaceTypes.CourseAudioParam>(
                    i < (table.audioParam?.Length ?? 0) ? table.audioParam[i]?.param : null, key => key._startDistance);
        }

        internal IEnumerator Prepare(IEnumerable<string> wordCues)
        {
            audio.InitializeSequenceAudio();
            if (hasChoices) audio.PrepareChoiceSounds();
            var cues = tracks.SelectMany(track => Enumerable.Range(0, track.Count).Select(i => track.At(i).cueName))
                .Concat(wordCues).Where(IsCue).Distinct(StringComparer.Ordinal);
            foreach (string cue in cues)
            {
                audio.PrepareSequenceCue("s", sheet, cue);
                yield return null;
            }
        }

        internal void PlayChoiceSound(bool selected, int row) => audio.PlayChoiceSound(selected, row);

        private static bool IsCue(string cue) => !string.IsNullOrEmpty(cue) && !IsStop(cue);
        private static bool IsStop(string cue) => string.Equals(cue, "stop", StringComparison.OrdinalIgnoreCase);
        private static string WordChannel(int index) => "voice/race/word/" + index;

        internal void Sample(float previousFrame, float frame, bool seek, StoryRacePlayback.PlaybackState playbackState)
        {
            if (playbackState == StoryRacePlayback.PlaybackState.Ready ||
                playbackState == StoryRacePlayback.PlaybackState.Finished ||
                playbackState == StoryRacePlayback.PlaybackState.Disposed)
            { SetState(playbackState); return; }

            bool restore = seek || previousFrame < 0f || frame < previousFrame;
            // A choice holds the performance frame, not the Cue playback clock.
            // Entry accounts for the last advancing interval here; subsequent
            // held frames use AdvanceChoice without retriggering any track key.
            audio.SetPaused(playbackState == StoryRacePlayback.PlaybackState.Paused);
            if (restore) Stop();
            else audio.Advance(Mathf.Max(0f, frame - previousFrame) / fps);

            // UpdateAudioSequence selects and starts cues on the event's whole
            // frame. The mixer above keeps advancing between those frames.
            frame = Mathf.Floor(frame);
            for (int i = 0; i < tracks.Length; ++i)
            {
                int index = tracks[i].LastIndex(frame);
                if (!restore && selected[i] == index) continue;
                int previousIndex = selected[i];
                selected[i] = index;
                string channel = Channels[i];
                var key = tracks[i].At(index);
                if (key == null) { audio.StopSequenceCue(channel); continue; }
                float elapsed = Mathf.Max(0f, frame - key._startDistance) / fps;
                string fadeChannel = Channels[i] + "/fade/" + index;
                bool continuedFade = !restore && previousIndex == index - 1 && IsStop(key.cueName) &&
                    audio.TryFadeSequenceCue(channel, fadeChannel, key.playPosition, elapsed);
                if (continuedFade) fades.Add(fadeChannel);
                else audio.StopSequenceCue(channel);
                if (IsStop(key.cueName))
                {
                    if (!restore && !continuedFade) RestoreFade(i, index, frame);
                }
                else if (IsCue(key.cueName))
                    audio.PlaySequenceCue(channel, "s", sheet, key.cueName, key.playPosition + elapsed);
                if (restore)
                    for (int j = 0; j <= index; ++j)
                        if (IsStop(tracks[i].At(j).cueName)) RestoreFade(i, j, frame);
            }
            audio.Synchronize();
            SetState(playbackState);
        }

        private void RestoreFade(int group, int index, float frame)
        {
            var key = tracks[group].At(index);
            var previous = tracks[group].At(index - 1);
            float elapsed = Mathf.Max(0f, frame - key._startDistance) / fps;
            if (key.playPosition <= elapsed || previous == null || !IsCue(previous.cueName)) return;
            // SoundManager.StopSe leaves the outgoing playback alive during its
            // fade. A new key can start on the next frame (020005132 BGM).
            string channel = Channels[group] + "/fade/" + index;
            fades.Add(channel);
            float offset = previous.playPosition + (key._startDistance - previous._startDistance) / fps;
            audio.PlaySequenceFade(channel, "s", sheet, previous.cueName, offset, key.playPosition, elapsed);
        }

        internal void PlayWord(int index, string cue, float elapsed)
        {
            string channel = WordChannel(index);
            audio.StopSequenceCue(channel);
            if (state == StoryRacePlayback.PlaybackState.Ready || state == StoryRacePlayback.PlaybackState.Finished ||
                state == StoryRacePlayback.PlaybackState.Disposed || !IsCue(cue)) return;
            audio.PlaySequenceCue(channel, "s", sheet, cue, elapsed);
        }

        internal void SetState(StoryRacePlayback.PlaybackState value)
        {
            state = value;
            if (value == StoryRacePlayback.PlaybackState.Finished && !string.IsNullOrEmpty(keepCue) &&
                tracks[0].At(selected[0])?.cueName == keepCue)
            {
                if (!KeepingSound) Stop(keepBgm: true);
                KeepingSound = true;
                audio.SetPaused(false);
                return;
            }
            if (value == StoryRacePlayback.PlaybackState.Ready || value == StoryRacePlayback.PlaybackState.Finished ||
                value == StoryRacePlayback.PlaybackState.Disposed) Stop();
            audio.SetPaused(value != StoryRacePlayback.PlaybackState.Playing &&
                value != StoryRacePlayback.PlaybackState.Choice);
        }

        internal void AdvanceChoice(float delta)
        {
            if (state != StoryRacePlayback.PlaybackState.Choice) return;
            // PauseRaceForChoice only changes RaceTimeController.MainDelta.
            // Native Cue playback and Cute.Cri faders continue in either dialog
            // mode; explicit PauseRace still pauses this owner through SetState.
            audio.Advance(delta);
            audio.Synchronize();
        }

        internal void Detach()
        {
            audioRoot.SetParent(null, false);
            audio.RetainSequenceAudio();
        }

        internal void AdvanceKeptSound(float delta)
        {
            audio.Advance(delta);
            audio.Synchronize();
        }

        internal bool StartLiveAction(UmaDatabaseEntry accompaniment) =>
            audio.StartSequenceAction(Channels[0], sheet, keepCue, accompaniment);
        internal long LiveActionTime => audio.SequenceActionTime(Channels[0]);
        internal bool OriginalCueEnded => audio.SequenceCueEnded(Channels[0]);

        private void Stop(bool keepBgm = false)
        {
            KeepingSound = false;
            for (int i = keepBgm ? 1 : 0; i < Channels.Length; ++i)
            { audio.StopSequenceCue(Channels[i]); selected[i] = -2; }
            for (int i = 0; i < 2; ++i) audio.StopSequenceCue(WordChannel(i));
            foreach (string channel in fades) audio.StopSequenceCue(channel);
            fades.Clear();
            if (!keepBgm) audio.ResetSequenceClock();
        }

        public void Dispose()
        {
            audio.Dispose();
            if (audioRoot) UnityEngine.Object.Destroy(audioRoot.gameObject);
        }
    }
}
