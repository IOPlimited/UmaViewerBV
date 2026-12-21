using System;
using UnityEngine;
using static Gallop.CutIn.Cutt.CutInTimelineWorkSheet;
using Object = UnityEngine.Object;

namespace Gallop
{
    // TrainingFootSmokeController uses the body clip clock and two fixed
    // model-space emitters. Both legs use the same interval in training.
    internal sealed class TrainingFootSmoke
    {
        internal readonly FootSmokeKey[] Keys;
        private readonly ParticleSystem[] emitters = new ParticleSystem[2];
        private float previousPhase, lastTrigger;
        internal int Step { get; private set; } = -1;

        internal static string PathFor(int type, int weather)
        {
            if (type == 0) return null;
            string surface = type switch {
                1 => "turf", 2 => "dirt", 3 => "slope", 4 => "beach",
                _ => throw new InvalidOperationException($"Unknown training foot effect: {type}")
            };
            return $"3d/effect/training/pfb_eff_tra_{surface}_01_{(weather is 1 or 2 ? "01" : "02")}";
        }

        internal TrainingFootSmoke(GameObject prefab, Transform model, FootSmokeKey[] keys, Color? probe)
        {
            Keys = keys;
            var properties = new MaterialPropertyBlock();
            for (int i = 0; i < emitters.Length; ++i)
            {
                // The loader keeps the actor inactive during binding. Resolve the
                // active particle root before parenting, as the wet turf prefab
                // also contains an inactive top_rain_turf_old before the live one.
                var effect = Object.Instantiate(prefab);
                var emitter = effect.GetComponentInChildren<ParticleSystem>();
                effect.transform.SetParent(model, false);
                if (!emitter) throw new InvalidOperationException($"Missing training particles: {prefab.name}");
                GachaCutInLoader.SetLayer(effect);
                effect.transform.localPosition = new Vector3(i == 0 ? -.1f : .1f, 0, 0);
                if (probe.HasValue)
                    foreach (var renderer in effect.GetComponentsInChildren<ParticleSystemRenderer>(true))
                    {
                        renderer.GetPropertyBlock(properties);
                        properties.SetColor("_LightProbeColor", probe.Value);
                        renderer.SetPropertyBlock(properties);
                    }
                emitters[i] = emitter;
                emitter.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                GachaCutInPlayer.KeepTrainingParticleSeeds(emitter.GetComponentsInChildren<ParticleSystem>(true));
            }
        }

        internal void Reset()
        {
            Step = -1;
            previousPhase = lastTrigger = 0f;
            foreach (var emitter in emitters)
                emitter.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        internal void Advance(FootSmokeKey key, float phase, bool visible)
        {
            Step++;
            // AddModelComponent enables the controller on creation. Sheets
            // without any timing key retain the constructor's 0.5s interval.
            float interval = key?._smokeTiming ?? .5f;
            bool trigger = false;
            if (visible && (key?._playSmoke ?? true) && interval > 0f)
            {
                if (phase < previousPhase) lastTrigger = 0f;
                previousPhase = phase;
                trigger = phase + .000001f >= lastTrigger + interval;
                if (trigger) lastTrigger += interval;
            }
            foreach (var emitter in emitters)
            {
                if (emitter.IsAlive(true))
                    emitter.Simulate(GachaCutInPlayer.PlaybackStep, true, false, false);
                if (trigger)
                {
                    emitter.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    emitter.Play(true);
                    emitter.Simulate(.0001f, true, false, false);
                }
            }
        }
    }
}
