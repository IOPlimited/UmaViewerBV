using System;
using LiveQueue = Gallop.Live.LiveModelRenderQueue;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Gallop
{
    public sealed partial class StoryRaceView : IDisposable
    {
        private sealed class Actor
        {
            public readonly UmaContainerCharacter Model;
            public readonly int ReplayIndex;
            public Renderer[] Renderers, CameraRenderers;
            public List<(Material Material, int Offset)> AlphaMaterials;
            public bool UpdatingHidden { get; private set; }
            private List<Renderer> hidden;
            private bool animateOnce, usesProjectorBounds;
            public readonly StoryRaceTrack<StoryRaceTypes.CourseCharacterTransformParam> Transform;
            public readonly StoryRaceTrack<StoryRaceTypes.CourseCharacterMotionParam> Motion;
            public StoryRaceTypes.CourseCharacterMotionParam CurrentMotion;
            public AnimationClip Clip;
            public AnimationClip[] RunClips;
            public AnimationClip StartClip;
            public AnimationClip OverrunClip;
            public AnimationClip FinishStart;
            public AnimationClip FinishLoop;
            public AnimationClip DefaultRun => RunClips?[1];
            public StoryRaceRunMotion Run;
            public StoryRaceReplayMotion ReplayMotion;
            public StoryRaceEarController Ear;
            public StoryRaceNodeController Nodes;
            public StoryRacePartsController Parts;
            public StoryRaceEyeController Eye;
            public StoryRaceBrowController Brow;
            public StoryRaceMouthController Mouth;
            public StoryRaceEyeTrackController EyeTrack;
            public StoryRaceFacialEffectController FacialEffect;
            public StoryRaceCharacterColorController Color;
            public StoryRaceCircleShadow Shadow;
            public StoryRaceAura Aura;
            public StoryRaceAfterGrow AfterGrow;
            public StoryRaceEyeReflection EyeReflection;
            public StoryRaceFootSmoke FootSmoke;
            public StoryRaceMotionCancel MotionCancel;
            public readonly StoryRaceSpring Spring;
            public CySpringWindParam InterpolatedWind;
            public float Distance;
            public float MotionRate = 1f;
            public Actor(UmaContainerCharacter model, int replayIndex,
                StoryRaceTypes.CourseCharacterTransformGroup transform, StoryRaceTypes.CourseCharacterMotionGroup motion)
            {
                Model = model;
                ReplayIndex = replayIndex;
                Transform = new StoryRaceTrack<StoryRaceTypes.CourseCharacterTransformParam>(transform?.TransformParamArray, key => key._startDistance);
                Motion = new StoryRaceTrack<StoryRaceTypes.CourseCharacterMotionParam>(motion?.MotionParamArray, key => key._startDistance);
                if ((Motion.Count > 0 || Transform.Count > 0) && model.LiveCySpringController)
                    Spring = new StoryRaceSpring(model.LiveCySpringController);
            }

            public void SetVisibility(bool visible, bool updateInvisible, bool forceOnce)
            {
                bool update = visible || updateInvisible;
                if (Model.gameObject.activeSelf != update) Model.gameObject.SetActive(update);
                animateOnce = forceOnce && !updateInvisible;
                SetCulling(updateInvisible || forceOnce);
                bool hide = update && !visible;
                if (hide == UpdatingHidden) return;
                UpdatingHidden = hide;
                if (hide)
                {
                    // The body list predates the shadow, sweat and foot effects.
                    // Include those children and preserve any existing render masks.
                    hidden ??= new List<Renderer>();
                    Model.GetComponentsInChildren(true, hidden);
                    hidden.RemoveAll(renderer => renderer.forceRenderingOff);
                    foreach (var renderer in hidden) renderer.forceRenderingOff = true;
                }
                else
                {
                    foreach (var renderer in hidden) if (renderer) renderer.forceRenderingOff = false;
                    hidden.Clear();
                }
            }

            public void HoldAnimation()
            {
                if (!animateOnce) return;
                animateOnce = false;
                SetCulling(false);
            }

            public void EnableProjectorBounds()
            {
                // A preview mesh has a 100 m box that intersects unrelated projectors.
                // Keep the pose current off camera so cuts see the right bones on frame one.
                usesProjectorBounds = true;
                SetCulling(true);
                foreach (var renderer in Renderers)
                {
                    if (!(renderer is SkinnedMeshRenderer skin)) continue;
                    skin.ResetLocalBounds();
                    skin.updateWhenOffscreen = true;
                }
            }

            private void SetCulling(bool always)
            {
                var animator = Model.UmaAnimator;
                var mode = always || usesProjectorBounds
                    ? AnimatorCullingMode.AlwaysAnimate : AnimatorCullingMode.CullUpdateTransforms;
                if (animator && animator.cullingMode != mode) animator.cullingMode = mode;
            }
        }

        private readonly StoryRaceResources resources;
        private readonly UmaViewerBuilder builder;

        private readonly bool landscape;
        private readonly List<Actor> actors = new List<Actor>();
        private readonly StoryRaceDirtController dirt = new StoryRaceDirtController();
        private readonly Dictionary<int, Actor> actorsBySlot = new Dictionary<int, Actor>();
        private GameObject root;
        private Camera camera;
        private StoryRacePostEffects postEffects;
        private Transform sky;
        private Transform courseRoot;
        private StoryRaceGrassFur courseGrass;
        private Transform courseTrees;
        private StoryRaceGate startGate;
        private static readonly int CourseAppTime = Shader.PropertyToID("_AppTime");
        private readonly List<Renderer> timedCourseRenderers = new();
        private float courseTime;
        private StoryRaceCourseEffect courseEffect;
        private StoryRaceWeather weather;
        private StoryRaceResultBoard resultBoard;
        private StoryRaceAudience audience;
        private StoryRaceTrack<StoryRaceTypes.CourseRacecourseParam> courseKeys;
        private StoryRaceEventTrack events;
        private GameObject halon;
        private bool initialHalon;
        private readonly Dictionary<string, (GameObject target, bool initial)> courseObjects = new();
        private readonly Dictionary<Material, (Material target, Shader shader, Texture light)> courseMaterials = new();
        private readonly Dictionary<int, (GameObject target, bool initial)> audienceGroups = new();
        private readonly List<(GameObject target, float hideFrom)> cameraFences = new();
        private int lastCourseIndex = -2;
        private Vector2? monitorGrain;
        private StoryRaceTrack<StoryRaceTypes.CourseSkyParam> skyKeys;
        private float skyDegreesPerSecond;
        private bool environmentActive;
        private readonly Dictionary<string, Vector4> previousEnvironmentVectors = new Dictionary<string, Vector4>();
        private readonly Dictionary<string, float> previousEnvironmentFloats = new Dictionary<string, float>();
        private Canvas canvas;
        private RenderTexture texture;
        private RawImage viewport;
        private Material presentation;
        private sealed class WordChannel
        {
            public StoryRaceTrack<StoryRaceTypes.CourseWordParam> Track;
            public StoryRaceTypes.CourseWordParam Current;
            public Text Label;
            public int FontSize;
            public float MaxWidth;

            public void SetCaption(string caption)
            {
                if (Label.text == caption) return;
                Label.text = caption;
                Label.fontSize = FontSize;
                if (caption.Length == 0) return;
                float width = Label.preferredWidth;
                if (width > MaxWidth)
                    Label.fontSize = Mathf.Max(1, Mathf.FloorToInt(FontSize * MaxWidth / width));
            }
        }

        private readonly WordChannel[] words = { new WordChannel(), new WordChannel() };
        private readonly Dictionary<int, StoryRaceTypes.Key> wordText = new Dictionary<int, StoryRaceTypes.Key>();
        private StoryRaceAudio audio;
        private RaceStoryChoiceController choiceController;
        private bool disposed;
        private StoryRaceTrack<StoryRaceTypes.CourseRaceProgressParam> raceProgress;
        private StoryRaceTrack<StoryRaceTypes.CourseLightParam> lights;
        private StoryRaceCourseShadow shadows;
        private sealed class CameraMotion : IDisposable
        {
            private readonly StoryRaceTrack<StoryRaceTypes.CourseCameraMotionParam> cameraMotions;
            private readonly Transform motionPose;
            private PlayableGraph motionGraph;
            private AnimationClipPlayable motionClip;
            private AnimationPlayableOutput motionOutput;

            internal CameraMotion(Transform root, StoryRaceTypes.CourseCameraMotionParam[] motions)
            {
                cameraMotions = new(motions, k => k._startDistance);
                motionPose = new GameObject("Story race camera motion").transform;
                motionPose.SetParent(root, false);
                var animator = motionPose.gameObject.AddComponent<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                motionGraph = PlayableGraph.Create("Story race camera motion");
                motionGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                motionOutput = AnimationPlayableOutput.Create(motionGraph, "Camera", animator);
            }

            internal void Apply(Camera camera, float frame, StoryRaceView view)
            {
                int index = cameraMotions.LastIndex(frame);
                var key = cameraMotions.At(index);
                if (key == null || !key.AnimationClip) return;

                // A continuation keeps the preceding time origin, even if the
                // character parent changes on this key.
                var timing = key;
                for (int i = index - 1; key.IsContinuePrevParam && i >= 0; --i)
                {
                    var previous = cameraMotions.At(i);
                    if (previous.IsContinuePrevParam) continue;
                    timing = previous;
                    break;
                }
                float time = timing.HeadTime + timing.PlaySpeed *
                    Mathf.Min((frame - timing._startDistance) / 30f, timing.TimeLength);
                var parent = key.ParentType == 1 && key.ParentIndex >= 0 && key.ParentIndex < 24
                    ? view.ResolveFocalTarget(key.ParentIndex) : null;
                if (parent && key.IsParentCharacterPosition) parent = parent.Find("Position") ?? parent;
                // Keep the sampler under the race root. This avoids adding animated
                // children to an actor and reproduces SetParent in world space.
                // The bundled generic clips drive the animator root, including FOV
                // on scale X. AnimationClip.SampleAnimation misses those channels.
                if (!motionClip.IsValid() || motionClip.GetAnimationClip() != key.AnimationClip)
                {
                    if (motionClip.IsValid()) motionClip.Destroy();
                    motionClip = AnimationClipPlayable.Create(motionGraph, key.AnimationClip);
                    motionClip.SetSpeed(0);
                    motionOutput.SetSourcePlayable(motionClip);
                }
                motionClip.SetTime(time);
                motionGraph.Evaluate(0f);
                Vector3 position = motionPose.localPosition;
                Quaternion rotation = motionPose.localRotation;
                if (parent)
                {
                    position = parent.TransformPoint(position);
                    rotation = parent.rotation * rotation;
                }
                camera.transform.SetPositionAndRotation(position + key.PositionOffset,
                    rotation * key.RotationOffset * MayaCameraRotation);
                float fov = motionPose.localScale.x;
                if (key.IsValidFieldOfView)
                {
                    var next = cameraMotions.At(index + 1);
                    float value = key.FieldOfView;
                    if (next?.IsValidFieldOfView == true && next.IsAddFieldOfView == key.IsAddFieldOfView)
                        value = Mathf.Lerp(value, next.FieldOfView, Blend(frame, key._startDistance,
                            next._startDistance, next.InterpolationType, next.InterpolationCurve));
                    fov = key.IsAddFieldOfView ? fov + value : value;
                }
                camera.fieldOfView = Mathf.Clamp(fov, 1f, 179f);
                camera.nearClipPlane = key.NearClipPlane;
                camera.farClipPlane = key.FarClipPlane;
            }

            public void Dispose()
            {
                if (motionGraph.IsValid()) motionGraph.Destroy();
            }
        }

        private sealed class CameraTracks
        {
            internal readonly StoryRaceTrack<StoryRaceTypes.CourseCameraTypeParam> Types;
            internal readonly StoryRaceTrack<StoryRaceTypes.CourseCameraFovParam> Fovs;
            internal readonly StoryRaceTrack<StoryRaceTypes.CourseCameraRollParam> Rolls;
            internal readonly StoryRaceTrack<StoryRaceTypes.CourseCameraTargetInfoParam> Targets;
            internal readonly StoryRaceTrack<StoryRaceTypes.CourseCameraTargetOffsetParam> Offsets;
            internal readonly StoryRaceCameraShake Shake;
            internal CameraMotion Motion;

            internal void BindMotion(Transform root, StoryRaceTypes.CourseCameraMotionParam[] keys)
            {
                if (keys != null && Array.Exists(keys, k => k.AnimationClip))
                    Motion = new CameraMotion(root, keys);
            }

            internal int ShiftOrder { get; private set; }
            private readonly bool hasShift;
            private static readonly Color DefaultBackground = new Color32(49, 77, 121, 0);
            // Fade and monitor cameras start with Unity's defaults. Split cameras
            // start with the values on their prefab before Camera.CopyFrom.
            internal (float Near, float Far) InitialClip = (.3f, 1000f);
            private int clipIndex = -1;
            private StoryRaceTypes.CourseCameraTypeParam clipOverride;

            internal void ApplyClip(Camera camera, int index, bool main)
            {
                // Only an enabled key writes both planes. Reconstruct the last
                // effective write independently per camera, including after a seek.
                if (index != clipIndex)
                {
                    clipIndex = index;
                    clipOverride = null;
                    for (int i = index; i >= 0; --i)
                    {
                        var key = Types.At(i);
                        if (!key.IsNearFar || i < index && key._startDistance == Types.At(i + 1)._startDistance)
                            continue;
                        clipOverride = key;
                        break;
                    }
                }
                float near = clipOverride?.NearClip ?? InitialClip.Near;
                // In story mode UpdateCameraViewRange exits early. The main
                // camera still adjusts its near plane after setting FOV (42EC1E1).
                if (main && !Types.At(index).IsNearFar)
                    near = camera.fieldOfView < 5f ? 3f : .3f;
                camera.nearClipPlane = near;
                camera.farClipPlane = clipOverride?.FarClip ?? (main ? 1500f : InitialClip.Far);
            }

            private int backgroundIndex = -1;
            private Color heldBackground;

            internal Color Background(int index, bool firstSection)
            {
                var key = Types.At(index);
                if (key.IsOverrideBackgroundColor) return key.BackgroundColor;
                if (!firstSection) return DefaultBackground;

                // Section one leaves the last clear color untouched. Recover it
                // from this camera's keys so a backward seek cannot retain a later color.
                if (index == backgroundIndex) return heldBackground;
                backgroundIndex = index;
                heldBackground = Color.black;
                for (int i = index - 1; i >= 0; --i)
                {
                    var previous = Types.At(i);
                    if (!previous.IsOverrideBackgroundColor ||
                        previous._startDistance == Types.At(i + 1)._startDistance) continue;
                    heldBackground = previous.BackgroundColor;
                    break;
                }
                return heldBackground;
            }

            // UpdateTarget_Other selects first, then advances once per positive
            // update. Episode cameras pass zero delay and retain order across cuts.
            internal void SampleShift(float previous, float frame, bool seek, int horseCount)
            {
                if (!hasShift) return;
                if (seek || previous < 0f || frame < previous)
                {
                    // A seek has no render history. Replay one update per authored
                    // frame, skipping whole intervals instead of ticking the scene.
                    ShiftOrder = 0;
                    int stop = Mathf.FloorToInt(frame);
                    for (int i = 0; i < Targets.Count; ++i)
                    {
                        var key = Targets.At(i);
                        int start = Mathf.CeilToInt(key._startDistance);
                        if (start >= stop) break;
                        var next = Targets.At(i + 1);
                        int end = next == null ? stop : Mathf.Min(stop, Mathf.CeilToInt(next._startDistance));
                        AdvanceOrder(key.TargetType, end - start, horseCount);
                    }
                }
                else if (frame > previous)
                    AdvanceOrder(Targets.Current(previous)?.TargetType ?? 0, 1, horseCount);
            }

            private void AdvanceOrder(int type, int steps, int horseCount)
            {
                if (type == 1 || type == 2) ShiftOrder = Mathf.Min(horseCount - 1, ShiftOrder + steps);
                if (type == 3) ShiftOrder = Mathf.Max(0, ShiftOrder - steps);
            }

            internal CameraTracks(EpisodeCourseEventTable table, StoryRaceTypes.CourseCameraTypeParam[] types,
                StoryRaceTypes.CourseCameraFovParam[] fovs, StoryRaceTypes.CourseCameraRollParam[] rolls,
                StoryRaceTypes.CourseCameraTargetInfoParam[] targets, StoryRaceTypes.CourseCameraTargetOffsetParam[] offsets,
                StoryRaceTypes.CourseCameraShakeParam[] shake)
            {
                Types = new(types, k => k._startDistance);
                Fovs = new(fovs, k => k._startDistance);
                Rolls = new(rolls, k => k._startDistance);
                Targets = new(targets, k => k._startDistance);
                hasShift = targets != null && Array.Exists(targets, k => k.TargetType >= 1 && k.TargetType <= 3);
                Offsets = new(offsets, k => k._startDistance);
                Shake = new StoryRaceCameraShake(table, shake);
            }
        }

        private CameraTracks mainTracks, fadeTracks, monitorTracks;
        private static readonly Quaternion MayaCameraRotation = Quaternion.Euler(0f, 180f, 0f);
        private StoryRaceMonitor monitor;
        private StoryRaceTrack<StoryRaceTypes.CourseCameraSwitchParam> switches;
        private Camera fadeCamera;
        private RenderTexture fadeTexture;
        private RenderTexture eyeCapture;
        private float springDelta;
        private RawImage fadeLayer;
        private StoryRaceStillController still;
        private StoryRacePrefabController prefabs;
        private StoryRacePrefabDraw prefabDraw;
        private const int CharacterStencil = 100;
        private Material characterStencilResolve;
        private Mesh stencilQuad;
        private StoryRaceTransparentScreen transparentScreen;
        private bool samplePrefabs, resetPrefabs;
        private StoryRacePostEffects fadeEffects;
        private readonly Live.Cutt.BezierCalcWork cameraCurve = new Live.Cutt.BezierCalcWork();
        private float sampledReplayTime;
        private float lastModelTime;
        private readonly List<float> replayTickTimes = new();
        private int playerHorse;
        private StoryRaceReplayMotion playerMotion;
        private readonly List<Renderer> blurSurfaces = new();
        private readonly MaterialPropertyBlock groundBlock = new();
        private static readonly int MultimapRate = Shader.PropertyToID("_MultimapRate");
        private float lastGroundBlur = -1f;
        private const float TargetHeight = 1.5f;
        private static readonly int BodyMotion = Animator.StringToHash("motion_1");

        public bool Finished => resources.Finished;

        private readonly string keepCue;

        internal StoryRaceAudio TakeKeptSound()
        {
            if (audio?.KeepingSound != true) return null;
            var retained = audio;
            retained.Detach();
            audio = null;
            return retained;
        }

        public StoryRaceView(StoryRaceResources resources, UmaViewerBuilder builder, bool landscape, string keepCue = null)
        {
            this.resources = resources ?? throw new ArgumentNullException(nameof(resources));
            this.builder = builder ?? throw new ArgumentNullException(nameof(builder));

            this.landscape = landscape;
            this.keepCue = keepCue;
        }

        public IEnumerator Prepare()
        {
            ThrowIfDisposed();
            root = new GameObject("Story Race");
            root.AddComponent<StoryRaceModelRuntime>().Bind(this);
            lights = new StoryRaceTrack<StoryRaceTypes.CourseLightParam>(
                resources.Performance.lightParam, key => key._startDistance);
            raceProgress = new StoryRaceTrack<StoryRaceTypes.CourseRaceProgressParam>(
                resources.Performance.raceProgressParam, key => key._startDistance);
            var horseIndices = Enumerable.Range(0, resources.Roster.HorseCount);
            playerHorse = horseIndices.FirstOrDefault(index => resources.Roster.Slots[index].Horse.is_user);
            BuildSurface();
            if (resources.Commercial == null)
            {
                var groups = resources.Performance.wordParam;
                foreach (var value in resources.Text.textData ?? Array.Empty<StoryRaceTypes.Key>())
                    if (value != null && !wordText.ContainsKey(value.key)) wordText.Add(value.key, value);
                for (int i = 0; i < words.Length; i++)
                {
                    var keys = i < (groups?.Length ?? 0) ? groups[i]?.param : null;
                    words[i].Track = new StoryRaceTrack<StoryRaceTypes.CourseWordParam>(keys, key => key._startDistance);
                }
                // Models and cameras must initialize on an active root, but the screen
                // overlay must not expose their render texture until Play.
                canvas.gameObject.SetActive(false);
                audio = new StoryRaceAudio(root.transform, resources.Performance, resources.VoiceSheet, keepCue);
                var wordCues = (groups ?? Array.Empty<StoryRaceTypes.CourseWordGroup>())
                    .SelectMany(group => group?.param ?? Array.Empty<StoryRaceTypes.CourseWordParam>())
                    .Where(key => key != null && key.wordNo != 0 && !key.IsNotPlayVoice)
                    .Select(key => wordText.TryGetValue(key.wordNo, out var line) ? line.cueName : null);
                yield return audio.Prepare(wordCues);
                if (resources.Performance.choiceParam?.Any(k => k?.WordArray?.Length > 0) == true)
                    choiceController = new RaceStoryChoiceController(viewport.transform, landscape, resources, audio.PlayChoiceSound);
            }
            BuildEnvironment();
            if (resources.Performance.AudienceParamArray?.Length > 0)
            {
                audience = new StoryRaceAudience(resources.Performance, root.transform);
                yield return audience.Build(resources, builder);
            }
            yield return BuildActors();
            BindCharacterStencil();
            playerMotion = actorsBySlot.TryGetValue(playerHorse, out var player) ? player.ReplayMotion :
                new StoryRaceReplayMotion(resources, playerHorse, 0, ReplayTickTime);
            prefabs = new StoryRacePrefabController(root.transform, camera.transform, resources.Performance,
                resources.Playback, ResolveFocalTarget, resources.StorySection);
            prefabs.BindShadows(shadows);
            postEffects.SetPrefabs(prefabs);
            fadeEffects?.SetPrefabs(prefabs);
            foreach (var slot in multiCameras) slot.Effects.SetPrefabs(prefabs);
            if (prefabs.Projectors is StoryRaceProjectors projectors)
            {
                projectors.Add(camera);
                if (fadeCamera) projectors.Add(fadeCamera);
                if (monitorTracks != null) projectors.Add(monitor.Camera);
                foreach (var slot in multiCameras) projectors.Add(slot.Camera);
                foreach (var actor in actors)
                {
                    actor.EnableProjectorBounds();
                    projectors.AddReceivers(actor.Renderers, true);
                }
                if (courseTrees) projectors.AddReceivers(courseTrees.GetComponentsInChildren<Renderer>(true), false);
            }
            if (prefabs.HasLateDraw || fadeCamera)
            {
                prefabDraw = new StoryRacePrefabDraw(prefabs);
                prefabDraw.Add(camera);
                if (fadeCamera) prefabDraw.BindFade(camera, fadeCamera);
                if (monitorTracks != null) prefabDraw.Add(monitor.Camera);
                foreach (var slot in multiCameras) prefabDraw.Add(slot.Camera, slot.Index);
            }
            if (resources.Commercial == null) Sample(-1f, resources.Playback.Frame, true);
            else
            {
                if (actors.Count != resources.Roster.HorseCount || !actorsBySlot.ContainsKey(playerHorse))
                    throw new InvalidDataException("CM cast is incomplete");
                SetVisible(false);
            }
            yield return null;
        }

        public void Play()
        {
            ThrowIfDisposed();
            if (resources.Playback.State == StoryRacePlayback.PlaybackState.Ready ||
                resources.Playback.State == StoryRacePlayback.PlaybackState.Finished)
            {
                mainTracks.Shake.Reset();
                fadeTracks?.Shake.Reset();
                monitorTracks?.Shake.Reset();
                foreach (var slot in multiCameras) slot.Tracks.Shake.Reset();
            }
            SetVisible(true);
            foreach (var word in words) word.Current = null;
            resources.Playback.Sample -= Sample;
            resources.Playback.Sample += Sample;
            resources.Playback.ChoiceRequested -= ShowChoice;
            resources.Playback.ChoiceRequested += ShowChoice;
            resources.Playback.StateChanged -= OnPlaybackStateChanged;
            resources.Playback.StateChanged += OnPlaybackStateChanged;
            resources.Playback.Play();
        }

        public void Advance(float delta)
        {
            if (disposed) return;
            bool held = resources.Playback.State == StoryRacePlayback.PlaybackState.Choice;
            bool sampling = resources.Playback.State == StoryRacePlayback.PlaybackState.Playing;
            resources.Playback.Advance(delta);
            if (resources.Playback.MainRunning) springDelta += delta;
            if (held && resources.Playback.State == StoryRacePlayback.PlaybackState.Choice)
                audio?.AdvanceChoice(delta);
            if (held && resources.Playback.MainRunning)
            {
                UpdateCourseTime(courseTime + delta * resources.Playback.TimeScale);
                prefabs?.AddedGrass?.SetTime(courseTime, groundBlock);
                courseEffect?.Advance(delta * resources.Playback.TimeScale);
                weather?.Advance(delta);
                foreach (var actor in actors)
                {
                    float elapsed = delta * resources.Playback.TimeScale;
                    actor.Aura?.Advance(elapsed);
                    actor.Ear?.Advance(delta); actor.Eye?.Advance(delta); actor.Brow?.Advance(delta); actor.Mouth?.Advance(delta);
                }
            }
            foreach (var actor in actors)
            {
                if (!sampling) actor.HoldAnimation();
                actor.Color?.SetRunning(resources.Playback.MainRunning);
                if (resources.Playback.MainRunning)
                {
                    actor.Color?.Advance(delta * resources.Playback.TimeScale);
                    actor.FacialEffect?.Advance(delta);
                }
            }
            choiceController?.Advance(delta);
        }

        internal void RestoreNodePose()
        {
            foreach (var actor in actors) actor.Nodes?.Restore();
        }

        // Animator evaluation follows the timeline Update. Consume only the time
        // supplied by Advance, including on a held choice with a running loop.
        private (Actor Actor, float Depth)[] alphaOrder;

        // RaceViewBase.UpdateRenderSettings (44b9980) sorts by head depth.
        // RaceViewReplay (44c19a7) passes the same rank to UpdateGraphicSettings.
        private void UpdateAlphaQueues()
        {
            if (alphaOrder == null) return;
            var view = camera.worldToCameraMatrix;
            for (int i = 0; i < actors.Count; i++)
            {
                var actor = actors[i];
                var head = actor.Model.HeadBone;
                alphaOrder[i] = (actor, view.MultiplyPoint(head ? head.transform.position : Vector3.zero).z);
            }
            Array.Sort(alphaOrder, (a, b) => LiveQueue.CompareDepth(a.Depth, b.Depth));
            for (int order = 0; order < alphaOrder.Length; order++)
            {
                var materials = alphaOrder[order].Actor.AlphaMaterials;
                if (materials == null) continue;
                foreach (var (material, offset) in materials)
                    material.renderQueue = LiveQueue.Queue(LiveQueue.Part.Alpha, order, offset);
            }
        }

        internal void ApplyFacialPose()
        {
            if (disposed) return;
            float elapsed = resources.Playback.MainRunning ? springDelta : 0f;
            springDelta = 0f;
            float scaledElapsed = elapsed * resources.Playback.TimeScale;
            audience?.ApplyFacialPose(scaledElapsed);
            foreach (var actor in actors)
            {
                var face = actor.Model ? actor.Model.FaceDrivenKeyTarget : null;
                if (!actor.Model || !actor.Model.gameObject.activeInHierarchy) continue;
                actor.Run?.Apply(actor.ReplayIndex == playerHorse && resources.Commercial?.CapturePhase is float phase
                    ? phase : actor.Model.UmaAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime);
                actor.Nodes?.Apply(resources.Commercial == null ? Mathf.Floor(resources.Playback.Frame) : resources.Playback.Frame);
                actor.Color?.Apply();
                if (face)
                {
                    if (actor.Ear != null) face.ChangeMorphEar(actor.Ear.Weights);
                    if (actor.Eye != null) face.ChangeMorphEye();
                    if (actor.Brow != null) face.ChangeMorphEyebrow();
                    if (actor.Mouth != null) face.ChangeMorphMouth();
                    if (actor.Brow != null) face.ApplyFacialPartsScale();
                }
                // The race clock owns spring simulation, including held frames.
                float springScale = actor.CurrentMotion?.IsCyspringTimescaleDisabled == true ? 1f : resources.Playback.TimeScale;
                float step = elapsed * springScale;
                if (step > 0f && actor.Model.EnablePhysics) actor.Spring?.BeforeStep(springScale);
                actor.Model.StepPlaybackPhysics(step);
                actor.MotionCancel?.Apply();
                if (actor.FootSmoke != null)
                {
                    var motion = actor.CurrentMotion;
                    bool run = motion?.isRunMotion == true ? motion.runMotionId == 9 : actor.Clip == actor.DefaultRun;
                    if (run && actor.Model.UmaAnimator && actor.Clip)
                        actor.FootSmoke.Apply(actor.Model.UmaAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime,
                            resources.Playback.MainRunning ? resources.Playback.TimeScale : 0f);
                    else actor.FootSmoke.Reset();
                }
                if (actor.Shadow?.Running == true && actor.Model.UmaAnimator && actor.Clip)
                    actor.Shadow.ApplyPhase(actor.Model.UmaAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime);
                if (face) actor.EyeTrack?.Apply();
                actor.Color?.ApplyLighting();
                if (face) actor.FacialEffect?.Apply();
                if (!actor.UpdatingHidden) actor.EyeReflection?.Apply(resources.Playback.Frame);
            }
            if (resources.Commercial != null) ApplyCommercialCamera();
            UpdateAlphaQueues();
            if (samplePrefabs)
            {
                prefabs.Sample(resources.Playback.Frame, resetPrefabs, monitor?.HiddenActors);
                if (multiTexture && prefabDraw != null)
                    viewport.texture = prefabDraw.UpdateSplitOverlay(camera, splitOverlayKey,
                        stencilComposition ? texture : multiTexture);
                prefabs.AddedGrass?.SetTime(courseTime, groundBlock);
                samplePrefabs = resetPrefabs = false;
            }
        }

        public void SetVisible(bool visible)
        {
            SetEnvironmentVisible(visible);
            if (root) root.SetActive(visible);
            if (canvas) canvas.gameObject.SetActive(visible);
        }

        private void BindCharacterStencil()
        {
            // JP ShaderManager.DEFAULT_CHARA_STENCIL_MASK is shared. Keep the
            // per-runner IDs only through the opaque face/hair/Mayu passes.
            // 100..124 share the upper three bits. The course mask (95) and
            // split-camera masks (200+) must not be rewritten.
            stencilQuad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            characterStencilResolve = new Material(Graphic.defaultGraphicMaterial);
            characterStencilResolve.SetInt("_Stencil", CharacterStencil);
            characterStencilResolve.SetInt("_StencilReadMask", 0xe0);
            characterStencilResolve.SetInt("_StencilComp", (int)CompareFunction.Equal);
            characterStencilResolve.SetInt("_StencilOp", (int)StencilOp.Replace);
            characterStencilResolve.SetInt("_ColorMask", 0);
            void BindStencil(Camera target) =>
                RenderPipeline.CameraExtension.GetCameraData(target).ResolveOpaqueStencil = ResolveCharacterStencil;
            BindStencil(camera);
            if (fadeCamera) BindStencil(fadeCamera);
            if (monitorTracks != null) BindStencil(monitor.Camera);
            foreach (var slot in multiCameras) BindStencil(slot.Camera);
        }

        private void ResolveCharacterStencil(CommandBuffer cmd, RenderPipeline.CameraData owner)
        {
            cmd.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(-.5f, .5f, -.5f, .5f, 0f, 1f));
            cmd.DrawMesh(stencilQuad, Matrix4x4.identity, characterStencilResolve, 0, 0);
            cmd.SetViewProjectionMatrices(owner.ViewMatrix, owner.ProjectionMatrix);
        }

        // Keep the authored canvas independent from the 3D surface. A camera
        // targeting a RenderTexture does not inherit the pipeline render scale.
        private static Vector2Int RenderSize(Vector2Int reference, int width, int height, int percent)
        {
            float fit = Mathf.Min((float)width / reference.x, (float)height / reference.y);
            // Preserve 1080p supersampling in small windows and cap the shared
            // camera descriptors at 4K. Use exact 16:9 (or 9:16) blocks.
            float scale = Mathf.Max(1f, fit) * Mathf.Clamp(percent, 50, 200) / 100f;
            int blocks = Mathf.Clamp(Mathf.RoundToInt(120 * scale), 1, Mathf.Min(240, SystemInfo.maxTextureSize / 16));
            return reference / 120 * blocks;
        }

        internal Camera CurrentShot
        {
            get
            {
                if (camera.enabled && !stencilComposition) return camera;
                foreach (var slot in multiCameras)
                    if (slot.Camera.enabled) return slot.Camera;
                return fadeCamera && fadeCamera.enabled ? fadeCamera : camera;
            }
        }

        internal bool IsPresentationCamera(Camera target)
        {
            if (target == camera || target == fadeCamera) return true;
            foreach (var slot in multiCameras)
                if (slot.Camera == target) return true;
            return false;
        }

        private void BuildSurface()
        {
            var table = resources.Performance;
            mainTracks = new CameraTracks(table, table.CameraTypeParamArray, table.CameraFovParamArray,
                table.CameraRollParamArray, table.CameraTargetInfoParamArray,
                table.CameraTargetOffsetParamArray, table.CameraShakeParamArray);
            mainTracks.BindMotion(root.transform, table.CameraMotionParamArray);
            switches = new(table.cameraSwitchParam, k => k._startDistance);
            Vector2Int size = landscape ? new Vector2Int(1920, 1080) : new Vector2Int(1080, 1920);
            var pixels = RenderSize(size, Screen.width, Screen.height, Config.Instance.RenderScalePercent);
            if (resources.Commercial == null)
            {
                texture = new RenderTexture(pixels.x, pixels.y, 24) { name = "Story race playback" };
                texture.Create();
            }
            camera = new GameObject("Story race camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.targetTexture = texture;
            camera.rect = new Rect(0f, 0f, 1f, 1f);
            camera.fieldOfView = 35f;
            camera.farClipPlane = 5000f;
            postEffects = new StoryRacePostEffects(camera, resources, ResolveFocalTarget);
            if (resources.Commercial != null)
            {
                camera.cullingMask &= ~(1 << GachaCutInLoader.PreviewLayer);
                camera.enabled = false;
                return;
            }
            BuildMultiCameras(table);
            canvas = new GameObject("Story race presentation", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            canvas.transform.SetParent(root.transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 490;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = size;
            // Match the viewport's FitInParent even when the window has the opposite orientation.
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            // The race camera renders only into a texture. Once preview and loading
            // are hidden, a screen camera is still needed to present the overlay.
            var screenCamera = new GameObject("Story race presentation camera", typeof(Camera)).GetComponent<Camera>();
            screenCamera.transform.SetParent(root.transform, false);
            screenCamera.clearFlags = CameraClearFlags.SolidColor;
            screenCamera.backgroundColor = Color.black;
            screenCamera.cullingMask = 0;
            screenCamera.depth = camera.depth - 1;

            var backdrop = new GameObject("Race margins", typeof(RectTransform), typeof(Image));
            backdrop.transform.SetParent(canvas.transform, false);
            var backdropRect = (RectTransform)backdrop.transform;
            backdropRect.anchorMin = Vector2.zero; backdropRect.anchorMax = Vector2.one;
            backdropRect.offsetMin = backdropRect.offsetMax = Vector2.zero;
            backdrop.GetComponent<Image>().color = Color.black;
            backdrop.GetComponent<Image>().raycastTarget = false;
            viewport = new GameObject("Race viewport", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter)).GetComponent<RawImage>();
            viewport.transform.SetParent(backdrop.transform, false);
            var rect = viewport.rectTransform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            presentation = new Material(Resources.Load<Shader>("Story/StoryRacePresentation"));
            // Filter the final scene only. The split-camera copies share the
            // shader, but must stay unfiltered until after stencil composition.
            if (Config.Instance.AntiAliasing > 0) presentation.EnableKeyword("STORY_RACE_FXAA");
            viewport.material = presentation;
            viewport.texture = texture;
            viewport.raycastTarget = false;
            var fitter = viewport.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = (float)size.x / size.y;
            if (table.FadeCameraTypeParamArray?.Length > 0 &&
                table.cameraSwitchParam?.Any(k => k.EnableFadeCamera) == true)
            {
                fadeTracks = new CameraTracks(table, table.FadeCameraTypeParamArray, table.FadeCameraFovParamArray,
                    table.FadeCameraRollParamArray, table.FadeCameraTargetInfoParamArray,
                    table.FadeCameraTargetOffsetParamArray, table.FadeCameraShakeParamArray);
                fadeTracks.BindMotion(root.transform, table.FadeCameraMotionParamArray);
                fadeTexture = new RenderTexture(texture.descriptor) { name = "Story race fade" };
                fadeTexture.Create();
                fadeCamera = new GameObject("Story race fade camera", typeof(Camera)).GetComponent<Camera>();
                fadeCamera.transform.SetParent(root.transform, false);
                fadeCamera.CopyFrom(camera);
                fadeCamera.targetTexture = fadeTexture;
                fadeCamera.depth = camera.depth - 1;
                fadeCamera.enabled = false;
                fadeEffects = new StoryRacePostEffects(fadeCamera, resources, ResolveFocalTarget, fade: true);

                // Same RT blend as StoryTimelineView, below both captions and the choice UI.
                fadeLayer = new GameObject("Race camera transition", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                fadeLayer.transform.SetParent(viewport.transform, false);
                fadeLayer.rectTransform.anchorMin = fadeLayer.rectTransform.offsetMin = Vector2.zero;
                fadeLayer.rectTransform.anchorMax = Vector2.one;
                fadeLayer.rectTransform.offsetMax = Vector2.zero;
                fadeLayer.raycastTarget = false;
                fadeLayer.material = presentation;
                fadeLayer.texture = fadeTexture;
                fadeLayer.enabled = false;
            }
            if (table.cameraSwitchParam?.Any(k => k.EnableTransparentCamera) == true)
                transparentScreen = new StoryRaceTransparentScreen(camera, switches);
            if (resources.StillTextures.Count != 0)
                still = new StoryRaceStillController(table.StillParam, resources.StillTextures,
                    camera, viewport.transform, ResolveFocalTarget);
            BuildWordLabels(size.x);
        }

        public void SetSubtitles(bool visible)
        {
            foreach (var channel in words) channel.Label.enabled = visible;
        }

        private void BuildWordLabels(float width)
        {
            var layout = JObject.Parse(Resources.Load<TextAsset>("Story/racewordlayout").text);
            var font = Resources.Load<Font>("Fonts/NotoSansCJKsc-Bold");
            var panel = StoryUIBuilder.Build((JObject)layout[landscape ? "landscape" : "portrait"],
                viewport.transform, font, null);
            var message = (RectTransform)panel.Find("Txt_message");
            for (int i = 0; i < words.Length; i++)
            {
                var channel = words[i];
                var label = channel.Label = message.Find("text" + i).GetComponent<Text>();
                channel.FontSize = label.fontSize;
                channel.MaxWidth = width + message.sizeDelta.x;
                var fitter = label.gameObject.AddComponent<ContentSizeFitter>();
                fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                var outline = label.gameObject.AddComponent<StoryTimelineTextOutline>();
                outline.effectColor = new Color(.2f, .2f, .2f, 1f);
                outline.effectDistance = Vector2.one;
            }
        }

        private void BuildEnvironment()
        {
            courseRoot = new GameObject("Story race course").transform;
            courseRoot.SetParent(root.transform, false);
            courseKeys = new(resources.Performance.RacecourseParamArray, k => k._startDistance);
            events = new StoryRaceEventTrack(resources.Performance.eventParam);
            GameObject grass = null;
            GameObject ground = null;
            int count = 0;
            foreach (var entry in resources.EnvironmentEntries)
            {
                var bundle = UmaAssetManager.Get(entry);
                if (!bundle) continue;
                string assetName = Path.GetFileNameWithoutExtension(entry.Name);
                var prefab = bundle.LoadAsset<GameObject>(assetName) ?? bundle.LoadAllAssets<GameObject>().FirstOrDefault();
                if (!prefab) continue;
                var instance = UnityEngine.Object.Instantiate(prefab, courseRoot, false);
                instance.name = assetName;
                if (assetName.EndsWith("_0000_002", StringComparison.Ordinal)) ground = instance;
                if (assetName.Contains("_0001_") && entry.Name.Contains("_0000/pfb_env_race")) grass = instance;
                if (assetName.Contains("_6000_")) courseTrees = instance.transform;
                if (entry.Name == resources.AudiencePath) BindAudience(instance);
                ++count;
            }
            if (resources.SkyPrefab)
            {
                sky = UnityEngine.Object.Instantiate(resources.SkyPrefab, courseRoot, false).transform;
                sky.name = resources.SkyPrefab.name;
                skyDegreesPerSecond = (float?)resources.EnvironmentProfile?["angle"] ?? 0f;
                skyKeys = new(resources.Performance.skyParam, k => k._startDistance);
            }
            if (ground) BindGoals(ground.transform);
            BindCourseTextures();
            if (resources.Performance.GrassParamArray?.Length > 0)
            {
                shadows = new StoryRaceCourseShadow(resources, root.transform);
                if (ground) shadows.BindGround(ground);
            }
            if (grass)
            {
                courseGrass = new StoryRaceGrassFur(resources.Performance) { Shadows = shadows };
                courseGrass.BindCourse(grass);
            }
            BindCourseMaterials();
            if (ground)
            {
                BindCourseDecorations(ground);
                BindFences(ground);
                foreach (var renderer in ground.GetComponentsInChildren<MeshRenderer>(true))
                {
                    string name = renderer.name;
                    if (name.Contains("turf_lm") || name.Contains("dirt_lm") || name.Contains("inside_seam_lm"))
                        blurSurfaces.Add(renderer);
                }
            }
            BindCourseObjects();
            if (resources.CourseEffects.Count != 0)
                courseEffect = new StoryRaceCourseEffect(resources, courseRoot);
            if (resources.WeatherPrefab)
                weather = new StoryRaceWeather(resources, camera);
            if (resources.GateBase) startGate = new StoryRaceGate(resources, courseRoot);
            if (resources.ResultBoardPrefab)
                resultBoard = new StoryRaceResultBoard(resources, courseRoot, ground ? ground.transform.Find("pos_result_board") : null);
            if (multiCameras.Count > 0)
                courseRenderers = root.GetComponentsInChildren<Renderer>(true);
            var table = resources.Performance;
            monitor = StoryRaceMonitor.Create(root.transform, camera, table);
            if (shadows != null)
            {
                shadows.AddCamera(camera);
                if (fadeCamera) shadows.AddCamera(fadeCamera);
                if (monitor != null) shadows.AddCamera(monitor.Camera);
                foreach (var slot in multiCameras) shadows.AddCamera(slot.Camera);
            }
            if (monitor != null && table.cameraSwitchParam?.Any(k => k.EnableMonitorCamera) == true)
                monitorTracks = new CameraTracks(table, table.MonitorCameraTypeParamArray, table.MonitorCameraFovParamArray,
                    table.MonitorCameraRollParamArray, table.MonitorCameraTargetInfoParamArray,
                    table.MonitorCameraTargetOffsetParamArray, table.MonitorCameraShakeParamArray);
            var cameras = root.AddComponent<StoryRaceCameraRuntime>();
            cameras.Bind(courseRoot, camera, fadeCamera, monitor?.Camera, resources.Playback);
            foreach (var slot in multiCameras) cameras.AddCamera(slot.Camera);
            if (count == 0)
                throw new InvalidDataException("StoryRace environment has no instantiable course prefab.");
        }

        private void BindAudience(GameObject stands)
        {
            var block = new MaterialPropertyBlock();
            block.SetTexture("_MainTex", resources.AudienceTexture);
            foreach (var renderer in stands.GetComponentsInChildren<Renderer>(true))
            {
                renderer.SetPropertyBlock(block);
                timedCourseRenderers.Add(renderer);
            }

            var groups = stands.GetComponent<CourseAudienceGroup>();
            if (!groups || groups._groupArray == null) return;
            foreach (var group in groups._groupArray)
                if (group?._object)
                    audienceGroups[group._groupId] = (group._object, group._object.activeSelf);
        }

        private void BindCourseMaterials()
        {
            var names = new HashSet<string>();
            for (int i = 0; i < courseKeys.Count; ++i)
            {
                var key = courseKeys.At(i);
                foreach (var item in key.ReplaceShaderList ?? Array.Empty<StoryRaceTypes.ReplaceValueParam>())
                    if (!string.IsNullOrEmpty(item?.MaterialName) && item.Replace && item.ReplaceShader)
                        names.Add(item.MaterialName);
                if (key.IsChangeLightMap && key.ChangeLightMapObjNameArray != null)
                    foreach (var name in key.ChangeLightMapObjNameArray)
                        if (!string.IsNullOrEmpty(name)) names.Add(name);
            }
            if (names.Count == 0) return;

            // Share one private copy per source without modifying the bundle.
            foreach (var renderer in courseRoot.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; ++i)
                {
                    var source = materials[i];
                    if (!source || !names.Contains(source.name)) continue;
                    if (!courseMaterials.TryGetValue(source, out var binding))
                    {
                        // Shadow and fur controllers already own private materials.
                        // A second clone would detach their animation from the renderer.
                        var target = shadows?.IsCourseInstance(source) == true ? source : new Material(source);
                        var light = source.HasProperty("_LightTex") ? source.GetTexture("_LightTex") : null;
                        binding = (target, source.shader, light);
                        courseMaterials.Add(source, binding);
                    }
                    if (source == binding.target) continue;
                    materials[i] = binding.target;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }

        private void BindGoals(Transform ground)
        {
            // CourseBaseObject.AttachToGoalGate keeps the prefab's local pose.
            foreach (var pair in resources.GoalPrefabs)
            {
                var holder = ground.Find(pair.Key);
                if (holder) UnityEngine.Object.Instantiate(pair.Value, holder, false);
            }
        }

        private void BindCourseDecorations(GameObject ground)
        {
            foreach (var holder in ground.GetComponentsInChildren<AssetHolder>(true))
            {
                if (holder._assetTable?.list == null) continue;
                // CourseBaseObject.InitClockHandsInternal reads the scheduled HHMM once.
                var minuteHand = holder.Get<GameObject>("clock_hands_long");
                var hourHand = holder.Get<GameObject>("clock_hands_short");
                if (minuteHand && hourHand)
                {
                    int time = resources.CourseInfo.ClockTime;
                    int minutes = time % 100;
                    minuteHand.transform.localRotation = Quaternion.Euler(0f, 0f, minutes * 6f);
                    hourHand.transform.localRotation = Quaternion.Euler(0f, 0f, time / 100 % 12 * 30f + minutes * .5f);
                }
                foreach (var pair in holder._assetTable.list)
                {
                    if (pair?.Key == null || pair.Value is not GameObject target ||
                        !target.transform.IsChildOf(ground.transform)) continue;
                    if (pair.Key.Contains("pond_") && target.TryGetComponent<Renderer>(out var water))
                        timedCourseRenderers.Add(water);
                    if (!resources.FlagPrefab || !pair.Key.Contains("pos_flag")) continue;
                    var flag = UnityEngine.Object.Instantiate(resources.FlagPrefab, target.transform, false);
                    var renderer = flag.GetComponentInChildren<Renderer>();
                    if (renderer) timedCourseRenderers.Add(renderer);
                }
            }
        }

        // CourseBg.Update accumulates RaceManager.ElapsedTime even off camera.
        private void UpdateCourseTime(float seconds)
        {
            courseTime = seconds;
            courseGrass?.SetTime(seconds, groundBlock);
            foreach (var renderer in timedCourseRenderers)
            {
                // Keep each stand's atlas and the flag's original shared material.
                renderer.GetPropertyBlock(groundBlock);
                groundBlock.SetFloat(CourseAppTime, seconds);
                renderer.SetPropertyBlock(groundBlock);
            }
        }

        private void BindFences(GameObject ground)
        {
            // CourseBaseObject collects the numbered rails in AssetHolder order.
            // The eight race_fence_set columns hold one-based indices, which can exceed eight.
            int number = 0;
            foreach (var holder in ground.GetComponentsInChildren<AssetHolder>(true))
            {
                if (holder._assetTable?.list == null) continue;
                foreach (var pair in holder._assetTable.list)
                {
                    if (pair?.Key?.StartsWith("rachi_", StringComparison.Ordinal) != true ||
                        pair.Value is not GameObject rail || !rail.transform.IsChildOf(ground.transform)) continue;
                    bool enabled = resources.CourseInfo.FenceNumbers.Contains(++number);
                    if (rail.activeSelf != enabled) rail.SetActive(enabled);
                    if (!enabled) continue;

                    if (resources.Commercial != null && resources.Commercial.HideFence.TryGetValue(number, out float at))
                        cameraFences.Add((rail, at));
                    // HideRachi only writes false. Seeking before the first hide restores the race set.
                    for (int i = 0; i < mainTracks.Types.Count; ++i)
                    {
                        var key = mainTracks.Types.At(i);
                        if (!key.IsRachiHide || key.RachiHideNoArray?.Contains(number) != true) continue;
                        if (mainTracks.Types.At(i + 1)?._startDistance == key._startDistance) continue;
                        cameraFences.Add((rail, key._startDistance));
                        break;
                    }
                }
            }
        }

        private void BindCourseObjects()
        {
            var names = new HashSet<string>();
            for (int i = 0; i < courseKeys.Count; ++i)
                foreach (var item in courseKeys.At(i).ObjectParamArray ?? Array.Empty<StoryRaceTypes.ObjectParam>())
                    if (!string.IsNullOrEmpty(item?.Name)) names.Add(item.Name);
            bool hasHalon = resources.Performance.eventParam?.Any(k => k.eventType == 1 || k.eventType == 2) == true;
            if (hasHalon) names.Add("halon");
            if (names.Count == 0) return;
            var holders = courseRoot.GetComponentsInChildren<AssetHolder>(true);
            var nodes = courseRoot.GetComponentsInChildren<Transform>(true);
            foreach (var name in names)
            {
                GameObject target = null;
                foreach (var holder in holders)
                {
                    target = holder.Get<GameObject>(name);
                    if (target && target.transform.IsChildOf(courseRoot)) break;
                    target = null;
                }
                // The 10202 course has named fences without AssetHolder entries.
                if (!target) target = nodes.FirstOrDefault(node => node.name == name)?.gameObject;
                if (!target) continue;
                if (name == "halon" && hasHalon)
                {
                    halon = target;
                    initialHalon = target.activeSelf;
                }
                else courseObjects.Add(name, (target, target.activeSelf));
            }
        }

        private void UpdateCourse(float frame)
        {
            foreach (var (rail, hideFrom) in cameraFences)
            {
                bool active = frame < hideFrom;
                if (rail.activeSelf != active) rail.SetActive(active);
            }
            // The course and its shadow pass read the episode's integer frame.
            float tick = Mathf.Floor(frame);
            shadows?.Sample(tick);
            courseGrass?.Sample(frame, landscape);
            int index = courseKeys.LastIndex(tick);
            var key = courseKeys.At(index);
            var next = courseKeys.At(index + 1) ?? key;
            float t = key == null || key == next ? 0f : Blend(tick, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            bool visible = key?.Visible ?? true;
            if (courseRoot.gameObject.activeSelf != visible) courseRoot.gameObject.SetActive(visible);
            courseRoot.SetLocalPositionAndRotation(key == null ? Vector3.zero : Vector3.Lerp(key.Position, next.Position, t),
                key == null ? Quaternion.identity : Quaternion.Slerp(key.Rotation, next.Rotation, t));
            courseRoot.localScale = key == null ? Vector3.one : Vector3.Lerp(key.Scale, next.Scale, t);

            // Discrete writes persist across keys that omit them. Rebuild
            // only when the selected key changes, including a backwards seek.
            if (index != lastCourseIndex)
            {
                lastCourseIndex = index;
                monitorGrain = null;
                for (int i = index; i >= 0; --i)
                {
                    var change = courseKeys.At(i);
                    if (!change.IsOverrideMonitorFilmGrain) continue;
                    if (!change.DefaultFilmGrainParamEnable) monitorGrain = change.MonitorFilmGrainParam;
                    break;
                }
                foreach (var pair in courseObjects)
                {
                    var (target, initial) = pair.Value;
                    bool active = initial;
                    for (int i = index; i >= 0; --i)
                    {
                        var items = courseKeys.At(i).ObjectParamArray;
                        int j = (items?.Length ?? 0) - 1;
                        while (j >= 0 && items[j]?.Name != pair.Key) --j;
                        if (j < 0) continue;
                        active = items[j].Visible;
                        break;
                    }
                    if (target.activeSelf != active) target.SetActive(active);
                }
                foreach (var pair in audienceGroups)
                {
                    var (target, initial) = pair.Value;
                    bool active = initial;
                    for (int i = index; i >= 0; --i)
                    {
                        var items = courseKeys.At(i).AudienceGroupParamArray;
                        int j = (items?.Length ?? 0) - 1;
                        // Group zero addresses every group in CourseAudienceGroup.
                        while (j >= 0 && items[j]?.GroupId != 0 && items[j]?.GroupId != pair.Key) --j;
                        if (j < 0) continue;
                        active = items[j].Visible;
                        break;
                    }
                    if (target.activeSelf != active) target.SetActive(active);
                }
                foreach (var pair in courseMaterials)
                {
                    // CourseBg ignores repeated enables until a restore.
                    Shader replacement = null;
                    string name = pair.Key.name;
                    for (int i = 0; i <= index; ++i)
                        foreach (var item in courseKeys.At(i).ReplaceShaderList ?? Array.Empty<StoryRaceTypes.ReplaceValueParam>())
                        {
                            if (item?.MaterialName != name) continue;
                            if (!item.Replace) replacement = null;
                            else if (!replacement) replacement = item.ReplaceShader;
                        }
                    var (target, original, light) = pair.Value;
                    var shader = replacement ? replacement : original;
                    if (target.shader != shader) target.shader = shader;
                    if (!target.HasProperty("_LightTex")) continue;
                    for (int i = index; i >= 0; --i)
                    {
                        var change = courseKeys.At(i);
                        if (!change.IsChangeLightMap) break;
                        if (change.ChangeLightMapObjNameArray?.Contains(name) != true) continue;
                        // A named write with a null texture clears the lightmap.
                        light = change.LightMapTex as Texture;
                        break;
                    }
                    if (target.GetTexture("_LightTex") != light) target.SetTexture("_LightTex", light);
                }
            }
            if (halon)
            {
                bool active = events.Current(frame).Halon ?? initialHalon;
                if (halon.activeSelf != active) halon.SetActive(active);
            }
            monitor?.SetAppearance(key == null ? 1f :
                Mathf.Lerp(key.MonitorColorIntensity, next.MonitorColorIntensity, t), monitorGrain);
        }

        private void UpdateSky(float frame)
        {
            if (!sky) return;
            // Only authored sky keys step. Automatic rotation uses elapsed time.
            float tick = Mathf.Floor(frame);
            int index = skyKeys.LastIndex(tick);
            var key = skyKeys.At(index);
            bool visible = key?.IsVisible ?? true;
            if (sky.gameObject.activeSelf != visible) sky.gameObject.SetActive(visible);
            if (key?.isControll == true)
            {
                var next = skyKeys.At(index + 1) ?? key;
                float t = key == next ? 0f : Blend(tick, key._startDistance, next._startDistance,
                    next.InterpolationType, next.InterpolationCurve);
                sky.SetLocalPositionAndRotation(Vector3.Lerp(key.Position, next.Position, t),
                    Quaternion.Lerp(key.Rotation, next.Rotation, t));
                sky.localScale = Vector3.Lerp(key.Scale, next.Scale, t);
                return;
            }

            // CourseSkydome resets its local transform when control ends. Consecutive
            // uncontrolled keys change visibility without restarting the rotation.
            while (index > 0 && !skyKeys.At(index - 1).isControll) --index;
            float start = index > 0 ? skyKeys.At(index)._startDistance : 0f;
            float elapsed = resources.Playback.ScaledSeconds(start, frame);
            sky.SetLocalPositionAndRotation(Vector3.zero,
                Quaternion.Euler(0f, skyDegreesPerSecond * elapsed, 0f));
            sky.localScale = Vector3.one;
        }

        private void BindCourseTextures()
        {
            // The course prefab's AssetHolder maps surfaces to shared materials.
            // Local property blocks keep the selected weather from affecting other views.
            var textures = resources.SurfaceTextures.ToDictionary(entry => entry.Key, entry =>
                UmaAssetManager.Get(entry.Value)?.LoadAsset<Texture>(Path.GetFileName(entry.Value.Name)));
            var bindings = new Dictionary<Material, Dictionary<string, Texture>>();
            foreach (var holder in root.GetComponentsInChildren<AssetHolder>(true))
            {
                if (holder._assetTable?.list == null) continue;
                foreach (var item in holder._assetTable.list)
                {
                    if (item == null || !(item.Value is Material material) || string.IsNullOrEmpty(item.Key)) continue;
                    bool sub = item.Key.StartsWith("sub_material_", StringComparison.Ordinal);
                    if (!sub && !item.Key.StartsWith("material_", StringComparison.Ordinal)) continue;
                    string surface = item.Key.Substring(sub ? 13 : 9).Split('_')[0] + (sub ? "_sub" : "");
                    if (!textures.TryGetValue(surface, out var texture) || !texture) continue;
                    if (!bindings.TryGetValue(material, out var slots))
                        bindings.Add(material, slots = new Dictionary<string, Texture>());
                    slots[sub ? "_SubTex" : "_MainTex"] = texture;
                }
            }
            var block = new MaterialPropertyBlock();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int index = 0; index < materials.Length; ++index)
                {
                    if (!materials[index] || !bindings.TryGetValue(materials[index], out var slots)) continue;
                    renderer.GetPropertyBlock(block, index);
                    foreach (var slot in slots) block.SetTexture(slot.Key, slot.Value);
                    renderer.SetPropertyBlock(block, index);
                }
            }
        }

        private void SetEnvironmentVisible(bool visible)
        {
            if (visible == environmentActive) return;
            var profile = resources.EnvironmentProfile;
            if (profile == null) return;
            environmentActive = visible;
            if (!visible)
            {
                foreach (var value in previousEnvironmentVectors) Shader.SetGlobalVector(value.Key, value.Value);
                foreach (var value in previousEnvironmentFloats) Shader.SetGlobalFloat(value.Key, value.Value);
                previousEnvironmentVectors.Clear();
                previousEnvironmentFloats.Clear();
                return;
            }

            Vector4 Read(string key, string x, string y, string z, string w)
            {
                var value = profile[key];
                return new Vector4((float)value[x], (float)value[y], (float)value[z], (float)value[w]);
            }
            Vector4 ColorValue(string key) => Read(key, "r", "g", "b", "a");
            Vector4 VectorValue(string key) => Read(key, "x", "y", "z", "w");
            void SetVector(string key, Vector4 value)
            {
                previousEnvironmentVectors.Add(key, Shader.GetGlobalVector(key));
                Shader.SetGlobalVector(key, value);
            }
            void SetFloat(string key, float value)
            {
                previousEnvironmentFloats.Add(key, Shader.GetGlobalFloat(key));
                Shader.SetGlobalFloat(key, value);
            }
            float density = (float)profile["density"];
            SetVector("_Global_LightmapColor", ColorValue("light"));
            SetVector("_Global_LightmapShadowColor", ColorValue("shadow"));
            SetVector("_Global_LightmapDensityAddColor", ColorValue("densityColor") * (2 * Mathf.Max((float)profile["minimum"], 1 - density)));
            SetVector("_Global_LightmapModulateColor", ColorValue("densityColor") * (2 * density));
            SetVector("_Global_FogColor", ColorValue("fog"));
            SetVector("_Global_FogMinDistance", VectorValue("fogMin"));
            SetVector("_Global_FogLength", VectorValue("fogMax") - VectorValue("fogMin"));
            SetVector("_Global_FogWorld_Origin", VectorValue("origin"));
            SetFloat("_Global_MaxDensity", 1 - (float)profile["fogDensity"] * .01f);
            SetFloat("_Global_MaxHeight", (float)profile["fogHeight"]);
        }

        private IEnumerator BuildActors()
        {
            var wetMaterials = new HashSet<Material>();
            var runs = resources.MotionEntries.Select(entry => UmaAssetManager.Get(entry))
                .Where(bundle => bundle).SelectMany(bundle => bundle.LoadAllAssets<AnimationClip>())
                .Where(value => value && value.name.IndexOf("run", StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            var fallback = new[]
            {
                runs.FirstOrDefault(clip => clip.name.EndsWith("_run05_base", StringComparison.Ordinal)),
                runs.FirstOrDefault(clip => clip.name.EndsWith("_run02_base", StringComparison.Ordinal)) ?? runs.FirstOrDefault(),
                runs.FirstOrDefault(clip => clip.name.EndsWith("_run03_base", StringComparison.Ordinal))
            };
            foreach (var member in resources.Roster.Slots)
            {
                if (member == null || member.SkipModel) continue;
                // Other actors occupy slots 18–23 and can copy a replay runner's model.
                bool copyHorse = !member.IsOther || member.Other.SrcCharaIndex >= 0;
                bool mobModel = copyHorse && member.Horse.MobId > 0;
                int characterId = copyHorse ? (mobModel ? member.Horse.MobId : member.Horse.CharaId) : member.Other.CharaId;
                int dressId = copyHorse ? member.Horse.race_dress_id : member.Other.DressId;
                if (characterId <= 0) continue;
                var character = (mobModel ? UmaViewerMain.Instance.MobCharacters : UmaViewerMain.Instance.Characters)
                    .FirstOrDefault(value => value.Id == characterId);
                if (character == null && mobModel)
                {
                    var mob = UmaDatabaseController.Instance.MobCharaData
                        .FirstOrDefault(row => Convert.ToInt32(row["mob_id"]) == characterId);
                    if (mob != null)
                        character = new CharaEntry { Id = characterId, IsMob = true, Name = Convert.ToString(mob["charaname"]) };
                }
                if (character == null)
                    throw new InvalidDataException("StoryRace character is missing: " + characterId);
                var selected = member.Slot == playerHorse ? resources.Commercial?.Model : null;
                if (selected != null)
                    dressId = selected.MasterDressId > 0 ? selected.MasterDressId : selected.CharaEntry.Id * 100 + 1;
                var dress = UmaDatabaseController.Instance.ReadDressData(dressId);
                if (dress == null && selected == null) continue;
                string costume = selected?.CostumeId ?? LiveFormationLoader.CostumeForDress(dress, character, UmaDatabaseController.Instance);
                string head = selected?.HeadCostumeId ?? (dress.Table.Columns.Contains("head_sub_id") ? Convert.ToInt32(dress["head_sub_id"]).ToString("D2") : "00");
                if (member.IsOther && member.Other.HeadId >= 0) head = member.Other.HeadId.ToString("D2");
                UmaContainerCharacter model = null;
                // RaceModelController.Init defaults to Race. Extra actors have their own
                // category even when they reuse a runner's character and dress.
                int category = member.IsOther ? member.Other.ClothCategory
                    : member.Runtime?.ClothCategory ?? (int)CySpringDataContainer.Category.Race;
                resources.LoadTracked(() => model = builder.CreatePlaybackCharacter(selected?.CharaEntry ?? character, costume, head,
                    root.transform, CharacterBuild.Race(dressId, (CySpringDataContainer.Category)category,
                        copyHorse ? 0 : member.Other.CharaDressColorSetId)));
                model.SetEyeTracking(false);
                model.StopPreviewIdle();
                if (model.UmaAnimator)
                {
                    // The preview controller re-enters motion_1 at every end,
                    // losing the cycle count and replaying non-looping clips.
                    // Reuse the single-state controller with its loop trigger off.
                    if (model.OverrideController && builder.CameraOverrideController)
                    {
                        model.OverrideController.runtimeAnimatorController =
                            builder.CameraOverrideController.runtimeAnimatorController;
                        model.UmaAnimator.Rebind();
                    }
                    model.UmaAnimator.enabled = true;
                    model.UmaAnimator.applyRootMotion = false;
                    model.UmaAnimator.keepAnimatorStateOnDisable = true;
                }
                var transforms = resources.Performance.CharacterTransformGroupArray;
                var motions = resources.Performance.CharacterMotionGroupArray;
                var actor = new Actor(model, member.ReplayIndex,
                    member.Slot < (transforms?.Length ?? 0) ? transforms[member.Slot] : null,
                    member.Slot < (motions?.Length ?? 0) ? motions[member.Slot] : null);
                if (!member.IsOther)
                    actor.RunClips = resources.RunClips.TryGetValue(member.Slot, out var clips) ? clips : fallback;
                if (member.ReplayIndex >= 0)
                {
                    bool usesSpeed = member.Slot < (motions?.Length ?? 0) &&
                        motions[member.Slot]?.MotionParamArray?.Any(StoryRaceMotionSample.UsesReplay) == true;
                    int runningType = usesSpeed ? UmaDatabaseController.Instance.ReadLiveRunMotionIdentity(character).RunningType : 0;
                    actor.ReplayMotion = new StoryRaceReplayMotion(resources, member.ReplayIndex, runningType, ReplayTickTime);
                }
                resources.StartClips.TryGetValue(member.Slot, out actor.StartClip);
                resources.OverrunClips.TryGetValue(member.Slot, out actor.OverrunClip);
                resources.FinishStarts.TryGetValue(member.Slot, out actor.FinishStart);
                resources.FinishLoops.TryGetValue(member.Slot, out actor.FinishLoop);
                actor.Renderers = model.GetComponentsInChildren<Renderer>(true);
                // Mayu draws over the actor's bangs using stencil equality. Sharing
                // the preview mask lets a rear runner draw over the foreground.
                int stencil = CharacterStencil + 1 + member.Slot;
                // RaceManager.GetUseCharacterEnvironmentTexture uses the replay
                // weather. Additional actors carry a separate costume override.
                bool wet = member.IsOther ? member.Other.IsUseWetTexture : resources.IsWetWeather;
                foreach (var renderer in actor.Renderers)
                {
                    bool alpha = LiveQueue.TryAlpha(renderer.name, out int offset, out _);
                    if (alpha) renderer.sortingOrder = 1000;
                    // Preserve authored material names for the emissive bindings below.
                    foreach (var material in RenderPipeline.RenderUtils.GetMaterialArray(renderer))
                    {
                        if (!material) continue;
                        // CharaPartsHolder.AlphaMeshInfo only queues the alpha material.
                        if (alpha && material.name.EndsWith("_Alpha" + offset, StringComparison.Ordinal))
                        {
                            actor.AlphaMaterials ??= new();
                            actor.AlphaMaterials.Add((material, offset));
                            material.renderQueue = LiveQueue.Queue(LiveQueue.Part.Alpha, 0, offset);
                        }
                        if (material.HasProperty("_StencilMask"))
                            material.SetInt("_StencilMask", material.renderQueue <= RenderQueueRange.opaque.upperBound
                                ? stencil : CharacterStencil);
                        if (wet) wetMaterials.Add(material);
                    }
                }
                if (member.ReplayIndex >= 0 && member.Slot < (motions?.Length ?? 0) &&
                    motions[member.Slot]?.MotionParamArray?.Any(k => k.CancelOffsetCheckTarget != 0 &&
                        (k.IsCancelX || k.IsCancelY || k.IsCancelZ)) == true)
                    actor.MotionCancel = new StoryRaceMotionCancel(model);
                if (resources.ShadowPrefab)
                    actor.Shadow = new StoryRaceCircleShadow(resources, member.Slot, model.transform, actor.Renderers);
                var parts = resources.Performance.CharacterPartsParamArray;
                if (member.Slot < (parts?.Length ?? 0))
                    actor.Parts = StoryRacePartsController.Bind(parts[member.Slot]?.PartsParamArray, actor.Renderers);
                var nodes = resources.Performance.CharacterNodeGroupArray;
                var nodeKeys = member.Slot < (nodes?.Length ?? 0) ? nodes[member.Slot]?.NodeParamArray : null;
                if (actor.Transform.Count > 0 || nodeKeys?.Length > 0)
                    actor.Nodes = new StoryRaceNodeController(nodeKeys, model, actor.Renderers);
                actor.Color = new StoryRaceCharacterColorController(resources.Performance, member.Slot,
                    actor.Renderers, actor.Shadow?.Renderers, allowed => actor.Brow?.SetColorAllowsMayu(allowed));
                var dirtGroups = resources.Performance.CharacterDirtParamArray;
                var dirtKeys = member.Slot < (dirtGroups?.Length ?? 0) ? dirtGroups[member.Slot]?.DirtParamArray : null;
                if (dirtKeys?.Length > 0 && (!member.IsOther || member.Other.IsUseDirtTexture))
                    resources.LoadTracked(model.LoadLiveDirtTextures);
                var sink = actor.Color.BindEmissive(model);
                if (sink.HasDirtController) dirt.Bind(dirtKeys, sink);
                actor.Color.BindProbes(model.transform, resources.CourseEnvironment, resources.CourseProbes);
                actor.Color.SetEnvironment(resources.PostFilmSet?.CharacterParam);
                if (model.FaceDrivenKeyTarget)
                {
                    model.LiveEyeHighlight ??= Live.LiveEyeHighlightController.Create(model);
                    actor.FacialEffect = new StoryRaceFacialEffectController(resources.Performance, member.Slot, model);
                    actor.FacialEffect.BindSweat(model, resources);
                    model.LiveSweat?.SetStencil((int)CompareFunction.Always, (int)StencilOp.Replace, CharacterStencil);
                    actor.Eye = new StoryRaceEyeController(resources.Performance, member.Slot, resources.Playback,
                        model.FaceDrivenKeyTarget, enable =>
                        {
                            if (model.LiveEyeHighlight == null) return;
                            model.LiveEyeHighlight.PupilScale = enable ? 1f : 0f;
                            model.LiveEyeHighlight.ApplyMaterial();
                        });
                    model.FaceDrivenKeyTarget.LiveEyeTrace ??= Live.LiveEyeTraceController.Create(model);
                    if (model.FaceDrivenKeyTarget.LiveEyeTrace != null)
                        actor.EyeTrack = new StoryRaceEyeTrackController(resources.Performance, member.Slot, model.FaceDrivenKeyTarget.LiveEyeTrace);
                    actor.Mouth = new StoryRaceMouthController(resources.Performance, member.Slot, resources.Playback, model.FaceDrivenKeyTarget);
                    actor.Brow = new StoryRaceBrowController(resources.Performance, member.Slot, resources.Playback, model);
                    actor.Ear = new StoryRaceEarController(resources.Performance, member.Slot, resources.Playback,
                        weights => model.FaceDrivenKeyTarget.ChangeMorphEar(weights));
                }
                var afterGrow = resources.Performance.CharacterAfterGrowParamArray;
                if (member.Runtime?.AfterGrowSize > 0 && member.Slot < (afterGrow?.Length ?? 0) &&
                    afterGrow[member.Slot]?.AfterGrowParamArray is { Length: > 0 } snapshots)
                    actor.AfterGrow = new StoryRaceAfterGrow(model.transform, actor.Renderers, snapshots, member.Runtime.AfterGrowSize);
                var auraGroups = resources.Performance.CharacterAuraParamArray;
                var auraKeys = member.Slot < (auraGroups?.Length ?? 0) ? auraGroups[member.Slot]?.AuraParamArray : null;
                if (resources.HasFluctuationNoise && auraKeys?.Any(k => k.IsEnable) == true)
                {
                    actor.Aura = new StoryRaceAura(auraKeys, actor.Renderers, model.LiveEyeHighlight);
                    actor.Aura.Bind(member.Slot, -1, postEffects);
                    foreach (var slot in multiCameras) actor.Aura.Bind(member.Slot, slot.Index, slot.Effects);
                }
                var eyes = resources.Performance.CharacterEyeParamArray;
                var eye = member.Slot < (eyes?.Length ?? 0) ? eyes[member.Slot] : null;
                if (eye?.EyeCameraPositionParamArray?.Any(k => k.IsEnable) == true)
                {
                    if (!eyeCapture && eye.EyeCameraPositionParamArray.Any(k => k.IsEnable && k.IsHighReso))
                        eyeCapture = new RenderTexture(texture.width, texture.height, 0) { name = "Story race eye capture" };
                    actor.EyeReflection = new StoryRaceEyeReflection(eye, model.transform, eyeCapture, ResolveFocalTarget);
                }
                // Split and monitor cameras filter the model together with shadow
                // and sweat. Foot smoke keeps its independent EFFECT layer.
                if (multiCameras.Count > 0 || (monitorTracks != null && member.Slot < (transforms?.Length ?? 0) &&
                    transforms[member.Slot]?.TransformParamArray?.Any(k => k.IsInvisibleMonitorCamera) == true))
                    actor.CameraRenderers = model.GetComponentsInChildren<Renderer>(true);
                if (resources.FootSmokePrefab && actor.ReplayIndex >= 0)
                {
                    actor.FootSmoke = new StoryRaceFootSmoke(resources.FootSmokePrefab, model.transform);
                    if (!resources.CourseInfo.UseFootSmokeProbe && resources.CourseEnvironment &&
                        resources.CourseEnvironment.GlobalLightMapParam is { } map)
                        actor.FootSmoke.SetProbeColor(map.LightmapColor);
                }
                actors.Add(actor);
                actorsBySlot[member.Slot] = actor;
                yield return null;
            }
            if (actors.Any(actor => actor.AlphaMaterials != null)) alphaOrder = new (Actor, float)[actors.Count];
            if (wetMaterials.Count > 0) yield return resources.ApplyWetTextures(wetMaterials);
        }

        private void SampleMotion(Actor actor, StoryRaceMotionSample sample, float frame, float speed, bool seek)
        {
            var animator = actor.Model.UmaAnimator;
            if (!animator || !actor.Model.OverrideController) return;
            var motion = sample.Current;
            var special = StoryRaceMotionSample.OneShot(motion);
            var clip = special;
            // JP PlayOneShot takes the authored clip even on a RunBlend key.
            int state = StoryRaceMotionSample.RunState(motion);
            bool run = actor.ReplayIndex >= 0 && (state == 9 || state == 11 || state == 8 && actor.StartClip ||
                state == 10 && actor.OverrunClip);
            var clips = actor.RunClips;
            if (run && clips != null && clips[0] && clips[1] && clips[2])
            {
                actor.Run ??= new StoryRaceRunMotion(animator, clips[0], clips[1], clips[2],
                    actor.StartClip, actor.OverrunClip, actor.FinishStart, actor.FinishLoop, resources.FarRunClip);
                actor.Run.State = state;
                actor.Run.Blend = resources.Commercial != null ? actor.ReplayMotion.At(frame).blend : sample.RunBlend;
            }
            else if (actor.Run != null)
            {
                actor.Run.Dispose();
                actor.Run = null;
            }
            if (!clip) clip = actor.DefaultRun;
            if (!clip) return;
            float rate = motion != null ? sample.Speed : Mathf.Clamp(speed / 8f, .65f, 2.2f);
            bool restart = run ? StoryRaceMotionSample.RunState(actor.CurrentMotion) != state :
                motion != actor.CurrentMotion && motion?.IsUpdatePlayFrame == true;
            // JP PlayOneShot sets the time even when the clip hasn't changed.
            // Keep it on the performance clock across cuts, pauses and hidden frames.
            if (special || clip != actor.Clip || seek || restart || resources.Commercial != null)
            {
                if (clip != actor.Clip)
                {
                    // An override without Position curves otherwise inherits the previous
                    // clip's displacement on runners and additional actors. Restore the
                    // bind pose before sampling so any new authored motion still wins.
                    var node = actor.Model.Position;
                    if (node && actor.Model.InitBoneTransform != null &&
                        actor.Model.InitBoneTransform.TryGetValue(node, out var pose))
                        node.SetLocalPositionAndRotation(pose.localPosition, pose.localRotation);
                    // Walking clips can key the upper-body control that running
                    // clips leave unbound. Drop the outgoing pose before sampling.
                    actor.Model.UpBodyReset();
                    actor.Model.OverrideController["clip_1"] = clip;
                }
                // Native motion PlayFrame uses the authored 30 Hz clock, even
                // when the imported AnimationClip has a different sample rate.
                float clipTime = (motion?.PlayFrame ?? 0) / 30f;
                if (resources.Commercial != null && actor.Run != null)
                    clipTime = actor.ReplayMotion.CommercialTime(frame, actor.Run.StartExitTime);
                else if (run || special)
                {
                    clipTime = StoryRaceMotionSample.ClipTime(actor.Motion, resources.Playback, frame,
                        actor.Run?.StartExitTime ?? 0f, out int runEntry, out float request, out float finish,
                        actor.ReplayMotion);
                    if (actor.Run != null)
                    {
                        BlendIntoRun(actor, runEntry, clipTime);
                        actor.Run.ReserveOverrun(request, finish);
                    }
                }
                else if (seek && motion != null)
                    clipTime += rate * (motion.IsMotionTimescaleDisabled
                        ? Mathf.Max(0f, frame - motion._startDistance) / resources.Performance.framePerSec
                        : resources.Playback.ScaledSeconds(motion._startDistance, frame));
                animator.Play(BodyMotion, 0, clip.length > 0 ? clipTime / clip.length : 0);
                if (actor.Model.gameObject.activeInHierarchy) animator.Update(0);
            }
            actor.Clip = clip;
            actor.CurrentMotion = motion;
            actor.MotionRate = rate;
            ApplyMotionSpeed(actor);
        }

        private void BlendIntoRun(Actor actor, int index, float time)
        {
            var previous = time < StoryRaceRunMotion.RunBlendDuration ? StoryRaceMotionSample.OneShot(actor.Motion.At(index - 1)) : null;
            float previousTime = 0f;
            if (previous)
            {
                float frame = actor.Motion.At(index)._startDistance;
                bool Updates(float at)
                {
                    var key = actor.Transform.Current(at);
                    return key == null || key.visible || key.IsUpdateInvisible;
                }
                if (!Updates(frame - 1f) || !Updates(frame)) previous = null;
                else previousTime = StoryRaceMotionSample.OneShotEndTime(actor.Motion, resources.Playback, index);
            }
            actor.Run.BlendFrom(previous, previousTime);
        }

        private void ApplyMotionSpeed(Actor actor)
        {
            // IsMotionTimescaleDisabled belongs to the motion consumer. It does
            // not disable pause, and IsCyspringTimescaleDisabled is independent.
            var playback = resources.Playback;
            // The Animator may advance a one-shot only during a looping choice,
            // when the performance clock is held and no Sample is dispatched.
            bool manual = resources.Commercial != null || StoryRaceMotionSample.OneShot(actor.CurrentMotion) &&
                playback.State != StoryRacePlayback.PlaybackState.Choice;
            actor.Model.UmaAnimator.speed = playback.MainRunning && !manual
                ? actor.MotionRate * (actor.CurrentMotion?.IsMotionTimescaleDisabled == true ? 1f : playback.TimeScale)
                : 0f;
        }

        // ForceSetDistance(false) uses the current leader. Rebuild that order
        // from the previous performance tick on a seek, sharing it across runners.
        private float ReplayTickTime(float tick)
        {
            if (resources.Commercial != null) return resources.Commercial.ReplayTime(tick);
            while (replayTickTimes.Count <= tick)
            {
                int index = replayTickTimes.Count;
                int leader = index == 0 ? 0 : SlotByOrder(0, replayTickTimes[index - 1]);
                replayTickTimes.Add(ResolveReplayTime(index, leader));
            }
            return replayTickTimes[(int)tick];
        }

        // JP section 1 normally holds progress, poses and camera controls for a full
        // performance tick. At higher output rates use section 2's continuous input.
        // Keep the authored clock and the discrete event tracks unchanged.
        private float SectionFrame(float frame)
        {
            int limit = Application.targetFrameRate;
            return resources.StorySection == 1 && limit > 0 && limit <= resources.Performance.framePerSec
                ? Mathf.Floor(frame) : frame;
        }

        private float ReplayTime(float frame)
        {
            if (resources.Commercial != null) return resources.Commercial.ReplayTime(frame);
            int tick = Mathf.Max(0, Mathf.FloorToInt(frame));
            float time = ReplayTickTime(tick);
            return frame > tick ? ResolveReplayTime(frame, SlotByOrder(0, time)) : time;
        }

        private float ResolveReplayTime(float frame, int leader)
        {
            // RaceEpisodeCameraEvent.AlterUpdate (JP 2.33.0, 0x42F00B2).
            // Type 1 measures the lane beyond the finish line from its own origin.
            var key = raceProgress.Current(frame);
            float length = resources.CourseInfo.DistanceWithRunUp;
            var overRun = resources.Course.OverRun;
            float distance = key?.Type switch
            {
                0 => key.ProgressRate(frame) * length,
                1 => length + key.ProgressRate(frame) * (overRun ? overRun.Distance : 0),
                _ => 0f
            };
            var replay = resources.ReplayData;
            float time = replay.TimeByDistance(leader, distance);
            return float.IsNaN(time) || float.IsInfinity(time) ? replay.FirstTime : time;
        }

        private void Sample(float previousFrame, float frame, bool seek)
        {
            if (seek) ClearChoices();
            if (disposed || resources.ReplayData == null || resources.Course == null) return;
            if (seek || frame < previousFrame) springDelta = 0f;
            float courseDistance = resources.CourseInfo.DistanceWithRunUp;
            // ForceSetDistance resolves one replay time against the reference runner.
            // Sampling each runner at its own time would erase race gaps and ordering.
            var replay = resources.ReplayData;
            float actorFrame = SectionFrame(frame);
            sampledReplayTime = ReplayTime(actorFrame);
            // Compare both progress curves at the cut so continuous turns keep their inertia.
            var progress = raceProgress.Current(actorFrame);
            var prior = raceProgress.Current(SectionFrame(previousFrame));
            bool relocated = !seek && frame > previousFrame && prior != null && progress != null &&
                prior != progress && (prior.Type != progress.Type ||
                    !Mathf.Approximately(prior.ProgressRate(progress._startDistance), progress.ProgressRate(progress._startDistance)));
            // UpdateHorseModel compares performance seconds, including reverse
            // seeks. The replay distance can be stationary while time advances.
            float modelTime = resources.Playback.Time;
            bool timeChanged = lastModelTime < modelTime - 1e-6f || lastModelTime > modelTime + 1e-6f;
            lastModelTime = modelTime;
            var light = new StoryRaceLight(lights, frame, seek || previousFrame < 0f || frame < previousFrame);
            dirt.Sample(frame);
            bool smoke = events.Current(frame).FootSmoke;
            var shadow = shadows?.Track.Current(Mathf.Floor(frame));
            foreach (var actor in actors)
            {
                Vector3 position = Vector3.zero;
                Quaternion rotation = Quaternion.identity;
                Quaternion nodeRotation = Quaternion.identity;
                float speed = 0, bank = 0;
                if (actor.ReplayIndex >= 0)
                {
                    var horse = replay.Sample(sampledReplayTime, actor.ReplayIndex);
                    actor.Distance = horse.Distance;
                    speed = horse.Speed;
                    SampleRunner(horse, out position, out rotation);
                }
                int keyIndex = actor.Transform.LastIndex(actorFrame);
                var key = actor.Transform.At(keyIndex);
                var next = actor.Transform.At(keyIndex + 1);
                float blend = 0f;
                if (key != null)
                {
                    blend = Blend(actorFrame, key._startDistance, next?._startDistance ?? actorFrame,
                        next?.InterpolationType ?? 0, next?.InterpolationCurve);
                    var offset = Vector3.Lerp(key.positionOffset, next?.positionOffset ?? key.positionOffset, blend);
                    var q = Quaternion.Lerp(key.rotationOffset, next?.rotationOffset ?? key.rotationOffset, blend);
                    bool runner = actor.ReplayIndex >= 0;
                    // The old runner mode rotates the offset with the entire key.
                    if (runner && key.isLocalSpace) rotation = q * rotation;
                    if (runner && key.IsBank)
                    {
                        bank = actor.ReplayMotion.BankAt(actorFrame);
                        rotation *= Quaternion.Euler(0f, 0f, bank);
                    }
                    // JP CalcTransform (3B27722–3B2774E) uses the rotated X/Z,
                    // but takes height directly from the authored offset.
                    var displacement = rotation * offset;
                    displacement.y = offset.y;
                    position += displacement;
                    if (!runner || !key.isLocalSpace)
                    {
                        // JP 3B367CE / 3B35ED6: yaw belongs to the model root.
                        // Pitch and roll are applied to the Position child after animation.
                        var angles = q.eulerAngles;
                        rotation = Quaternion.Euler(0f, angles.y, 0f) * rotation;
                        nodeRotation = Quaternion.Euler(angles.x, 0f, angles.z);
                    }
                }
                actor.Nodes?.SetPositionNode(key != null ? actor.Model.Position : null, nodeRotation,
                    actor.ReplayIndex >= 0 && key?.IsClipAnimation == false);
                var motion = new StoryRaceMotionSample(actor.Motion, actorFrame, actor.ReplayMotion);
                if (relocated && actor.ReplayIndex >= 0 && actor.Model.gameObject.activeSelf &&
                    motion.Current?.IsDisableAffectOwnerRotationCySpring != true)
                    actor.Spring?.Reorient(actor.Model.transform.rotation, rotation);
                actor.Model.transform.SetPositionAndRotation(position, rotation);
                actor.MotionCancel?.Sample(motion);
                motion.ApplyWind(actor.Model.LiveCySpringController, ref actor.InterpolatedWind, actor.ReplayIndex >= 0);
                bool visible = key?.visible ?? actor.ReplayIndex >= 0;
                bool update = visible || key?.IsUpdateInvisible == true;
                bool resetSpring = seek || frame < previousFrame || !actor.Model.gameObject.activeSelf;
                actor.Spring?.Sample(motion.Current, key, resetSpring);
                if (update && resetSpring) actor.Model.LiveCySpringController?.Reset();
                actor.SetVisibility(visible, key?.IsUpdateInvisible == true,
                    timeChanged && motion.Current?.IsAlwaysAnimateOnce == true);
                actor.Aura?.Sample(resources.Playback, previousFrame, frame, seek, visible);
                if (!visible) actor.EyeReflection?.Hide();
                if (seek || !update || frame < previousFrame) actor.FootSmoke?.Reset();
                actor.FootSmoke?.SetVisible(smoke, key?.IsUpdateInvisible == true);
                actor.Nodes?.Restore();
                if (update) SampleMotion(actor, motion, actorFrame, speed, seek);
                // Additional actors use the sampled Position node as their
                // base unless the clip owns that motion. Read it after the
                // Animator seek, never from the previous world transform.
                if (update && actor.ReplayIndex < 0 && key?.IsClipAnimation == false && actor.Model.Position)
                {
                    var node = actor.Model.Position;
                    position += node.localPosition;
                    rotation *= node.localRotation;
                    actor.Model.transform.SetPositionAndRotation(position, rotation);
                }
                if (update) actor.Shadow?.Sample(shadow, key, next, blend,
                    motion, actor.Clip && actor.Clip == actor.DefaultRun, bank);
                // The camera event writes parts directly, before the model applies facial visibility.
                actor.Parts?.Sample(previousFrame, frame, seek);
                actor.Ear?.Sample(previousFrame, frame, seek);
                actor.Eye?.Sample(previousFrame, frame, seek);
                actor.Brow?.Sample(previousFrame, frame, seek);
                actor.Mouth?.Sample(previousFrame, frame, seek);
                actor.EyeTrack?.Sample(resources.Commercial == null ? Mathf.Floor(frame) : frame);
                actor.AfterGrow?.Sample(frame, seek);
                actor.FacialEffect?.Sample(previousFrame, frame, seek);
                actor.Color.Sample(previousFrame, frame, seek, light);
                if (actor.FootSmoke != null && resources.CourseInfo.UseFootSmokeProbe)
                    actor.FootSmoke.SetProbeColor(actor.Color.ProbeColor);
            }
            UpdateCourse(frame);
            if (timedCourseRenderers.Count != 0 || courseGrass != null || prefabs?.AddedGrass != null)
            {
                bool reset = seek || previousFrame < 0f || frame < previousFrame;
                float start = reset ? 0f : previousFrame;
                UpdateCourseTime((reset ? 0f : courseTime) + resources.Playback.ScaledSeconds(start, frame));
            }
            courseEffect?.Sample(resources.Playback, previousFrame, frame, seek);
            weather?.Sample(previousFrame, frame, seek);
            startGate?.Sample(frame);
            resultBoard?.Sample(frame);
            audience?.Sample(frame, seek || frame < previousFrame, light);
            UpdateSky(frame);
            if (resources.Commercial != null)
            {
                samplePrefabs = true;
                resetPrefabs = seek;
                return; // The event camera needs the final animated head in LateUpdate.
            }
            UpdateCameras(previousFrame, frame, seek);
            bool cameraChanged = seek || frame < previousFrame ||
                mainTracks.Types.LastIndex(frame) != mainTracks.Types.LastIndex(previousFrame);
            foreach (var actor in actors)
                actor.Run?.UpdateFarBlend(camera, actor.Model.transform,
                    actor.CurrentMotion.IsFarMotionBlendDisable || !actor.Model.gameObject.activeSelf ||
                    actor.Distance > courseDistance, cameraChanged);
            samplePrefabs = prefabs != null;
            resetPrefabs |= seek || previousFrame < 0f || frame < previousFrame;
            still?.Sample(frame);
            audio?.Sample(previousFrame, frame, seek, resources.Playback.State);
            UpdateWords(frame, seek);
        }

        private float FadeWeight(int index, float frame)
        {
            var key = switches.At(index);
            if (key == null) return 0f;
            if (key.FadeFrame <= 0) return key.EnableFadeCamera ? 1f : 0f;
            // JP consults PrevIndexParam before allowing a timed fade out.
            if (!key.EnableFadeCamera && switches.At(index - 1)?.EnableFadeCamera != true) return 0f;
            // Switch easing starts at Linear = 0, one earlier than CourseBaseParamInterp.
            int mode = key.FadeCameraInterpolationType;
            float rate = StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                key._startDistance + key.FadeFrame, mode >= 0 && mode <= 3 ? mode + 1 : 1, null);
            return key.EnableFadeCamera ? rate : 1f - rate;
        }

        private void UpdateCameras(float previousFrame, float frame, bool seek)
        {
            // Episode camera parameters are updated even while the output is hidden.
            int count = resources.Roster.HorseCount;
            mainTracks.SampleShift(previousFrame, frame, seek, count);
            monitorTracks?.SampleShift(previousFrame, frame, seek, count);
            fadeTracks?.SampleShift(previousFrame, frame, seek, count);
            foreach (var slot in multiCameras) slot.Tracks.SampleShift(previousFrame, frame, seek, count);
            UpdateCamera(camera, mainTracks, previousFrame, frame);
            mainTracks.Motion?.Apply(camera, frame, this);
            // UpdateIndex drives composition on whole frames in both sections.
            float tick = Mathf.Floor(frame);
            int index = switches.LastIndex(tick);
            if (monitor != null)
            {
                var capture = monitor.Camera;
                capture.enabled = monitorTracks != null && switches.At(index)?.EnableMonitorCamera == true &&
                    UpdateCamera(capture, monitorTracks, previousFrame, frame);
                monitor.HiddenActors.Clear();
                if (capture.enabled)
                    foreach (var actor in actors)
                        if (actor.Transform.Current(tick)?.IsInvisibleMonitorCamera == true)
                            monitor.HiddenActors.Add(actor.CameraRenderers);
            }
            postEffects.Sample(frame);
            var key = switches.At(index);
            bool split = UpdateMultiCameras(key, previousFrame, frame, tick);
            SetStencilComposition(split && !key.enableMainCamera && key.IsDrawAfterPostEffectWithStencil && prefabDraw != null);
            transparentScreen?.Sample(index, tick);
            camera.enabled = !split || key.enableMainCamera || stencilComposition;
            if (!fadeCamera) return;
            float weight = FadeWeight(index, tick);
            // Some switches precede the first authored fade pose. Never show a stale RT.
            bool visible = weight > 0f && UpdateCamera(fadeCamera, fadeTracks, previousFrame, frame);
            fadeCamera.enabled = visible;
            bool composite = prefabDraw.SetFade(visible && key.enableMainCamera ? weight : 0f);
            fadeLayer.enabled = visible && !composite;
            if (!visible) return;
            camera.enabled = key.enableMainCamera || stencilComposition;
            fadeTracks.Motion?.Apply(fadeCamera, frame, this);
            fadeEffects.Sample(frame);
            fadeLayer.color = new Color(1f, 1f, 1f, weight);
        }

        private void UpdateGroundBlur(float frame, float rate)
        {
            if (blurSurfaces.Count == 0 || playerMotion == null) return;
            float blur = Mathf.Clamp01(rate) * Mathf.Min(1f, playerMotion.RaceSpeedAt(frame) / 15f);
            if (blur == lastGroundBlur) return;
            lastGroundBlur = blur;
            foreach (var surface in blurSurfaces)
            {
                // Preserve the weather textures already bound to the first material.
                surface.GetPropertyBlock(groundBlock, 0);
                groundBlock.SetFloat(MultimapRate, blur);
                surface.SetPropertyBlock(groundBlock, 0);
            }
        }

        private bool UpdateCamera(Camera camera, CameraTracks tracks, float previousFrame, float frame)
        {
            float decimalFrame = frame;
            frame = SectionFrame(frame);
            int index = tracks.Types.LastIndex(frame);
            var type = tracks.Types.At(index);
            if (type == null)
            {
                if (tracks == mainTracks) UpdateGroundBlur(frame, 0f);
                return false;
            }
            var next = tracks.Types.At(index + 1);
            float blend = Blend(frame, type._startDistance, next?._startDistance ?? frame,
                next?.InterpolationType ?? 0, next?.InterpolationCurve);
            if (tracks == mainTracks)
                UpdateGroundBlur(frame, Mathf.Lerp(type.GroundBlurRate, next?.GroundBlurRate ?? type.GroundBlurRate, blend));
            Vector3 position = type.Vec_0;
            Vector3 look = type.Vec_1;
            if (next != null)
            {
                position = InterpolateCameraVector(type.Vec_0, next.Vec_0, next.BezierPoint0Array, blend);
                look = InterpolateCameraVector(type.Vec_1, next.Vec_1, next.BezierPoint1Array, blend);
            }
            var targetInfo = tracks.Targets.Current(frame);
            CameraTargetPose(targetInfo, tracks.ShiftOrder, out var targetOrigin, out var targetRotation);
            var offset = tracks.Offsets.Current(frame);
            var nextOffset = tracks.Offsets.At(tracks.Offsets.LastIndex(frame) + 1);
            float offsetBlend = offset == null ? 0f : Blend(frame, offset._startDistance, nextOffset?._startDistance ?? frame,
                nextOffset?.InterpolationType ?? 0, nextOffset?.InterpolationCurve);
            Vector3 targetOffset = offset == null ? Vector3.zero :
                InterpolateCameraVector(offset.TargetOffset, nextOffset?.TargetOffset ?? offset.TargetOffset,
                    nextOffset?.BezierPointArray, offsetBlend);
            Vector3 target = targetOrigin + targetRotation * targetOffset;
            // Pan uses a world position and tracks the target. Truck uses a target-relative
            // camera position; Fix overrides the target with its authored second vector.
            if (type.ControlType == 2 || type.ControlType == 3)
                position = (type.IsTargetOffsetEnabled ? target : targetOrigin) + targetRotation * position;
            if (type.ControlType == 4) target = look;
            tracks.Shake.Evaluate(previousFrame, frame, position, target,
                resources.Playback.State != StoryRacePlayback.PlaybackState.Playing,
                out var shakePosition, out var shakeTarget, out var shakeRoll, decimalFrame);
            position += shakePosition;
            target += shakeTarget;
            camera.transform.position = position;
            if ((target - position).sqrMagnitude > 1e-8f) camera.transform.LookAt(target);
            camera.backgroundColor = tracks.Background(index, resources.StorySection == 1);
            var fov = tracks.Fovs.Current(frame);
            if (fov == null) camera.fieldOfView = 35f;
            if (fov != null)
            {
                var nextFov = tracks.Fovs.At(tracks.Fovs.LastIndex(frame) + 1);
                float t = Blend(frame, fov._startDistance, nextFov?._startDistance ?? frame,
                    nextFov?.InterpolationType ?? 0, nextFov?.InterpolationCurve);
                // Long shots in the performance tables go down to 0.1 degrees.
                camera.fieldOfView = Mathf.Lerp(fov.Fov, nextFov?.Fov ?? fov.Fov, t);
            }
            tracks.ApplyClip(camera, index, tracks == mainTracks);
            var roll = tracks.Rolls.Current(frame);
            if (roll != null)
            {
                var nextRoll = tracks.Rolls.At(tracks.Rolls.LastIndex(frame) + 1);
                float t = Blend(frame, roll._startDistance, nextRoll?._startDistance ?? frame,
                    nextRoll?.InterpolationType ?? 0, nextRoll?.InterpolationCurve);
                camera.transform.Rotate(0f, 0f, Mathf.Lerp(roll.Roll, nextRoll?.Roll ?? roll.Roll, t), Space.Self);
            }
            camera.transform.Rotate(0f, 0f, shakeRoll, Space.Self);
            return true;
        }

        private Transform ResolveFocalTarget(int slot)
        {
            return actorsBySlot.TryGetValue(slot, out var actor) && actor.Model ? actor.Model.transform : null;
        }

        private void SampleRunner(StoryRaceReplayData.Horse horse, out Vector3 position, out Quaternion facing)
        {
            resources.Course.Sample(horse.Distance, out position, out facing);
            float width = resources.CourseInfo.Turn == 2 ? 11.25f : -11.25f;
            position += facing * Vector3.right * (horse.Lane * width);
        }

        private void CameraTargetPose(StoryRaceTypes.CourseCameraTargetInfoParam info, int shiftOrder,
            out Vector3 origin, out Quaternion rotation)
        {
            // GetTargetPosition / GetTargetRotation use race info even when the model was skipped.
            int slot = SelectCameraTarget(info, shiftOrder);
            if (slot >= 0 && slot < resources.Roster.HorseCount)
            {
                SampleRunner(resources.ReplayData.Sample(sampledReplayTime, slot), out origin, out rotation);
                // Cameras use GetRotationOnLane, models use GetRotationFacingFront.
                if (resources.CourseInfo.Turn != 2) rotation *= Quaternion.Euler(0f, 180f, 0f);
                origin += Vector3.up * TargetHeight;
                return;
            }
            // Only RaceViewReplay follows an extra model. RaceViewStoryReplay is a
            // sibling class, so its extra slots use the authored world offset and
            // UpdateTarget_Other's height. UpdateTarget_World omits the height.
            rotation = Quaternion.identity;
            origin = slot < 0 ? Vector3.zero : Vector3.up * TargetHeight;
        }

        private (float NegativeDistance, int Slot)[] cameraOrder;

        private int SlotByOrder(int order, float replayTime)
        {
            // HorseOrderCalculator compares current distance descending, then
            // HorseIndex ascending. Extra actors never enter the race order.
            int count = resources.Roster.HorseCount;
            if (order < 0 || order >= count) return 0;
            cameraOrder ??= new (float, int)[count];
            for (int i = 0; i < count; ++i)
                cameraOrder[i] = (-resources.ReplayData.Sample(replayTime, i).Distance, i);
            Array.Sort(cameraOrder);
            return cameraOrder[order].Slot;
        }

        private int SelectCameraTarget(StoryRaceTypes.CourseCameraTargetInfoParam info, int shiftOrder)
        {
            switch (info?.TargetType)
            {
                case 0: return 0;
                case 1:
                case 2:
                case 3: return SlotByOrder(shiftOrder, sampledReplayTime);
                case 4:
                case 12: return SlotByOrder(0, sampledReplayTime);
                case 5: return SlotByOrder(resources.Roster.HorseCount - 1, sampledReplayTime);
                case 7: return playerHorse;
                case 8: return SlotByOrder(info.TargetIndexDirect, sampledReplayTime);
                case 9: return info.TargetIndexDirect;
                case 13: return -1; // World target: offset is an absolute position.
                default: return actors.Count > 0 ? actors[0].ReplayIndex : -1;
            }
        }

        private void UpdateWords(float frame, bool seek)
        {
            frame = Mathf.Floor(frame);
            float fps = resources.Performance.framePerSec;
            for (int index = 0; index < words.Length; ++index)
            {
                var channel = words[index];
                var key = channel.Track.Current(frame);
                StoryRaceTypes.Key line = null;
                if (key != null && key.wordNo != 0) wordText.TryGetValue(key.wordNo, out line);
                // UpdateWord includes the last display frame. PlayWordVoice uses
                // either explicit frames or the original text length, independent of translation.
                float display = key?.IsDisplayFrameDirect == true ? key.DisplayFrame : (line?.text?.Length ?? 0) * .4f * fps;
                string caption = line != null && frame <= key._startDistance + display ? resources.DisplayLine(line.key) : string.Empty;
                channel.SetCaption(caption);
                if (!seek && ReferenceEquals(key, channel.Current)) continue;
                channel.Current = key;
                float elapsed = key == null ? 0f : (frame - key._startDistance) / fps;
                audio?.PlayWord(index, key?.IsNotPlayVoice == false ? line?.cueName : null, elapsed);
            }
            // Both native labels share one anchor. Some pairs already reserve separate lines.
            var first = words[0].Label;
            var second = words[1].Label;
            bool stack = first.text.Length != 0 && second.text.Length != 0 &&
                !(first.text.EndsWith("\n", StringComparison.Ordinal) && second.text.StartsWith("\n", StringComparison.Ordinal));
            first.rectTransform.anchoredPosition = stack
                ? Vector2.up * ((first.preferredHeight + second.preferredHeight) * .5f) : Vector2.zero;
        }

        private void ShowChoice(int index, StoryRaceTypes.CourseChoiceParam choice) =>
            choiceController?.SetChoice(index, choice);

        private void OnPlaybackStateChanged(StoryRacePlayback.PlaybackState state)
        {
            audio?.SetState(state);
            foreach (var actor in actors)
            {
                actor.Color?.SetRunning(resources.Playback.MainRunning);
                if (!actor.Model.UmaAnimator) continue;
                ApplyMotionSpeed(actor);
            }
            choiceController?.Synchronize(state);
        }

        private void ClearChoices() => choiceController?.Clear();

        private Vector3 InterpolateCameraVector(Vector3 start, Vector3 end, Vector3[] points, float weight)
        {
            int count = points?.Length ?? 0;
            if (count == 0) return Vector3.Lerp(start, end, weight);
            cameraCurve.Set(start, end, count);
            cameraCurve.UpdatePoints(points, end);
            cameraCurve.Calc(count, weight, out var position);
            return position;
        }

        // All current StoryRace consumers use the native incoming-key easing.
        private static float Blend(float frame, float start, float end, int type, AnimationCurve curve)
        {
            return StoryRaceInterpolation.Evaluate(frame, start, end, type, curve);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            SetEnvironmentVisible(false);
            if (resources.Playback != null)
            {
                resources.Playback.Sample -= Sample;
                resources.Playback.ChoiceRequested -= ShowChoice;
                resources.Playback.StateChanged -= OnPlaybackStateChanged;
            }
            choiceController?.Dispose();
            choiceController = null;
            audio?.Dispose();
            audio = null;
            ReleaseMultiCameras();
            mainTracks?.Motion?.Dispose();
            fadeTracks?.Motion?.Dispose();
            transparentScreen?.Dispose();
            weather?.Dispose();
            if (characterStencilResolve) UnityEngine.Object.Destroy(characterStencilResolve);
            prefabDraw?.Dispose();
            prefabs?.Dispose();
            courseGrass?.Dispose();
            shadows?.Dispose();
            monitor?.Dispose();
            still?.Dispose();
            prefabs = null;
            foreach (var pair in courseMaterials)
                if (pair.Value.target != pair.Key) UnityEngine.Object.Destroy(pair.Value.target);
            courseMaterials.Clear();
            monitor = null;
            postEffects?.Dispose();
            fadeEffects?.Dispose();
            postEffects = fadeEffects = null;
            if (camera) { camera.enabled = false; camera.targetTexture = null; }
            if (fadeCamera) { fadeCamera.enabled = false; fadeCamera.targetTexture = null; }
            if (fadeTexture) { fadeTexture.Release(); UnityEngine.Object.Destroy(fadeTexture); }
            foreach (var actor in actors)
            {
                actor.Run?.Dispose();
                actor.AfterGrow?.Dispose();
                actor.EyeReflection?.Hide();
            }
            if (eyeCapture) { eyeCapture.Release(); UnityEngine.Object.Destroy(eyeCapture); }
            if (canvas) UnityEngine.Object.Destroy(canvas.gameObject);
            if (presentation) UnityEngine.Object.Destroy(presentation);
            if (texture && resources.Commercial == null) { texture.Release(); UnityEngine.Object.Destroy(texture); }
            if (root) UnityEngine.Object.Destroy(root);
            RestoreNodePose();
            audience?.Dispose();
            dirt.Dispose();
            foreach (var actor in actors) actor.Color?.Dispose();
            actors.Clear();
            actorsBySlot.Clear();
        }

        private void ThrowIfDisposed()
        {
            if (disposed) throw new ObjectDisposedException(nameof(StoryRaceView));
        }
    }

    internal sealed class StoryRaceModelRuntime : MonoBehaviour
    {
        private StoryRaceView view;
        internal void Bind(StoryRaceView value) => view = value;
        private void Update() => view?.RestoreNodePose();
        private void LateUpdate() => view?.ApplyFacialPose();
    }

    internal sealed class StoryRaceCameraRuntime : MonoBehaviour
    {
        private StoryRacePlayback playback;
        private CourseBillboardBounds[] groups;
        private readonly Plane[] frustum = new Plane[6];
        private readonly Plane[] sidePlanes = new Plane[4];
        private readonly HashSet<Camera> viewers = new();

        internal void AddCamera(Camera camera) { if (camera) viewers.Add(camera); }

        internal void Bind(Transform course, Camera camera, Camera fadeCamera, Camera monitorCamera, StoryRacePlayback playback)
        {
            this.playback = playback;
            AddCamera(camera);
            AddCamera(fadeCamera);
            AddCamera(monitorCamera);
            groups = course.GetComponentsInChildren<CourseBillboardBounds>(true);
            foreach (var group in groups) group.Initialize();
        }

        private static readonly int CameraFov = Shader.PropertyToID("_GlobalCameraFov");
        private static readonly int OutlineWidth = Shader.PropertyToID("_GlobalOutlineWidth");
        private static readonly int OutlineOffset = Shader.PropertyToID("_GlobalOutlineOffset");
        private static readonly int EffectTimeScale = Shader.PropertyToID("_GlobalTimeScale");
        private readonly Stack<(float fov, float width, float offset, float effectScale)> previous = new();

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            while (previous.Count > 0) RestoreCameraGlobals();
        }

        private void RestoreCameraGlobals()
        {
            var saved = previous.Pop();
            Shader.SetGlobalFloat(CameraFov, saved.fov);
            Shader.SetGlobalFloat(OutlineWidth, saved.width);
            Shader.SetGlobalFloat(OutlineOffset, saved.offset);
            Shader.SetGlobalFloat(EffectTimeScale, saved.effectScale);
        }

        private void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (viewers.Contains(camera) && previous.Count > 0) RestoreCameraGlobals();
        }

        private void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!viewers.Contains(camera)) return;
            // JP CameraData.OnBeforeCameraRendering and GraphicSettings.UpdateCharacterEnv.
            // The preview's distance-based FOV also amplifies the face outline's depth bias.
            previous.Push((Shader.GetGlobalFloat(CameraFov), Shader.GetGlobalFloat(OutlineWidth),
                Shader.GetGlobalFloat(OutlineOffset), Shader.GetGlobalFloat(EffectTimeScale)));
            Shader.SetGlobalFloat(CameraFov, Mathf.Min(camera.fieldOfView / 30f, 1f));
            Shader.SetGlobalFloat(OutlineWidth, 1f);
            Shader.SetGlobalFloat(OutlineOffset, 1f);
            // JP SetDeltaTimeScale -> RaceViewBase.SetModelSpeedScale (44b84de).
            // Particle simulation and the shader UV clock both follow the race speed.
            GraphicSettings.SetEffectTimeScale(playback.MainRunning ? playback.TimeScale : 0f);

            GeometryUtility.CalculateFrustumPlanes(camera, frustum);
            // CourseBillboardBounds.LookToTarget excludes the near and far planes.
            Array.Copy(frustum, sidePlanes, sidePlanes.Length);
            var target = camera.transform.position;
            foreach (var group in groups) group.FaceCamera(sidePlanes, target);
        }
    }
}
