using System;
using System.Collections.Generic;
using Gallop.Live.Cutt;
using UnityEngine;
using DirtKey = Gallop.StoryRaceTypes.CourseCharacterDirtParam;

namespace Gallop
{
    // Per-model rates share one GraphicSettings palette, written in actor slot order.
    internal sealed class StoryRaceDirtController : IDisposable
    {
        private readonly List<(StoryRaceTrack<DirtKey> Track, LiveModelEmissiveSink Sink)> bindings = new();
        private LiveDirtGlobalSettings settings;
        private Color originalDirt, originalRim, originalToon;
        private bool active;

        internal void Bind(DirtKey[] keys, LiveModelEmissiveSink sink)
        {
            if (keys == null || keys.Length == 0 || !sink.HasDirtController) return;
            bindings.Add((new StoryRaceTrack<DirtKey>(keys, key => key._startDistance), sink));
        }

        internal void Sample(float frame)
        {
            bool any = false;
            foreach (var (track, sink) in bindings)
            {
                int index = track.LastIndex(frame);
                if (index < 0)
                {
                    if (active) sink.SetDirtRate(0f, 0f, 0f);
                    continue;
                }
                if (!active && !any)
                {
                    settings = GraphicSettings.DirtSettings;
                    if (settings != null)
                    {
                        originalDirt = settings.DirtColor;
                        originalRim = settings.RimSpecularColor;
                        originalToon = settings.ToonColor;
                    }
                }
                any = true;
                var key = track.At(index);
                var next = track.At(index + 1) ?? key;
                float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                    next._startDistance, next.InterpolationType, next.InterpolationCurve);
                // UpdateCharacterDirtTrack passes foot, lower, upper (B, G, R).
                sink.SetDirtParameter(Mathf.Lerp(key.DirtEnergyB, next.DirtEnergyB, t),
                    Mathf.Lerp(key.DirtEnergyG, next.DirtEnergyG, t),
                    Mathf.Lerp(key.DirtEnergyR, next.DirtEnergyR, t),
                    Color.Lerp(key.DirtColor, next.DirtColor, t),
                    Color.Lerp(key.DirtRimSpecularColor, next.DirtRimSpecularColor, t),
                    Color.Lerp(key.DirtToonColor, next.DirtToonColor, t));
            }
            if (!any && active) Restore();
            active = any;
        }

        private void Restore()
        {
            if (settings != null && settings == GraphicSettings.DirtSettings)
            {
                settings.SetColors(originalDirt, originalRim, originalToon);
                settings.UpdateDirtParameters();
            }
            settings = null;
            active = false;
        }

        public void Dispose()
        {
            Restore();
            bindings.Clear();
        }
    }
}
