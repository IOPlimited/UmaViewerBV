using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryRaceTrack<T> where T : class
    {
        private readonly T[] keys;
        private readonly float[] frames;
        public int Count => keys.Length;

        public StoryRaceTrack(T[] keys, Func<T, float> startFrame)
        {
            if (startFrame == null) throw new ArgumentNullException(nameof(startFrame));
            this.keys = keys == null ? Array.Empty<T>() : (T[])keys.Clone();
            frames = new float[this.keys.Length];
            for (int index = 0; index < this.keys.Length; ++index)
            {
                if (this.keys[index] == null) throw new ArgumentException("Null StoryRace key.", nameof(keys));
                float frame = startFrame(this.keys[index]);
                if (float.IsNaN(frame) || float.IsInfinity(frame) || index > 0 && frame < frames[index - 1])
                    throw new ArgumentException("StoryRace keys must be finite and ordered.", nameof(keys));
                frames[index] = frame;
            }
        }

        internal float Start(int index) => frames[index];
        public T At(int index) => index >= 0 && index < keys.Length ? keys[index] : null;

        // The native Sequence selects the last key at or before this frame.
        // Duplicate start frames are legal and preserve their serialized order.
        public int LastIndex(float frame)
        {
            int first = 0, last = frames.Length;
            while (first < last)
            {
                int middle = first + (last - first) / 2;
                if (frames[middle] <= frame) first = middle + 1;
                else last = middle;
            }
            return first - 1;
        }

        public T Current(float frame) => At(LastIndex(frame));

        // The episode event selects only the last key visible at each whole
        // frame. Rebuild that same sequence on seek without advancing hidden keys.
        internal IEnumerable<(float Frame, T Key)> WholeFrameHistory(float frame)
        {
            int last = LastIndex(Mathf.Floor(frame));
            for (int i = 0; i <= last; ++i)
            {
                float tick = Mathf.Ceil(frames[i]);
                if (i < last && frames[i + 1] <= tick) continue;
                yield return (tick, keys[i]);
            }
        }

        public void Crossed(float previousFrame, float frame, Action<int, T> action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (frame < previousFrame) return;
            int end = LastIndex(frame);
            for (int index = LastIndex(previousFrame) + 1; index <= end; ++index) action(index, keys[index]);
        }

        public static float RaceProgress(StoryRaceTypes.CourseRaceProgressParam key, float frame)
        {
            return key?.ProgressRate(frame) ?? 0f;
        }
    }
}
