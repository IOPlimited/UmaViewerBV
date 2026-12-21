using System;
using Gallop.Live.Cutt;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Gallop
{
    // RacePlayableAnimation state 1 uses the same run05/run02/run03 thresholds
    // as Live. The Animator remains the phase source for footfalls and shadows.
    internal sealed class StoryRaceRunMotion : IDisposable
    {
        private readonly PlayableGraph graph;
        private readonly AnimationMixerPlayable mixer;
        private readonly AnimationLayerMixerPlayable layers;
        private readonly AnimationClipPlayable farRun;
        private bool farEnabled;
        private readonly AnimationClipPlayable[] inputs = new AnimationClipPlayable[3];
        private readonly AnimationClipPlayable start;
        private AnimationClipPlayable previous;
        private float previousTime;
        internal const float RunBlendDuration = .2f;
        private readonly AnimationClipPlayable overrun;
        private readonly AnimationClipPlayable finishStart, finishLoop;
        private float overrunTime, finishTime;
        private readonly float exitTime, duration;
        internal float StartExitTime => exitTime;
        internal int State;
        internal float Blend;

        internal StoryRaceRunMotion(Animator animator, AnimationClip slow, AnimationClip normal, AnimationClip fast,
            AnimationClip startClip, AnimationClip overrunClip, AnimationClip finish, AnimationClip loop,
            AnimationClip farClip)
        {
            graph = PlayableGraph.Create("StoryRace RunBlend");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            bool hasFinish = overrunClip && finish && loop;
            mixer = AnimationMixerPlayable.Create(graph, hasFinish ? 7 : overrunClip ? 5 : startClip ? 4 : 3);
            Bind(0, slow);
            Bind(1, normal);
            Bind(2, fast);
            if (startClip)
            {
                start = AnimationClipPlayable.Create(graph, startClip);
                mixer.ConnectInput(3, start, 0);
                // JP StateConnect uses normalized exit times and durations in seconds.
                bool right = startClip.name.EndsWith("_R", StringComparison.OrdinalIgnoreCase);
                exitTime = startClip.length * (right ? .062502436f : .001093237f);
                duration = right ? .25f : .26637599f;
            }
            if (overrunClip)
            {
                overrun = AnimationClipPlayable.Create(graph, overrunClip);
                mixer.ConnectInput(4, overrun, 0);
            }
            if (hasFinish)
            {
                finishStart = AnimationClipPlayable.Create(graph, finish);
                finishLoop = AnimationClipPlayable.Create(graph, loop);
                mixer.ConnectInput(5, finishStart, 0);
                mixer.ConnectInput(6, finishLoop, 0);
            }
            var output = AnimationPlayableOutput.Create(graph, "RunBlend", animator);
            if (farClip)
            {
                layers = AnimationLayerMixerPlayable.Create(graph, 2);
                farRun = AnimationClipPlayable.Create(graph, farClip);
                layers.ConnectInput(0, mixer, 0, 1f);
                layers.ConnectInput(1, farRun, 0, 0f);
                layers.SetLayerAdditive(1, true);
                output.SetSourcePlayable(layers);
            }
            else output.SetSourcePlayable(mixer);
            graph.Play();
        }

        private void Bind(int index, AnimationClip clip)
        {
            inputs[index] = AnimationClipPlayable.Create(graph, clip);
            mixer.ConnectInput(index, inputs[index], 0);
        }

        internal void UpdateFarBlend(Camera camera, Transform model, bool disabled, bool cameraChanged)
        {
            if (!farRun.IsValid()) return;
            // JP samples the camera on a cut or a change of the disable flag.
            // A moving camera inside the same shot keeps the sampled amount.
            bool enable = !disabled && State == 9;
            if (farEnabled == enable && !cameraChanged) return;
            farEnabled = enable;
            float weight = 0f;
            if (enable)
            {
                float distance = Vector3.Distance(camera.transform.position, model.position);
                float height = 2f * distance * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
                weight = Mathf.Clamp01(height / 20f) * (.7f + .3f * Mathf.Clamp01(Blend));
            }
            layers.SetInputWeight(1, weight);
        }

        // JP keeps the outgoing PlayOneShot on a separate mixer input.
        // Reuse that port on a seek even if the previous clip changes.
        internal void BlendFrom(AnimationClip clip, float time)
        {
            if (previous.IsValid() && previous.GetAnimationClip() != clip)
            {
                int port = mixer.GetInputCount() - 1;
                mixer.DisconnectInput(port);
                graph.DestroyPlayable(previous);
                mixer.SetInputCount(port);
            }
            if (!clip) return;
            if (!previous.IsValid())
            {
                previous = AnimationClipPlayable.Create(graph, clip);
                mixer.AddInput(previous, 0, 0f);
            }
            previousTime = time;
        }

        internal void ReserveOverrun(float request, float finish)
        {
            // State 1 accepts a reservation for 5, but has no edge to 6.
            // A finish reservation before 5 begins replaces the pending one.
            float length = inputs[1].GetAnimationClip().length;
            overrunTime = (Mathf.Floor(request / length) + 1f) * length;
            if (finish < overrunTime) overrunTime = float.PositiveInfinity;
            finishTime = float.PositiveInfinity;
            if (finishStart.IsValid() && !float.IsPositiveInfinity(overrunTime))
            {
                float cycle = overrun.GetAnimationClip().length;
                finishTime = overrunTime + (Mathf.Floor((finish - overrunTime) / cycle) + 1f) * cycle;
            }
        }

        internal void Apply(float phase)
        {
            if (farEnabled) farRun.SetTime(phase * inputs[1].GetAnimationClip().length);
            LiveRunMotionRuntime.GetBlendMotionIndex(Blend, out int first, out int second, out float weight);
            float runWeight = 1f;
            if (previous.IsValid())
            {
                float elapsed = phase * inputs[1].GetAnimationClip().length;
                runWeight = Mathf.Clamp01(elapsed / RunBlendDuration);
                mixer.SetInputWeight(mixer.GetInputCount() - 1, 1f - runWeight);
                if (runWeight < 1f) previous.SetTime(previousTime + elapsed);
            }
            if (start.IsValid())
            {
                if (State == 8)
                {
                    float length = inputs[1].GetAnimationClip().length;
                    float elapsed = phase * length;
                    float runTime = Mathf.Max(0f, elapsed - exitTime);
                    runWeight = Mathf.Clamp01(runTime / duration);
                    if (runWeight < 1f) start.SetTime(elapsed);
                    phase = runTime / length;
                }
                mixer.SetInputWeight(3, State == 8 ? 1f - runWeight : 0f);
            }
            if (overrun.IsValid())
            {
                float time = phase * inputs[1].GetAnimationClip().length;
                float slowDown = Mathf.Clamp01((time - overrunTime) / 1.197073f);
                float finish = 0f;
                if (finishStart.IsValid())
                {
                    // 5 -> 6 at a cycle boundary, then 6 -> 7 at the
                    // authored normalized exit and loop entry offsets.
                    float elapsed = time - finishTime;
                    finish = Mathf.Clamp01(elapsed / .15370379f);
                    float sinceLoop = elapsed - finishStart.GetAnimationClip().length * .94818568f;
                    float loop = Mathf.Clamp01(sinceLoop / .063212506f);
                    mixer.SetInputWeight(5, finish * (1f - loop));
                    mixer.SetInputWeight(6, loop);
                    if (finish > 0f && loop < 1f) finishStart.SetTime(elapsed);
                    if (loop > 0f)
                    {
                        float length = finishLoop.GetAnimationClip().length;
                        finishLoop.SetTime((sinceLoop + .90077698f * length) % length);
                    }
                }
                runWeight *= (1f - slowDown) * (1f - finish);
                mixer.SetInputWeight(4, slowDown * (1f - finish));
                if (slowDown > 0f && finish < 1f)
                    overrun.SetTime((time - overrunTime) % overrun.GetAnimationClip().length);
            }
            float cycle = Mathf.Repeat(phase, 1f);
            for (int i = 0; i < inputs.Length; i++)
            {
                float amount = i == first ? 1f - weight : i == second ? weight : 0f;
                mixer.SetInputWeight(i, amount * runWeight);
                if (amount > 0f) inputs[i].SetTime(cycle * inputs[i].GetAnimationClip().length);
            }
            graph.Evaluate(0f);
        }

        public void Dispose()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
