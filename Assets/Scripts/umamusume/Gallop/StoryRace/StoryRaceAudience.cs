using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using Gallop.Live;
using Gallop.Live.Cutt;
using UnityEngine;
using ShaderKind = Gallop.ShaderManager.ShaderKinds;
using Key = Gallop.StoryRaceTypes.CourseAudienceParam;
using Track = Gallop.StoryTimelineTypes.StoryTimelineCharaTrackData;
using Rim = Gallop.StoryRaceCharacterColorController.Rim;
using LightKey = Gallop.StoryRaceTypes.CourseLightParam;
using KeyColor = Gallop.StoryTimelineTypes.KeyColor;

namespace Gallop
{
    internal sealed class StoryRaceAudience : IDisposable
    {
        // RaceLoaderStory.AudienceAnimationType, including the separate mirrored clips.
        private static readonly string[] motions =
        {
            "sudachi01_06_loop", "sudachi04_loop", "sudachi06_loop", "cheer10_loop", "fight07_loop",
            "joy04_loop", "gatts06_loop", "gatts06_loop_mirror", "gatts02_loop", "gatts02_loop_mirror",
            "clap01_loop", "clap07_loop", "oh09_loop", "oh08_01_loop", "banzai01", "byebye07_loop",
            "sudachi02_loop", "sudachi07_loop", "koshiate02_loop", "koshiate08_loop", "udekumi05_loop",
            "udekumi07_loop", "muneate04_loop", "muneate05_loop", "tekumi01_loop"
        };

        internal static string MotionPath(int type) => (uint)type < motions.Length
            ? "3d/motion/event/body/type00/anm_eve_type00_" + motions[type] : null;

        private static readonly int BodyMotion = Animator.StringToHash("motion_1");
        private StoryRaceResources resources;
        private readonly Transform root;
        private readonly StoryRaceTrack<Key> keys;
        private readonly UmaContainerCharacter[] models;
        private readonly Renderer[][] renderers;
        private readonly StoryRaceToonController[] lighting;
        private readonly MaterialPropertyBlock block = new();
        private readonly List<Material> materials = new();
        private Key current;
        private Color? appliedProbe;
        private Rim environmentFirst, environmentSecond, first, second;
        private int rimIndex = -1;
        private float rimWeight;

        internal StoryRaceAudience(EpisodeCourseEventTable table, Transform parent)
        {
            keys = new(table.AudienceParamArray, k => k._startDistance);
            models = new UmaContainerCharacter[table.runtimeSetting?.AudienceModelParamArray?.Length ?? 0];
            renderers = new Renderer[models.Length][];
            lighting = new StoryRaceToonController[models.Length];
            root = new GameObject("Story race audience").transform;
            root.SetParent(parent, false);
        }

        internal IEnumerator Build(StoryRaceResources resources, UmaViewerBuilder builder)
        {
            this.resources = resources;
            StoryRaceCharacterColorController.GetEnvironmentRims(resources.PostFilmSet?.CharacterParam,
                out environmentFirst, out environmentSecond);
            first = environmentFirst;
            second = environmentSecond;
            var table = resources.Performance;
            var database = UmaDatabaseController.Instance;
            var slots = table.AudienceParamArray.SelectMany(k => k.AudienceOffsetArray ?? Array.Empty<StoryRaceTypes.AudienceOffset>())
                .Where(o => o.Visible).Select(o => o.TargetIndex).Distinct();
            foreach (int slot in slots)
            {
                if ((uint)slot >= models.Length) continue;
                int id = table.runtimeSetting.AudienceModelParamArray[slot].AudienceId;
                var data = database.ReadStoryRaceAudience(id);
                if (data == null)
                {
                    Debug.LogWarning("StoryRace audience is missing: " + id);
                    continue;
                }
                var track = Appearance(slot, data);
                var dress = database.ReadDressData(track.DressId);
                if (dress == null) continue;
                string costume = LiveFormationLoader.CostumeForDress(dress, null, database);
                resources.LoadTracked(() => models[slot] = builder.CreateStoryAudience(track, costume, root));
                var model = models[slot];
                renderers[slot] = model.GetComponentsInChildren<Renderer>(true);
                // JP AudienceWork.LoadAsync callback (4409af5) calls SetMayuRendererActive(false).
                // Facial poses still animate the face, without the separate over-hair pass.
                foreach (var renderer in renderers[slot])
                    if (StoryRaceBrowController.IsMayuRenderer(renderer)) renderer.enabled = false;
                lighting[slot] = new StoryRaceToonController(model, renderers[slot], audience: true);
                lighting[slot].SetEnvironment(resources.PostFilmSet?.CharacterParam);
                model.SetEyeTracking(false);
                model.StopPreviewIdle();
                model.UmaAnimator.applyRootMotion = false;
                model.UmaAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                model.UmaAnimator.speed = 0f;
                models[slot].gameObject.SetActive(false);
                yield return null;
            }
        }

        // RaceEpisodeCameraEvent.UpdateAudienceSequence interpolates the common root.
        // Each offset belongs only to the current key, including its visibility.
        internal void Sample(float frame, bool seek, StoryRaceLight light)
        {
            // The common root and the audience motion clock share the whole frame.
            frame = Mathf.Floor(frame);
            int index = keys.LastIndex(frame);
            var key = keys.At(index);
            if (key != null)
            {
                var next = keys.At(index + 1) ?? key;
                float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                    next._startDistance, next.InterpolationType, next.InterpolationCurve);
                root.SetLocalPositionAndRotation(Vector3.Lerp(key.RootPosition, next.RootPosition, t),
                    Quaternion.Lerp(key.RootRotation, next.RootRotation, t));
            }
            bool changed = key != current;
            if (changed)
            {
                current = key;
                foreach (var model in models)
                    if (model) model.gameObject.SetActive(false);
            }
            foreach (var controller in lighting)
            {
                if (controller == null) continue;
                if (seek) controller.Reset();
                controller.Consume(null, light);
            }
            ApplyLighting(light, changed, seek);
            if (key?.AudienceOffsetArray == null || key.AudienceOffsetArray.Length == 0) return;
            // JP accumulates complete 30 Hz steps from the current audience key.
            float elapsed = resources.Playback.ScaledSeconds(key._startDistance,
                key._startDistance + Mathf.Floor(frame - key._startDistance));
            foreach (var offset in key.AudienceOffsetArray)
            {
                if ((uint)offset.TargetIndex >= models.Length) continue;
                var model = models[offset.TargetIndex];
                if (!model) continue;
                if (changed)
                {
                    model.transform.SetLocalPositionAndRotation(offset.LocalPosition, offset.LocalRotation);
                    model.transform.localScale = Vector3.one * offset.ScaleRate;
                    model.gameObject.SetActive(offset.Visible);
                    if (offset.Visible) SetColors(offset);
                    if (offset.Visible && model.FaceDrivenKeyTarget)
                        SetFace(model.FaceDrivenKeyTarget, offset.FaceTypeName, key._startDistance);
                }
                if (!offset.Visible) continue;
                if (seek || changed && offset.ResetCyspring)
                    model.LiveCySpringController?.Reset();
                if (!resources.AudienceMotions.TryGetValue(offset.AnimationType, out var clip)) continue;
                if (changed) model.OverrideController["clip_1"] = clip;
                float time = offset.AnimationHeadTime + offset.AnimationSpeed * elapsed;
                var animator = model.UmaAnimator;
                animator.Play(BodyMotion, 0, clip.length > 0f ? time / clip.length : 0f);
                if (animator.isActiveAndEnabled) animator.Update(0f);
            }
        }

        private void SetRim(LightKey key, LightKey next, float t)
        {
            if (key?.isEnabledRim != true) return;
            if (key.isUsePostFilmSetRim)
            {
                first = environmentFirst;
                second = environmentSecond;
                return;
            }
            next ??= key;
            if (key.isEnabledRim1)
                first = new Rim {
                    Shadow = Mathf.Lerp(key.globalRimShadowRate, next.globalRimShadowRate, t),
                    Color = Color.Lerp(key.rimColor, next.rimColor, t),
                    Step = Mathf.Lerp(key.rimStep, next.rimStep, t),
                    Feather = Mathf.Lerp(key.rimFeather, next.rimFeather, t),
                    Spec = Mathf.Lerp(key.rimSpecRate, next.rimSpecRate, t),
                    Horizon = Mathf.Lerp(key.rimHorizonOffset, next.rimHorizonOffset, t),
                    Vertical = Mathf.Lerp(key.rimVerticalOffset, next.rimVerticalOffset, t) };
            if (key.isEnabledRim2)
                second = new Rim {
                    Shadow = Mathf.Lerp(key.globalRimShadowRate2, next.globalRimShadowRate2, t),
                    Color = Color.Lerp(key.rimColor2, next.rimColor2, t),
                    Step = Mathf.Lerp(key.rimStep2, next.rimStep2, t),
                    Feather = Mathf.Lerp(key.rimFeather2, next.rimFeather2, t),
                    Spec = Mathf.Lerp(key.rimSpecRate2, next.rimSpecRate2, t),
                    Horizon = Mathf.Lerp(key.rimHorizonOffset2, next.rimHorizonOffset2, t),
                    Vertical = Mathf.Lerp(key.rimVerticalOffset2, next.rimVerticalOffset2, t) };
        }

        // AlterUpdate supplies one color to all audience models, including
        // inactive slots. Only runners sample the track's probe grid.
        private void ApplyLighting(StoryRaceLight light, bool changed, bool seek)
        {
            var environment = resources.CourseEnvironment;
            Color probe = light.ProbeColor ?? (environment ? environment.DirectionalLightParam?.LightProbeColor : null) ?? Color.white;
            var key = light.Track.At(light.Index);
            bool blend = key?.isEnabledRim == true && !key.isUsePostFilmSetRim;
            if (!changed && !seek && appliedProbe.HasValue && appliedProbe.Value.Equals(probe) &&
                light.Index == rimIndex && (!blend || light.Weight == rimWeight)) return;

            // Disabled groups retain the previous result. Rebuild both channels
            // on jumps, ignoring superseded keys at the same frame.
            if (seek || light.Index < rimIndex || light.Index > rimIndex + 1)
            {
                first = environmentFirst;
                second = environmentSecond;
                for (int i = 0; i < light.Index; ++i)
                {
                    var previous = light.Track.At(i);
                    var next = light.Track.At(i + 1);
                    float last = Mathf.Ceil(next._startDistance) - 1f;
                    if (!previous.isEnabledRim || last < previous._startDistance) continue;
                    SetRim(previous, next, StoryRaceLight.Blend(previous, next, last));
                }
            }
            SetRim(key, light.Track.At(light.Index + 1), light.Weight);
            rimIndex = light.Index;
            rimWeight = light.Weight;
            foreach (var group in renderers)
            {
                if (group == null) continue;
                foreach (var renderer in group)
                {
                    if (!renderer) continue;
                    renderer.GetPropertyBlock(block);
                    block.SetColor("_LightProbeColor", probe);
                    first.Write(block, false, writeShadow: true);
                    second.Write(block, true, writeShadow: true);
                    renderer.SetPropertyBlock(block);
                }
            }
            appliedProbe = probe;
        }

        private void SetColors(StoryRaceTypes.AudienceOffset offset)
        {
            var environment = resources.PostFilmSet?.CharacterParam;
            bool enabled = environment != null && environment.IsEnableToon;
            Color neutral = new(1f, 1f, 1f, 0f);
            var bright = enabled ? environment.ToonBrightColor : neutral;
            var dark = enabled ? environment.ToonDarkColor : neutral;
            if (!offset.IsEnabledEnvToonColor)
            {
                bright = offset.ToonBrightColor;
                dark = offset.ToonDarkColor;
            }
            bool outline = offset.OutlineWidthPower > .000001f;
            foreach (var renderer in renderers[offset.TargetIndex])
            {
                if (!renderer) continue;
                renderer.GetPropertyBlock(block);
                LiveCharacterColorBlock.WriteToon(block, bright, dark, 1f,
                    enabled ? environment.NosePretenseThreshold : .775f);
                LiveCharacterColorBlock.WriteOutlineParameters(block, offset.OutlineWidthPower * .325f,
                    new Color(32f / 255f, 12f / 255f, 0f, 50f / 255f), colorAsVector: true);
                renderer.SetPropertyBlock(block);
                // CreateStoryAudience already instantiated the character materials.
                renderer.GetSharedMaterials(materials);
                foreach (var material in materials)
                {
                    if (!material || !material.shader) continue;
                    ShaderKind? kind = material.shader.name switch
                    {
                        "Gallop/3D/Chara/Toon/TSER" when !outline => ShaderKind.CharacterNolineToonTSER,
                        "Gallop/3D/Chara/ToonFace/TSER" when !outline => ShaderKind.CharacterNolineToonFaceTSER,
                        "Gallop/3D/Chara/ToonHair/TSER" when !outline => ShaderKind.CharacterNolineToonHairTSER,
                        "Gallop/3D/Chara/NolineToon/TSER" when outline => ShaderKind.CharacterToonTSER,
                        "Gallop/3D/Chara/NolineToonFace/TSER" when outline => ShaderKind.CharacterToonFaceTSER,
                        "Gallop/3D/Chara/NolineToonHair/TSER" when outline => ShaderKind.CharacterToonHairTSER,
                        _ => null
                    };
                    if (!kind.HasValue) continue;
                    var shader = ShaderManager.GetShader(kind.Value);
                    if (shader) material.shader = shader;
                }
            }
        }

        // RaceLoaderStory.SetAudienceModelFace submits all groups at weight 1, duration 0.
        private static void SetFace(FaceDrivenKeyTarget face, string name, float frame)
        {
            var parts = UmaDatabaseController.Instance.LiveSystemTextFaceParts.GetParts(name ?? "Base");
            face.SubmitFacialGroupParts(LiveFacialPartGroup.Eye, parts._eyeL, parts._eyeR, 0f, default, frame);
            face.SubmitFacialGroupParts(LiveFacialPartGroup.Eyebrow, parts._eyebrowL, parts._eyebrowR, 0f, default, frame);
            face.SubmitFacialGroupParts(LiveFacialPartGroup.Mouth, parts._mouth, null, 0f, default, frame);
            face.AdvanceFacialEyes(0f);
            face.AdvanceFacialEyebrows(0f);
            face.AdvanceStoryLipSync(0f);
        }

        internal void ApplyFacialPose(float elapsed)
        {
            for (int slot = 0; slot < models.Length; ++slot)
            {
                var model = models[slot];
                if (!model || !model.gameObject.activeInHierarchy) continue;
                var face = model.FaceDrivenKeyTarget;
                if (face)
                {
                    face.ChangeMorphEye();
                    face.ChangeMorphEyebrow();
                    face.ChangeMorphMouth();
                }
                model.StepPlaybackPhysics(elapsed);
                lighting[slot].Apply();
            }
        }

        public void Dispose()
        {
            foreach (var controller in lighting) controller?.Dispose();
        }

        private static Track Appearance(int slot, DataRow row)
        {
            return new Track
            {
                GroupIndex = slot,
                CharaId = 900,
                DressId = Convert.ToInt32(row["dress_id"]),
                FaceKindId = Convert.ToInt32(row["chara_face_model"]),
                HairKindId = Convert.ToInt32(row["chara_hair_model"]),
                SkinType = Convert.ToInt32(row["chara_skin_color"]),
                BodySize = Convert.ToInt32(row["shape"]),
                BustType = Convert.ToInt32(row["chara_bust_size"]),
                IsUseHeightValue = true,
                HeightValueMeter = Convert.ToInt32(row["chara_height"]) * .01f,
                ColorData = ReadColors(row)
            };
        }

        internal static StoryTimelineTypes.StoryTimelineAudienceColorData ReadColors(DataRow row)
        {
            KeyColor Read(string field)
            {
                if (!ColorUtility.TryParseHtmlString(Convert.ToString(row[field]), out var color))
                    throw new InvalidDataException("Invalid StoryRace audience color: " + field);
                return new KeyColor { _isValid = true, _value = color };
            }

            return new StoryTimelineTypes.StoryTimelineAudienceColorData
            {
                BodyDiffColorR1 = Read("color_r1"), BodyDiffColorR2 = Read("color_r2"),
                BodyDiffColorG1 = Read("color_g1"), BodyDiffColorG2 = Read("color_g2"),
                BodyDiffColorB1 = Read("color_b1"), BodyDiffColorB2 = Read("color_b2"),
                BodyShadColorR1 = Read("toon_color_r1"), BodyShadColorR2 = Read("toon_color_r2"),
                BodyShadColorG1 = Read("toon_color_g1"), BodyShadColorG2 = Read("toon_color_g2"),
                BodyShadColorB1 = Read("toon_color_b1"), BodyShadColorB2 = Read("toon_color_b2"),
                HairDiffColorR1 = Read("hair_color_r1"), HairDiffColorR2 = Read("hair_color_r2"),
                HairDiffColorG1 = Read("hair_color_g1"), HairDiffColorG2 = Read("hair_color_g2"),
                HairDiffColorB1 = Read("hair_color_b1"), HairDiffColorB2 = Read("hair_color_b2"),
                HairShadColorR1 = Read("hair_toon_color_r1"), HairShadColorR2 = Read("hair_toon_color_r2"),
                HairShadColorG1 = Read("hair_toon_color_g1"), HairShadColorG2 = Read("hair_toon_color_g2"),
                HairShadColorB1 = Read("hair_toon_color_b1"), HairShadColorB2 = Read("hair_toon_color_b2"),
                FaceColorR1 = Read("mayu_color_r1"), FaceColorR2 = Read("mayu_color_r2"),
                FaceColorG1 = Read("mayu_color_g1"), FaceColorG2 = Read("mayu_color_g2"),
                FaceColorB1 = Read("mayu_color_b1"), FaceColorB2 = Read("mayu_color_b2"),
                FaceToonColorR1 = Read("mayu_toon_color_r1"), FaceToonColorR2 = Read("mayu_toon_color_r2"),
                FaceToonColorG1 = Read("mayu_toon_color_g1"), FaceToonColorG2 = Read("mayu_toon_color_g2"),
                FaceToonColorB1 = Read("mayu_toon_color_b1"), FaceToonColorB2 = Read("mayu_toon_color_b2"),
                EyeDiffColorR1 = Read("eye_color_r1"), EyeDiffColorR2 = Read("eye_color_r2"),
                EyeDiffColorG1 = Read("eye_color_g1"), EyeDiffColorG2 = Read("eye_color_g2"),
                EyeDiffColorB1 = Read("eye_color_b1"), EyeDiffColorB2 = Read("eye_color_b2"),
            };
        }
    }
}
