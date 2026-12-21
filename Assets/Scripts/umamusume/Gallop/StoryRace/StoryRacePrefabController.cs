using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Key = Gallop.StoryRaceTypes.CoursePrefabParam;
using Group = Gallop.StoryRaceTypes.CoursePrefabGroup;
using Child = Gallop.StoryRaceTypes.ChildTransformValue;
using ParticleParam = Gallop.StoryRaceTypes.ParticleParam;
using CustomProjector = Gallop.RenderPipeline.CustomProjector;

namespace Gallop
{
    internal sealed class StoryRacePrefabController : IDisposable
    {
        private static readonly string[] Targets = { null, "M_Face", "Waist", "Spine", "Chest", "Neck",
            "Head", "Eye_L", "Eye_R", "Toe_L", "Toe_R", "Nose" };

        private readonly Transform root, camera;
        private readonly StoryRacePlayback playback;
        private readonly float fps;
        private readonly bool transparentEnabled, automaticEffects;
        private readonly Func<int, Transform> actor;
        private readonly Dictionary<(int, string), Transform> bones = new();
        private readonly List<Sequence> sequences = new();
        internal readonly List<(int index, Renderer[] renderers)> SplitDraw = new();
        private readonly MaterialPropertyBlock block = new();
        private readonly List<Material> mirrorMaterials = new();
        private readonly StoryRaceGrassFur fur;
        internal StoryRaceGrassFur AddedGrass => fur;
        private Transform inactiveParent;
        internal readonly List<Renderer[]> IgnoreCorrection = new();
        internal bool HasLateDraw { get; }
        internal StoryRaceProjectors Projectors { get; }
        internal uint ActiveLayers { get; private set; }

        internal StoryRacePrefabController(Transform root, Transform camera, EpisodeCourseEventTable table,
            StoryRacePlayback playback, Func<int, Transform> actor, int storySection)
        {
            this.root = root;
            this.camera = camera;
            this.playback = playback;
            this.actor = actor;
            automaticEffects = storySection == 1;
            fps = table.framePerSec;
            transparentEnabled = table.runtimeSetting?.IsEnabledTransparent == true;
            for (int i = 0; i < (table.prefabParam?.Length ?? 0); ++i)
            {
                var group = table.prefabParam[i];
                if (group?.prefabParam == null || !group.prefabObject || !group.prefabParam.Any(k => k.visible))
                    continue;
                sequences.Add(new Sequence(group, i));
                if (group.GrassFurPrefab && table.UseGrassFur && table.GrassParamArray?.Length > 0)
                    fur ??= new StoryRaceGrassFur(table);
                if (group.prefabObject.GetComponentInChildren<CustomProjector>(true))
                    Projectors ??= new StoryRaceProjectors();
                HasLateDraw |= group.prefabParam.Any(k => k.visible && k.IsDrawOrder && k.IsDrawPostEffectAfter);
            }
        }

        internal void BindShadows(StoryRaceCourseShadow shadows)
        {
            if (fur != null) fur.Shadows = shadows;
        }

        private Transform Anchor(Key key)
        {
            if (key.cameraAttach) return camera;
            if (!key.attachChara) return null;
            var model = actor(key.attachNo);
            int id = key.CharaAttachTarget;
            if (id == 0 || !model) return model;
            string name = id == 900 ? key.AttachBoneName : id > 0 && id < Targets.Length ? Targets[id] : null;
            if (string.IsNullOrEmpty(name)) return null;
            var target = (key.attachNo, name);
            if (!bones.TryGetValue(target, out var bone))
                bones[target] = bone = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
            return bone;
        }

        // Runs after the animator, node offsets, facial pose and camera have settled.
        internal void Sample(float frame, bool seek, List<Renderer[]> hidden)
        {
            IgnoreCorrection.Clear();
            SplitDraw.Clear();
            Projectors?.BeginSample();
            ActiveLayers = 0;
            foreach (var sequence in sequences) sequence.Sample(this, frame, seek, hidden);
            fur?.Sample(frame);
        }

        public void Dispose()
        {
            SplitDraw.Clear();
            Projectors?.Dispose();
            fur?.Dispose();
            // MirrorReflection owns its camera and texture. Its renderer.materials
            // copies belong to this race, just like the other scene materials.
            foreach (var material in mirrorMaterials) UnityEngine.Object.Destroy(material);
            mirrorMaterials.Clear();
        }

        private GameObject Clone(GameObject source, bool hasMirror, GameObject ground = null)
        {
            // Keep Awake from selecting a preview camera or allocating an RT for
            // a mirror that the sequence never enables.
            if (hasMirror && !inactiveParent)
            {
                inactiveParent = new GameObject("Story race mirror staging").transform;
                inactiveParent.SetParent(root, false);
                inactiveParent.gameObject.SetActive(false);
            }
            var clone = UnityEngine.Object.Instantiate(source, hasMirror ? inactiveParent : root, false);
            clone.SetActive(false);
            if (hasMirror) clone.transform.SetParent(root, false);
            if (ground) fur?.Attach(ground, clone.transform);
            return clone;
        }

        private sealed class Sequence
        {
            private readonly GameObject source, ground;
            private readonly bool hasMirror, directChildren, ignoreTimeScale;
            private readonly StoryRaceTrack<Key> track;
            private readonly Key[] interpolationTargets;
            private readonly float[] starts;
            private readonly float longestShot;
            private Instance normal;
            private readonly List<Instance> shots = new();
            private readonly Stack<Instance> free = new();
            private int previous = -1;

            private readonly int groupIndex;

            internal Sequence(Group group, int groupIndex)
            {
                this.groupIndex = groupIndex;
                source = group.prefabObject;
                directChildren = group.IsIgnoreGrandchildren;
                // JP SetupPrefab (42fc0b0) configures the normal instance from
                // the first serialized key, even when that key is hidden.
                ignoreTimeScale = group.prefabParam[0].IsIgnoreTimeScale;
                ground = group.GrassFurPrefab;
                hasMirror = source.GetComponentInChildren<MirrorReflection>(true);
                // JP SequenceBase.Update (42ee480) searches backwards in asset order.
                // A later entry starting at or before an earlier one always wins.
                // Only reachable keys belong in the chronological playback track.
                var raw = group.prefabParam;
                var indices = new List<int>(raw.Length);
                for (int i = raw.Length - 1; i >= 0; --i)
                    if (indices.Count == 0 || raw[i]._startDistance < raw[indices[indices.Count - 1]]._startDistance)
                        indices.Add(i);
                indices.Reverse();
                var keys = indices.Select(i => raw[i]).ToArray();
                // UpdateNormal (43235b0) still interpolates toward the immediate
                // serialized neighbour, even if it can never become the current key.
                interpolationTargets = indices.Select(i => i + 1 < raw.Length ? raw[i + 1] : null).ToArray();
                track = new StoryRaceTrack<Key>(keys, k => k._startDistance);
                starts = new float[keys.Length];
                for (int i = 0; i < keys.Length; i++)
                {
                    var key = keys[i];
                    starts[i] = i > 0 && keys[i - 1].visible && !keys[i - 1].IsOneShot
                        ? starts[i - 1] : key._startDistance;
                    if (key.IsOneShot && key.visible) longestShot = Mathf.Max(longestShot, key.OneShotDuration);
                }
            }

            internal void Sample(StoryRacePrefabController owner, float frame, bool seek, List<Renderer[]> hidden)
            {
                int index = track.LastIndex(frame);
                var key = track.At(index);
                if (key != null && key.visible && !key.IsOneShot)
                {
                    normal ??= new Instance(owner.Clone(source, hasMirror, ground), directChildren, ignoreTimeScale);
                    var next = interpolationTargets[index];
                    if (next == null || next.IsOneShot) next = key;
                    float t = next == key ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                        next._startDistance, next.InterpolationType, next.InterpolationCurve);
                    normal.Apply(owner, key, next, t, starts[index], frame, seek, hidden, track);
                    // MultiCamera addresses the original sequence slot, not the
                    // compact list. Bursts and post-effect draws are independent.
                    if (normal.SplitRenderers is { } renderers)
                        owner.SplitDraw.Add((groupIndex, renderers));
                }
                else normal?.Hide();

                if (longestShot <= 0f) return;
                // A later hidden key ends the normal effect, but each burst owns its lifetime.
                for (int i = shots.Count - 1; i >= 0; --i)
                {
                    var shot = shots[i].Shot;
                    if (!seek && frame >= shot._startDistance && frame <= shot._startDistance + shot.OneShotDuration)
                        continue;
                    shots[i].Hide();
                    free.Push(shots[i]);
                    shots.RemoveAt(i);
                }
                int first = seek ? 0 : previous + 1;
                for (int i = index; i >= first; --i)
                {
                    var shot = track.At(i);
                    if (frame > shot._startDistance + longestShot) break;
                    if (!shot.IsOneShot || !shot.visible || frame > shot._startDistance + shot.OneShotDuration) continue;
                    var instance = free.Count == 0 ? new Instance(owner.Clone(source, hasMirror), directChildren, ignoreTimeScale: false) : free.Pop();
                    instance.Shot = shot;
                    shots.Add(instance);
                }
                previous = index;
                foreach (var instance in shots)
                {
                    var shot = instance.Shot;
                    instance.Apply(owner, shot, shot, 0f, shot._startDistance, frame, seek, hidden);
                }
            }
        }

        // One snapshot per edited instance. Reuse and seek must start from the
        // authored modules even if the preceding key only edited some systems.
        private sealed class ParticleSettings
        {
            private readonly ParticleSystem system;
            private readonly bool enabled, loop;
            private readonly float duration, rate;
            private readonly ParticleSystemSimulationSpace space;
            private readonly ParticleSystem.MinMaxGradient color;
            private readonly Vector3 scale;
            private readonly uint seed;
            private readonly int hash;

            // UpdateParticleToTarget (4325207) restarts only the newly enabled emitter.
            internal bool Restart;

            internal ParticleSettings(ParticleSystem system)
            {
                this.system = system;
                hash = Live.Cutt.FNVHash.Generate(system.name);
                enabled = system.gameObject.activeSelf;
                var main = system.main;
                loop = main.loop;
                duration = main.duration;
                space = main.simulationSpace;
                color = main.startColor;
                rate = system.emission.rateOverTimeMultiplier;
                scale = system.shape.scale;
                seed = system.useAutoRandomSeed ? 0u : system.randomSeed;
            }

            // 020006212 has named sweat particles with an unpopulated hash.
            internal bool Matches(ParticleParam edit) => edit.ObjectNameHash != 0
                ? edit.ObjectNameHash == hash : !string.IsNullOrEmpty(edit.ObjectName) && edit.ObjectName == system.name;

            internal bool Apply(ParticleParam edit, ParticleParam allSpace, ParticleParam allSeed, bool restore = false)
            {
                bool active = edit?.IsEnabled ?? (restore ? enabled : system.gameObject.activeSelf);
                bool restart = active != system.gameObject.activeSelf;
                if (restart) system.gameObject.SetActive(active);
                if (edit?.UseOnlyEnabled == true) edit = null;

                var main = system.main;
                // JP 43250d0 leaves modules intact for enable-only edits.
                bool modules = restore || edit != null;
                float length = edit?.MainDuration ?? duration;
                uint random = allSeed != null ? unchecked((uint)allSeed.RandomSeed) :
                    edit?.IsUpdateRandomSeed == true ? unchecked((uint)edit.RandomSeed) : seed;
                bool changeSeed = (restore || allSeed != null || edit?.IsUpdateRandomSeed == true) &&
                    (random == 0 ? !system.useAutoRandomSeed : system.useAutoRandomSeed || system.randomSeed != random);
                bool changeDuration = modules && length > 0f && !Mathf.Approximately(main.duration, length);
                if (changeDuration || changeSeed)
                {
                    system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    if (changeDuration) main.duration = length;
                    if (changeSeed)
                    {
                        system.useAutoRandomSeed = random == 0;
                        if (random != 0) system.randomSeed = random;
                    }
                    restart = true;
                }
                var simulation = allSpace ?? (edit?.IsUpdateMainSimulationSpace == true ? edit : null);
                if (restore) main.simulationSpace = space;
                else if (simulation != null && (simulation.MainSimulationSpace == 0 || simulation.MainSimulationSpace == 1))
                    main.simulationSpace = (ParticleSystemSimulationSpace)simulation.MainSimulationSpace;
                Restart = restart && active;
                if (!modules) return restart;

                main.loop = edit?.MainLooping ?? loop;
                if (edit == null) main.startColor = color;
                else if (color.mode == ParticleSystemGradientMode.Color) main.startColor = edit.MainStartColorMax;
                else if (color.mode == ParticleSystemGradientMode.TwoColors)
                    main.startColor = new ParticleSystem.MinMaxGradient(edit.MainStartColorMin, edit.MainStartColorMax);
                var emission = system.emission;
                emission.rateOverTimeMultiplier = edit?.EmissionRateOverTimeMultiplier ?? rate;
                var shape = system.shape;
                shape.scale = edit?.ShapeScale ?? scale;
                return restart;
            }
        }

        private sealed class Instance
        {
            internal Key Shot;
            private readonly Transform transform;
            private readonly Renderer[] renderers;
            private readonly Renderer[] colorTargets, uncoloredProps;
            private readonly ParticleSystem[] systems;
            private readonly Animator[] animators;
            private readonly CustomProjector projector;
            private readonly MirrorReflection mirror;
            private List<(Renderer renderer, int slot, Material material)> grass;
            private ParticleSettings[] settings;
            private Key particleKey;
            private readonly int defaultLayer;
            private readonly int characterLayer = GraphicSettings.GetLayer(GraphicSettings.LayerIndex.LayerCHAR);
            private Renderer[] characterRenderers;
            private uint layer = uint.MaxValue;
            internal Renderer[] SplitRenderers => start >= 0f && layer == 1u ? renderers : null;
            private readonly Transform top;
            private readonly bool directChildren, ignoreTimeScale;
            private Transform[] children;
            private readonly Dictionary<Transform, (Vector3 pos, Quaternion rot, Vector3 scale)> original = new();
            private float start = -1f, previousFrame;

            internal Instance(GameObject clone, bool directChildren, bool ignoreTimeScale)
            {
                this.directChildren = directChildren;
                this.ignoreTimeScale = ignoreTimeScale;
                transform = clone.transform;
                defaultLayer = clone.layer;
                mirror = clone.GetComponentInChildren<MirrorReflection>(true);
                if (mirror) mirror.gameObject.SetActive(false);
                renderers = clone.GetComponentsInChildren<Renderer>(true);
                systems = clone.GetComponentsInChildren<ParticleSystem>(true);
                // JP 4321d40 writes _Color to materials for props and to the block
                // for particles. A renderer-wide override also affects undeclared
                // uniforms in Prop/Toon, replacing the authored diffuse colors.
                colorTargets = renderers;
                if (systems.Length == 0)
                {
                    colorTargets = renderers.Where(r => r.sharedMaterials.Any(m => m && m.HasProperty("_Color"))).ToArray();
                    uncoloredProps = renderers.Except(colorTargets).ToArray();
                }
                projector = clone.GetComponentInChildren<CustomProjector>(true);
                // PrefabWork drives particle controllers manually. Keep non-effect props paused.
                animators = clone.GetComponentsInChildren<Animator>(true)
                    .Where(a => a.runtimeAnimatorController).ToArray();
                if (systems.Length == 0)
                {
                    foreach (var animator in animators) animator.speed = 0f;
                    animators = Array.Empty<Animator>();
                }
                foreach (var animator in animators)
                {
                    animator.enabled = false;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
                foreach (var system in systems)
                {
                    var main = system.main;
                    // Automatic playback scales the step directly. Manual playback
                    // also writes the native speed into the module before simulation.
                    main.simulationSpeed = 1f;
                    main.playOnAwake = false;
                    main.stopAction = ParticleSystemStopAction.None;
                    system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
                top = transform.Find("nodetop");
            }

            private static void SetLayer(Transform node, int value)
            {
                node.gameObject.layer = value;
                for (int i = 0; i < node.childCount; ++i) SetLayer(node.GetChild(i), value);
            }

            internal void Hide()
            {
                if (transform.gameObject.activeSelf) transform.gameObject.SetActive(false);
                start = -1f;
            }

            internal void Apply(StoryRacePrefabController owner, Key key, Key next, float t, float from,
                float frame, bool seek, List<Renderer[]> hidden, StoryRaceTrack<Key> track = null)
            {
                var anchor = owner.Anchor(key);
                if ((key.cameraAttach || key.attachChara) && !anchor) { Hide(); return; }
                var position = Vector3.Lerp(key.Position, next.Position, t);
                var rotation = Quaternion.Slerp(key.Rotation, next.Rotation, t);
                var scale = Vector3.Lerp(key.Scale, next.Scale, t);
                if (anchor)
                {
                    position = anchor.position + (key.localScape ? anchor.rotation * position : position);
                    rotation = anchor.rotation * rotation;
                    scale += anchor.localScale;
                }
                transform.SetLocalPositionAndRotation(position, rotation);
                transform.localScale = scale;
                ApplyChildren(key, next, t);
                if (start < 0f) transform.gameObject.SetActive(true);
                bool restart = seek || start != from || frame < previousFrame;
                // Animator writes per-renderer curves (including _MainTex_ST) into
                // the property block. Install the sequence defaults before sampling it.
                var color = ApplyMaterial(owner, key, next, t, frame);
                if (systems.Length != 0)
                {
                    // Restore the authored snapshot on seek or pooled burst reuse.
                    // Normal keys are sparse edits, including across hidden intervals.
                    if (restart)
                    {
                        if (settings != null)
                            foreach (var snapshot in settings) snapshot.Apply(null, null, null, restore: true);
                        particleKey = null;
                        // A seek can land in a hidden interval. Reconstruct state
                        // when the instance next becomes visible. Manual playback
                        // itself replays all keys from the start of that interval.
                        float before = owner.automaticEffects ? key._startDistance : from;
                        if (track != null)
                        {
                            for (int i = 0; i < track.Count && track.At(i)._startDistance < before; ++i)
                            {
                                var prior = track.At(i);
                                if (prior.visible && !prior.IsOneShot && prior.IsParticleParam) ApplyParticles(prior);
                            }
                        }
                    }
                    if (owner.automaticEffects)
                    {
                        if (particleKey != key) restart |= ApplyParticles(key);
                        AdvanceAutomatic(owner, from, frame, restart);
                    }
                    else AdvanceManual(owner, track, key, from, frame, restart);
                }
                previousFrame = frame;
                start = from;
                if (mirror) ApplyMirror(owner, key);
                if (projector && projector.Material) owner.Projectors.Sample(projector, key, next, t, color);
                // JP PrefabWork (4333df4) gates UpdateDrawOrder (43231a7) on a
                // nonempty particle array. Scene props retain ordinary depth testing.
                uint mask = systems.Length == 0 ? 1u : StoryRacePrefabDraw.Mask(key);
                if (layer != mask)
                {
                    foreach (var renderer in renderers) renderer.renderingLayerMask = mask;
                    layer = mask;
                }
                owner.ActiveLayers |= mask;
                // JP UpdateDrawOrder runs after UpdateLayer and moves late effects
                // off the transparent actor layer. Here their rendering mask selects the pass.
                int target = mask == 1u && key.IsTransparent && owner.transparentEnabled
                    ? GraphicSettings.GetLayer(GraphicSettings.LayerIndex.LayerCharacter3D_0) : defaultLayer;
                if (transform.gameObject.layer != target)
                {
                    SetLayer(transform, target);
                    characterRenderers = target == characterLayer ? renderers : Array.Empty<Renderer>();
                }
                // JP OnColorCorrection (432965e) draws the CHAR layer after the
                // background curve. Include authored CHAR children even when
                // the key does not explicitly exempt the whole prefab.
                if (mask == 1u)
                {
                    characterRenderers ??= renderers.Where(r => r.gameObject.layer == characterLayer).ToArray();
                    var exempt = !key.IsTransparent && key.IsIgnoreColorCorrectionLayer ? renderers : characterRenderers;
                    if (exempt.Length > 0) owner.IgnoreCorrection.Add(exempt);
                }
                if (key.IsInvisibleMonitorCamera) hidden?.Add(renderers);
            }

            private void AdvanceAutomatic(StoryRacePrefabController owner, float from, float frame, bool restart)
            {
                // JP 42EFEE6 sets simulationSpeed in Update, before Unity advances
                // particles. 42EF9A9 starts them in LateUpdate. 4320EAE skips
                // ManualUpdateEffect for part one. Sample the incoming rate and
                // replay missed performance ticks when restoring a paused effect.
                float cursor = restart ? from : previousFrame;
                do
                {
                    float tick = Mathf.Min(cursor + 1f, frame);
                    float step = (tick - cursor) * (ignoreTimeScale ? 1f : owner.playback.TimeScaleAt(tick)) / owner.fps;
                    if (restart || step > 0f)
                    {
                        AdvanceAnimators(step, restart, 1f);
                        AdvanceParticles(step, restart, false);
                    }
                    restart = false;
                    cursor = tick;
                } while (cursor < frame);
            }

            private void AdvanceManual(StoryRacePrefabController owner, StoryRaceTrack<Key> track, Key key,
                float from, float frame, bool restart)
            {
                // JP UpdateEffect (433323c, 43332cc) uses the same float for
                // elapsed ticks and the first visible tick. Rounding up to 1/30
                // can expire a burst before its final visible frame.
                const float secondsPerTick = 0.0333333f;
                // Replay the rate and emitter switches in order on seek. One-shots
                // keep their own key even if the regular sequence has advanced.
                float cursor = restart ? from : previousFrame;
                if (!restart && cursor == frame)
                {
                    // ApplyMaterial replaced the animated property blocks on this sample.
                    foreach (var animator in animators)
                        if (animator.gameObject.activeInHierarchy) animator.Update(0f);
                    return;
                }
                while (restart || cursor < frame)
                {
                    // Reconstruct skipped ticks at the sampled phase. JP clamps
                    // the previous frame to the visible key, so a fractional
                    // first step must not also receive a full tick.
                    float tick = restart ? frame - Mathf.Floor(frame - from) : Mathf.Min(cursor + 1f, frame);
                    var current = track?.Current(tick) ?? key;
                    if (particleKey != current) ApplyParticles(current);
                    float speed = ignoreTimeScale ? 1f : owner.playback.TimeScaleAt(tick);
                    float delta = (tick - cursor) * secondsPerTick * speed;
                    // 4333274..43332cc, Math.IsFloatEqualLight (25904f0).
                    if (restart && tick <= from + 1e-6f && delta <= 1e-6f) delta = secondsPerTick;
                    AdvanceParticles(delta, restart, current.IsUseFixedUpdate, speed);
                    AdvanceAnimators(delta, restart, speed);
                    restart = false;
                    cursor = tick;
                }
            }

            private void AdvanceParticles(float delta, bool restart, bool fixedStep, float? speed = null)
            {
                // JP UpdateSpeed (4333637) sets simulationSpeed independently of
                // the scaled delta passed to Simulate (433341d) in manual mode.
                for (int i = 0; i < systems.Length; ++i)
                {
                    var system = systems[i];
                    if (!system.gameObject.activeInHierarchy) continue;
                    float step = delta;
                    if (speed.HasValue)
                    {
                        var main = system.main;
                        if (main.simulationSpeed != speed.Value) main.simulationSpeed = speed.Value;
                        // GetSafeParticleTime (57cc190) floors non-prewarmed simulation.
                        if (step < 0.00001f && !main.prewarm) step = 0.00001f;
                    }
                    // JP 4333389 also starts empty, unpaused systems in manual
                    // effects without an Animator (e.g. a newly enabled branch).
                    bool startSystem = restart || settings?[i].Restart == true ||
                        ((speed.HasValue || animators.Length != 0) && !system.isPaused && system.particleCount == 0);
                    if (settings != null) settings[i].Restart = false;
                    system.Simulate(step, false, startSystem, fixedStep);
                }
            }

            private void AdvanceAnimators(float delta, bool restart, float speed)
            {
                // UpdateAnimation (4332ea8) scales the Animator.Update argument too.
                foreach (var animator in animators)
                {
                    if (!animator.gameObject.activeInHierarchy) continue;
                    if (restart) animator.Rebind();
                    animator.speed = speed;
                    animator.Update(delta * speed);
                }
            }

            private void ApplyMirror(StoryRacePrefabController owner, Key key)
            {
                if (!key.UseMirrorReflection)
                {
                    if (mirror.gameObject.activeSelf) mirror.gameObject.SetActive(false);
                    return;
                }

                if (!mirror.IsInitialized)
                {
                    var camera = owner.camera.GetComponent<Camera>();
                    mirror.SetupBaseCamera(camera, null);
                    mirror.gameObject.SetActive(true);
                    if (!mirror.IsInitialized || mirror.BaseCamera != camera) mirror.Initialize(camera);
                    if (!mirror.IsInitialized) return;
                    owner.mirrorMaterials.AddRange(mirror.GetComponent<Renderer>().sharedMaterials);
                }
                else mirror.SetActive(true);

                // SequencePrefab.UpdateNormal reads both values from the current key.
                if (mirror.MirrorReflectionRate != key.MirrorReflectionRate)
                    mirror.MirrorReflectionRate = key.MirrorReflectionRate;
                mirror.SetLightMirrorShader(key.IsToonMirror);
                mirror.PrepareAutomaticRender();
            }

            private bool ApplyParticles(Key key)
            {
                particleKey = key;
                // UpdateParticleParam (4324e90) visits only the entries in this key.
                if (!key.IsParticleParam || systems.Length == 0) return false;
                settings ??= Array.ConvertAll(systems, s => new ParticleSettings(s));
                int count = Mathf.Min(key.ParticleParamNum, key.ParticleParamArray?.Length ?? 0);
                ParticleParam allSpace = null, allSeed = null;
                for (int i = 0; i < count; ++i)
                {
                    var edit = key.ParticleParamArray[i];
                    if (edit.UseOnlyEnabled || !(edit.IsUpdateMainSimulationSpace || edit.IsUpdateRandomSeed)) continue;
                    foreach (var target in settings)
                    {
                        if (!target.Matches(edit)) continue;
                        if (edit.IsUpdateMainSimulationSpace && edit.IsSetAllMainSimulationSpace) allSpace = edit;
                        if (edit.IsUpdateRandomSeed && edit.IsSetAllRandomSeed) allSeed = edit;
                        break;
                    }
                }
                bool restart = false;
                foreach (var target in settings)
                {
                    ParticleParam edit = null;
                    for (int i = 0; i < count; ++i)
                        if (target.Matches(key.ParticleParamArray[i])) edit = key.ParticleParamArray[i];
                    if (edit != null || allSpace != null || allSeed != null)
                        restart |= target.Apply(edit, allSpace, allSeed);
                }
                return restart;
            }

            private void ApplyChildren(Key key, Key next, float t)
            {
                foreach (var entry in original)
                {
                    var pose = entry.Value;
                    entry.Key.SetLocalPositionAndRotation(pose.pos, pose.rot);
                    entry.Key.localScale = pose.scale;
                }
                if (key.IsTopChildTransform && top)
                {
                    float rate = next.IsTopChildTransform ? t : 0f;
                    SetChild(top, Vector3.Lerp(key.ChildTopPosition, next.ChildTopPosition, rate),
                        Quaternion.Slerp(key.ChildTopRotation, next.ChildTopRotation, rate),
                        Vector3.Lerp(key.ChildTopScale, next.ChildTopScale, rate));
                }
                if (!top || !key.IsChildTransform || key.ChildTransformValueList == null) return;
                // SequencePrefab indexes descendants of nodetop, excluding nodetop itself.
                // Keep indices stable while the instance is hidden or being replayed.
                children ??= directChildren ? top.Cast<Transform>().ToArray()
                    : top.GetComponentsInChildren<Transform>(true).Skip(1).ToArray();
                foreach (var value in key.ChildTransformValueList)
                {
                    if ((uint)value.ChildIndex >= (uint)children.Length) continue;
                    var child = children[value.ChildIndex];
                    Child to = value;
                    if (next.IsChildTransform && next.ChildTransformValueList != null)
                        foreach (var candidate in next.ChildTransformValueList)
                            if (candidate.ChildIndex == value.ChildIndex) { to = candidate; break; }
                    SetChild(child, Vector3.Lerp(value.ChildPositionOffset, to.ChildPositionOffset, t),
                        Quaternion.Slerp(value.ChildRotationOffset, to.ChildRotationOffset, t),
                        Vector3.Lerp(value.ChildScaleOffset, to.ChildScaleOffset, t));
                }
            }

            private void SetChild(Transform child, Vector3 position, Quaternion rotation, Vector3 scale)
            {
                original.TryAdd(child, (child.localPosition, child.localRotation, child.localScale));
                child.SetLocalPositionAndRotation(position, rotation);
                child.localScale = scale;
            }

            private Color ApplyMaterial(StoryRacePrefabController owner, Key key, Key next, float t, float frame)
            {
                var block = owner.block;
                block.Clear();
                // SequencePrefab.UpdateInternal restores GraphicSettings defaults
                // locally. Clearing the block above lets later keys use the course again.
                if (key.IsDisableGlobalFog)
                {
                    block.SetColor("_Global_FogColor", new Color(.76f, 1f, 1f, 1f));
                    block.SetVector("_Global_FogMinDistance", Vector4.zero);
                    block.SetVector("_Global_FogLength", Vector4.one * 1000f);
                    block.SetFloat("_Global_MaxDensity", 1f);
                    block.SetFloat("_Global_MaxHeight", 100f);
                    block.SetVector("_Global_FogWorld_Origin", Vector4.zero);
                }
                if (key.IsDisableGlobalLightmap)
                {
                    block.SetColor("_Global_LightmapColor", Color.white);
                    block.SetColor("_Global_LightmapShadowColor", new Color(.25f, .25f, .25f, 1f));
                    block.SetColor("_Global_LightmapDensityAddColor", Color.clear);
                    block.SetColor("_Global_LightmapModulateColor", new Color(1f, 1f, 1f, 2f));
                }
                float rate = key.IsColorLerp ? t : 0f;
                var color = Color.Lerp(key.Color, next.Color, rate);
                float power = Mathf.Lerp(key.ColorPower, next.ColorPower, rate);
                if (key.ColorProperty == 0)
                {
                    // JP SequencePrefab.UpdateColor (4322319) scales RGB only, preserving opacity.
                    color.r *= power;
                    color.g *= power;
                    color.b *= power;
                }
                else
                {
                    block.SetColor("_MulColor0", color);
                    block.SetFloat(key.ColorProperty == 1 ? "_ColorPower" : "_MultimapRate", power);
                }
                if (key.IsSmoke)
                {
                    var target = owner.actor(key.SmokeTargetCharacterIndex);
                    if (target) block.SetFloat("_Height", target.position.y + key.SmokeHeightOffset);
                }
                if (key.IsUpdateUVScroll)
                {
                    block.SetFloat("_UVScrollX", key.UVScrollSpeed.x);
                    block.SetFloat("_UVScrollY", key.UVScrollSpeed.y);
                    block.SetVector("_MainTex_ST", new Vector4(key.TextureTiling.x, key.TextureTiling.y, 0f, 0f));
                }
                // Both persistent effects and overlapping bursts share the performance clock.
                block.SetFloat("_AppTime", frame * .05f);
                if (key.IsBgWave)
                {
                    block.SetFloat("_WaveAmplitude", Mathf.Lerp(key.WaveAmplitude, next.WaveAmplitude, t));
                    block.SetFloat("_WaveLength", Mathf.Lerp(key.WaveLength, next.WaveLength, t));
                }
                if (key.ColorProperty == 0)
                {
                    if (uncoloredProps != null)
                        foreach (var renderer in uncoloredProps) renderer.SetPropertyBlock(block);
                    block.SetColor("_Color", color);
                }
                foreach (var renderer in key.ColorProperty == 0 ? colorTargets : renderers)
                    renderer.SetPropertyBlock(block);
                if (grass != null || key.GrassParameterArray?.Length > 0) ApplyGrass(block, key, next, t, frame);
                return color;
            }

            private void ApplyGrass(MaterialPropertyBlock block, Key key, Key next, float t, float frame)
            {
                if (grass == null)
                {
                    grass = new();
                    foreach (var renderer in renderers)
                    {
                        var materials = renderer.sharedMaterials;
                        for (int i = 0; i < materials.Length; ++i)
                            if (materials[i] && materials[i].HasProperty("_WindParam"))
                                grass.Add((renderer, i, materials[i]));
                    }
                }
                foreach (var (renderer, slot, material) in grass)
                {
                    bool matched = false;
                    for (int i = 0; i < (key.GrassParameterArray?.Length ?? 0); ++i)
                    {
                        var from = key.GrassParameterArray[i];
                        if (!from.TargetMaterial || (from.TargetMaterial != material &&
                            from.TargetMaterial.name != material.name)) continue;
                        var to = i < (next.GrassParameterArray?.Length ?? 0) ? next.GrassParameterArray[i] : from;
                        var wind = Vector2.Lerp(from.WindParam, to.WindParam, t);
                        // SequencePrefab.UpdateGrass uses the absolute performance frame.
                        float time = frame * .0333333f * Mathf.Lerp(from.SpeedScale, to.SpeedScale, t);
                        renderer.GetPropertyBlock(block);
                        block.SetVector("_WindParam", new Vector4(wind.x, wind.y, time, time));
                        block.SetFloat("_WindScale", Mathf.Lerp(from.WindScale, to.WindScale, t));
                        if (from.WindTexture) block.SetTexture("_WindDirTex", from.WindTexture);
                        renderer.SetPropertyBlock(block, slot);
                        matched = true;
                        break;
                    }
                    if (!matched) renderer.SetPropertyBlock(null, slot);
                }
            }
        }
    }
}
