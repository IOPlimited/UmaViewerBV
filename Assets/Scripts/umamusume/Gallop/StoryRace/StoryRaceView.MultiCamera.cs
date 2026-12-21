using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using MultiKey = Gallop.StoryRaceTypes.CourseCameraTypeMultiParam;

namespace Gallop
{
    public sealed partial class StoryRaceView
    {
        private sealed class MultiCameraSlot
        {
            internal int Index;
            internal Camera Camera;
            internal CameraTracks Tracks;
            internal StoryRacePostEffects Effects;
            internal Mesh Quad;
            internal Material Mask, Copy;
            internal Matrix4x4 Matrix;
            internal bool DrawBackground, Clear, LightMode;
            internal int SceneMask;
            internal Actor LightTarget;
            internal StoryRaceTypes.IndexVisiblePair[] PrefabVisibility;
        }

        private readonly List<MultiCameraSlot> multiCameras = new();
        private readonly List<Renderer> hiddenForSplit = new();
        private readonly List<(GameObject node, int layer)> splitLayers = new();
        private readonly int lightLayer = GraphicSettings.GetLayer(GraphicSettings.LayerIndex.LayerCharacter3D_0);
        private Renderer[] courseRenderers;
        private RenderTexture multiTexture;
        private CommandBuffer composite;
        private bool stencilComposition;
        private StoryRaceTypes.CourseCameraSwitchParam splitOverlayKey;
        private float mainDepth;
        private int mainMask;

        // UpdateIndex keeps the main camera alive with no scene layers for the
        // after-post stencil pass. The last split has finished using multiTexture
        // by then, so it can receive the final picture without a third full-size RT.
        private void SetStencilComposition(bool active)
        {
            if (stencilComposition == active) return;
            stencilComposition = active;
            if (active)
            {
                mainDepth = camera.depth;
                mainMask = camera.cullingMask;
            }
            camera.depth = active ? mainDepth + StoryRacePrefabDraw.SplitCameraCount + 1 : mainDepth;
            camera.cullingMask = active ? 0 : mainMask;
            camera.targetTexture = active ? multiTexture : texture;
            viewport.texture = camera.targetTexture;
            prefabDraw.SetStencilSource(active ? camera : null, active ? texture : null, mainMask);
        }

        private void BuildMultiCameras(EpisodeCourseEventTable table)
        {
            var types = table.MultiCameraTypeParamArray;
            for (int i = 0; i < (types?.Length ?? 0); ++i)
            {
                var keys = types[i]?.MultiCameraParamArray;
                if (keys == null || keys.Length == 0 || table.cameraSwitchParam?.Any(k =>
                    i < (k.enableMultiCamera?.Length ?? 0) && k.enableMultiCamera[i]) != true) continue;

                var prefab = resources.MultiCameraPrefab;
                var maskRenderer = prefab ? prefab.GetComponentInChildren<MeshRenderer>(true) : null;
                var original = maskRenderer ? maskRenderer.sharedMaterial : null;
                var shader = original ? original.shader : ShaderManager.GetShader(ShaderManager.ShaderKinds.RaceMultiCameraMask);
                if (!shader) continue;
                var slot = new MultiCameraSlot { Index = i };
                multiCameras.Add(slot);
                // RaceEpisodeCameraEvent.MultiCamera.Initialize. Reuse the indexed
                // camera/quad when cached. The stock quad has the same unit bounds.
                var node = prefab ? Object.Instantiate(prefab, root.transform, false) :
                    new GameObject("Story race multi camera", typeof(Camera));
                node.transform.SetParent(root.transform, false);
                node.name = "Story race multi camera " + i;
                var renderer = node.GetComponentInChildren<MeshRenderer>(true);
                if (renderer) renderer.enabled = false;
                slot.Quad = renderer ? renderer.GetComponent<MeshFilter>().sharedMesh : Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                slot.Mask = original ? new Material(original) : new Material(shader);
                slot.Mask.SetInt("_StencilComp", (int)CompareFunction.Always);
                slot.Mask.SetInt("_StencilOp", (int)StencilOp.Replace);
                slot.Mask.SetInt("_ZWrite", 0);
                slot.Mask.SetInt("_ColorMask", 0);
                // Cameras render consecutively. Each copy finishes before the next
                // slot starts, so they can reuse one color/depth target.
                if (!multiTexture)
                {
                    multiTexture = new RenderTexture(texture.descriptor) { name = "Story race split camera" };
                    multiTexture.Create();
                    composite = new CommandBuffer { name = "Story race split composition" };
                    RenderPipelineManager.beginCameraRendering += BeginMultiCamera;
                    RenderPipelineManager.endCameraRendering += EndMultiCamera;
                }
                // JP selects the resolved camera by stencil. Its alpha can contain
                // depth of field data and must not blend the previous view back in.
                slot.Copy = new Material(Resources.Load<Shader>("Story/StoryRacePresentation")) { mainTexture = multiTexture };
                var cam = slot.Camera = node.GetComponent<Camera>();
                var initialClip = (cam.nearClipPlane, cam.farClipPlane);
                cam.CopyFrom(camera);
                slot.SceneMask = cam.cullingMask;
                cam.enabled = false;
                cam.targetTexture = multiTexture;
                cam.depth = camera.depth + i + 1;
                T Group<T>(T[] groups) where T : class => i < (groups?.Length ?? 0) ? groups[i] : null;
                slot.Tracks = new CameraTracks(table, keys,
                    Group(table.MultiCameraFovParamArray)?.CameraFovParamArray,
                    Group(table.MultiCameraRollParamArray)?.CameraRollParamArray,
                    Group(table.MultiCameraTargetInfoParamArray)?.CameraTargetInfoParamArray,
                    Group(table.MultiCameraTargetOffsetParamArray)?.CameraTargetOffsetParamArray,
                    Group(table.MultiCameraShakeParamArray)?.CameraShakeParamArray);
                slot.Tracks.InitialClip = initialClip;
                slot.Tracks.BindMotion(root.transform, Group(table.MultiCameraMotionGroupArray)?.CameraMotionParamArray);
                slot.Effects = new StoryRacePostEffects(cam, resources, ResolveFocalTarget, multi: i);
            }
        }

        private bool UpdateMultiCameras(StoryRaceTypes.CourseCameraSwitchParam key, float previous, float frame, float tick)
        {
            bool active = false;
            foreach (var slot in multiCameras)
            {
                var flags = key?.enableMultiCamera;
                slot.Camera.enabled = slot.Index < (flags?.Length ?? 0) && flags[slot.Index] &&
                    UpdateCamera(slot.Camera, slot.Tracks, previous, frame);
                bool light = slot.Camera.enabled && key.StencilLightMode && key.IsDrawMaskIn;
                if (slot.LightMode != light)
                {
                    slot.LightMode = light;
                    slot.Camera.cullingMask = light
                        ? GraphicSettings.GetCullingLayer(GraphicSettings.LayerIndex.LayerDefault) | (1 << lightLayer)
                        : slot.SceneMask;
                }
                slot.LightTarget = null;
                if (!slot.Camera.enabled) continue;
                if (light && slot.Tracks.Targets.Current(tick) is { TargetType: 9 } target)
                    actorsBySlot.TryGetValue(target.TargetIndexDirect, out slot.LightTarget);
                slot.Clear = !active && !key.enableMainCamera;
                active = true;
                var track = slot.Tracks.Types;
                int i = track.LastIndex(tick);
                var current = (MultiKey)track.At(i);
                var next = (MultiKey)track.At(i + 1) ?? current;
                float t = current == next ? 0f : Blend(tick, current._startDistance, next._startDistance,
                    next.InterpolationType, next.InterpolationCurve);
                slot.Matrix = Matrix4x4.TRS(Vector3.Lerp(current.MaskPosition, next.MaskPosition, t),
                    Quaternion.Lerp(current.MaskRotation, next.MaskRotation, t),
                    Vector3.Lerp(current.MaskScale, next.MaskScale, t));
                // JP ApplyMultiCamera 42f5302 and OnPreCull 431532b only
                // suppress the course for masks that draw inside the quad.
                slot.DrawBackground = !key.IsDrawMaskIn || current.IsBgDraw;
                slot.PrefabVisibility = key.IsDrawMaskIn ? current.IsDrawPrefabArray : null;
                if (!slot.DrawBackground)
                {
                    var color = Color.Lerp(current.MaskColor, next.MaskColor, t);
                    color.a = 1f;
                    slot.Camera.backgroundColor = color;
                }
                int stencil = key.IsDrawMaskIn ? 200 + slot.Index : 100;
                slot.Mask.SetInt("_Stencil", stencil);
                slot.Copy.SetInt("_Stencil", stencil);
                slot.Copy.SetInt("_StencilComp", (int)(key.IsDrawMaskIn ? CompareFunction.Equal : CompareFunction.NotEqual));
                slot.Tracks.Motion?.Apply(slot.Camera, frame, this);
                slot.Effects.Sample(frame);
            }
            splitOverlayKey = active ? key : null;
            return active;
        }

        private void BeginMultiCamera(ScriptableRenderContext context, Camera cam)
        {
            foreach (var slot in multiCameras)
            {
                if (slot.Camera != cam) continue;
                if (!slot.DrawBackground && courseRenderers != null) HideForSplit(courseRenderers);
                if (slot.LightMode)
                {
                    // Imported models and attached effects can also render on Default.
                    foreach (var actor in actors)
                        SetSplitActor(actor.CameraRenderers, actor == slot.LightTarget);
                }
                var flags = slot.PrefabVisibility;
                if (flags != null && prefabs != null)
                {
                    foreach (var (index, renderers) in prefabs.SplitDraw)
                    {
                        if (index >= flags.Length || flags[index]?.Visible != true) HideForSplit(renderers);
                        else if (slot.LightMode) MoveToLightLayer(renderers);
                    }
                }
                return;
            }
        }

        private void SetSplitActor(Renderer[] renderers, bool selected)
        {
            if (selected) MoveToLightLayer(renderers);
            else HideForSplit(renderers);
        }

        private void MoveToLightLayer(Renderer[] renderers)
        {
            foreach (var renderer in renderers)
            {
                if (!renderer) continue;
                var node = renderer.gameObject;
                if (node.layer == lightLayer) continue;
                splitLayers.Add((node, node.layer));
                node.layer = lightLayer;
            }
        }

        private void HideForSplit(Renderer[] renderers)
        {
            foreach (var renderer in renderers)
            {
                if (!renderer || renderer.forceRenderingOff) continue;
                hiddenForSplit.Add(renderer);
                renderer.forceRenderingOff = true;
            }
        }

        private void RestoreSplitRenderers()
        {
            foreach (var renderer in hiddenForSplit) if (renderer) renderer.forceRenderingOff = false;
            hiddenForSplit.Clear();
            foreach (var (node, layer) in splitLayers) if (node) node.layer = layer;
            splitLayers.Clear();
        }

        private void EndMultiCamera(ScriptableRenderContext context, Camera cam)
        {
            foreach (var slot in multiCameras)
            {
                if (slot.Camera != cam) continue;
                RestoreSplitRenderers();
                // URP resolves each camera separately. Draw the native mask into
                // the presentation stencil, then copy only the selected pixels.
                composite.Clear();
                composite.SetRenderTarget(texture);
                composite.SetViewport(new Rect(0, 0, texture.width, texture.height));
                composite.ClearRenderTarget(true, slot.Clear, Color.black);
                composite.SetViewProjectionMatrices(Matrix4x4.Scale(new Vector3(1, 1, -1)),
                    GL.GetGPUProjectionMatrix(cam.projectionMatrix, false));
                composite.DrawMesh(slot.Quad, slot.Matrix, slot.Mask, 0, 0);
                composite.SetViewProjectionMatrices(Matrix4x4.identity,
                    GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-.5f, .5f, -.5f, .5f, -1f, 1f), false));
                composite.DrawMesh(slot.Quad, Matrix4x4.identity, slot.Copy, 0, 0);
                Graphics.ExecuteCommandBuffer(composite);
                return;
            }
        }

        private void ReleaseMultiCameras()
        {
            SetStencilComposition(false);
            prefabDraw?.DisableSplitOverlay();
            RenderPipelineManager.beginCameraRendering -= BeginMultiCamera;
            RenderPipelineManager.endCameraRendering -= EndMultiCamera;
            RestoreSplitRenderers();
            composite?.Release();
            foreach (var slot in multiCameras)
            {
                slot.Tracks?.Motion?.Dispose();
                slot.Effects?.Dispose();
                if (slot.Camera) { slot.Camera.enabled = false; slot.Camera.targetTexture = null; }
                if (slot.Mask) Object.Destroy(slot.Mask);
                if (slot.Copy) Object.Destroy(slot.Copy);
            }
            multiCameras.Clear();
            if (multiTexture) { multiTexture.Release(); Object.Destroy(multiTexture); }
        }
    }
}
