using System;
using System.Collections.Generic;
using System.Linq;
using Gallop.Live;
using Gallop.Live.Cutt;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Gallop
{
    public sealed partial class StoryTimelineScene : IDisposable
    {
        internal const string HomeHallPath = "bg/bg_0397_00110";
        public const int CharacterLayer = 27;
        internal static int FaceCutoutLayer => LayerMask.NameToLayer("Character3D_NotReflect");
        private readonly StoryTimelineResources resources;
        private readonly GameObject root;
        private readonly Dictionary<string, Transform> stations = new Dictionary<string, Transform>();
        private readonly List<Material> materials = new List<Material>();
        private readonly MeshRenderer[] backgrounds = new MeshRenderer[3];
        private readonly List<StoryTimelineActor> actors = new List<StoryTimelineActor>();
        private readonly LiveModelRenderQueue modelQueues = new LiveModelRenderQueue();
        private bool modelQueuesDirty;
        private readonly MaterialPropertyBlock lightingBlock = new MaterialPropertyBlock();
        private readonly Dictionary<UmaContainerCharacter, LiveCharacterLightingRuntime> actorLighting = new Dictionary<UmaContainerCharacter, LiveCharacterLightingRuntime>();
        private readonly Dictionary<UmaContainerCharacter, (bool Step, bool Feather)> actorToonValidity = new Dictionary<UmaContainerCharacter, (bool, bool)>();
        private readonly Light directionalLight;
        internal Light DirectionalLight => directionalLight;
        private StoryEnvParam environment;
        private StoryCameraSettingPreset cameraPresets;
        private StoryTimelineCameraClipData previousCamera;
        private StoryTimelineCameraClipData previousMultiCamera;
        private int mainShotStart, multiShotStart, transitionStart;
        private StoryTimelineCameraTransitionClipData transition;
        internal Camera FadeCamera { get; private set; }
        internal float CameraTransitionRate { get; private set; }
        private StoryTimelineTypes.StoryTimelineBlockData block;
        private StoryTimelineBgClipData background;
        private int backgroundFadeEnd;
        private readonly Dictionary<Camera, MotionCameraSampler> cameraMotions = new();
        private MeshRenderer singleModeBackground;
        private readonly Dictionary<Camera, float?> renderFovs = new Dictionary<Camera, float?>();
        private Light previousSun;
        private bool sunOverridden;
        private readonly bool adjustNearSquareFov;
        internal bool IgnoreAdjustFov { get; set; }
        private readonly Vector3 defaultCameraPosition;
        private readonly Quaternion defaultCameraRotation;
        private readonly float defaultFov, defaultNear, defaultFar;
        private readonly Transform backgroundOffsetNode;
        private readonly Transform backgroundAspectNode;
        private readonly Transform backgroundShakeNode;
        private readonly Vector3 backgroundShakeOrigin;
        private readonly Dictionary<Transform, Vector3> stationOrigins = new Dictionary<Transform, Vector3>();
        private StoryTimelineBgOffsetClipData backgroundOffset;
        private readonly int storyCategory;
        private readonly bool singleModeLayout;
        private readonly bool singleModeStory;
        private (float X, float Y, float Width, float Height) backgroundLayout = (0f, 0f, 1f, 1f);
        private readonly bool useStoryBackground;
        private bool reverseLight;

        public Camera Camera { get; private set; }
        public bool Landscape { get; set; } = true;
        internal int LightingRevision { get; private set; }
        internal int LightingEnvironmentStart { get; private set; } = -1;

        public StoryTimelineScene(StoryTimelineResources owner, Transform parent, bool useHomeHall = false,
            StoryFovAdjustTarget fovSettings = null, StoryTimelineAudio audio = null, JToken homeLayout = null, bool use3DHomeHall = false)
        {
            resources = owner;
            objectAudio = audio;
            if (owner.Timeline.SceneType == 0 && int.TryParse(owner.Timeline.StoryId, out int storyId))
            {
                storyCategory = storyId / 10000000;
                singleModeStory = homeLayout == null && UmaDatabaseController.Instance.IsSingleModeStory(storyId);
                useStoryBackground = homeLayout == null && !useHomeHall && (storyId < 400003500 || storyId > 400003504);
                if (!fovSettings) fovSettings = Resources.Load<StoryFovAdjustTarget>("Story/FovAdjustTarget");
                adjustNearSquareFov = fovSettings && fovSettings.IsTarget(storyCategory, storyId % 10000000 / 1000);
            }
            root = Build(JObject.Parse(Resources.Load<TextAsset>("Story/scene").text), parent).gameObject;
            root.SetActive(true);
            backgroundOffsetNode = root.GetComponentsInChildren<Transform>(true).Single(node => node.name == "BgOffsetNode");
            backgroundAspectNode = backgroundOffsetNode.Find("BgAspectOffsetNode");
            backgroundShakeNode = backgroundAspectNode.Find("BgShakeNode");
            backgroundShakeOrigin = backgroundShakeNode.localPosition;
            foreach (var node in root.GetComponentsInChildren<Transform>(true))
            {
                if (node.name.StartsWith("Chara", StringComparison.Ordinal) && node.parent && node.parent.name == "CharacterNode")
                {
                    stations.Add(node.name.Substring(5), node);
                }
                if (node.name == "3D")
                    node.gameObject.SetActive(true);
            }
            Camera.enabled = false;
            Camera.depth = 100;
            Camera.cullingMask = 1 << CharacterLayer;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = Color.black;
            // StoryCameraController.SetupCameraTransform sets the initial range.
            // Copy it to the transition camera before either track applies custom planes.
            if (owner.Timeline.IsAutoCorrectNearFar)
            {
                Camera.nearClipPlane = 1f;
                Camera.farClipPlane = 50f;
            }
            if (FadeCamera && owner.Timeline.MultiCameraCount > 0)
            {
                FadeCamera.CopyFrom(Camera);
                FadeCamera.enabled = false;
                for (var node = FadeCamera.transform; node && node != root.transform; node = node.parent)
                    node.gameObject.SetActive(true);
            }
            var lightObject = new GameObject("Story directional light");
            lightObject.transform.SetParent(root.transform, false);
            directionalLight = lightObject.AddComponent<Light>();
            directionalLight.type = LightType.Directional;
            directionalLight.intensity = 1f;
            directionalLight.cullingMask = 1 << CharacterLayer;
            // Default-camera training events use the host's single-mode layout,
            // rather than the StoryScene prefab's landscape preview positions.
            // Authored/Maya camera timelines keep their existing transforms.
            var cameraKeys = owner.Timeline.BlockList
                .SelectMany(value => value.CameraTrack?.ClipList?.OfType<StoryTimelineCameraClipData>() ?? Enumerable.Empty<StoryTimelineCameraClipData>())
                .Where(value => value && value.IsEnableClip).ToArray();
            if (homeLayout != null)
                ApplyHomeLayout(homeLayout, useHomeHall && !use3DHomeHall);
            else if (singleModeStory && !owner.Timeline.UseMayaCamera &&
                cameraKeys.Length > 0 && cameraKeys.All(value => value.PresetType == 1))
            {
                // StaticVariableDefine.Story: camera (0,1.237,-7.85),
                // C (0,0,-2), LC (-.26,0,-.16), RC (.26,0,.046).
                Camera.transform.parent.localPosition = new Vector3(0f, 1.237f, -7.85f);
                Station("C").localPosition = new Vector3(0f, 0f, -2f);
                Station("LC").localPosition = new Vector3(-.26f, 0f, -.16f);
                Station("RC").localPosition = new Vector3(.26f, 0f, .046f);
                singleModeLayout = true;
                ApplyBackgroundTransform();
            }
            foreach (var station in stations.Values) stationOrigins[station] = station.localPosition;
            defaultCameraPosition = Camera.transform.parent.localPosition;
            defaultCameraRotation = Camera.transform.parent.localRotation;
            defaultFov = Camera.fieldOfView;
            defaultNear = Camera.nearClipPlane;
            defaultFar = Camera.farClipPlane;
            for (int index = 0; index < backgrounds.Length; index++)
            {
                string name = index == 0 ? "Bg1st" : index == 1 ? "Bg2nd" : "Bg3rd";
                backgrounds[index] = CreateBackground(name, index, Shader.Find("Unlit/Texture"));
            }
            if (useHomeHall)
            {
                if (use3DHomeHall) CreateHomeHall(homeLayout);
                else
                {
                    backgrounds[0].sharedMaterial.mainTexture = resources.Load<Texture2D>(HomeHallPath);
                    backgrounds[0].enabled = true;
                    environment = LoadEnvironment("story/env/story/ast_prm_story0397_00110");
                }
            }
            ApplyEnvironmentDirection();
            RenderPipelineManager.beginCameraRendering += BeginStoryCameraRendering;
            RenderPipelineManager.endCameraRendering += EndStoryCameraRendering;
        }

        internal float StoryFovFactor(Camera camera)
        {
            float aspect = camera.aspect;
            float factor = 1f;
            if (background?.Category == 1)
                factor = Mathf.Min(.61538464f / aspect, 1f);
            else if (Landscape)
            {
                if (adjustNearSquareFov && !IgnoreAdjustFov && aspect < 16f / 9f)
                    factor = (16f / 9f) / aspect;
                else
                    factor = aspect < 1f ? Mathf.Min(aspect / (6f / 13f), 1f) : Mathf.Min((13f / 6f) / aspect, 1f);
            }
            return factor;
        }

        private (Color Color, Color Rim, Color Toon)? savedDirt;

        private void BeginStoryCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera != Camera && camera != FadeCamera || renderFovs.ContainsKey(camera)) return;
            if (modelQueuesDirty)
            {
                modelQueues.Bind(actors.Select(actor => actor.Model).ToArray(), i => actors[i].ModelRenderers);
                for (int i = 0; i < actors.Count; i++)
                    modelQueues.Actors[i].applyOrder = actors[i].ApplyDrawOrder;
                modelQueuesDirty = false;
            }
            for (int i = 0; i < actors.Count; i++)
            {
                var actor = actors[i];
                bool sub = singleModeStory && IsAtStation(actor, "LC");
                bool single = sub || singleModeStory && (IsAtStation(actor, "C") || IsAtStation(actor, "RC"));
                modelQueues.Actors[i].depthOverride = single ? (sub ? 2f : 1f) : null;
            }
            modelQueues.BeginCamera(camera);
            if (renderFovs.Count == 0)
            {
                // One global palette, as in StoryRace. Only override it for this camera.
                foreach (var actor in actors)
                {
                    var key = actor.CustomDirt;
                    if (!key || !actor.Model.gameObject.activeInHierarchy) continue;
                    savedDirt ??= GachaEnvironment.ReadDirt();
                    GachaEnvironment.WriteDirt((key.DirtColor, key.DirtRimSpecularColor, key.DirtToonColor));
                }
            }
            if (renderFovs.Count == 0 && homeLightmap.HasValue)
            {
                savedLightmap = GachaEnvironment.LightmapColors.Read();
                homeLightmap.Value.Write();
            }
            float factor = StoryFovFactor(camera);
            var data = camera.GetComponent<RenderPipeline.CameraData>();
            if (data) data.FieldOfViewFactor = factor;
            if (renderFovs.Count == 0 && directionalLight.isActiveAndEnabled)
            {
                previousSun = RenderSettings.sun;
                RenderSettings.sun = directionalLight;
                sunOverridden = true;
            }
            renderFovs.Add(camera, factor == 1f ? (float?)null : camera.fieldOfView);
            if (factor != 1f) camera.fieldOfView *= factor;
            if (camera == Camera)
            {
                if (worldEffectCamera && worldEffectCamera.enabled) PlaybackEffectCamera.CopyProjection(camera, worldEffectCamera);
                if (uiEffectCamera && uiEffectCamera.enabled) PlaybackEffectCamera.CopyProjection(camera, uiEffectCamera);
            }
        }

        private void EndStoryCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (!renderFovs.TryGetValue(camera, out var original)) return;
            if (original.HasValue) camera.fieldOfView = original.Value;
            renderFovs.Remove(camera);
            modelQueues.EndCamera(camera);
            if (renderFovs.Count == 0) RestoreStorySun();
        }

        private void RestoreStorySun()
        {
            if (savedDirt is { } dirt)
            {
                GachaEnvironment.WriteDirt(dirt);
                savedDirt = null;
            }
            savedLightmap?.Write();
            savedLightmap = null;
            if (!sunOverridden) return;
            RenderSettings.sun = previousSun;
            previousSun = null;
            sunOverridden = false;
        }

        public Transform Station(string position)
        {
            if (!stations.TryGetValue(position, out var station))
                throw new InvalidOperationException("Native Story station is unavailable: " + position);
            return station;
        }

        public bool IsAtStation(StoryTimelineActor actor, string position) =>
            stations.TryGetValue(position, out var station) && actor.TimelineParent.parent == station;

        internal Transform GazeTarget(string target)
        {
            if (int.TryParse(target, out int id))
                return id == 0 ? Camera.transform : FindActor(null, id)?.Nose;
            return FindActor(target)?.Nose;
        }

        private StoryTimelineActor FindActor(string station, int? characterId = null)
        {
            // Prepared models can share an ID or station across costume changes.
            // Keep hidden targets addressable when there is no visible replacement.
            StoryTimelineActor fallback = null;
            foreach (var actor in actors)
            {
                if (characterId.HasValue)
                {
                    // A replacement model can share its ID with a different scripted actor.
                    if (actor.CharacterId != characterId &&
                        (!actor.Model.CharaEntry.IsMob || actor.Model.CharaEntry.Id != characterId)) continue;
                }
                else if (!IsAtStation(actor, station)) continue;
                if (actor.Model.gameObject.activeSelf) return actor;
                fallback ??= actor;
            }
            return fallback;
        }

        internal Transform FindObjectTarget(string name) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(node => node.name == name);

        internal void SetScreenShake(float backgroundAmplitude, float characterAmplitude)
        {
            backgroundShakeNode.localPosition = backgroundShakeOrigin + ShakeOffset(backgroundAmplitude);
            foreach (var station in stationOrigins)
                station.Key.localPosition = station.Value + ShakeOffset(characterAmplitude);
        }

        private static Vector3 ShakeOffset(float amplitude) => amplitude == 0f ? Vector3.zero :
            (Vector3)(Vector2)UnityEngine.Random.insideUnitSphere * amplitude;

        public void EnterBlock(StoryTimelineTypes.StoryTimelineBlockData value, int startFrame)
        {
            if (value.BlockIndex == 0 && block != null)
            {
                if (previousCamera) ResetCamera(Camera);
                if (previousMultiCamera) ResetCamera(FadeCamera);
                previousCamera = previousMultiCamera = null;
                backgroundAspectNode.localPosition = Vector3.zero;
                transition = null;
                CameraTransitionRate = 0f;
            }
            block = value;
            imageBlockStart = startFrame;
            loopTarget = null;
            objectKeys.Clear();
            if (value.BlockIndex == 0)
            {
                foreach (int group in speedEffects.Keys) DestroyObject(group);
                speedEffects.Clear();
            }
        }

        private void ResetCamera(Camera target)
        {
            target.transform.parent.SetLocalPositionAndRotation(defaultCameraPosition, defaultCameraRotation);
            target.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            target.fieldOfView = defaultFov;
            target.nearClipPlane = defaultNear;
            target.farClipPlane = defaultFar;
        }

        public void RegisterActor(StoryTimelineActor actor)
        {
            actors.Add(actor);
            directionalLight.cullingMask |= 1 << actor.RenderLayer;
            BindActorModel(actor);
        }

        internal void BindActorModel(StoryTimelineActor actor, UmaContainerCharacter previous = null)
        {
            modelQueuesDirty = true;
            if (bg3dCircleShadows.TryGetValue(actor, out var shadow))
                shadow.transform.SetParent(actor.Model.transform, false);
            if (previous)
            {
                foreach (var state in objects.Values)
                {
                    var key = state.Clip;
                    if (key.IsWorld || !key.IsAttachChara || key.IsAttachProp ||
                        !state.Instance.transform.IsChildOf(previous.transform)) continue;
                    var parent = actor.Model.GetComponentsInChildren<Transform>(true).FirstOrDefault(node => node.name == key.AttachNode);
                    if (parent) state.Instance.transform.SetParent(parent, false);
                }
            }
            if (actorLighting.ContainsKey(actor.Model)) return;
            var model = actor.Model;
            var lighting = new LiveCharacterLightingRuntime();
            lighting.Bind(model.Renderers);
            actorLighting.Add(model, lighting);
            BindHomeActor(actor);
            ApplyLighting(actor, null);
        }

        internal void ApplyLighting(StoryTimelineActor actor, StoryTimelineCharaEnvClipData clip,
            StoryTimelineTypes.TimelineKeyCharacterColorData sampledColor = null,
            StoryTimelineTypes.DirectionalLightParam sampledDirection = null)
        {
            var model = actor.Model;
            var authored = clip && clip.IsControl ? sampledColor ?? clip.CharacterColorData : null;
            homeLighting.TryGetValue(model, out var homeColor);
            var color = authored ?? homeColor ?? environment?.CharacterColorData;
            var direction = clip && clip.IsControl && clip.OverwriteDirectionalLight
                ? sampledDirection ?? clip.DirectionalLightParam : environment?.DirectionalLightParam;
            if (color == null && direction == null)
                return;
            actorToonValidity.TryGetValue(model, out var previousToon);
            var lighting = actorLighting[model];
            if (color != null)
            {
                lighting.UseGlobalDirection = color.LightDir?._isValid == true;
                lighting.GlobalRotation = Quaternion.Euler(lighting.UseGlobalDirection
                    ? color.LightDir._value : direction?.LightRotation ?? Vector3.zero);
                if (reverseLight)
                {
                    var rotation = lighting.GlobalRotation;
                    lighting.GlobalRotation = new Quaternion(rotation.x, -rotation.y, -rotation.z, rotation.w);
                }
                var angles = color.OriginalDirectionalLightDir?._value ?? Vector3.zero;
                angles.x += 180f;
                var facial = new FacialToonUpdateInfo
                {
                    CheekPretenseThreshold = color.CheekPretenseThreshold?._value ?? .775f,
                    NosePretenseThreshold = color.NosePretenseThreshold?._value ?? .775f,
                    CylinderBlend = color.CylinderBlend?._value ?? 0f,
                    HairNormalBlend = color.HairNormalBlend?._value ?? 1f,
                    UseOriginalDirectionalLight = (LiveTimelineDefine.FacialToonLightType)
                        (color.UseOriginalDirectionalLight?._isValid == true ? color.UseOriginalDirectionalLight._intValue : 0),
                    OriginalDirectionalLightDir = angles,
                    EyeToonStep = color.EyeToonStep?._value ?? .4f,
                    EyeToonFeather = color.EyeToonFeather?._value ?? .01f,
                    EyeSaturation = color.EyeSaturation?._value ?? 1f
                };
                lighting.SetFacial(ref facial);
            }
            Color? probe = direction?.LightProbeColor;
            if (!probe.HasValue && homeLightmap.HasValue) probe = resources.Hall.Environment._lightProbeColor;
            actor.SetPropLighting(color, lighting.GlobalRotation * Vector3.back, probe);
            foreach (var renderer in model.Renderers)
            {
                if (!renderer)
                    continue;
                renderer.GetPropertyBlock(lightingBlock);
                if (probe.HasValue) lightingBlock.SetColor("_LightProbeColor", probe.Value);
                if (color != null)
                {
                    ApplyBaseColor(lightingBlock, color, toon: true, prop: false);
                    SetColor("_RimColor2", color.RimColor2);
                    SetMaterialSlider(renderer, "_ToonStep", color.ToonStep, previousToon.Step);
                    SetMaterialSlider(renderer, "_ToonFeather", color.ToonFeather, previousToon.Feather);
                    SetSlider("_RimStep2", color.RimStep2);
                    SetSlider("_RimFeather2", color.RimFeather2);
                    SetSlider("_RimSpecRate2", color.RimSpecRate2);
                    SetFloat("_RimHorizonOffset", color.RimHorizonOffset);
                    SetFloat("_RimVerticalOffset", color.RimVerticalOffset);
                    SetFloat("_RimHorizonOffset2", color.RimHorizonOffset2);
                    SetFloat("_RimVerticalOffset2", color.RimVerticalOffset2);
                    SetFloat("_RimShadowRate2", color.GlobalRimShadowRate2);
                    SetFloat("_VertexColorToonPower", color.VertexColorToonPower);
                }
                renderer.SetPropertyBlock(lightingBlock);
            }
            if (color != null)
                actorToonValidity[model] = (color.ToonStep?._isValid == true, color.ToonFeather?._isValid == true);
            UpdateActorLighting(model);
            void SetColor(string name, StoryTimelineTypes.KeyColor key)
            {
                if (key != null) lightingBlock.SetColor(name, key._value);
            }
            void SetSlider(string name, StoryTimelineTypes.KeyFloatSlider key)
            {
                if (key != null) lightingBlock.SetFloat(name, key._value);
            }
            void SetFloat(string name, StoryTimelineTypes.KeyFloat key)
            {
                if (key != null) lightingBlock.SetFloat(name, key._value);
            }
            void SetMaterialSlider(Renderer renderer, string name, StoryTimelineTypes.KeyFloatSlider key, bool wasValid)
            {
                if (key == null || !key._isValid && !wasValid)
                    return;
                foreach (var material in renderer.sharedMaterials)
                    if (material && material.HasProperty(name))
                        material.SetFloat(name, key._value);
            }
        }

        // EventTimelineModelController shares the main rim, tint and outline with props.
        internal static void ApplyBaseColor(MaterialPropertyBlock block, StoryTimelineTypes.TimelineKeyCharacterColorData color,
            bool toon, bool prop)
        {
            block.SetColor("_CharaColor", (color.CharaColor?._value ?? Color.white) * (color.ColorPower?._value ?? 1f));
            if (toon)
            {
                if (color.ToonDarkColor != null) block.SetColor("_ToonDarkColor", color.ToonDarkColor._value);
                if (color.ToonBrightColor != null) block.SetColor("_ToonBrightColor", color.ToonBrightColor._value);
            }
            if (color.RimColor != null) block.SetColor("_RimColor", color.RimColor._value);
            if (color.RimStep != null) block.SetFloat("_RimStep", color.RimStep._value);
            if (color.RimFeather != null) block.SetFloat("_RimFeather", color.RimFeather._value);
            if (color.RimSpecRate != null) block.SetFloat("_RimSpecRate", color.RimSpecRate._value);
            if (color.GlobalRimShadowRate != null)
                block.SetFloat(prop ? "_RimShadow" : "_RimShadowRate", color.GlobalRimShadowRate._value);
            if (color.OutlineWidthPower != null)
                block.SetFloat("_OutlineWidth", color.OutlineWidthPower._value * .325f);
            if (color.OutlineColor != null)
            {
                var outline = color.OutlineColor._value;
                int mode = color.OutlineColorBlendType?._isValid == true ? color.OutlineColorBlendType._intValue : 0;
                outline.a = mode == 0 ? (1f - outline.a) * .5f : mode == 1 ? outline.a * .5f + .5f : .5f;
                block.SetColor("_OutlineColor", outline);
            }
        }

        internal void UpdateActorLighting(UmaContainerCharacter model)
        {
            if (!actorToonValidity.ContainsKey(model) || !actorLighting.TryGetValue(model, out var lighting))
                return;
            var head = model.HeadToonBaseTransform ? model.HeadToonBaseTransform : model.HeadBone?.transform;
            if (!head)
                return;
            var holder = model.Head ? model.Head.GetComponent<AssetHolder>() : null;
            var offsets = UmaContainerCharacter.ReadLiveHeadLightingBaseOffsets(holder, Vector3.zero) * model.BodyScale;
            lighting.Apply(head.position, head.up, head.forward, head.rotation, offsets);
        }

        private void ApplyEnvironmentDirection()
        {
            if (homeLightmap.HasValue)
            {
                directionalLight.transform.localRotation = Quaternion.Euler(resources.Hall.Environment._LightRotation);
                return;
            }
            directionalLight.enabled = environment?.DirectionalLightParam != null;
            if (!directionalLight.enabled)
                return;
            var direction = environment.DirectionalLightParam;
            directionalLight.transform.localRotation = Quaternion.Euler(direction.LightRotation);
            if (reverseLight)
            {
                var rotation = directionalLight.transform.localRotation;
                directionalLight.transform.localRotation = new Quaternion(rotation.x, -rotation.y, -rotation.z, rotation.w);
            }
        }

        public void SetActorVisible(StoryTimelineActor actor, bool visible)
        {
            if (visible && stations.Values.Contains(actor.TimelineParent.parent))
                foreach (var other in actors)
                    if (other != actor && other.TimelineParent.parent == actor.TimelineParent.parent && !other.IsFadingOut)
                        other.Model.gameObject.SetActive(false);
            actor.Model.gameObject.SetActive(visible);
        }

        public void Sample(int eventFrame, float presentationFrame, float waitingFrame, float elapsedSeconds = 0f, bool highSpeed = false)
        {
            RestoreScreenNoise();
            stillPlaybackClock += elapsedSeconds;
            if (homeSky) homeSky.Rotate(Vector3.up, resources.Hall.Environment._skydomeRotationAngle * elapsedSeconds);
            SampleObjects(eventFrame, highSpeed);
            var next = block.BgTrack?.Enable == true
                ? StoryTimelineActor.Latest<StoryTimelineBgClipData>(block.BgTrack.ClipList, eventFrame) : null;
            bool backgroundChanged = next && next != background;
            if (backgroundChanged)
            {
                if (next.Category == 1)
                {
                    var singleModeOffset = root.transform.Find("3D/CameraNode/SingleStillOffset");
                    singleModeOffset.SetPositionAndRotation(new Vector3(0f, -.12f, 0f), Quaternion.identity);
                    singleModeOffset.localScale = new Vector3(.27076924f, .715f, 1f);
                    if (!singleModeBackground)
                    {
                        var surface = GameObject.CreatePrimitive(PrimitiveType.Quad);
                        UnityEngine.Object.Destroy(surface.GetComponent<Collider>());
                        surface.transform.SetParent(root.transform.Find("3D/CameraNode/SingleStillOffset/SingleStillImage"), false);
                        surface.layer = CharacterLayer;
                        singleModeBackground = surface.GetComponent<MeshRenderer>();
                        singleModeBackground.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        singleModeBackground.receiveShadows = false;
                        var material = new Material(Shader.Find("Unlit/Texture")) { renderQueue = 2004 };
                        materials.Add(material);
                        singleModeBackground.sharedMaterial = material;
                    }
                    singleModeBackground.sharedMaterial.mainTexture = resources.Load<Texture2D>(SingleModeBackgroundPath(next));
                    singleModeBackground.gameObject.SetActive(true);
                    singleModeBackground.enabled = true;
                }
                else if (singleModeBackground)
                {
                    singleModeBackground.enabled = false;
                    singleModeBackground.gameObject.SetActive(false);
                }
                loopTarget = null;
                if (next.BgInfoList?.FirstOrDefault()?.IsLoop == true && next.Category != 1)
                {
                    var target = NextBackground(next);
                    if (target && target.BgInfoList?.FirstOrDefault()?.IsLoop == true)
                        loopTarget = target;
                }
                for (int index = 0; index < backgrounds.Length; index++)
                {
                    var info = next.BgInfoList != null && index < next.BgInfoList.Count ? next.BgInfoList[index] : null;
                    backgrounds[index].enabled = next.Category != 1 && info != null && info.IsEnable;
                    if (!backgrounds[index].enabled || !info.IsLoop) loopOffsets[index] = 0f;
                    if (backgrounds[index].enabled)
                    {
                        var material = backgrounds[index].sharedMaterial;
                        // StaticVariableDefine.Story.StoryCameraController uses 16.056 x 8.234
                        // for loop layers, versus the scene nodes' 13.38 x 8.234.
                        float scale = info.IsLoop ? 1.2f : 1f;
                        bool flip = index == 0 && backgroundOffset && backgroundOffset.IsHorizontalFlip;
                        backgrounds[index].transform.localScale = new Vector3(flip ? -scale : scale, 1f, 1f);
                        bool layered = info.IsLayered || info.IsLoop;
                        bool overlay = layered && index > 0;
                        material.shader = Shader.Find(overlay ? "Unlit/Transparent" : "Unlit/Texture");
                        material.renderQueue = layered ? 1980 + index : -1;
                        var texture = resources.Load<Texture2D>(BackgroundPath(info, index));
                        if (info.IsLoop && texture.wrapModeU != TextureWrapMode.Repeat)
                        {
                            loopWrapModes[texture] = texture.wrapModeU;
                            texture.wrapModeU = TextureWrapMode.Repeat;
                        }
                        material.mainTexture = texture;
                        material.mainTextureOffset = new Vector2(loopOffsets[index], 0f);
                    }
                }
                // JP ShowBackgroundProcess updates the shared offset node in layer order.
                // Resolve the final enabled layer after any race background substitution.
                var layout = next.BgInfoList?.LastOrDefault(layer => layer?.IsEnable == true && layer.MainBgId != -1 && layer.SubBgId != -1);
                backgroundLayout = useStoryBackground && singleModeStory && next.Category == 0 &&
                    layout != null && !layout.IsVerticalBg && !layout.IsFlowBg
                    ? UmaDatabaseController.Instance.ReadStoryBackgroundOffset(layout.MainBgId, layout.SubBgId, layout.OffsetId)
                    : (0f, 0f, 1f, 1f);
                background = next;
                backgroundFadeEnd = 0;
                if (next.IsCrossFade && next.Lerp != 0 && backgrounds[0].enabled)
                    BeginBackgroundFade(next);
                MotionSeFloorMaterial = next.FloorMaterialId;
                flowFrame = 0;
                var nextEnvironment = LoadEnvironment(EnvironmentPath(next));
                ApplyAdditiveBackground(nextEnvironment, next);
                if (nextEnvironment)
                {
                    bool changed = !environment || !environment.HasSameBackground(nextEnvironment);
                    environment = nextEnvironment;
                    LightingEnvironmentStart = imageBlockStart + next.StartFrame;
                    if (changed) ApplyEnvironmentPostEffects();
                    LightingRevision++;
                    ApplyEnvironmentDirection();
                    foreach (var actor in actors)
                        ApplyLighting(actor, null);
                }
            }
            if (backgroundFadeEnd > 0)
                backgrounds[0].sharedMaterial.SetFloat("_Mix", Mathf.InverseLerp(background.StartFrame, backgroundFadeEnd, presentationFrame));
            SampleBg3D(presentationFrame);
            ApplyBg3DMaterialTime(imageBlockStart + eventFrame);
            if (background?.BgInfoList?.Count > 0 && background.Category != 1 && background.BgInfoList[0].IsFlowBg)
                backgrounds[0].sharedMaterial.mainTexture = resources.Load<Texture2D>(BackgroundPath(background.BgInfoList[0], flowFrame % 10));
            var offset = StoryTimelineActor.Latest<StoryTimelineBgOffsetClipData>(block.BgTrack?.StoryTimelineBgOffsetTrackData?.ClipList, eventFrame);
            if (offset && offset != backgroundOffset)
            {
                backgroundOffset = offset;
                ApplyBackgroundTransform();
                float width = Mathf.Abs(backgrounds[0].transform.localScale.x);
                backgrounds[0].transform.localScale = new Vector3(offset.IsHorizontalFlip ? -width : width, 1f, 1f);
                if (reverseLight != offset.ApplyEnvParamOnFlipBg)
                {
                    reverseLight = offset.ApplyEnvParamOnFlipBg;
                    LightingRevision++;
                    ApplyEnvironmentDirection();
                }
            }
            else if (backgroundChanged && useStoryBackground)
                ApplyBackgroundTransform();
            var shot = StoryTimelineActor.Latest<StoryTimelineCameraClipData>(block.CameraTrack?.ClipList, eventFrame);
            UpdateShot(Camera, shot, ref previousCamera, ref mainShotStart, presentationFrame, waitingFrame);
            if (FadeCamera && resources.Timeline.MultiCameraCount > 0)
            {
                FadeCamera.aspect = Camera.aspect;
                var secondary = block.MultiCameraTrackList?.FirstOrDefault();
                var multiShot = secondary?.Enable == true ? StoryTimelineActor.Latest<StoryTimelineCameraClipData>(secondary.ClipList, eventFrame) : null;
                UpdateShot(FadeCamera, multiShot, ref previousMultiCamera, ref multiShotStart, presentationFrame, waitingFrame);
                var track = block.CameraTransitionTrack;
                var key = track?.Enable == true ? StoryTimelineActor.Latest<StoryTimelineCameraTransitionClipData>(track.ClipList, eventFrame) : null;
                if (key && key != transition)
                {
                    transition = key;
                    transitionStart = imageBlockStart + key.StartFrame;
                }
                CameraTransitionRate = transition ? transition.Rate(imageBlockStart + eventFrame - transitionStart) : 0f;
            }
            SampleLoopBlur(presentationFrame);
            SamplePostEffects(imageBlockStart + eventFrame);
            SampleScreenNoise(eventFrame, presentationFrame);
            UpdateBg3DBillboards(Camera);
            SampleObjectCameras();
            SampleSingleImage(eventFrame, presentationFrame);
            SampleStill(presentationFrame, eventFrame);
        }

        // JP ShowBackgroundProcess and ApplyBackgroundOffset compose the camera
        // eye level with the authored offset. Grand Live and home own their layout.
        private void ApplyBackgroundTransform()
        {
            var position = backgroundOffset ? backgroundOffset.Position : Vector3.zero;
            var scale = backgroundOffset ? backgroundOffset.Scale : Vector3.one;
            position.x += backgroundLayout.X;
            position.y += backgroundLayout.Y;
            scale.x *= backgroundLayout.Width;
            scale.y *= backgroundLayout.Height;
            if (singleModeLayout)
            {
                position.y -= .25f;
                scale.x *= .89f;
                scale.y *= .89f;
            }
            if (useStoryBackground && storyCategory != 8 &&
                (storyCategory != 2 || background && background.UseEyeLevelOffset) &&
                (!background || background.Category == 0 && background.BgInfoList?.FirstOrDefault()?.IsVerticalBg != true))
                position.y -= .7f;
            backgroundOffsetNode.SetPositionAndRotation(position, backgroundOffset ? Quaternion.Euler(backgroundOffset.Rotation) : Quaternion.identity);
            backgroundOffsetNode.localScale = scale;
        }

        private readonly float[] loopOffsets = new float[3];
        private readonly Dictionary<Texture, TextureWrapMode> loopWrapModes = new();
        private StoryTimelineBgClipData loopTarget;

        private StoryTimelineBgClipData NextBackground(StoryTimelineBgClipData current) =>
            block.BgTrack.ClipList.OfType<StoryTimelineBgClipData>()
                .Where(key => key && key.IsEnableClip && key.StartFrame > current.StartFrame)
                .OrderBy(key => key.StartFrame).FirstOrDefault();

        // Consume each playback step once, including time held on a text boundary.
        // Changing speed preserves the UV phase (JP KeepLoopOffset).
        internal void AdvanceLoopBackground(float seconds, float frame)
        {
            if (!background || background.Category == 1 || background.BgInfoList == null || seconds <= 0f) return;
            float weight = loopTarget ? Mathf.InverseLerp(background.StartFrame, loopTarget.StartFrame, frame) : 0f;
            for (int i = 0; i < backgrounds.Length && i < background.BgInfoList.Count; i++)
            {
                if (!backgrounds[i].enabled || !background.BgInfoList[i].IsLoop) continue;
                float speed = background.BgInfoList[i].LoopSpeed;
                if (loopTarget && i < loopTarget.BgInfoList.Count)
                    speed = Mathf.Lerp(speed, loopTarget.BgInfoList[i].LoopSpeed, weight);
                loopOffsets[i] = Mathf.Repeat(loopOffsets[i] + seconds * speed, 1f);
                backgrounds[i].sharedMaterial.mainTextureOffset = new Vector2(loopOffsets[i], 0f);
            }
        }

        private void BeginBackgroundFade(StoryTimelineBgClipData current)
        {
            // JP InitBackgroundCrossFade blends to layer zero of the next enabled key.
            var incoming = NextBackground(current);
            var info = incoming?.BgInfoList?.FirstOrDefault();
            if (info?.IsEnable != true || incoming.Category == 1) return;

            var material = backgrounds[0].sharedMaterial;
            var outgoing = material.mainTexture;
            material.shader = Resources.Load<Shader>("Story/StoryRaceStill");
            material.renderQueue = 2000;
            material.mainTexture = outgoing;
            material.SetTexture("_NextTex", resources.Load<Texture2D>(BackgroundPath(info, 0)));
            var full = new Vector4(1f, 1f, 0f, 0f);
            material.SetVector("_Crop", full);
            material.SetVector("_NextCrop", full);
            backgroundFadeEnd = incoming.StartFrame;
        }

        private void UpdateShot(Camera target, StoryTimelineCameraClipData shot, ref StoryTimelineCameraClipData previous,
            ref int start, float presentationFrame, float waitingFrame)
        {
            if (shot && shot != previous)
            {
                start = imageBlockStart + shot.StartFrame;
                foreach (var actor in actors)
                    actor.AdjustPositionY(shot.CharaPosYEnabled);
            }
            if (!shot)
                shot = previous;
            if (!shot)
                return;
            float seconds = (Mathf.Max(0f, imageBlockStart + presentationFrame - start) +
                (shot.IsAddWaitingTime ? waitingFrame : 0f)) / StoryTimelinePlayback.FramesPerSecond;
            var animation = target.transform.parent;
            switch (shot.PresetType)
            {
                case 0:
                    var curves = shot.SelectCameraAnimation;
                    if (shot.IsUseNewEvaluate)
                        seconds = Mathf.Min(seconds, shot.ClipLength / StoryTimelinePlayback.FramesPerSecond);
                    animation.localPosition = new Vector3(Evaluate(curves.CurveX, seconds, defaultCameraPosition.x),
                        Evaluate(curves.CurveY, seconds, defaultCameraPosition.y), Evaluate(curves.CurveZ, seconds, defaultCameraPosition.z));
                    animation.localEulerAngles = new Vector3(Evaluate(curves.CurveRotX, seconds, 0f),
                        Evaluate(curves.CurveRotY, seconds, 0f), Evaluate(curves.CurveRotZ, seconds, 0f));
                    target.fieldOfView = Evaluate(curves.CurveFov, seconds, 13f);
                    break;
                case 1:
                    break;
                case 2:
                    animation.position = shot.ManualCameraParameter.CameraPosition;
                    animation.eulerAngles = shot.ManualCameraParameter.CameraRotation;
                    target.fieldOfView = shot.ManualCameraParameter.FieldOfView;
                    break;
                case 3:
                    if (!string.IsNullOrEmpty(shot.MotionCameraParameter.Path))
                    {
                        if (!cameraMotions.TryGetValue(target, out var motion))
                            cameraMotions.Add(target, motion = new MotionCameraSampler(root.transform));
                        if (shot != previous)
                            motion.Bind(resources.Load<AnimationClip>(shot.MotionCameraParameter.Path));
                        float progress = seconds * StoryTimelinePlayback.FramesPerSecond / Mathf.Max(1, shot.ClipLength);
                        var pose = motion.Sample(progress * shot.MotionCameraParameter.Speed);
                        animation.SetLocalPositionAndRotation(pose.Position, pose.Rotation);
                        target.fieldOfView = pose.Fov;
                    }
                    break;
                case 4:
                    if (shot != previous)
                        ApplyCameraPreset(shot.PresetCameraParameter.PresetIndex, animation);
                    target.fieldOfView = shot.PresetCameraParameter.CurveFov.Evaluate(seconds);
                    break;
                default:
                    throw new NotSupportedException("Story camera preset needs its original setting data: " + shot.PresetType);
            }
            // ManualCameraOffsetter uses the render aspect, with zero offset at 16:9.
            // The background has a separate node between the scripted offset and shake.
            float aspect = target.aspect;
            bool vertical = aspect < 16f / 9f;
            float amount = shot.AspectCorrectionType == 2 && shot.PresetType != 1
                ? Mathf.InverseLerp(16f / 9f, vertical ? 4f / 3f : 13f / 6f, aspect) : 0f;
            target.transform.localPosition = (vertical ? shot.VerticalOffsetPosition : shot.HorizontalOffsetPosition) * amount;
            target.transform.localRotation = Quaternion.Euler((vertical ? shot.VerticalOffsetRotation : shot.HorizontalOffsetRotation) * amount);
            if (target == Camera)
                backgroundAspectNode.localPosition = (vertical ? shot.VerticalBgAspectOffset : shot.HorizontalBgAspectOffset) * amount;
            if (shot.IsCustumNearFar)
            {
                target.nearClipPlane = shot.NearPlane;
                target.farClipPlane = shot.FarPlane;
            }
            previous = shot;
        }

        public static IEnumerable<string> ResourcePaths(StoryTimelineData timeline)
        {
            var stillGroups = new HashSet<int>();
            foreach (var block in timeline.BlockList)
                if (block.StillTrack?.Enable == true && block.StillTrack.ClipList != null)
                    foreach (var clip in block.StillTrack.ClipList.OfType<StoryTimelineStillClipData>())
                    {
                        if (!clip || !clip.IsEnableClip || !clip.IsVisible) continue;
                        if (clip.UseCommonParticle) yield return SingleImageParticlePath;
                        if (stillGroups.Add(clip.StoryStillGroupId))
                            foreach (var path in UmaDatabaseController.Instance.ReadStoryStillPaths(clip.StoryStillGroupId))
                                if (UmaViewerMain.Instance.AbList.ContainsKey(path))
                                    yield return path;
                                else
                                    Debug.LogWarning("Story Still prefab is not indexed: " + path);
                    }
            foreach (string path in SingleImageResourcePaths(timeline))
                yield return path;
            foreach (string path in ObjectKeys(timeline).Select(key => key.Path).Distinct())
                if (UmaViewerMain.Instance.AbList.ContainsKey(path))
                    yield return path;
                else
                    Debug.LogWarning("Story object prefab is not indexed: " + path);
            if (timeline.Use3DBg && timeline.BlockList.Select(block => block.Bg3DTrack)
                .Any(track => track?.Enable == true && track.ClipList != null &&
                    track.ClipList.OfType<StoryTimelineBg3DClipData>().Any(UsesBg3DCircleShadow)))
            {
                yield return Bg3DCircleShadowPrefab;
                yield return Bg3DCircleShadowMaterial;
            }
            foreach (var track in timeline.BlockList.Select(block => block.Bg3DTrack).Where(track => track?.Enable == true))
                foreach (var clip in track.ClipList?.OfType<StoryTimelineBg3DClipData>() ?? Enumerable.Empty<StoryTimelineBg3DClipData>())
                    if (clip && clip.IsEnableClip && !clip.IsDestory)
                    {
                        if (!string.IsNullOrEmpty(clip.BgPath)) yield return clip.BgPath;
                        if (!string.IsNullOrEmpty(clip.EnvPath)) yield return clip.EnvPath;
                    }
            foreach (var block in timeline.BlockList)
            {
                foreach (var clip in block.BgTrack?.ClipList?.OfType<StoryTimelineBgClipData>() ?? Enumerable.Empty<StoryTimelineBgClipData>())
                    if (clip && clip.IsEnableClip)
                    {
                        if (clip.Category == 1 || clip.UseCommonParticle) yield return SingleImageParticlePath;
                        if (clip.Category == 1)
                        {
                            yield return SingleModeBackgroundPath(clip);
                            continue;
                        }
                        string envPath = EnvironmentPath(clip);
                        if (envPath != null && UmaViewerMain.Instance.AbList.ContainsKey(envPath))
                            yield return envPath;
                        for (int index = 0; index < clip.BgInfoList.Count; index++)
                            if (clip.BgInfoList[index].IsEnable)
                            {
                                yield return BackgroundPath(clip.BgInfoList[index], index);
                                if (index == 0 && clip.BgInfoList[index].IsFlowBg)
                                    for (int texture = 1; texture < 10; texture++)
                                        yield return BackgroundPath(clip.BgInfoList[index], texture);
                            }
                    }
                foreach (var cameraTrack in new[] { block.CameraTrack }.Concat(block.MultiCameraTrackList ?? Enumerable.Empty<StoryTimelineTypes.StoryTimelineCameraTrackData>()))
                foreach (var clip in cameraTrack?.ClipList?.OfType<StoryTimelineCameraClipData>() ?? Enumerable.Empty<StoryTimelineCameraClipData>())
                    if (clip && clip.IsEnableClip)
                    {
                        if (clip.PresetType == 3 && !string.IsNullOrEmpty(clip.MotionCameraParameter.Path))
                            yield return clip.MotionCameraParameter.Path;
                        if (clip.PresetType == 4)
                            yield return StoryCameraSettingPreset.ResourcePath;
                    }
            }
        }

        private int flowFrame;
        internal void AdvanceBackground() => flowFrame++;

        private static string SingleModeBackgroundPath(StoryTimelineBgClipData clip)
        {
            var info = clip.BgInfoList[0];
            return $"story/still/{info.TransformId:D2}/{info.VariationId:D4}/singlemode_still_{info.MainBgId:D9}_{info.SubBgId:D2}";
        }

        private static string BackgroundPath(StoryTimelineTypes.BgInfo info, int index)
        {
            if (info.IsFlowBg)
                return $"story/flowbg/{info.MainBgId:D3}_{info.SubBgId:D5}_{info.TransformId:D4}_{info.VariationId:D2}/flbg_{info.MainBgId:D3}_{info.SubBgId:D5}_{info.TransformId:D4}_{info.VariationId:D2}_{index:D3}";
            if (info.IsLoop)
                return $"story/loopbg/{info.MainBgId:D4}_{info.SubBgId:D5}/lpbg_{info.MainBgId:D4}_{info.SubBgId:D5}_{index}";
            if (info.IsVerticalBg)
                return $"bg/vertical_bg_{info.MainBgId:D4}_{info.SubBgId:D5}";
            if (info.IsStoryStill)
                return $"story/still/{info.TransformId:D2}/{info.VariationId:D4}/{info.MainBgId:D9}/story_still_{info.MainBgId:D9}_{info.SubBgId:D2}";
            if (info.IsLayered)
                return $"story/layeredbg/{info.MainBgId:D4}_{info.SubBgId:D5}/lyrbg_{info.MainBgId:D4}_{info.SubBgId:D5}_{index}";
            return $"bg/bg_{info.MainBgId:D4}_{info.SubBgId:D5}";
        }

        private static string AdditivePath(StoryEnvParam env, StoryTimelineBgClipData key)
        {
            bool replace = key && key.IsOverrideAdditiveTexture;
            if ((!replace && !env) || (key && key.Category == 1)) return null;
            bool enabled = replace ? key.UseAdditiveTexture : env.IsTreeSunbeams;
            int id = replace ? key.AdditiveId : env.AdditiveBgId;
            return enabled && id >= 0 ? $"bg/additive/additive_{id:D5}" : null;
        }

        // These dependencies are specified by the environment asset, after the first download.
        internal static IEnumerable<string> AdditivePaths(StoryTimelineResources owner)
        {
            var paths = new HashSet<string>();
            foreach (var block in owner.Timeline.BlockList)
            {
                if (block.BgTrack?.Enable == true && block.BgTrack.ClipList != null)
                    foreach (var key in block.BgTrack.ClipList.OfType<StoryTimelineBgClipData>())
                    {
                        if (!key || !key.IsEnableClip || key.Category == 1) continue;
                        if (key.IsOverrideAdditiveTexture)
                        {
                            string texture = AdditivePath(null, key);
                            if (texture != null) yield return texture;
                        }
                        else paths.Add(EnvironmentPath(key));
                    }
                if (block.Bg3DTrack?.Enable == true && block.Bg3DTrack.ClipList != null)
                    foreach (var key in block.Bg3DTrack.ClipList.OfType<StoryTimelineBg3DClipData>())
                        if (key && key.IsEnableClip && !key.IsDestory) paths.Add(key.EnvPath);
            }
            foreach (string path in paths)
            {
                if (string.IsNullOrEmpty(path) || !UmaViewerMain.Instance.AbList.TryGetValue(
                    path.Replace('\\', '/').ToLowerInvariant(), out var entry)) continue;
                string texture = AdditivePath(owner.Load<StoryEnvParam>(entry.Name), null);
                if (texture != null) yield return texture;
            }
        }

        private MeshRenderer additiveBackground;

        private void ApplyAdditiveBackground(StoryEnvParam env, StoryTimelineBgClipData key)
        {
            if (additiveBackground) additiveBackground.enabled = false;
            if (!env) return;
            string path = AdditivePath(env, key);
            if (path == null || !UmaViewerMain.Instance.AbList.TryGetValue(path, out var entry) ||
                !UmaViewerDownload.IsAssetCached(entry)) return;
            if (!additiveBackground)
            {
                // JP StorySceneController.ChangeBackgroundAdditive draws only on nonzero stencil.
                var shader = ShaderManager.GetShader(ShaderManager.ShaderKinds.StoryStillCharacterAdd);
                if (!shader || !shader.isSupported) return;
                additiveBackground = CreateBackground("BgAdditive", 3, shader);
                var material = additiveBackground.sharedMaterial;
                material.SetInt("_Stencil", 0);
                material.SetInt("_StencilComp", (int)CompareFunction.NotEqual);
                material.renderQueue = 3000;
            }
            var overlay = additiveBackground.sharedMaterial;
            overlay.mainTexture = resources.Load<Texture2D>(path);
            overlay.SetColor("_Color", key && key.IsOverrideAdditiveTexture ? key.AdditiveTextureColor : env.TreeSunbeamsColor);
            additiveBackground.enabled = true;
        }

        private MeshRenderer CreateBackground(string name, int index, Shader shader)
        {
            var node = root.GetComponentsInChildren<Transform>(true).Single(value => value.name == name);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            UnityEngine.Object.Destroy(quad.GetComponent<Collider>());
            quad.name = "Story background texture";
            quad.layer = CharacterLayer;
            quad.transform.SetParent(node, false);
            quad.transform.localPosition = new Vector3(0, 0, -index * .001f);
            var material = new Material(shader);
            materials.Add(material);
            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.enabled = false;
            return renderer;
        }

        private StoryEnvParam LoadEnvironment(string path)
        {
            if (path == null || !UmaViewerMain.Instance.AbList.TryGetValue(path.Replace('\\', '/').ToLowerInvariant(), out var entry) ||
                !UmaViewerDownload.IsAssetCached(entry))
                return null;
            return resources.Load<StoryEnvParam>(entry.Name);
        }

        private static string EnvironmentPath(StoryTimelineBgClipData clip)
        {
            if (clip.BgInfoList == null || clip.EnvReferenceId < 0 || clip.EnvReferenceId >= clip.BgInfoList.Count)
                return null;
            var info = clip.BgInfoList[clip.EnvReferenceId];
            if (info == null || info.IsStoryStill || info.MainBgId < 0 || info.SubBgId < 0)
                return null;
            if (clip.BgInfoList.Any(bg => bg != null && bg.IsFlowBg))
                return $"story/env/story/ast_prm_story{info.MainBgId:D3}_{info.SubBgId:D5}_{info.TransformId:D4}_{info.VariationId:D2}";
            return $"story/env/story/ast_prm_story{info.MainBgId:D4}_{info.SubBgId:D5}";
        }

        private void ApplyCameraPreset(int index, Transform animation)
        {
            if (!cameraPresets)
                cameraPresets = resources.Load<StoryCameraSettingPreset>(StoryCameraSettingPreset.ResourcePath);
            if (index < 0 || index >= cameraPresets.PresetList.Count)
                return;
            var preset = cameraPresets.PresetList[index];
            animation.position = preset.CameraPos;
            if (preset.CameraPresetType == 0)
            {
                int positionIndex = (preset.CameraPositionOriginIndex & 255) - 10;
                var positions = new[] { "C", "L", "R", "LC", "RC", "EL1" };
                if (positionIndex < 0 || positionIndex >= positions.Length)
                    return;
                var model = FindActor(positions[positionIndex])?.Model;
                if (!model)
                    return;
                if (preset.IsCharaHeightOffset)
                {
                    var position = preset.CameraPos;
                    position.y *= model.LiveTotalScale;
                    animation.position = position;
                }
                int part = preset.CameraPositionOriginIndex >> 8;
                animation.LookAt(CameraTarget(model, part) + preset.LookAtPosOffset);
            }
            else if (preset.CameraPresetType == 1)
            {
                var direction = preset.LookAtPos + preset.LookAtPosOffset - preset.CameraPos;
                if (direction.sqrMagnitude > float.Epsilon)
                    animation.rotation = Quaternion.LookRotation(direction);
            }
            else if (preset.CameraPresetType == 2)
                animation.localRotation = Quaternion.Euler(preset.CameraRot);
        }

        private static Vector3 CameraTarget(UmaContainerCharacter model, int part)
        {
            var bones = model.GetComponentsInChildren<Transform>(true);
            if (part == 3)
            {
                var left = bones.FirstOrDefault(value => value.name == "Knee_L");
                var right = bones.FirstOrDefault(value => value.name == "Knee_R");
                return ((left ? left.position : Vector3.zero) + (right ? right.position : Vector3.zero)) * .5f;
            }
            string name = part == 0 ? "Head" : part == 1 ? "Chest" : "Hip";
            var target = part == 0 && model.HeadBone ? model.HeadBone.transform : bones.FirstOrDefault(value => value.name == name);
            return target ? target.position : Vector3.zero;
        }

        private Transform Build(JObject data, Transform parent)
        {
            var node = new GameObject((string)data["name"]).transform;
            node.SetParent(parent, false);
            node.localPosition = data["position"].ToObject<Vector3>();
            node.localRotation = data["rotation"].ToObject<Quaternion>();
            node.localScale = data["scale"].ToObject<Vector3>();
            if (data["camera"] is JObject parameters)
            {
                var camera = node.gameObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.fieldOfView = (float)parameters["field of view"];
                camera.nearClipPlane = (float)parameters["near clip plane"];
                camera.farClipPlane = (float)parameters["far clip plane"];
                if (node.name == "Chara3dCamera")
                    Camera = camera;
                else if (node.name == "MultiCamera1")
                    FadeCamera = camera;
            }
            foreach (var child in data["children"].OfType<JObject>())
                Build(child, node);
            node.gameObject.SetActive((bool)data["active"]);
            return node;
        }

        private static float Evaluate(AnimationCurve curve, float time, float fallback) => curve != null && curve.length > 0 ? curve.Evaluate(time) : fallback;

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= BeginStoryCameraRendering;
            RenderPipelineManager.endCameraRendering -= EndStoryCameraRendering;
            foreach (var entry in renderFovs)
                if (entry.Key && entry.Value.HasValue) entry.Key.fieldOfView = entry.Value.Value;
            renderFovs.Clear();
            modelQueues.Clear();
            foreach (var motion in cameraMotions.Values) motion.Dispose();
            cameraMotions.Clear();
            RestoreStorySun();
            SetSingleImageParticles(false);
            ClearImageParticles(stillImageEmitters, stillImageSystems);
            ReleaseStillTexture();
            if (homeCameraEffect) UnityEngine.Object.Destroy(homeCameraEffect);
            DisposeBg3DCircleShadows();
            DisposeBg3D();
            DisposeObjects();
            foreach (var pair in loopWrapModes)
                if (pair.Key) pair.Key.wrapModeU = pair.Value;
            foreach (var material in materials)
                UnityEngine.Object.Destroy(material);
            UnityEngine.Object.Destroy(root);
        }
    }
}
