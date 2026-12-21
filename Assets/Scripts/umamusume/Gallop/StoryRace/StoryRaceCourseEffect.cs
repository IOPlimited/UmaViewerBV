using UnityEngine;

namespace Gallop
{
    // RaceViewBase.InitCourseEffectRace slots 1 and 2 share the course transform.
    // Slot 0 is camera weather and has a separate controller.
    internal sealed class StoryRaceCourseEffect
    {
        private readonly Transform parent;
        private readonly ParticleSystem[] particles;
        private readonly Animator[] animators;
        private bool ready;

        internal StoryRaceCourseEffect(StoryRaceResources owner, Transform course)
        {
            parent = new GameObject("Story race course effects").transform;
            parent.SetParent(course, false);
            foreach (var prefab in owner.CourseEffects)
                Object.Instantiate(prefab, parent, false);

            var light = owner.CourseEnvironment.DirectionalLightParam;
            if (light != null)
            {
                var properties = new MaterialPropertyBlock();
                properties.SetColor("_LightProbeColor", light.LightProbeColor);
                foreach (var renderer in parent.GetComponentsInChildren<Renderer>())
                    renderer.SetPropertyBlock(properties);
            }

            animators = BindAnimators(parent);
            particles = parent.GetComponentsInChildren<ParticleSystem>();
            float gravity = TimelineParticlePhysics.GravityModifierScale(Physics.gravity);
            for (int i = 0; i < particles.Length; ++i)
            {
                var particle = particles[i];
                particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = particle.main;
                main.playOnAwake = false;
                TimelineParticlePhysics.ScaleGravityModifier(main, gravity);
                // Replaying a seek must not reseed a waterfall or a patch of petals.
                if (particle.useAutoRandomSeed) particle.randomSeed = (uint)i + 1;
            }
        }

        internal void Sample(StoryRacePlayback playback, float previous, float frame, bool seek)
        {
            if (!parent.gameObject.activeInHierarchy)
            {
                ready = false;
                return;
            }
            bool reset = !ready || seek || previous < 0f || frame < previous;
            Step(playback.ScaledSeconds(reset ? 0f : previous, frame), reset);
            ready = true;
        }

        internal void Advance(float seconds)
        {
            if (ready && parent.gameObject.activeInHierarchy) Step(seconds, false);
        }

        internal static Animator[] BindAnimators(Transform root)
        {
            var result = root.GetComponentsInChildren<Animator>();
            foreach (var animator in result)
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.speed = 0f;
            }
            return result;
        }

        internal static void StepAnimators(Animator[] animators, float seconds, bool reset)
        {
            foreach (var animator in animators)
            {
                if (reset) animator.Rebind();
                animator.speed = 1f;
                animator.Update(seconds);
                animator.speed = 0f;
            }
        }

        private void Step(float seconds, bool reset)
        {
            if (!reset && seconds <= 0f) return;
            StepAnimators(animators, seconds, reset);
            foreach (var particle in particles)
                particle.Simulate(seconds, false, reset, false);
        }
    }
}
