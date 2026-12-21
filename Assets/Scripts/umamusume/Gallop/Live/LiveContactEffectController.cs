using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gallop.Live.Cutt;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Gallop.Live
{
    public sealed class LiveContactEffectController : IDisposable
    {
        readonly IList<UmaContainerCharacter> characters;
        readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
        readonly List<UmaDatabaseEntry> resources = new List<UmaDatabaseEntry>();
        readonly Dictionary<(int timeline, int slot), Contact> contacts = new Dictionary<(int, int), Contact>();

        public LiveContactEffectController(IList<UmaContainerCharacter> characters)
        {
            this.characters = characters;
        }

        static bool Selected(ILiveTimelineKeyDataList keys, TimelinePlayerMode mode)
        {
            return keys != null && !keys.HasAttribute(LiveTimelineKeyDataListAttr.Disable) && keys.EnablePlayModeTimeline(mode);
        }

        public static void CollectResourcePaths(LiveTimelineWorkSheet sheet, TimelinePlayerMode mode, ICollection<string> paths)
        {
            if (sheet?.ContactEffectDataList != null)
                foreach (var group in sheet.ContactEffectDataList)
                    if (group != null && Selected(group.keys, mode)) paths.Add(group.GetPrefabPath());
        }

        public void Load(LiveTimelineWorkSheet sheet, TimelinePlayerMode mode)
        {
            Dispose();
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CollectResourcePaths(sheet, mode, paths);
            foreach (string path in paths)
            {
                var prefab = Resources.Load<GameObject>(path);
                if (prefab == null)
                {
                    var entry = LiveEffectController.FindResourceEntry(path);
                    if (entry != null && File.Exists(entry.Path))
                    {
                        var bundle = UmaAssetManager.LoadAssetBundle(entry, neverUnload: false, isRecursive: true);
                        resources.Add(entry);
                        if (bundle != null) prefab = LiveEffectController.LoadPrefab(bundle, path);
                    }
                }
                if (prefab != null) prefabs.Add(path, prefab);
                else Debug.LogWarning("[LiveContactEffect] Missing original prefab: " + path);
            }
        }

        public void Update(ContactEffectUpdateInfo info)
        {
            for (int slot = 0; slot < characters.Count; slot++)
            {
                var character = characters[slot];
                if (character == null) continue;
                bool enabled = info.IsEnabled && ((int)info.CharacterFlag & (1 << slot)) != 0;
                var key = (info.TimelineIndex, slot);
                if (!contacts.TryGetValue(key, out var contact) && enabled && info.CharaFootGroundData != null
                    && prefabs.TryGetValue(info.EffectPath, out var prefab))
                {
                    contact = new Contact(character.transform, prefab, info.CharaFootGroundData);
                    contacts.Add(key, contact);
                }
                if (contact == null) continue;
                contact.Set(info, enabled);
            }
        }

        public void PreLateUpdate(int slot)
        {
            foreach (var pair in contacts) if (pair.Key.slot == slot) pair.Value.PreLateUpdate();
        }

        public void ResetForSeek()
        {
            foreach (var contact in contacts.Values) contact.ResetForSeek();
        }

        public void Dispose()
        {
            foreach (var contact in contacts.Values) contact.Dispose();
            contacts.Clear();
            prefabs.Clear();
            foreach (var entry in resources) UmaAssetManager.UnloadAssetBundle(entry, false);
            resources.Clear();
        }

        static Color EffectColor(Color color, float power, bool rgbOnly)
        {
            return new Color(color.r * power, color.g * power, color.b * power, color.a * (rgbOnly ? 1f : power));
        }

        sealed class Contact : IDisposable
        {
            readonly Transform root;
            readonly CharaFootGroundData settings;
            readonly List<FootContact> feet = new List<FootContact>();
            readonly EffectPool pool;
            ContactEffectUpdateInfo info;
            float previousTime;
            bool enabled, reset, seek;

            public Contact(Transform root, GameObject prefab, CharaFootGroundData settings)
            {
                this.root = root;
                this.settings = settings;
                pool = new EffectPool(prefab, root);
                var bones = root.GetComponentsInChildren<Transform>(true);
                if (settings.TargetInfoArray != null)
                    foreach (var target in settings.TargetInfoArray)
                    {
                        var bone = target != null ? bones.FirstOrDefault(item => item.name == target.RootBoneName) : null;
                        if (bone != null && target.FootInfo != null) feet.Add(new FootContact(bone, target.FootInfo));
                    }
            }

            public void Set(ContactEffectUpdateInfo value, bool isEnabled)
            {
                if (isEnabled) info = value;
                else info.CurrentTime = value.CurrentTime;
                enabled = isEnabled;
                reset |= value.ResetEffectAll;
            }

            public void ResetForSeek() { seek = true; pool.Reset(); }

            public void PreLateUpdate()
            {
                if (root == null || !root.gameObject.activeInHierarchy) return;
                if (seek)
                {
                    foreach (var foot in feet) foot.Reset();
                    previousTime = info.CurrentTime;
                    seek = false;
                }
                if (reset) { pool.Reset(); reset = false; return; }
                float delta = Mathf.Max(info.CurrentTime - previousTime, 0f);
                previousTime = info.CurrentTime;
                pool.MaxCount = Mathf.Max(info.EffectMaxCount, 1);
                pool.Duration = settings.EffectDuration;
                pool.ResetColor = info.ResetEffectColor;
                pool.Color = EffectColor(info.EffectColor, info.EffectColorPower, info.IsEffectColorPowerRGBOnly);
                pool.Offset = info.EffectOffset;
                pool.Rotation = Quaternion.Euler(info.EffectRotate);
                if (enabled && delta > 0f)
                    foreach (var foot in feet)
                        if (foot.Update(info.ContactPlaneHeight, settings, out var position, out float scale))
                            pool.Play(position, Vector3.up, scale);
                pool.Update(delta);
            }

            public void Dispose() { pool.Dispose(); }
        }

        sealed class FootContact
        {
            readonly Transform bone;
            readonly Gallop.FootGround.FootInfo info;
            Vector3 current;
            bool grounded;

            public FootContact(Transform bone, Gallop.FootGround.FootInfo info)
            {
                this.bone = bone;
                this.info = info;
            }

            public void Reset()
            {
                current = bone.TransformPoint(info.Offset);
                grounded = false;
            }

            public bool Update(float height, CharaFootGroundData settings, out Vector3 hit, out float scale)
            {
                Vector3 previous = current;
                current = bone.TransformPoint(info.Offset);
                hit = Vector3.zero;
                scale = 0f;
                Vector3 tip = current + info.Direction;
                if (grounded) grounded = tip.y - height < info.ReleaseDistance;
                if (grounded) return false;
                Vector3 segment = tip - previous;
                if (Mathf.Abs(segment.y) < 0.000001f) return false;
                float distance = (height - previous.y) / segment.y;
                if (distance < 0f || distance > 1f) return false;
                hit = previous + segment * distance;
                float velocity = (current - previous).magnitude / 0.0333333f;
                scale = Mathf.Clamp(settings.EffectScaleCurveByVelocity?.Evaluate(velocity) ?? 0f,
                    0f, Mathf.Max(settings.EffectScaleMax, 0f));
                grounded = true;
                return true;
            }
        }

        sealed class EffectPool : IDisposable
        {
            readonly GameObject prefab;
            readonly Transform parent;
            readonly List<Effect> effects = new List<Effect>();
            public int MaxCount = 1;
            public float Duration;
            public bool ResetColor;
            public Color Color;
            public Vector3 Offset;
            public Quaternion Rotation = Quaternion.identity;

            public EffectPool(GameObject prefab, Transform parent)
            {
                this.prefab = prefab;
                this.parent = parent;
            }

            public void Play(Vector3 position, Vector3 normal, float scale)
            {
                var effect = effects.FirstOrDefault(item => !item.Active);
                if (effect == null && effects.Count < MaxCount)
                {
                    effect = new Effect(prefab, parent);
                    effects.Add(effect);
                }
                if (effect == null) effect = effects.OrderByDescending(item => item.Elapsed).FirstOrDefault();
                if (effect == null) return;
                effect.Setup(this);
                effect.Play(position + Offset, Quaternion.FromToRotation(Vector3.up, normal) * Rotation, scale);
            }

            public void Update(float delta)
            {
                foreach (var effect in effects)
                {
                    effect.Setup(this);
                    effect.Update(delta, Duration);
                }
            }

            public void Reset() { foreach (var effect in effects) effect.Stop(); }
            public void Dispose() { foreach (var effect in effects) effect.Dispose(); effects.Clear(); }
        }

        sealed class Effect : IDisposable
        {
            readonly GameObject instance;
            readonly ParticleSystem[] particles, simulationRoots;
            readonly ParticleSystem.MinMaxGradient[] colors;
            public float Elapsed { get; private set; }
            public bool Active { get; private set; }

            public Effect(GameObject prefab, Transform parent)
            {
                instance = Object.Instantiate(prefab, parent, false);
                particles = instance.GetComponentsInChildren<ParticleSystem>(true);
                colors = particles.Select(particle => particle.main.startColor).ToArray();
                foreach (var particle in particles)
                {
                    var main = particle.main;
                    main.playOnAwake = false;
                }
                simulationRoots = particles.Where(particle => !particles.Any(other => other != particle
                    && particle.transform.IsChildOf(other.transform))).ToArray();
                Stop();
            }

            public void Setup(EffectPool pool)
            {
                for (int index = 0; index < particles.Length; index++)
                {
                    var main = particles[index].main;
                    main.startColor = pool.ResetColor ? colors[index] : new ParticleSystem.MinMaxGradient(pool.Color);
                }
            }

            public void Play(Vector3 position, Quaternion rotation, float scale)
            {
                instance.transform.SetPositionAndRotation(position, rotation);
                instance.transform.localScale = Vector3.one * scale;
                instance.SetActive(true);
                foreach (var particle in simulationRoots)
                {
                    particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    particle.Play(true);
                    particle.Simulate(0f, true, true, false);
                    particle.Pause(true);
                }
                Elapsed = 0f;
                Active = true;
            }

            public void Update(float delta, float duration)
            {
                if (!Active) return;
                if (delta > 0f)
                    foreach (var particle in simulationRoots)
                    {
                        particle.Simulate(delta, true, false, false);
                        particle.Pause(true);
                    }
                Elapsed += delta;
                if (Elapsed >= duration) Stop();
            }

            public void Stop()
            {
                foreach (var particle in simulationRoots) particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                Active = false;
                instance.SetActive(false);
            }

            public void Dispose() { Stop(); Object.Destroy(instance); }
        }
    }
}
