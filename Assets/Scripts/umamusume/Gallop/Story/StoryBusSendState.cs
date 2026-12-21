using System;
using System.Collections.Generic;

namespace Gallop
{
    internal sealed class StoryBusSendState
    {
        [Serializable]
        internal sealed class Send
        {
            public string bus;
            public string destination;
            public float level;
        }

        [Serializable]
        internal sealed class Preset
        {
            public string name;
            public int slot;
            public int fadeOutMs;
            public int fadeOutCurve;
            public int fadeInMs;
            public int fadeInCurve;
            public Volume[] volumes;
            public int effectPriority;
            public int effectFadeOutMs;
            public int effectFadeOutCurve;
            public int effectFadeInMs;
            public int effectFadeInCurve;
            public Send[] effects;
        }

        [Serializable]
        internal sealed class Volume
        {
            public string bus;
            public float? decibels;
            public bool mute;
            public float initial = 1f;

            public float Gain => mute || !decibels.HasValue ? 0f :
                System.Math.Min(1f, (float)System.Math.Pow(10, decibels.Value / 20f));
        }

        private enum Phase
        {
            Enable, Enabling, Hold, Disable, Disabling
        }

        private sealed class Entry
        {
            public readonly Preset Preset;
            public Phase Phase;
            public float Elapsed;
            public int Priority;

            public Entry(Preset preset, int priority)
            {
                Preset = preset;
                Priority = priority;
            }
        }

        private sealed class Route
        {
            public float Level;
            public float From;
            public float Elapsed;
            public float Target;
            public int Priority;
            public bool PriorityMuted;
            public bool FinishedRelease;
            public Phase Phase;
            public Preset LastTransition;

            public void Begin(Phase phase)
            {
                Phase = phase;
                From = Level;
                Elapsed = 0f;
            }
        }

        private readonly List<Entry> entries = new List<Entry>();
        private readonly Dictionary<(string Bus, string Destination), Route> routes =
            new Dictionary<(string, string), Route>();
        private readonly List<(string Bus, string Destination)> finished =
            new List<(string, string)>();

        public void Set(Preset preset, bool enable, int overridePriority)
        {
            if (preset?.effects == null || preset.effects.Length == 0)
                return;
            int priority = overridePriority > 0 ? overridePriority : preset.effectPriority;
            var entry = entries.Find(value => value.Preset == preset);
            if (entry == null)
            {
                if (enable)
                    entries.Add(new Entry(preset, priority));
                return;
            }
            if (enable && entry.Phase != Phase.Enable && entry.Phase != Phase.Enabling)
            {
                entry.Priority = priority;
                entry.Phase = Phase.Enable;
                entry.Elapsed = 0f;
            }
            else if (!enable && entry.Phase < Phase.Disable)
            {
                entry.Phase = Phase.Disable;
                entry.Elapsed = 0f;
            }
        }

        public void Advance(float seconds, Action<string, string, float> apply)
        {
            int priority = 0;
            foreach (var route in routes.Values)
            {
                route.Priority = -1;
                route.Target = 0f;
            }
            foreach (var entry in entries)
            {
                bool releasing = entry.Phase >= Phase.Disable;
                foreach (var send in entry.Preset.effects)
                {
                    var key = (send.bus, send.destination);
                    if (!routes.TryGetValue(key, out var route))
                    {
                        route = new Route { Priority = -1 };
                        routes.Add(key, route);
                        Configure(route, entry.Preset, Phase.Enabling);
                        Merge(route, entry.Priority, send.level);
                        priority = System.Math.Max(priority, entry.Priority);
                        continue;
                    }
                    if (entry.Phase == Phase.Enable || entry.Phase == Phase.Disable)
                        Configure(route, entry.Preset, releasing ? Phase.Disabling : Phase.Enabling);
                    if (!releasing)
                    {
                        Merge(route, entry.Priority, send.level);
                        priority = System.Math.Max(priority, entry.Priority);
                    }
                }
                if (entry.Phase == Phase.Hold)
                    continue;
                entry.Elapsed += seconds;
                if (releasing)
                    entry.Phase = Phase.Disabling;
                else
                    entry.Phase = entry.Elapsed >= entry.Preset.effectFadeOutMs * .001f ? Phase.Hold : Phase.Enabling;
            }

            foreach (var pair in routes)
            {
                var route = pair.Value;
                bool suppressed = route.Priority != priority;
                if (suppressed)
                {
                    route.Elapsed += seconds;
                    if (System.Math.Abs(route.Level) <= 1e-6f)
                    {
                        FinishFade(route, route.LastTransition.effectFadeInMs * .001f);
                        if (route.FinishedRelease && route.Priority < 0)
                            finished.Add(pair.Key);
                        continue;
                    }
                    if (!route.PriorityMuted)
                    {
                        route.PriorityMuted = true;
                        route.FinishedRelease = false;
                        route.Begin(Phase.Disabling);
                    }
                }
                else
                {
                    if (route.Phase == Phase.Hold)
                        continue;
                    if (route.PriorityMuted)
                    {
                        route.PriorityMuted = false;
                        route.FinishedRelease = false;
                        route.Begin(Phase.Enabling);
                    }
                    route.Elapsed += seconds;
                }

                bool release = suppressed || route.Phase == Phase.Disabling;
                var preset = route.LastTransition;
                float duration = (release ? preset.effectFadeInMs : preset.effectFadeOutMs) * .001f;
                float target = suppressed ? 0f : route.Target;
                route.Level = Fade(route.From, target, route.Elapsed, duration,
                    release ? preset.effectFadeInCurve : preset.effectFadeOutCurve);
                if (!string.IsNullOrEmpty(pair.Key.Bus) && !string.IsNullOrEmpty(pair.Key.Destination))
                    apply(pair.Key.Bus, pair.Key.Destination, route.Level);
                FinishFade(route, duration);
                if (route.FinishedRelease && route.Priority < 0)
                    finished.Add(pair.Key);
            }
            foreach (var key in finished)
                routes.Remove(key);
            finished.Clear();
            entries.RemoveAll(entry => entry.Phase == Phase.Disabling &&
                entry.Elapsed >= entry.Preset.effectFadeInMs * .001f);
        }

        private static void Configure(Route route, Preset preset, Phase phase)
        {
            route.LastTransition = preset;
            route.Begin(phase);
        }

        private static void Merge(Route route, int priority, float level)
        {
            if (priority < route.Priority)
                return;
            route.Priority = priority;
            route.Target = level;
        }

        private static void FinishFade(Route route, float duration)
        {
            if (route.Elapsed < duration)
                return;
            if (route.Phase == Phase.Enabling)
                route.Phase = Phase.Hold;
            else if (route.Phase == Phase.Disabling)
                route.FinishedRelease = true;
        }

        internal static float Fade(float from, float target, float elapsed, float duration, int curve)
        {
            if (duration < 1e-6f || elapsed >= duration)
                return target;
            if (elapsed <= 0f)
                return from;
            float time = elapsed / duration;
            float inverse = 1f - time;
            float weight;
            switch (curve)
            {
                case 1: weight = time * time * time; break;
                case 2: weight = 1f - inverse * inverse * inverse; break;
                case 3: weight = time < .5f ? 4f * time * time * time : 1f - 4f * inverse * inverse * inverse; break;
                case 4: weight = (float)System.Math.Pow(2, 10f * (time - 1f)); break;
                case 5: weight = 1f - (float)System.Math.Pow(2, -10f * time); break;
                case 6: weight = time < .5f
                    ? .5f * (float)System.Math.Pow(2, 20f * time - 10f)
                    : 1f - .5f * (float)System.Math.Pow(2, 10f - 20f * time); break;
                default: weight = time; break;
            }
            return from + (target - from) * weight;
        }

        public void Clear()
        {
            entries.Clear();
            routes.Clear();
            finished.Clear();
        }
    }
}
