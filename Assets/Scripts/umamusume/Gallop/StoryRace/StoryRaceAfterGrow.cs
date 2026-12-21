using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Kind = Gallop.ShaderManager.ShaderKinds;
using Key = Gallop.StoryRaceTypes.CourseCharacterAfterGrowParam;

namespace Gallop
{
    // RaceEpisodeCameraEvent.UpdateCharacterAfterGrowTrack. Snapshots are authored
    // local TRS in hierarchy order, independent of the current animator pose.
    internal sealed class StoryRaceAfterGrow : IDisposable
    {
        private readonly StoryRaceTrack<Key> track;
        private readonly Transform source;
        private readonly Renderer[] renderers;
        private readonly Image[] pool;
        private int index = -1;
        private float lastFrame = -1f;

        internal StoryRaceAfterGrow(Transform source, Renderer[] renderers, Key[] keys, int capacity)
        {
            this.source = source;
            this.renderers = renderers;
            track = new StoryRaceTrack<Key>(keys, k => k._startDistance);
            pool = new Image[capacity];
        }

        internal void Sample(float frame, bool seek)
        {
            if (!seek && frame == lastFrame) return;
            int end = track.LastIndex(frame);
            if (seek || frame < lastFrame)
            {
                Stop();
                // Rebuild on the authored 30 Hz clock. At duplicate keys only
                // the final key of the tick can become Sequence.CurrentParam.
                int first = end;
                while (first >= 0 && !track.At(first).IsAllStop) --first;
                for (int i = first + 1; i <= end; ++i)
                {
                    var key = track.At(i);
                    if (i < end && track.At(i + 1)._startDistance == key._startDistance) continue;
                    float before = Mathf.Max(0, key._startDistance - 1f);
                    UpdateImages(before);
                    Trigger(key, before);
                }
            }
            else if (end >= 0 && end != index)
            {
                // UpdateCharacterAfterGrowTrack advances *all* live images,
                // including the one just spawned, by currentFrame - prevFrame.
                Trigger(track.At(end), Mathf.Max(0, lastFrame));
            }
            index = end;
            lastFrame = frame;
            UpdateImages(frame);
        }

        private void Trigger(Key key, float before)
        {
            if (key.IsAllStop) { Stop(); return; }
            if (key.FadeFrame <= 0 || key.SnapData?.PostureArray is not { Length: > 0 }) return;
            // AppearFromSnapshot uses the first free image, or slot zero if full.
            int slot = Array.FindIndex(pool, image => image == null || !image.Active);
            if (slot < 0) slot = 0;
            var image = pool[slot] ??= new Image(source, renderers, key.SnapData.PostureArray.Length);
            image.Appear(key, before);
        }

        private void Stop()
        {
            foreach (var image in pool) image?.Hide();
        }

        private void UpdateImages(float frame)
        {
            bool active = false;
            foreach (var image in pool)
            {
                if (image == null || !image.Active) continue;
                image.Update(frame);
                active |= image.Active;
            }
            if (!active) return;
            Array.Sort(pool, (a, b) => (a?.Rate ?? 0f).CompareTo(b?.Rate ?? 0f));
            for (int i = 0; i < pool.Length; ++i)
                if (pool[i] != null && pool[i].Active) pool[i].Apply(2400 - 5 * i);
        }

        public void Dispose()
        {
            foreach (var image in pool) image?.Dispose();
        }

        private sealed class Image : IDisposable
        {
            private readonly List<Transform> bones = new();
            private readonly List<(Renderer source, Renderer copy, Material[] materials)> meshes = new();
            private readonly GameObject root;
            private Key key;
            private float origin;
            internal float Rate { get; private set; }
            internal bool Active => key != null;

            internal Image(Transform source, Renderer[] renderers, int poseCount)
            {
                // The viewer keeps the old prefab roots, driven-key locators,
                // collision helpers and spawned effects alongside the merged rig.
                // They were not present when the race snapshot was recorded.
                bool merged = source.TryGetComponent<UmaContainerCharacter>(out var model) && model.Position;
                var nodes = new Dictionary<Transform, Transform>();
                Transform CopyNode(Transform original, Transform parent)
                {
                    var node = new GameObject(original.name) { layer = original.gameObject.layer };
                    if (original == source) node.SetActive(false);
                    node.transform.SetParent(parent, false);
                    node.transform.SetLocalPositionAndRotation(original.localPosition, original.localRotation);
                    node.transform.localScale = original.localScale;
                    nodes.Add(original, node.transform);
                    bones.Add(node.transform);
                    var tail = merged && original.name == "Hip" ? original.Find("Tail_Ctrl") : null;
                    if (tail) CopyNode(tail, node.transform);
                    foreach (Transform child in original)
                    {
                        if (merged && (child == tail || child.name.StartsWith("Col_", StringComparison.Ordinal) ||
                            child.name.StartsWith("pfb_", StringComparison.Ordinal))) continue;
                        if (merged && original == source && child != model.Position && child.name != "Eyes" &&
                            !child.TryGetComponent<Renderer>(out _)) continue;
                        CopyNode(child, node.transform);
                    }
                    return node.transform;
                }

                root = CopyNode(source, source.parent).gameObject;
                root.name += " AfterGrow";
                // Older asymmetric face rigs only serialized the left Mouth_sub
                // helper. Keep the right helper in the skin, outside the pose list.
                if (merged && bones.Count == poseCount + 1)
                    bones.RemoveAll(b => b.name == "Mouth_sub_01_R");
                foreach (var src in renderers)
                {
                    if (!nodes.TryGetValue(src.transform, out var target)) continue;
                    var node = target.gameObject;
                    Renderer copy;
                    if (src is SkinnedMeshRenderer skin)
                    {
                        var dst = node.AddComponent<SkinnedMeshRenderer>();
                        dst.sharedMesh = skin.sharedMesh;
                        dst.bones = Array.ConvertAll(skin.bones, b => b && nodes.TryGetValue(b, out var bone) ? bone : null);
                        if (skin.rootBone && nodes.TryGetValue(skin.rootBone, out var skeleton)) dst.rootBone = skeleton;
                        dst.localBounds = skin.localBounds;
                        dst.updateWhenOffscreen = true;
                        copy = dst;
                    }
                    else if (src is MeshRenderer && src.TryGetComponent<MeshFilter>(out var filter))
                    {
                        node.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                        copy = node.AddComponent<MeshRenderer>();
                    }
                    else continue;
                    copy.shadowCastingMode = ShadowCastingMode.Off;
                    meshes.Add((src, copy, new Material[src.sharedMaterials.Length]));
                }
            }

            internal void Appear(Key value, float before)
            {
                var poses = value.SnapData.PostureArray;
                if (poses.Length > bones.Count)
                {
                    Hide();
                    Debug.LogWarning($"AfterGrow snapshot has {poses.Length} transforms for {bones.Count} nodes.");
                    return;
                }
                for (int i = 0; i < poses.Length; ++i)
                {
                    bones[i].SetLocalPositionAndRotation(poses[i].Position, poses[i].Rotation);
                    bones[i].localScale = poses[i].Scale;
                }
                foreach (var (src, dst, materials) in meshes)
                {
                    dst.enabled = src.enabled && src.gameObject.activeSelf;
                    if (!dst.enabled) continue;
                    var originals = src.sharedMaterials;
                    for (int i = 0; i < materials.Length; ++i)
                    {
                        var original = i < originals.Length ? originals[i] : null;
                        if (!original)
                        {
                            if (materials[i]) Object.Destroy(materials[i]);
                            materials[i] = null;
                            continue;
                        }
                        var m = materials[i] ??= new Material(FadeShader(original.shader));
                        m.CopyPropertiesFromMaterial(original);
                        m.SetFloat("_StencilComp", (int)CompareFunction.NotEqual);
                        m.SetFloat("_StencilOp", (int)StencilOp.Keep);
                        m.SetFloat("_ZWrite", 0f);
                        m.SetFloat("_ZTest", (int)CompareFunction.Equal);
                        m.SetColor("_FadeColor", value.FadeColor);
                    }
                    dst.sharedMaterials = materials;
                }
                origin = before;
                key = value;
                root.SetActive(true);
            }

            internal void Update(float frame)
            {
                Rate = Mathf.Clamp01(1f - (frame - origin) / key.FadeFrame);
                if (Rate <= 0f) Hide();
            }

            internal void Apply(int queue)
            {
                foreach (var (_, dst, materials) in meshes)
                {
                    if (!dst.enabled) continue;
                    foreach (var m in materials)
                    {
                        if (!m) continue;
                        m.SetFloat("_FadeRate", Rate);
                        m.renderQueue = queue;
                    }
                }
            }

            internal void Hide()
            {
                key = null;
                Rate = 0f;
                root.SetActive(false);
            }

            public void Dispose()
            {
                foreach (var mesh in meshes)
                    foreach (var material in mesh.materials)
                        if (material) Object.Destroy(material);
                Object.Destroy(root);
            }
        }

        // JP 2.33 GetColorFadeShader (0x5854350). Use names because the viewer
        // and the game's shader enums do not have identical numeric layouts.
        private static Shader FadeShader(Shader shader)
        {
            if (shader == ShaderManager.GetShader(Kind.CharacterToonTSER) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonTSER) ||
                shader == ShaderManager.GetShader(Kind.CharacterDitherToonTSER) ||
                shader == ShaderManager.GetShader(Kind.CharacterDitherNolineToonTSER))
                return ShaderManager.GetShader(Kind.CharacterNolineToonTSERCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonTSERA) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonTSERA))
                return ShaderManager.GetShader(Kind.CharacterNolineToonTSERACf);
            if (shader == ShaderManager.GetShader(Kind.CharacterAlphaNolineToonTSER) ||
                shader == ShaderManager.GetShader(Kind.CharacterAlphaDitherNolineToonTSER))
                return ShaderManager.GetShader(Kind.CharacterAlphaNolineToonTSERCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterAlphaNolineToonTSERA))
                return ShaderManager.GetShader(Kind.CharacterAlphaNolineToonTSERACf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonTSEREm) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonTSEREm) ||
                shader == ShaderManager.GetShader(Kind.CharacterDitherToonTSEREm) ||
                shader == ShaderManager.GetShader(Kind.CharacterDitherNolineToonTSEREm))
                return ShaderManager.GetShader(Kind.CharacterNolineToonTSEREmCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonTSERAEm) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonTSERAEm))
                return ShaderManager.GetShader(Kind.CharacterNolineToonTSERAEmCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonMayu) ||
                shader == ShaderManager.GetShader(Kind.CharacterDitherToonMayu))
                return ShaderManager.GetShader(Kind.CharacterToonMayuCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonMayuA))
                return ShaderManager.GetShader(Kind.CharacterToonMayuACf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonEyeT) ||
                shader == ShaderManager.GetShader(Kind.CharacterToonEyeTRef) ||
                shader == ShaderManager.GetShader(Kind.CharacterDitherToonEyeT))
                return ShaderManager.GetShader(Kind.CharacterToonEyeTRefCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonEyeTA))
                return ShaderManager.GetShader(Kind.CharacterToonEyeTACf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonFaceTSER) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonFaceTSER) ||
                shader == ShaderManager.GetShader(Kind.CharacterDitherToonFaceTSER))
                return ShaderManager.GetShader(Kind.CharacterNolineToonFaceTSERCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonFaceTSEREm) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonFaceTSEREm))
                return ShaderManager.GetShader(Kind.CharacterNolineToonFaceTSEREmCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonFaceTSERA) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonFaceTSERA))
                return ShaderManager.GetShader(Kind.CharacterNolineToonFaceTSERACf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonFaceTSERAEm) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonFaceTSERAEm) ||
                shader == ShaderManager.GetShader(Kind.CharacterDitherToonFaceTSEREm))
                return ShaderManager.GetShader(Kind.CharacterNolineToonFaceTSERAEmCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonHairTSER) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonHairTSER) ||
                shader == ShaderManager.GetShader(Kind.CharacterDitherToonHairTSER))
                return ShaderManager.GetShader(Kind.CharacterNolineToonHairTSERCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonHairTSEREm) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonHairTSEREm) ||
                shader == ShaderManager.GetShader(Kind.CharacterDitherToonHairTSEREm))
                return ShaderManager.GetShader(Kind.CharacterNolineToonHairTSEREmCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonHairTSERA) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonHairTSERA))
                return ShaderManager.GetShader(Kind.CharacterNolineToonHairTSERACf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonHairTSERAEm) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonHairTSERAEm))
                return ShaderManager.GetShader(Kind.CharacterNolineToonHairTSERAEmCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterAlphaNolineToonHairTSER) ||
                shader == ShaderManager.GetShader(Kind.CharacterAlphaDitherNolineToonHairTSER))
                return ShaderManager.GetShader(Kind.CharacterAlphaNolineToonHairTSERCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterAlphaNolineToonHairTSERA))
                return ShaderManager.GetShader(Kind.CharacterAlphaNolineToonHairTSERACf);
            if (shader == ShaderManager.GetShader(Kind.CharacterToonColorTSER) ||
                shader == ShaderManager.GetShader(Kind.CharacterNolineToonColorTSER) ||
                shader == ShaderManager.GetShader(Kind.CharacterDitherToonColorTSER))
                return ShaderManager.GetShader(Kind.CharacterNolineToonColorTSERCf);
            if (shader == ShaderManager.GetShader(Kind.CharacterMultiplyCheek) ||
                shader == ShaderManager.GetShader(Kind.CharacterDitherMultiplyCheek))
                return ShaderManager.GetShader(Kind.CharacterMultiplyCheekCf);
            return shader;
        }
    }
}
