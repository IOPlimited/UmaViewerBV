using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private RawImage cameraBlend;
        private RenderTexture secondaryView;
        private UnityEngine.Rendering.RenderPipeline.StandardRequest cameraRequest;

        private void UpdateCameraTransition(float weight)
        {
            if (weight <= 0f)
            {
                if (cameraBlend) cameraBlend.enabled = false;
                return;
            }
            var main = session.Scene.Camera;
            var other = session.Scene.FadeCamera;
            if (!cameraBlend)
            {
                var node = new GameObject("Story camera transition", typeof(RectTransform), typeof(Canvas), typeof(RawImage));
                node.layer = root.layer;
                var rect = (RectTransform)node.transform;
                rect.SetParent(root.transform, false);
                rect.anchorMin = rect.offsetMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMax = Vector2.zero;
                var canvas = node.GetComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = -1;
                cameraBlend = node.GetComponent<RawImage>();
                cameraBlend.raycastTarget = false;
            }
            int width = Mathf.Max(1, main.pixelWidth), height = Mathf.Max(1, main.pixelHeight);
            if (!secondaryView || secondaryView.width != width || secondaryView.height != height)
            {
                ReleaseCameraTransition();
                secondaryView = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                secondaryView.Create();
                cameraRequest = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = secondaryView };
                cameraBlend.texture = secondaryView;
            }
            other.aspect = main.aspect;
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(other, cameraRequest);
            cameraBlend.enabled = true;
            cameraBlend.color = new Color(1f, 1f, 1f, weight);
        }

        private void ReleaseCameraTransition()
        {
            if (!secondaryView) return;
            if (cameraBlend) cameraBlend.texture = null;
            secondaryView.Release();
            Object.Destroy(secondaryView);
            secondaryView = null;
            cameraRequest = null;
        }
    }
}
