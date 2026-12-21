using System;
using System.Collections.Generic;
using System.Linq;
using Gallop.CutIn;
using Gallop.Live;
using Gallop.Live.Cutt;
using UnityEngine;
using UnityEngine.Rendering;

namespace Gallop
{
    public sealed partial class StoryTimelineScene
    {
        private GameObject bg3dObject;
        private string bg3dPath;
        private string bg3dEnvironmentPath;
        private StoryEnvParam environmentBeforeBg3d;
        private StoryTimelineBg3DClipData bg3dKey;
        private readonly Dictionary<int, Transform> bg3dChildren = new Dictionary<int, Transform>();
        private readonly Dictionary<Material, Color> bg3dDefaultColors = new Dictionary<Material, Color>();
        private Transform bg3dIndependentParent;
        private readonly List<CutInBillboardData> bg3dBillboards = new List<CutInBillboardData>();
        private readonly List<MirrorReflection> bg3dMirrors = new List<MirrorReflection>();
        private bool bg3dRenderCallback;
        internal int MotionSeFloorMaterial { get; private set; }

        private void SampleBg3D(float frame)
        {
            var track = block?.Bg3DTrack;
            var key = track?.Enable == true ? StoryTimelineActor.Latest<StoryTimelineBg3DClipData>(track.ClipList, frame) : null;
            SampleBg3DCircleShadows(key);
            if (!key)
                return;
            if (!key.IsDestory)
                MotionSeFloorMaterial = key.FloorMaterialId;
            if (key.IsDestory)
            {
                DestroyBg3D();
                return;
            }
            if (string.IsNullOrEmpty(key.BgPath))
                return;
            if (bg3dPath != key.BgPath)
                LoadBg3D(key);
            if (!bg3dObject)
                return;
            var next = NextBg3D(track.ClipList, key);
            bool interpolate = key.Lerp > 0 && next != key;
            bool changed = key != bg3dKey;
            bg3dKey = key;
            if (changed)
            {
                bg3dObject.transform.SetParent(key.Is3DBgParentIndependent ? bg3dIndependentParent : backgroundShakeNode, true);
                ApplyBg3DTransform(key, key, 0f, key.IsBgLocalPosition);
                ApplyBg3DChildren(key, key, 0f);
            }
            float weight = InterpolationWeight(key, next, frame);
            if (interpolate)
            {
                ApplyBg3DTransform(key, next, weight, true);
                ApplyBg3DChildren(key, next, weight);
            }
            ApplyBg3DFill(key, next, weight);
            if (!string.IsNullOrEmpty(key.EnvPath) && key.EnvPath != bg3dEnvironmentPath)
                ChangeBg3DEnvironment(key.EnvPath);
        }

        private static StoryTimelineBg3DClipData NextBg3D(List<StoryTimelineClipData> clips, StoryTimelineBg3DClipData key)
        {
            if (clips == null) return key;
            return clips.OfType<StoryTimelineBg3DClipData>().Where(clip => clip && clip.IsEnableClip && clip.StartFrame > key.StartFrame)
                .OrderBy(clip => clip.StartFrame).FirstOrDefault() ?? key;
        }

        private static float InterpolationWeight(StoryTimelineBg3DClipData key, StoryTimelineBg3DClipData next, float frame)
        {
            if (!next || next == key || key.Lerp <= 0)
                return 0f;
            float duration = Mathf.Max(1f, next.StartFrame - key.StartFrame);
            float age = frame - key.StartFrame;
            float value = Mathf.Clamp01(age / duration);
            if (key.Lerp == 3 && key.AnimationCurve != null && key.AnimationCurve.length > 0)
                return key.AnimationCurve.Evaluate(value);
            if (key.Lerp == 2)
                return LiveTimelineEasing.GetValue((LiveTimelineEasing.Type)key.EasingType, age, 0f, 1f, duration);
            return value;
        }

        private void LoadBg3D(StoryTimelineBg3DClipData key)
        {
            ReleaseBg3DObject();
            var prefab = resources.Load<GameObject>(key.BgPath);
            if (!prefab)
                return;
            if (!bg3dIndependentParent)
            {
                bg3dIndependentParent = new GameObject("Story3dBgParent").transform;
                bg3dIndependentParent.SetParent(root.transform, false);
            }
            Transform parent = key.Is3DBgParentIndependent ? bg3dIndependentParent : backgroundShakeNode;
            bg3dObject = UnityEngine.Object.Instantiate(prefab, parent, false);
            bg3dObject.name = prefab.name + " (Story3D)";
            bg3dPath = key.BgPath;
            bg3dChildren.Clear();
            bg3dDefaultColors.Clear();
            bg3dBillboards.Clear();
            bg3dMirrors.Clear();
            foreach (var node in bg3dObject.GetComponentsInChildren<Transform>(true))
            {
                node.gameObject.layer = CharacterLayer;
                int hash = FNVHash.Generate(node.name);
                if (!bg3dChildren.ContainsKey(hash)) bg3dChildren.Add(hash, node);
            }
            bg3dBillboards.AddRange(bg3dObject.GetComponentsInChildren<CutInBillboardData>(true));
            if (!bg3dRenderCallback)
            {
                RenderPipelineManager.beginCameraRendering += OnBg3DCameraRendering;
                bg3dRenderCallback = true;
            }
            bg3dMirrors.AddRange(bg3dObject.GetComponentsInChildren<MirrorReflection>(true));
            var copies = new Dictionary<Material, Material>();
            foreach (var renderer in bg3dObject.GetComponentsInChildren<Renderer>(true))
            {
                var slots = renderer.sharedMaterials;
                for (int index = 0; index < slots.Length; index++)
                {
                    var original = slots[index];
                    if (!original) continue;
                    if (!copies.TryGetValue(original, out var material))
                    {
                        material = new Material(original);
                        copies.Add(original, material);
                        bg3dDefaultColors.Add(material, original.HasProperty("_MulColor0") ? original.GetColor("_MulColor0") : Color.white);
                    }
                    slots[index] = material;
                }
                renderer.sharedMaterials = slots;
            }
            foreach (var mirror in bg3dMirrors)
            {
                mirror.Initialize(Camera, -1, false);
                mirror.AddCullingMask(1 << CharacterLayer);
                mirror.SetActive(true);
            }
            var attachedMaterials = new HashSet<Material>(bg3dObject.GetComponentsInChildren<Renderer>(true)
                .SelectMany(renderer => renderer.sharedMaterials).Where(material => material));
            foreach (var material in bg3dDefaultColors.Keys.Where(material => !attachedMaterials.Contains(material)).ToArray())
            {
                bg3dDefaultColors.Remove(material);
                UnityEngine.Object.Destroy(material);
            }
            foreach (var material in attachedMaterials)
                if (!bg3dDefaultColors.ContainsKey(material))
                    bg3dDefaultColors.Add(material, material.HasProperty("_MulColor0") ? material.GetColor("_MulColor0") : Color.white);
        }

        private void ApplyBg3DTransform(StoryTimelineBg3DClipData key, StoryTimelineBg3DClipData next, float weight, bool localPosition)
        {
            var transform = bg3dObject.transform;
            Vector3 position = Vector3.Lerp(key.BgPosition, next.BgPosition, weight);
            Vector3 rotation = Vector3.Lerp(key.BgRotation, next.BgRotation, weight);
            Vector3 scale = Vector3.Lerp(key.BgScale, next.BgScale, weight);
            if (localPosition) transform.localPosition = position;
            else transform.position = position;
            transform.rotation = Quaternion.Euler(rotation);
            transform.localScale = scale;
        }

        private void ApplyBg3DChildren(StoryTimelineBg3DClipData key, StoryTimelineBg3DClipData next, float weight)
        {
            foreach (var child in key.ChildTransformValueList ?? Enumerable.Empty<StoryTimelineBg3DClipData.ChildTransformValueBg3dClip>())
            {
                if (child == null || !bg3dChildren.TryGetValue(child.KeyNameHash, out var target))
                    continue;
                var other = next.ChildTransformValueList?.FirstOrDefault(value => value != null &&
                    value.KeyNameHash == child.KeyNameHash) ?? child;
                target.localPosition = Vector3.Lerp(child.ChildPositionOffset, other.ChildPositionOffset, weight);
                target.rotation = Quaternion.Euler(Vector3.Lerp(child.ChildRotationOffset, other.ChildRotationOffset, weight));
                target.localScale = Vector3.Lerp(child.ChildScaleOffset, other.ChildScaleOffset, weight);
            }
        }

        private void ApplyBg3DFill(StoryTimelineBg3DClipData key, StoryTimelineBg3DClipData next, float weight)
        {
            Color fill = next.IsApplyFillColor ? Color.Lerp(key.FillColor, next.FillColor, weight) : key.FillColor;
            foreach (var pair in bg3dDefaultColors)
            {
                if (!pair.Key) continue;
                if (pair.Key.HasProperty("_MulColor0")) pair.Key.SetColor("_MulColor0", key.IsApplyFillColor ? fill : pair.Value);
            }
        }

        private void ApplyBg3DMaterialTime(float frame)
        {
            foreach (var material in bg3dDefaultColors.Keys)
            {
                if (material && material.HasProperty("_AppTime")) material.SetFloat("_AppTime", frame / 30f);
            }
        }

        private void ChangeBg3DEnvironment(string path)
        {
            var next = LoadEnvironment(path);
            if (!next) return;
            if (string.IsNullOrEmpty(bg3dEnvironmentPath)) environmentBeforeBg3d = environment;
            bg3dEnvironmentPath = path;
            environment = next;
            ApplyAdditiveBackground(next, null);
            ApplyEnvironmentPostEffects();
            LightingRevision++;
            ApplyEnvironmentDirection();
            foreach (var actor in actors) ApplyLighting(actor, null);
        }

        private void OnBg3DCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera == Camera || camera == FadeCamera) UpdateBg3DBillboards(camera);
        }

        private void UpdateBg3DBillboards(Camera camera)
        {
            Vector3 cameraPosition = camera.transform.position;
            foreach (var billboard in bg3dBillboards)
            {
                if (!billboard) continue;
                Vector3 direction = cameraPosition - billboard.transform.position;
                if (billboard.IsInverse) direction = -direction;
                if (direction.sqrMagnitude < .000001f) continue;
                if (billboard.RotationType == 0)
                {
                    direction.y = 0f;
                    if (direction.sqrMagnitude < .000001f) continue;
                    billboard.transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
                }
                else if (billboard.RotationType == 2)
                    billboard.transform.LookAt(cameraPosition);
                else
                    billboard.transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
            }
        }

        private void ReleaseBg3DObject()
        {
            if (bg3dObject)
            {
                bg3dObject.SetActive(false);
                UnityEngine.Object.Destroy(bg3dObject);
            }
            bg3dObject = null;
            bg3dPath = null;
            bg3dKey = null;
            bg3dChildren.Clear();
            foreach (var material in bg3dDefaultColors.Keys) UnityEngine.Object.Destroy(material);
            bg3dDefaultColors.Clear();
            bg3dBillboards.Clear();
            bg3dMirrors.Clear();
            if (bg3dRenderCallback)
            {
                RenderPipelineManager.beginCameraRendering -= OnBg3DCameraRendering;
                bg3dRenderCallback = false;
            }
        }

        private void DestroyBg3D()
        {
            ReleaseBg3DObject();
            // The same environment can have a different 2D clip override, or no previous overlay.
            if (string.IsNullOrEmpty(bg3dEnvironmentPath)) return;
            ApplyAdditiveBackground(environmentBeforeBg3d, background);
            if (environment != environmentBeforeBg3d)
            {
                environment = environmentBeforeBg3d;
                ApplyEnvironmentPostEffects();
                LightingRevision++;
                ApplyEnvironmentDirection();
                foreach (var actor in actors) ApplyLighting(actor, null);
            }
            environmentBeforeBg3d = null;
            bg3dEnvironmentPath = null;
        }

        private void DisposeBg3D()
        {
            ReleaseBg3DObject();
            if (bg3dIndependentParent) UnityEngine.Object.Destroy(bg3dIndependentParent.gameObject);
            bg3dIndependentParent = null;
        }
    }
}
