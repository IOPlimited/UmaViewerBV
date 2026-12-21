using System.Linq;
using UnityEngine;

namespace Gallop
{
    internal sealed class StoryRaceFootSmoke
    {
        private static readonly int HeightId = Shader.PropertyToID("_Height");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private sealed class Leg
        {
            private readonly Transform toe, effect;
            private readonly ParticleSystem[] particles;
            private readonly ParticleSystemRenderer[] renderers;
            private int playedCycle = -1;

            internal Leg(Transform toe, Transform model, GameObject prefab)
            {
                this.toe = toe;
                effect = Object.Instantiate(prefab, model, false).transform;
                int layer = GraphicSettings.GetLayer(GraphicSettings.LayerIndex.LayerEFFECT);
                foreach (var node in effect.GetComponentsInChildren<Transform>(true))
                    node.gameObject.layer = layer;
                particles = effect.GetComponentsInChildren<ParticleSystem>(true);
                renderers = effect.GetComponentsInChildren<ParticleSystemRenderer>(true);
                particles[0].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            internal void SetHeight(float height, MaterialPropertyBlock properties)
            {
                foreach (var renderer in renderers)
                {
                    renderer.GetPropertyBlock(properties);
                    properties.SetFloat(HeightId, height);
                    renderer.SetPropertyBlock(properties);
                }
            }

            internal void SetProbeColor(Color color, MaterialPropertyBlock properties)
            {
                foreach (var renderer in renderers)
                {
                    renderer.GetPropertyBlock(properties);
                    properties.SetColor("_LightProbeColor", color);
                    renderer.SetPropertyBlock(properties);
                }
            }

            internal void SetVisible(bool visible, MaterialPropertyBlock properties)
            {
                foreach (var renderer in renderers)
                {
                    var material = renderer.sharedMaterial;
                    if (!material || !material.HasProperty(ColorId)) continue;
                    var color = material.GetColor(ColorId);
                    color.a = visible ? 1f : 0f;
                    renderer.GetPropertyBlock(properties);
                    properties.SetColor(ColorId, color);
                    renderer.SetPropertyBlock(properties);
                }
            }

            internal void Reset()
            {
                if (playedCycle < 0) return;
                particles[0].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                playedCycle = -1;
            }

            internal void SetSpeed(float speed)
            {
                foreach (var particle in particles)
                {
                    var main = particle.main;
                    main.simulationSpeed = speed;
                }
            }

            internal void Apply(int cycle, bool trigger, float ground)
            {
                var position = toe.position;
                position.y = ground;
                effect.position = position;
                if (!trigger || playedCycle == cycle) return;
                playedCycle = cycle;
                particles[0].Stop(true, ParticleSystemStopBehavior.StopEmitting);
                particles[0].Play(true);
            }
        }

        private readonly Transform model;
        private readonly Leg left, right;
        private readonly MaterialPropertyBlock properties = new();
        private bool visible = true;
        private bool updateInvisible;
        private float speed = -1f;
        private float groundHeight = float.NaN;
        private Color? probeColor;

        internal StoryRaceFootSmoke(GameObject prefab, Transform model)
        {
            this.model = model;
            var nodes = model.GetComponentsInChildren<Transform>(true);
            var l = nodes.FirstOrDefault(t => t.name == "Toe_L");
            var r = nodes.FirstOrDefault(t => t.name == "Toe_R");
            if (!l || !r) return;
            left = new Leg(l, model, prefab);
            right = new Leg(r, model, prefab);
        }

        internal void Reset()
        {
            left?.Reset();
            right?.Reset();
        }

        internal void SetProbeColor(Color color)
        {
            if (left == null || probeColor.HasValue && probeColor.Value.Equals(color)) return;
            left.SetProbeColor(color, properties);
            right.SetProbeColor(color, properties);
            probeColor = color;
        }

        internal void SetVisible(bool value, bool updateWhenHidden)
        {
            updateInvisible = updateWhenHidden;
            if (visible == value || left == null) return;
            visible = value;
            left.SetVisible(value, properties);
            right.SetVisible(value, properties);
        }

        internal void Apply(float normalizedTime, float timeScale)
        {
            if (left == null) return;
            if (!visible && !updateInvisible) timeScale = 0f;
            if (speed != timeScale)
            {
                speed = timeScale;
                left.SetSpeed(speed);
                right.SetSpeed(speed);
            }
            if (speed <= 0f) return;
            // RaceFootSmokeController.IsShouldPlay: RunBlend starts on the right.
            int loop = (int)normalizedTime;
            // RaceFootSmokeController uses the owner's local height for
            // GroundGallopFade and its world height for the emitter position.
            float height = model.localPosition.y;
            if (height != groundHeight)
            {
                left.SetHeight(height, properties);
                right.SetHeight(height, properties);
                groundHeight = height;
            }
            float ground = model.position.y;
            right.Apply(loop, true, ground);
            left.Apply(loop, normalizedTime - loop > .5f, ground);
        }
    }
}
