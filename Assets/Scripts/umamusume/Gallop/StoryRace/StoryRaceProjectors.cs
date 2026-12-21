using System;
using System.Collections.Generic;
using Gallop.RenderPipeline;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Key = Gallop.StoryRaceTypes.CoursePrefabParam;
using Owner = Gallop.RenderPipeline.CameraData;
using Kind = Gallop.ShaderManager.ShaderKinds;

namespace Gallop
{
    internal sealed class StoryRaceProjectors : IDisposable
    {
        private readonly ProjectorRenderPass normal = new();
        private readonly List<CustomProjector> active = new();
        private readonly List<(Owner owner, int id)> cameras = new();
        private readonly Dictionary<CustomProjector, Projection> instances = new();
        private readonly List<Receiver> horses = new(), trees = new();
        private readonly Plane[] planes = new Plane[6];

        private sealed class Projection
        {
            internal Material Original;
            internal Key Key;
            internal readonly Dictionary<Material, Material> Cutoff = new();
        }

        private sealed class Receiver
        {
            internal Renderer Renderer;
            internal Material[] Sources;
        }

        internal void Add(Camera camera)
        {
            var owner = camera.GetCameraData();
            ref var pass = ref owner.GetCustomRenderParameter(out int id);
            if (id < 0) throw new InvalidOperationException("No free StoryRace projector render pass.");
            cameras.Add((owner, id));
            pass.RenderPassEvent = normal.renderPassEvent;
            pass.OnExecute = Execute;
            pass.IsEnable = true;
        }

        internal void AddReceivers(Renderer[] renderers, bool character)
        {
            foreach (var renderer in renderers)
            {
                if (!renderer) continue;
                var materials = renderer.sharedMaterials;
                if (materials.Length == 0 || !Array.TrueForAll(materials, SupportsCutoff)) continue;
                (character ? horses : trees).Add(new Receiver { Renderer = renderer, Sources = materials });
            }
        }

        private static bool SupportsCutoff(Material material)
        {
            if (!material || !material.HasProperty("_CutoffType")) return false;
            int type = material.GetInt("_CutoffType");
            return type >= -1 && type <= 5;
        }

        internal void BeginSample() => active.Clear();

        internal void Sample(CustomProjector source, Key key, Key next, float t, Color color)
        {
            if (!instances.TryGetValue(source, out var projection))
            {
                projection = new Projection { Original = source.Material };
                instances.Add(source, projection);
                source.Material = new Material(source.Material) { hideFlags = HideFlags.DontSave };
            }
            source.NearClipPlane = Mathf.Lerp(key.NearClipPlane, next.NearClipPlane, t);
            source.FarClipPlane = Mathf.Lerp(key.FarClipPlane, next.FarClipPlane, t);
            source.FieldOfView = Mathf.Lerp(key.FieldOfView, next.FieldOfView, t);
            source.AspectRatio = Mathf.Lerp(key.AspectRatio, next.AspectRatio, t);
            source.OrthoGraphic = key.Orthographic;
            source.OrthoGraphicSize = Mathf.Lerp(key.OrthographicSize, next.OrthographicSize, t);
            source.IgnoreLayer = key.IgnoreLayers;

            var material = source.Material;
            if (projection.Key != key)
            {
                var kind = key.BlendType == 2 ? Kind.MulProjector :
                    key.BlendType == 1 ? Kind.AddProjector : Kind.BlendProjector;
                var shader = ShaderManager.GetShader(kind);
                if (shader && material.shader != shader) material.shader = shader;
                material.SetInt("_OutlineLightModeTag", key.BlendType + 1);
                material.SetTexture("_MainTex", key.MaskTexture);
                material.SetInt("_StencilMask", key.IsPixelOnce ? key.StencilRefId : 0);
                material.SetInt("_StencilComp", (int)(key.IsPixelOnce ? CompareFunction.NotEqual : CompareFunction.Always));
                material.SetInt("_StencilOp", (int)(key.IsPixelOnce ? StencilOp.Replace : StencilOp.Keep));
                if (material.HasProperty("_SecondColor")) material.SetColor("_SecondColor", key.ProjectorSecondColor);
                projection.Key = key;
            }
            material.SetColor("_Color", color);
            active.Add(source);
        }

        private void Execute(CustomRenderPass pass, ScriptableRenderContext context, ref RenderingData data)
            => DrawLayers(context, ref data, pass.CameraData.RenderingLayerMask);

        internal void DrawLayers(ScriptableRenderContext context, ref RenderingData data, uint renderingLayers)
        {
            if (!normal.Setup(active)) return;
            normal.Draw(context, ref data, renderingLayers);
            var mask = data.cameraData.camera.cullingMask;
            foreach (var source in active)
            {
                var projection = instances[source];
                var key = projection.Key;
                if (!key.IsCutoffProjector || !source.isActiveAndEnabled || (mask & (1 << source.gameObject.layer)) == 0)
                    continue;

                // JP copies the frustum but clears IgnoreLayer for the category draw.
                source.CalculateMatrices(out var culling, out var matrix, out var clip);
                GeometryUtility.CalculateFrustumPlanes(culling, planes);
                var cmd = CommandBufferPool.Get("Story race cutoff projector");
                try
                {
                    cmd.SetGlobalMatrix(ShaderManager.GetPropertyId(ShaderManager.PropertyId.unity_Projector), matrix);
                    cmd.SetGlobalMatrix(ShaderManager.GetPropertyId(ShaderManager.PropertyId.unity_ProjectorClip), clip);
                    if (key.IsCutoffTargetHorse) Draw(cmd, mask, renderingLayers, horses, projection, source.Material);
                    if (key.IsCutoffTargetTree) Draw(cmd, mask, renderingLayers, trees, projection, source.Material);
                    context.ExecuteCommandBuffer(cmd);
                }
                finally { CommandBufferPool.Release(cmd); }
            }
        }

        private void Draw(CommandBuffer cmd, int mask, uint renderingLayers, List<Receiver> targets,
            Projection projection, Material normalMaterial)
        {
            int blend = projection.Key.BlendType;
            var shader = ShaderManager.GetShader(blend == 2 ? Kind.CutoffMulProjector :
                blend == 1 ? Kind.CutoffAddProjector : Kind.CutoffBlendProjector);
            if (!shader) return;
            foreach (var target in targets)
            {
                var renderer = target.Renderer;
                if (!renderer || !renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy ||
                    (renderer.renderingLayerMask & renderingLayers) == 0 ||
                    (mask & (1 << renderer.gameObject.layer)) == 0 || !GeometryUtility.TestPlanesAABB(planes, renderer.bounds))
                    continue;
                for (int i = 0; i < target.Sources.Length; i++)
                {
                    var receiver = target.Sources[i];
                    if (!receiver) continue;
                    if (!projection.Cutoff.TryGetValue(receiver, out var material))
                    {
                        material = new Material(shader) { hideFlags = HideFlags.DontSave };
                        projection.Cutoff.Add(receiver, material);
                    }
                    if (material.shader != shader) material.shader = shader;
                    material.CopyPropertiesFromMaterial(normalMaterial);
                    int type = receiver.GetInt("_CutoffType");
                    if (type >= 2 && type <= 5)
                    {
                        string texture = type == 3 ? "_TripleMaskMap" : "_MainTex";
                        if (!receiver.HasProperty(texture) || (type <= 3 && !receiver.HasProperty("_Cutoff"))) type = -1;
                        else
                        {
                            material.SetTexture("_CutoffTex", receiver.GetTexture(texture));
                            if (type <= 3) material.SetFloat("_Cutoff", receiver.GetFloat("_Cutoff"));
                        }
                    }
                    material.SetInt("_CutoffType", type);
                    if (receiver.HasProperty("_BillboardScale") && material.HasProperty("_BillboardScale"))
                        material.SetFloat("_BillboardScale", receiver.GetFloat("_BillboardScale"));
                    cmd.DrawRenderer(renderer, material, i, 0);
                }
            }
        }

        public void Dispose()
        {
            foreach (var camera in cameras)
            {
                int id = camera.id;
                if (camera.owner) camera.owner.ReleaseCustomRenderParameter(ref id);
            }
            cameras.Clear();
            normal.Dispose();
            foreach (var pair in instances)
            {
                foreach (var material in pair.Value.Cutoff.Values) CoreUtils.Destroy(material);
                if (!pair.Key) continue;
                CoreUtils.Destroy(pair.Key.Material);
                pair.Key.Material = pair.Value.Original;
            }
            instances.Clear();
            active.Clear();
            horses.Clear();
            trees.Clear();
        }
    }
}
