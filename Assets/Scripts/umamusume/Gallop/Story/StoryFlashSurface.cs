using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Gallop
{
    // Shared Flash camera/target/composite platform for Story wipes and choice UI.
    internal static class StoryFlashSurface
    {
        internal static void Create(Transform parent, Transform contentOwner, string name, int order, float depth,
            out Camera camera, out RawImage surface, out RenderTexture texture,
            out UnityEngine.Rendering.RenderPipeline.StandardRequest request, out Material composite, Vector2Int size, bool flash = true)
        {
            int width = size.x;
            int height = size.y;
            texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            texture.Create();
            request = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = texture };
            var cameraNode = new GameObject(name + " Camera", typeof(Camera));
            cameraNode.transform.SetParent(contentOwner, false);
            cameraNode.transform.position = new Vector3(0f, 0f, depth);
            camera = cameraNode.GetComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 5f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 30f;
            camera.cullingMask = 1 << 30;
            camera.aspect = (float)width / height;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.useOcclusionCulling = false;
            var renderSettings = cameraNode.AddComponent<Gallop.RenderPipeline.CameraData>();
            renderSettings.IsUIRendering = flash;
            renderSettings.IsClearDepth = true;
            renderSettings.RequestAntiAliasing = Gallop.RenderPipeline.CameraData.AntiAliasLevel.None;
            var cameraSettings = camera.GetUniversalAdditionalCameraData();
            // Use the default Gallop UI pass. The stock renderer leaves these
            // offscreen Flash targets transparent in the Windows player.
            cameraSettings.renderPostProcessing = false;
            cameraSettings.renderShadows = false;
            var node = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(RawImage));
            node.layer = parent.gameObject.layer;
            var rect = (RectTransform)node.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var layer = node.GetComponent<Canvas>();
            layer.overrideSorting = true;
            layer.sortingOrder = order;
            surface = node.GetComponent<RawImage>();
            surface.raycastTarget = false;
            surface.texture = texture;
            composite = flash ? new Material(Resources.Load<Shader>("Story/StoryWipeComposite")) : null;
            surface.material = composite;
        }
    }
}
