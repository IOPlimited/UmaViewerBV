using System;
using UnityEngine;

namespace Gallop
{
    // Owns only the native performance clock. The scene consumes sampled frames;
    // it must not also advance this clock from Animator, FixedUpdate or Live.
    public sealed class StoryRacePlayback : IDisposable
    {
        public enum PlaybackState { Ready, Playing, Paused, Choice, Finished, Disposed }

        private readonly EpisodeCourseEventTable table;
        private readonly StoryRaceTrack<StoryRaceTypes.CourseChoiceParam> choices;
        private readonly StoryRaceTrack<StoryRaceTypes.CourseTimescaleParam> timescales;
        private int nextChoice;
        private double framePosition;
        public PlaybackState State { get; private set; }
        private PlaybackState resumeState;
        public float Time => (float)(framePosition / table.framePerSec);
        public float Frame => (float)framePosition;
        // RaceManagerStoryReplay advances the performance clock without this
        // multiplier. RaceEpisodeCameraEvent applies it to individual consumers.
        public float TimeScale => TimeScaleAt(Frame);
        internal float TimeScaleAt(float frame) => timescales.Current(frame)?.timescale ?? 1f;
        public double Duration => (double)table.courseDistance / table.framePerSec;
        public StoryRaceTypes.CourseChoiceParam PendingChoice { get; private set; }
        // RaceManagerStoryReplay holds its performance frame for both dialog
        // types. Only OpenDialog also pauses RaceTimeController.MainDelta;
        // OpenDialogPlayingLoop leaves the current component animations running.
        public bool MainRunning => State == PlaybackState.Playing ||
            State == PlaybackState.Choice && PendingChoice?.UseLoop == true;

        // previousFrame is -1 at the start, allowing frame-zero cues exactly once.
        // A seek is explicit: consumers restore sustained states without replaying
        // every transient sound, particle trigger or choice crossed by the seek.
        public event Action<float, float, bool> Sample;
        public event Action<PlaybackState> StateChanged;
        public event Action<int, StoryRaceTypes.CourseChoiceParam> ChoiceRequested;

        public StoryRacePlayback(EpisodeCourseEventTable table)
        {
            if (!table) throw new ArgumentNullException(nameof(table));
            if (table.framePerSec <= 0 || !Finite(table.courseDistance) || table.courseDistance <= 0f)
                throw new ArgumentException("StoryRace needs a positive frame rate and duration.", nameof(table));
            this.table = table;
            timescales = new StoryRaceTrack<StoryRaceTypes.CourseTimescaleParam>(
                table.timescaleParam, key => key._startDistance);
            choices = new StoryRaceTrack<StoryRaceTypes.CourseChoiceParam>(
                System.Array.FindAll(table.choiceParam ?? System.Array.Empty<StoryRaceTypes.CourseChoiceParam>(),
                    key => key?.WordArray?.Length > 0), key => key._startDistance);
        }

        public void Play()
        {
            ThrowIfDisposed();
            if (State == PlaybackState.Playing || State == PlaybackState.Choice) return;
            if (State == PlaybackState.Paused) { Resume(); return; }
            framePosition = 0d;
            nextChoice = 0;
            PendingChoice = null;
            ChangeState(PlaybackState.Playing);
            SetFrame(0d, -1f, false);
        }

        public void Advance(float delta)
        {
            ThrowIfDisposed();
            if (!Finite(delta) || delta < 0f) throw new ArgumentOutOfRangeException(nameof(delta));
            if (State != PlaybackState.Playing) return;
            // Convert the float delta to performance frames before accumulation.
            // Repeated 1f/30f seconds otherwise drift past exact keys and bypass
            // JP UpdateEffect's first-visible-frame step. Keep subframes intact.
            float deltaFrames = delta * table.framePerSec;
            SetFrame(System.Math.Min(table.courseDistance, framePosition + deltaFrames), Frame, false);
        }

        // A commercial resumes on a different event camera. Reset the old
        // pose and split time at the exact incoming keys, even on a fast tick.
        internal float? CameraStart { get; set; }
        internal void SampleCameraFace<T>(StoryRaceTrack<T> track, float previous, float frame,
            Action reset, Action<T> submit, Action<float> advance) where T : class
        {
            float cursor = previous;
            if (previous < CameraStart.Value)
            {
                reset();
                cursor = CameraStart.Value;
                submit(track.Current(cursor));
            }
            int last = track.LastIndex(frame);
            for (int i = track.LastIndex(cursor) + 1; i <= last; ++i)
            {
                float tick = track.Start(i);
                advance(FacialSeconds(cursor, tick));
                submit(track.At(i));
                cursor = tick;
            }
            advance(FacialSeconds(cursor, frame));
        }

        // Expression transitions use the performance clock, including slow-motion shots.
        internal float FacialSeconds(float startFrame, float endFrame)
            => Mathf.Max(0f, endFrame - startFrame) / table.framePerSec;

        // Restore a motion's elapsed time on seek without applying the final
        // multiplier to its entire history. Timescale keys are discrete holds.
        public float ScaledSeconds(float startFrame, float endFrame)
        {
            ThrowIfDisposed();
            if (!Finite(startFrame) || !Finite(endFrame)) throw new ArgumentOutOfRangeException();
            if (endFrame <= startFrame) return 0f;
            int index = timescales.LastIndex(startFrame);
            double frames = 0d;
            float cursor = startFrame;
            while (cursor < endFrame)
            {
                var next = timescales.At(index + 1);
                float end = next == null ? endFrame : System.Math.Min(endFrame, next._startDistance);
                frames += (end - cursor) * (double)(timescales.At(index)?.timescale ?? 1f);
                cursor = end;
                ++index;
            }
            return (float)(frames / table.framePerSec);
        }

        public void Pause()
        {
            ThrowIfDisposed();
            if (State != PlaybackState.Playing && State != PlaybackState.Choice) return;
            resumeState = State;
            ChangeState(PlaybackState.Paused);
        }

        public void Resume()
        {
            ThrowIfDisposed();
            if (State == PlaybackState.Paused) ChangeState(resumeState);
        }

        public void Seek(float seconds)
        {
            ThrowIfDisposed();
            if (!Finite(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            SeekFrame(seconds * table.framePerSec);
        }

        internal void SeekFrame(float frame)
        {
            float previous = Frame;
            framePosition = Mathf.Clamp(frame, 0f, table.courseDistance);
            PendingChoice = null;
            nextChoice = choices.LastIndex(Frame) + 1;
            var state = framePosition >= table.courseDistance ? PlaybackState.Finished :
                State == PlaybackState.Ready ? PlaybackState.Ready :
                State == PlaybackState.Paused ? PlaybackState.Paused : PlaybackState.Playing;
            resumeState = PlaybackState.Playing;
            ChangeState(state);
            Sample?.Invoke(previous, Frame, true);
        }

        public void ResolveChoice(int option)
        {
            ThrowIfDisposed();
            if (State != PlaybackState.Choice || PendingChoice == null)
                throw new InvalidOperationException("StoryRace is not waiting for a choice.");
            if (option < 0 || option >= (PendingChoice.WordArray?.Length ?? 0))
                throw new ArgumentOutOfRangeException(nameof(option));
            PendingChoice = null;
            ChangeState(PlaybackState.Playing);
        }

        private void SetFrame(double targetFrame, float previous, bool seek)
        {
            var choice = choices.At(nextChoice);
            if (!seek && choice != null && choice._startDistance <= targetFrame)
            {
                framePosition = choice._startDistance;
                PendingChoice = choice;
                int index = nextChoice++;
                ChangeState(PlaybackState.Choice);
                Sample?.Invoke(previous, Frame, false);
                ChoiceRequested?.Invoke(index, choice);
                return;
            }
            framePosition = targetFrame;
            Sample?.Invoke(previous, Frame, seek);
            if (framePosition >= table.courseDistance) ChangeState(PlaybackState.Finished);
        }

        private void ChangeState(PlaybackState state)
        {
            if (State == state) return;
            State = state;
            StateChanged?.Invoke(state);
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public void Dispose()
        {
            if (State == PlaybackState.Disposed) return;
            State = PlaybackState.Disposed;
            PendingChoice = null;
            Sample = null;
            StateChanged = null;
            ChoiceRequested = null;
        }

        private void ThrowIfDisposed()
        {
            if (State == PlaybackState.Disposed) throw new ObjectDisposedException(nameof(StoryRacePlayback));
        }
    }
}
