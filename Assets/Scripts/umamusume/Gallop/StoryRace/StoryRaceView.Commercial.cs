using System;
using System.Collections.Generic;
using UnityEngine;
using Kind = Gallop.ShaderManager.ShaderKinds;

namespace Gallop
{
    public sealed partial class StoryRaceView
    {
        private CommercialRace.Shot currentShot;
        private float appliedCameraFrame = -1f;
        private CameraKeyContainer.Target fixedTarget;
        private Vector3 relativeTarget;
        private Quaternion relativeRotation;
        private readonly Dictionary<Actor, List<(Material Material, Shader Original, Shader Dither)>> dither = new();
        private readonly HashSet<Actor> faded = new();

        private RenderPipeline.PostImageEffectFeature.Parameter cutPost;

        internal void BindCommercial(RenderTexture output, RenderPipeline.PostImageEffectFeature.Parameter post)
        {
            texture = output;
            cutPost = post;
        }

        internal void ShowCommercial(bool visible)
        {
            if (!visible)
            {
                currentShot = null;
                fixedTarget = null;
                resources.Playback.Pause();
                camera.enabled = false;
                foreach (var actor in actors) SetDither(actor, false);
            }
            SetVisible(visible);
        }

        internal void PauseCommercial(bool pause)
        {
            camera.enabled = !pause;
            if (pause) resources.Playback.Pause();
            else resources.Playback.Resume();
        }

        internal void SampleCommercial(float frame)
        {
            var clock = resources.Playback;
            var shot = resources.Commercial.At(frame);
            bool entering = shot != currentShot;
            float previous = entering ? -1 : clock.Frame;
            if (entering)
            {
                resources.Commercial.Enter(resources.ReplayData, frame);
                clock.CameraStart = shot.Start;
                currentShot = shot;
                appliedCameraFrame = -1f;
                fixedTarget = null;
                if (clock.State == StoryRacePlayback.PlaybackState.Ready) clock.Play();
                else clock.Resume();
            }
            clock.SeekFrame(frame);
            Sample(previous, frame, entering);
            springDelta = entering ? 0f : (frame - previous) / 30f;
        }

        private static float Keys<T>(List<T> list, float seconds, out T a, out T b) where T : CameraKeyContainer.Key
        {
            int index = 0;
            while (index + 1 < list.Count && list[index + 1].startTime <= seconds) ++index;
            a = list[index];
            b = index + 1 < list.Count ? list[index + 1] : a;
            return a == b ? 0 : StoryRaceInterpolation.Evaluate(seconds, a.startTime, b.startTime, a.interpolationType, null);
        }

        internal void FramePoster()
        {
            // The first LateUpdate can still see the standing pose. The narrow
            // finish camera must lock onto the sampled runner, after rig updates.
            var model = actorsBySlot[playerHorse].Model;
            var head = model.HeadBone.transform;
            var left = head.Find("Eye_target_locator_L");
            var right = head.Find("Eye_target_locator_R");
            var face = left && right ? Vector3.Lerp((left.position + right.position) * .5f, head.position, .25f) : head.position;
            var lens = camera.transform;
            lens.LookAt(face);
            // Leave room for the shoulders and keep both eyes between the captions.
            float distance = Vector3.Distance(lens.position, face);
            float halfHeight = distance * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
            lens.LookAt(face - lens.up * (.14f * halfHeight));
            // Some side views cross the infield rail or hedge. Keep the runner's
            // full reach in front of the face without drawing that foreground.
            camera.nearClipPlane = Mathf.Max(camera.nearClipPlane, distance - model.BodyScale);
        }

        private void ApplyCommercialCamera()
        {
            if (currentShot == null || !resources.Playback.MainRunning) return;
            float frame = resources.Playback.Frame;
            // Reapplying shake at the same time would feed the resulting
            // rotation back into itself on a zero-delta resume.
            if (frame == appliedCameraFrame) return;
            appliedCameraFrame = frame;
            float t = currentShot.Seconds(frame);
            var c = currentShot.Camera;
            var main = actorsBySlot[playerHorse];
            var root = main.Model.transform;
            float p = Keys(c.pivotKeyList, t, out var from, out var to);
            float q = Keys(c.targetKeyList, t, out var target, out var next);
            float f = Keys(c.fovKeyList, t, out var fov, out var nextFov);
            float angle = 0f;
            if (c.rollKeyList.Count > 0)
            {
                float r = Keys(c.rollKeyList, t, out var roll, out var nextRoll);
                angle = Mathf.Lerp(roll.roll, nextRoll.roll, r);
            }
            float scale = main.Model.BodyScale;
            var eye = root.position + root.rotation * (Vector3.Lerp(from.offset, to.offset, p) * scale);
            var origin = target.targetType == 1 ? main.Model.HeadBone.transform.position : root.position;
            // ApplyTarget freezes the relative layout on entry, and never blends
            // offsets across a change of target bone.
            if (fixedTarget != target)
            {
                fixedTarget = target;
                relativeTarget = origin - root.position;
                relativeRotation = root.rotation;
            }
            Vector3 offset = target.targetType == next.targetType ? Vector3.Lerp(target.offset, next.offset, q) : target.offset;
            offset *= scale;
            var aim = target.fixLayout ? root.position + relativeTarget + relativeRotation * offset : origin + root.rotation * offset;
            if (c.shakeKeyList.Count > 0)
            {
                // KeyframeCameraPlayer.ApplyShake reads the existing camera
                // rotation before LookAt and roll write this sample's rotation.
                var orientation = camera.transform.rotation;
                Keys(c.shakeKeyList, t, out var shake, out _);
                Vector3 Noise(float frequency, float scale)
                {
                    float v = t * frequency;
                    float n = Mathf.PerlinNoise(v, v) * scale;
                    return orientation * new Vector3(n, n, 0);
                }
                eye += Noise(shake.selfFrequency, shake.selfScale);
                aim += Noise(shake.targetFrequency, shake.targetScale);
            }
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye) *
                Quaternion.Euler(0, 0, angle));
            camera.fieldOfView = Mathf.Lerp(fov.fov, nextFov.fov, f);
            camera.nearClipPlane = from.IsNear ? from.NearClipPlane : .1f;
            // RaceCameraManager.UpdateCameraViewRange, event camera branch.
            camera.farClipPlane = 900f - Vector3.Dot(camera.transform.localPosition, camera.transform.forward);
            camera.enabled = true;
            if (c.GroundBlurList.Count > 0)
            {
                Keys(c.GroundBlurList, t, out var ground, out _);
                UpdateGroundBlur(frame, ground.IsEnable ? ground.BlurRate : 0);
            }
            postEffects.Sample(frame, cutPost);

            var half = (eye - root.position) * .5f;
            var bounds = new Bounds(root.position + half, 2f * new Vector3(Mathf.Max(1.5f, Mathf.Abs(half.x) + 1f),
                Mathf.Abs(half.y) + .5f, Mathf.Max(.5f, Mathf.Abs(half.z))));
            foreach (var actor in actors)
            {
                var runner = actor.Model.transform;
                var rear = runner.position - Vector3.Scale(runner.forward, new Vector3(.75f, 0, .75f));
                SetDither(actor, actor != main && !c.disableDither && (bounds.Contains(runner.position) || bounds.Contains(rear)));
                actor.Run?.UpdateFarBlend(camera, runner, actor.Distance > resources.CourseInfo.DistanceWithRunUp, true);
            }
        }

        private static readonly (Kind Source, Kind Faded)[] DitherShaders = {
            (Kind.CharacterToonTSER, Kind.CharacterDitherToonTSER),
            (Kind.CharacterToonTSERRfl, Kind.CharacterDitherToonTSER),
            (Kind.CharacterNolineToonTSERB, Kind.CharacterDitherNolineToonTSERB),
            (Kind.CharacterNolineToonTSER, Kind.CharacterDitherNolineToonTSER),
            (Kind.CharacterAlphaNolineToonTSER, Kind.CharacterAlphaDitherNolineToonTSER),
            (Kind.CharacterToonTSEREm, Kind.CharacterDitherToonTSEREm),
            (Kind.CharacterNolineToonTSEREm, Kind.CharacterDitherNolineToonTSEREm),
            (Kind.CharacterToonMayu, Kind.CharacterDitherToonMayu),
            (Kind.CharacterToonEyeT, Kind.CharacterDitherToonEyeT),
            (Kind.CharacterToonEyeTRef, Kind.CharacterDitherToonEyeT),
            (Kind.CharacterToonFaceTSER, Kind.CharacterDitherToonFaceTSER),
            (Kind.CharacterNolineToonFaceTSER, Kind.CharacterDitherToonFaceTSER),
            (Kind.CharacterToonFaceTSEREm, Kind.CharacterDitherToonFaceTSEREm),
            (Kind.CharacterToonHairTSER, Kind.CharacterDitherToonHairTSER),
            (Kind.CharacterNolineToonHairTSER, Kind.CharacterDitherToonHairTSER),
            (Kind.CharacterToonHairTSEREm, Kind.CharacterDitherToonHairTSEREm),
            (Kind.CharacterAlphaNolineToonHairTSER, Kind.CharacterAlphaDitherNolineToonHairTSER),
            (Kind.CharacterToonColorTSER, Kind.CharacterDitherToonColorTSER),
            (Kind.CharacterMultiplyCheek, Kind.CharacterDitherMultiplyCheek)
        };

        private void SetDither(Actor actor, bool enable)
        {
            if (enable == faded.Contains(actor)) return;
            if (!dither.TryGetValue(actor, out var bindings))
            {
                bindings = new();
                foreach (var renderer in actor.Renderers)
                foreach (var material in renderer.sharedMaterials)
                {
                    if (!material) continue;
                    foreach (var pair in DitherShaders)
                    {
                        if (material.shader != ShaderManager.GetShader(pair.Source)) continue;
                        var shader = ShaderManager.GetShader(pair.Faded);
                        if (!shader || !shader.isSupported) throw new InvalidOperationException("Missing CM shader " + pair.Faded);
                        bindings.Add((material, material.shader, shader));
                        break;
                    }
                }
                // RaceModelController writes the sampler through MaterialBlock.
                // Several Dither shaders do not expose it as a material property.
                var block = new MaterialPropertyBlock();
                foreach (var renderer in actor.Renderers)
                {
                    renderer.GetPropertyBlock(block);
                    block.SetTexture("_DitherTex", resources.Commercial.Dither);
                    renderer.SetPropertyBlock(block);
                }
                dither.Add(actor, bindings);
            }
            if (enable) faded.Add(actor);
            else faded.Remove(actor);
            foreach (var (material, original, shader) in bindings)
            {
                int queue = material.renderQueue;
                material.shader = enable ? shader : original;
                material.renderQueue = queue;
            }
        }
    }
}
