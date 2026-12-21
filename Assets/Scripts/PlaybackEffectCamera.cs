using UnityEngine;
using UnityEngine.Rendering.Universal;

internal static class PlaybackEffectCamera
{
    internal const float ScreenEffectOrthoSize = 5f;
    internal const int WorldLayer = 17;
    internal const int UiLayer = 18;

    internal static void Sample(Camera camera, ref Camera overlay, int layer, bool visible,
        bool clearDepth, string name, int stackIndex, Transform screenRoot = null)
    {
        if (!overlay && visible)
        {
            overlay = new GameObject(name).AddComponent<Camera>();
            overlay.transform.SetParent(screenRoot ? screenRoot : camera.transform, false);
            if (screenRoot)
            {
                overlay.transform.localPosition = new Vector3(0f, 0f, -50f);
                overlay.orthographic = true;
                overlay.orthographicSize = ScreenEffectOrthoSize;
                overlay.nearClipPlane = -20f;
                overlay.farClipPlane = 70f;
            }
            overlay.clearFlags = CameraClearFlags.Depth;
            overlay.cullingMask = 1 << layer;
            overlay.allowHDR = false;
            overlay.allowMSAA = false;
            overlay.useOcclusionCulling = false;
            var data = overlay.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Overlay;
            data.renderPostProcessing = false;
            data.renderShadows = false;
            var renderData = overlay.gameObject.AddComponent<Gallop.RenderPipeline.CameraData>();
            renderData.IsClearDepth = clearDepth;
            var stack = camera.GetUniversalAdditionalCameraData().cameraStack;
            stack.Insert(stackIndex, overlay);
        }
        if (!overlay)
            return;
        overlay.enabled = visible;
        if (!visible)
            return;
        if (screenRoot)
        {
            overlay.aspect = camera.aspect;
            return;
        }
        CopyProjection(camera, overlay);
    }

    internal static void CopyProjection(Camera camera, Camera overlay)
    {
        overlay.aspect = camera.aspect;
        overlay.orthographic = camera.orthographic;
        overlay.orthographicSize = camera.orthographicSize;
        overlay.fieldOfView = camera.fieldOfView;
        overlay.nearClipPlane = camera.nearClipPlane;
        overlay.farClipPlane = camera.farClipPlane;
        overlay.lensShift = camera.lensShift;
    }
}
