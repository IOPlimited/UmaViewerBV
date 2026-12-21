using UnityEngine;
using Key = Gallop.StoryRaceTypes.CourseCharacterMotionParam;

namespace Gallop
{
    // JP UpdateCharacterMotion shares one incoming-key weight across speed,
    // run blend, and (when the target matches) motion cancellation.
    internal readonly struct StoryRaceMotionSample
    {
        internal readonly Key Current;
        internal readonly Key Next;
        internal readonly float Weight;
        internal readonly float Speed;
        internal readonly float RunBlend;

        internal StoryRaceMotionSample(StoryRaceTrack<Key> track, float frame, StoryRaceReplayMotion replay = null)
        {
            int index = track.LastIndex(frame);
            Current = track.At(index);
            Next = track.At(index + 1);
            Weight = Current == null || Next == null ? 0f : StoryRaceInterpolation.Evaluate(frame,
                Current._startDistance, Next._startDistance, Next.InterpolationType, Next.InterpolationCurve);
            if (replay != null && UsesReplay(Current))
            {
                (Speed, RunBlend) = replay.At(frame);
                return;
            }
            float speed = Current?.runMotionSpeed ?? 0f;
            float blend = Current?.runBlendRate ?? 0f;
            Speed = Mathf.Max(0f, Mathf.Lerp(speed, Next?.runMotionSpeed ?? speed, Weight));
            RunBlend = Mathf.Lerp(blend, Next?.runBlendRate ?? blend, Weight);
        }

        // Both JP model paths check isRunMotion before dispatching PlayOneShot.
        internal static bool UsesReplay(Key key) => key?.isRunMotion == false;
        internal static AnimationClip OneShot(Key key) => key?.isRunMotion == true ? key.specialMotion : null;
        internal static int RunState(Key key) =>
            key == null || OneShot(key) ? 0 : key.isRunMotion ? key.runMotionId : 9;
        internal static bool IsStart(Key key) => RunState(key) == 8;
        internal static bool IsOverrun(Key key) => RunState(key) == 10;

        private static int OneShotStart(StoryRaceTrack<Key> track, int index)
        {
            while (index > 0 && !track.At(index).IsUpdatePlayFrame &&
                OneShot(track.At(index)) == OneShot(track.At(index - 1))) --index;
            return index;
        }

        // PlayFrame belongs to PlayOneShot. RunBlend keeps its clock across
        // speed and weight keys until the actor actually changes state.
        internal static float ClipTime(StoryRaceTrack<Key> track, StoryRacePlayback playback, float frame,
            float startExitTime, out int runEntry, out float overrunRequest, out float finishRequest,
            StoryRaceReplayMotion replay = null)
        {
            int last = track.LastIndex(frame);
            int state = RunState(track.At(last));
            int first = state == 0 ? OneShotStart(track, last) : last;
            if (state != 0)
                while (first > 0 && RunState(track.At(first - 1)) == state) --first;
            runEntry = state == 9 ? first : -1;

            float time = state != 0 ? 0f : track.At(first).PlayFrame / 30f;
            overrunRequest = finishRequest = float.PositiveInfinity;
            int finish = first;
            if (state == 11)
                while (IsOverrun(track.At(first - 1))) --first;
            int request = first;
            if (state == 10 || state == 11)
                while (RunState(track.At(first - 1)) == 9) --first;
            // StartGo can have already crossed into RunBlend before the first
            // explicit RunBlend key. Keep that phase when the state is unchanged.
            if (startExitTime > 0f && RunState(track.At(first)) == 9 && IsStart(track.At(first - 1)))
            {
                int start = first - 1;
                while (IsStart(track.At(start - 1))) --start;
                float elapsed = Elapsed(track, playback, start, first - 1, track.At(first)._startDistance);
                time = Mathf.Max(0f, elapsed - startExitTime);
            }
            if (first < request)
            {
                time += Elapsed(track, playback, first, request - 1, track.At(request)._startDistance, replay);
                first = request;
            }
            if (IsOverrun(track.At(request))) overrunRequest = time;
            if (state == 11 && request < finish)
            {
                time += Elapsed(track, playback, request, finish - 1, track.At(finish)._startDistance);
                finishRequest = time;
                first = finish;
            }
            return time + Elapsed(track, playback, first, last, frame, replay);
        }

        internal static float OneShotEndTime(StoryRaceTrack<Key> track, StoryRacePlayback playback, int runEntry)
        {
            int first = OneShotStart(track, runEntry - 1);
            return track.At(first).PlayFrame / 30f +
                Elapsed(track, playback, first, runEntry - 1, track.At(runEntry)._startDistance);
        }

        private static float Elapsed(StoryRaceTrack<Key> track, StoryRacePlayback playback, int first, int last,
            float frame, StoryRaceReplayMotion replay = null)
        {
            double time = 0d;
            for (int i = first; i <= last; i++)
            {
                var key = track.At(i);
                var next = track.At(i + 1);
                float cursor = key._startDistance;
                float end = i == last ? frame : next._startDistance;
                bool simulated = replay != null && UsesReplay(key);
                bool ramp = !simulated && next?.InterpolationType > 0 && next.runMotionSpeed != key.runMotionSpeed;
                float rate = Mathf.Max(0f, key.runMotionSpeed);
                while (cursor < end)
                {
                    // JP 430a70b accumulates the sampled speed per tick. At
                    // a key boundary 430a66a finishes the old key at its last rate.
                    float stop = ramp || simulated ? Mathf.Min(cursor + 1f, end) : end;
                    if (simulated) rate = replay.At(cursor).speed;
                    if (ramp && stop < next._startDistance)
                        rate = new StoryRaceMotionSample(track, stop).Speed;
                    float seconds = key.IsMotionTimescaleDisabled
                        ? (stop - cursor) / 30f : playback.ScaledSeconds(cursor, stop);
                    time += rate * seconds;
                    cursor = stop;
                }
            }
            return (float)time;
        }

        internal void ApplyWind(CySpringController spring, ref CySpringWindParam interpolated, bool runner)
        {
            if (!spring) return;
            spring.WindPowerRate = runner && (Current?.isRunMotion == true || UsesReplay(Current))
                ? Mathf.Clamp01(RunBlend) : 1f;
            // EndWind returns to the movement-driven profile. SetHasWindAll
            // independently decides whether that profile is actually active.
            bool custom = Current?.IsEnableWind == true && Current.WindParam != null;
            spring.SetHasWindAll(custom || Current?.IsEnableRaceWind == true);
            if (!custom)
            {
                spring.EndWind();
                return;
            }

            var wind = Current.WindParam;
            if (Next?.InterpolationType > 0 && Next.WindParam != null)
            {
                interpolated ??= new CySpringWindParam();
                CySpringWindParam.SetInterp(wind, Next.WindParam, interpolated, Weight);
                wind = interpolated;
            }
            spring.BeginWind(wind);
        }
    }
}
