using System;
using System.Collections.Generic;

namespace Gallop
{
    internal sealed class StoryBusVolumeState
    {
        private enum Phase { Enable, Enabling, Hold, Disable, Disabling }

        private sealed class Entry
        {
            public StoryBusSendState.Preset Preset;
            public Phase State;
            public float Time;
        }

        private sealed class Bus
        {
            public readonly Dictionary<int, float> Slots = new Dictionary<int, float>();
            public float Current = 1f, From = 1f, Time, Duration;
            public int Curve;
            public Phase State;

            public void Merge(int slot, float gain)
            {
                if (Slots.TryGetValue(slot, out float previous))
                    gain = System.Math.Min(gain, previous);
                Slots[slot] = gain;
            }

            public float Target()
            {
                float gain = 1f;
                foreach (float value in Slots.Values)
                    gain *= value;
                return gain;
            }

            public void Begin(Phase phase, int milliseconds, int curve)
            {
                State = phase;
                From = Current;
                Duration = milliseconds * .001f;
                Curve = curve;
            }
        }

        private readonly List<Entry> entries = new List<Entry>();
        private readonly Dictionary<string, Bus> buses = new Dictionary<string, Bus>(StringComparer.Ordinal);

        public void Set(StoryBusSendState.Preset preset, bool enable)
        {
            if (preset?.volumes == null || preset.volumes.Length == 0)
                return;
            var entry = entries.Find(item => item.Preset == preset);
            if (entry == null)
            {
                if (enable) entries.Add(new Entry { Preset = preset });
                return;
            }
            if (enable && (entry.State == Phase.Hold || entry.State >= Phase.Disable))
            {
                entry.State = Phase.Enable;
                entry.Time = 0f;
            }
            else if (!enable && entry.State < Phase.Disable)
            {
                entry.State = Phase.Disable;
                entry.Time = 0f;
            }
        }

        public float Gain(string bus) => buses.TryGetValue(bus, out var value) ? value.Current : 1f;

        public void Advance(float seconds)
        {
            foreach (var bus in buses.Values) bus.Slots.Clear();
            foreach (var entry in entries)
            {
                var preset = entry.Preset;
                bool release = entry.State >= Phase.Disable;
                if (entry.State != Phase.Hold)
                    entry.Time += seconds;
                foreach (var volume in preset.volumes)
                {
                    if (string.IsNullOrEmpty(volume.bus)) continue;
                    if (!buses.TryGetValue(volume.bus, out var bus))
                    {
                        bus = new Bus();
                        buses.Add(volume.bus, bus);
                        bus.Begin(Phase.Enabling, preset.fadeOutMs, preset.fadeOutCurve);
                    }
                    if (entry.State == Phase.Enable)
                        bus.Begin(Phase.Enabling, preset.fadeOutMs, preset.fadeOutCurve);
                    else if (entry.State == Phase.Disable)
                        bus.Begin(Phase.Disabling, preset.fadeInMs, preset.fadeInCurve);
                    bus.Time = entry.Time;
                    bus.Merge(preset.slot, release ? volume.initial : volume.Gain);
                }
                if (release) entry.State = Phase.Disabling;
                else if (entry.State != Phase.Hold)
                    entry.State = entry.Time >= preset.fadeOutMs * .001f ? Phase.Hold : Phase.Enabling;
            }
            foreach (var bus in buses.Values)
            {
                if (bus.State == Phase.Hold)
                    continue;
                bus.Current = StoryBusSendState.Fade(bus.From, bus.Target(), bus.Time, bus.Duration, bus.Curve);
                if (bus.Time >= bus.Duration)
                    bus.State = Phase.Hold;
            }
            entries.RemoveAll(entry => entry.State == Phase.Disabling &&
                entry.Time >= entry.Preset.fadeInMs * .001f);
        }

        public void Clear()
        {
            entries.Clear();
            buses.Clear();
        }
    }
}
