using System;
using UnityEngine;

namespace Cute.Cri
{
    // JP Cute.Cri.FaderCore, driven explicitly instead of UpdateDispatcher.
    // PlayerVolumeFader.StopWithVolumeFade uses this volume envelope, rather
    // than CRI's real-time AttachFader API.
    internal sealed class FaderCore : IDisposable
    {
        internal enum FadeStatus { Idle, Starting, Running, Ending, Complete }
        internal FadeStatus Status { get; private set; }
        internal bool Pause { get; set; }
        internal float ElapsedValue { get; private set; }
        private float from, to, duration, elapsed;
        private int curve;
        private Func<float> getter;
        private Action<float> setter;
        private Action startCallback, endCallback;

        internal void Do(float from, float to, float duration, Func<float> getter, Action<float> setter,
            Action startCallback = null, Action endCallback = null, int curve = 0)
        {
            if (getter == null || setter == null) { Status = FadeStatus.Idle; return; }
            this.from = from; this.to = to; this.duration = duration;
            this.getter = getter; this.setter = setter;
            this.startCallback = startCallback; this.endCallback = endCallback;
            this.curve = curve;
            elapsed = ElapsedValue = 0f;
            Status = FadeStatus.Starting;
        }

        internal void FastUpdate(float delta)
        {
            switch (Status)
            {
                case FadeStatus.Starting:
                    var start = startCallback; startCallback = null; start?.Invoke();
                    setter(from);
                    Status = FadeStatus.Running;
                    return;
                case FadeStatus.Running:
                    if (duration <= 0f)
                    {
                        ElapsedValue = to; setter(to); Status = FadeStatus.Ending;
                        return;
                    }
                    if (Pause) return;
                    ElapsedValue = Mathf.Lerp(from, to, EvaluateCurve(elapsed / duration, curve));
                    setter(ElapsedValue);
                    elapsed += delta < .1f ? delta : 1f / 60f;
                    float value = getter();
                    if (from > to ? value <= to : value >= to) Status = FadeStatus.Ending;
                    return;
                case FadeStatus.Ending:
                    var end = endCallback; endCallback = null; end?.Invoke();
                    Status = FadeStatus.Complete;
                    return;
            }
        }

        internal void Kill()
        {
            startCallback = endCallback = null;
            Status = FadeStatus.Idle;
        }

        public void Dispose() => Kill();

        internal static float EvaluateCurve(float progress, int curve)
        {
            float value = Mathf.Clamp01(progress);
            float inverse = 1f - value;
            switch (curve)
            {
                case 1: return value * value * value;
                case 2: return 1f - inverse * inverse * inverse;
                case 3: return value < .5f ? 4f * value * value * value : 1f - 4f * inverse * inverse * inverse;
                case 4: return value <= 0f ? 0f : (float)Math.Pow(2d, 10d * (value - 1f));
                case 5: return value >= 1f ? 1f : 1f - (float)Math.Pow(2d, -10d * value);
                case 6: return value <= 0f ? 0f : value >= 1f ? 1f : value < .5f
                    ? .5f * (float)Math.Pow(2d, 10d * (2f * value - 1f))
                    : 1f - .5f * (float)Math.Pow(2d, 10d * (1f - 2f * value));
                default: return value;
            }
        }
    }
}
