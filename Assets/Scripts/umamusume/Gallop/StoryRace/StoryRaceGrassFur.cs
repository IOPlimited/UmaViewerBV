using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Key = Gallop.StoryRaceTypes.CourseGrassParam;
using Object = UnityEngine.Object;

namespace Gallop
{
    internal sealed class StoryRaceGrassFur : IDisposable
    {
        private readonly StoryRaceTrack<Key> track;
        internal StoryRaceCourseShadow Shadows { get; set; }
        private readonly List<MeshRenderer> addedRenderers = new();
        private readonly int layers, addedLayers;
        private readonly float step, addedStep;
        private readonly List<(GameObject node, Mesh mesh, Material material)> grounds = new();

        internal StoryRaceGrassFur(EpisodeCourseEventTable table)
        {
            track = new StoryRaceTrack<Key>(table.GrassParamArray, key => key._startDistance);
            var settings = table.runtimeSetting;
            // CourseBg.SetupGrassParamFromStoryRace permits separate geometry for added ground.
            layers = settings?.IsOverrideFurCreateSettings == true ? settings.FurShellAmountMax : 50;
            step = settings?.IsOverrideFurCreateSettings == true ? settings.FurShellStep : .001f;
            addedLayers = settings?.IsOverrideAddedFurCreateSettings == true ? settings.AddedFurShellAmountMax : layers;
            addedStep = settings?.IsOverrideAddedFurCreateSettings == true ? settings.AddedFurShellStep : step;
        }

        // The course instance already carries weather texture overrides from BindCourseTextures.
        internal void BindCourse(GameObject course)
        {
            foreach (var filter in course.GetComponentsInChildren<MeshFilter>())
            {
                filter.gameObject.SetActive(false);
                Bind(filter, null, layers, step);
            }
        }

        internal void Attach(GameObject source, Transform parent)
        {
            // 020202132 also references a particle-only effect as GrassFurPrefab.
            foreach (var filter in source.GetComponentsInChildren<MeshFilter>())
                Bind(filter, parent, addedLayers, addedStep);
        }

        private void Bind(MeshFilter filter, Transform parent, int count, float spacing)
        {
            if (!filter.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.sharedMaterial ||
                !filter.sharedMesh || !filter.sharedMesh.isReadable || count <= 0) return;
            var shader = ShaderManager.GetShader(ShaderManager.ShaderKinds.BgLightmapColorFogFur);
            if (!shader || !shader.isSupported) return;
            var mesh = Shells(filter.sharedMesh, count, spacing);
            var material = new Material(renderer.sharedMaterial) { shader = shader, renderQueue = 2451 };
            var instance = parent ? Object.Instantiate(filter, parent, true) : filter;
            instance.sharedMesh = mesh;
            var target = instance.GetComponent<MeshRenderer>();
            target.sharedMaterial = material;
            target.receiveShadows = true;
            grounds.Add((instance.gameObject, mesh, material));
            if (parent) addedRenderers.Add(target);
            Shadows?.AddGrass(material);
        }

        private static Mesh Shells(Mesh source, int count, float spacing)
        {
            var points = source.vertices;
            var normals = source.normals;
            if (normals.Length == 0)
            {
                var copy = Object.Instantiate(source);
                copy.RecalculateNormals();
                normals = copy.normals;
                Object.Destroy(copy);
            }
            var indices = source.triangles;
            var vertices = new Vector3[points.Length * count];
            var uv3 = new Vector2[vertices.Length];
            var triangles = new int[indices.Length * count];
            for (int shell = 0; shell < count; ++shell)
            {
                int offset = shell * points.Length;
                float distance = (shell + 1) * spacing;
                float fraction = (float)shell / count;
                for (int i = 0; i < points.Length; ++i)
                {
                    vertices[offset + i] = points[i] + normals[i] * distance;
                    uv3[offset + i].x = fraction;
                }
                for (int i = 0; i < indices.Length; ++i)
                    triangles[shell * indices.Length + i] = offset + indices[i];
            }

            T[] Repeat<T>(T[] values)
            {
                var result = new T[values.Length * count];
                for (int i = 0; i < count; ++i) values.CopyTo(result, i * values.Length);
                return result;
            }

            return new Mesh
            {
                name = source.name + " (StoryRace grass)",
                indexFormat = vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                vertices = vertices, triangles = triangles, uv = Repeat(source.uv), uv2 = Repeat(source.uv2),
                uv3 = uv3, normals = Repeat(normals), colors = Repeat(source.colors)
            };
        }

        internal void Sample(float frame, bool? landscape = null)
        {
            if (grounds.Count == 0) return;
            // Course and prefab grass share the same grass control sequence.
            frame = Mathf.Floor(frame);
            int index = track.LastIndex(frame);
            var key = track.At(index);
            bool active = key?.UseGrassFur == true && key.GrassControlParam != null;
            foreach (var (node, _, _) in grounds)
                if (node.activeSelf != active) node.SetActive(active);
            if (!active) return;

            var next = track.At(index + 1);
            float t = next == null ? 0f : StoryRaceInterpolation.Evaluate(frame, key._startDistance,
                next._startDistance, next.InterpolationType, next.InterpolationCurve);
            var a = key.GrassControlParam;
            var b = next?.GrassControlParam ?? a;
            bool wide = landscape ?? Screen.width >= Screen.height;
            foreach (var (_, _, mat) in grounds)
            {
                mat.SetTexture("_NoiseTex", a.NoiseTex as Texture);
                mat.SetVector("_NoiseTex_ST", Vector2.Lerp(a.NoiseTexSize, b.NoiseTexSize, t));
                mat.SetInt("_ShellAmountMax", layers);
                mat.SetInt("_ShellAmount", a.ShellAmount + (int)((b.ShellAmount - a.ShellAmount) * t));
                mat.SetFloat("_ShellStep", step);
                mat.SetFloat("_ShellStepScale", Mathf.Lerp(a.ShellStepScale, b.ShellStepScale, t));
                mat.SetFloat("_AlphaCutout", Mathf.Lerp(a.AlphaCutout, b.AlphaCutout, t));
                mat.SetFloat("_Occlusion", Mathf.Lerp(a.Occlusion, b.Occlusion, t));
                mat.SetVector("_BaseMove", Vector4.Lerp(a.BaseMove, b.BaseMove, t));
                mat.SetVector("_WindFreq", Vector4.Lerp(a.WindFreq, b.WindFreq, t));
                mat.SetVector("_WindMove", Vector4.Lerp(a.WindMove, b.WindMove, t));
                mat.SetColor("_Brightness", Color.Lerp(a.Brightness, b.Brightness, t));
                mat.SetFloat("_GrassFadeBeginDist", wide
                    ? Mathf.Lerp(a.GrassFadeBeginDistLandscape, b.GrassFadeBeginDistLandscape, t)
                    : Mathf.Lerp(a.GrassFadeBeginDistPortrait, b.GrassFadeBeginDistPortrait, t));
                mat.SetFloat("_GrassFadeEndDist", wide
                    ? Mathf.Lerp(a.GrassFadeEndDistLandscape, b.GrassFadeEndDistLandscape, t)
                    : Mathf.Lerp(a.GrassFadeEndDistPortrait, b.GrassFadeEndDistPortrait, t));
                mat.SetFloat("_GrassFadeOffsetPower", wide
                    ? Mathf.Lerp(a.GrassFadeOffsetPowerLandscape, b.GrassFadeOffsetPowerLandscape, t)
                    : Mathf.Lerp(a.GrassFadeOffsetPowerPortrait, b.GrassFadeOffsetPowerPortrait, t));
            }
        }

        internal void SetTime(float seconds, MaterialPropertyBlock block)
        {
            // CourseBaseObject.Update writes the private fur materials, including
            // the extra shells registered by TryAddGrassFurGround.
            foreach (var (_, _, material) in grounds) material.SetFloat("_AppTime", seconds);
            foreach (var renderer in addedRenderers)
            {
                // SequencePrefab also sets _AppTime on every child renderer.
                // Preserve its other overrides while restoring the course clock.
                renderer.GetPropertyBlock(block);
                block.SetFloat("_AppTime", seconds);
                renderer.SetPropertyBlock(block);
            }
        }

        public void Dispose()
        {
            foreach (var (node, mesh, material) in grounds)
            {
                if (node) node.SetActive(false);
                Object.Destroy(mesh);
                Object.Destroy(material);
            }
            addedRenderers.Clear();
            grounds.Clear();
        }
    }
}
