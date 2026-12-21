using System;
using UnityEngine;
using UnityEngine.Rendering;
using Key = Gallop.StoryRaceTypes.CourseCharacterTransformParam;

namespace Gallop
{
    internal sealed class StoryRaceCircleShadow
    {
        private readonly int slot;
        private readonly Transform shadow;
        private readonly Material circle, run;
        private readonly Color defaultColor;
        private readonly MaterialPropertyBlock block = new();
        private readonly Renderer[] casters;
        private bool initialized;
        private Vector3 offset, scale;
        private Quaternion rotation;
        private float speed, bank;
        internal readonly Renderer[] Renderers;
        internal bool Visible => shadow.gameObject.activeSelf;
        internal bool Running { get; private set; }

        internal StoryRaceCircleShadow(StoryRaceResources resources, int slot, Transform parent, Renderer[] model)
        {
            this.slot = slot;
            casters = Array.FindAll(model, r => IsCaster(r.name));
            circle = resources.CircleShadow;
            run = resources.RunShadow;
            var environment = resources.CourseEnvironment;
            defaultColor = !environment ? circle.GetColor("_ShadowColor") :
                resources.CourseInfo.Ground == 1 ? environment.characterTurfShadow : environment.characterDirtShadow;
            shadow = UnityEngine.Object.Instantiate(resources.ShadowPrefab, parent, false).transform;
            shadow.gameObject.SetActive(false);
            Renderers = shadow.GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in Renderers) renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        // CharaPartsHolder.SetShadowCasting controls the main meshes, props and alpha parts.
        private static bool IsCaster(string name) =>
            name is "M_Body" or "M_Face" or "M_Hair" or "M_Tail" or "M_Attach" ||
            name.Contains("M_Body_Prop") || name.Contains("M_Hair_Prop") || name.Contains("M_Face_Prop") ||
            Live.LiveModelRenderQueue.TryAlpha(name, out _, out _);

        internal void Sample(StoryRaceTypes.CourseGrassParam grass, Key key, Key next, float t,
            StoryRaceMotionSample motion, bool defaultRun, float runnerBank = 0f)
        {
            bool visible = grass?.IsUseRealTimeShadow != true ||
                (slot < (grass.UseCircleShadowArray?.Length ?? 0) && grass.UseCircleShadowArray[slot]);
            if (!initialized || visible != Visible)
            {
                initialized = true;
                shadow.gameObject.SetActive(visible);
                foreach (var renderer in casters)
                    if (renderer) renderer.shadowCastingMode = visible ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }
            if (!visible) { Running = false; return; }

            bool edit = key?.IsShadowOverride == true;
            int id = motion.Current?.isRunMotion == true ? motion.Current.runMotionId : defaultRun ? 9 : 0;
            Running = edit ? key.ShadowOverrideRunningType == 1 : id >= 8 && id <= 11;
            bank = runnerBank;
            speed = id == 9 ? Mathf.Clamp01(motion.RunBlend) : 0f;
            next ??= key;
            offset = edit ? Vector3.Lerp(key.ShadowOffset, next.ShadowOffset, t) : Vector3.zero;
            rotation = edit ? Quaternion.Lerp(Quaternion.Euler(key.ShadowAngle), Quaternion.Euler(next.ShadowAngle), t)
                : Quaternion.identity;
            scale = edit ? Vector3.Lerp(key.ShadowScale, next.ShadowScale, t) : Vector3.one;
            block.SetColor("_ShadowColor", edit ? Color.Lerp(key.ShadowColor, next.ShadowColor, t) : defaultColor);
            var material = Running ? run : circle;
            foreach (var renderer in Renderers)
            {
                if (renderer.sharedMaterial != material) renderer.sharedMaterial = material;
                renderer.SetPropertyBlock(block);
            }

            if (Running) ApplyPhase(0f);
            else
            {
                shadow.SetLocalPositionAndRotation(edit ? offset : new Vector3(0f, .001f, .2f), rotation);
                shadow.localScale = edit ? scale : Vector3.one * .8f;
            }
        }

        // RaceShadowController.CalcTransform alternates feet every half cycle.
        // The detail texture flips about local Z and stretches at each quarter cycle.
        internal void ApplyPhase(float normalizedTime)
        {
            float phase = Mathf.Repeat(normalizedTime, 1f);
            float stretch = Mathf.PingPong(phase * 4f, 1f);
            var position = new Vector3(0f, .001f, (.2f + .15f * speed) * stretch);
            var size = new Vector3(1.3f, 1f, Mathf.Lerp(.7f, 1.4f + .6f * speed, stretch));
            // UpdateStoryRaceTransform cancels the runner's lean in CalcTransform.
            // The lane slope is already part of the parent rotation in this viewer.
            var flip = Quaternion.Euler(0f, 0f, (phase >= .5f ? 180f : 0f) - bank);
            shadow.SetLocalPositionAndRotation(position + offset, flip * rotation);
            shadow.localScale = Vector3.Scale(size, scale);
        }
    }
}
