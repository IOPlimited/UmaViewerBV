using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Gallop
{
    // JP UI mixes Canvas images with AnText MeshRenderers. Present the native
    // hierarchy through the same Flash render platform used by Story wipes.
    internal sealed class StoryChoicePresentation : IDisposable
    {
        internal readonly Camera Camera;
        internal readonly RawImage Surface;
        internal readonly RenderTexture Texture;
        internal readonly Transform Content;
        private readonly UnityEngine.Rendering.RenderPipeline.StandardRequest request;
        private readonly Material composite;
        private readonly List<StoryChoiceButton> buttons = new List<StoryChoiceButton>();

        internal StoryChoicePresentation(Transform parent, bool landscape)
        {
            StoryFlashSurface.Create(parent, null, "Story native choices", 1801, -10000f,
                out Camera, out Surface, out Texture, out request, out composite,
                landscape ? new Vector2Int(1920, 1080) : new Vector2Int(1080, 1920));
            var content = new GameObject("Native choice image canvas", typeof(RectTransform), typeof(Canvas));
            content.layer = 30;
            Content = content.transform; Content.SetParent(Camera.transform, false);
            Content.localPosition = Vector3.forward * 10f;
            var canvas = content.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace; canvas.overrideSorting = true; canvas.sortingOrder = 1853;
        }

        internal void Add(StoryChoiceButton button) => buttons.Add(button);

        internal void Render()
        {
            Canvas.ForceUpdateCanvases();
            var viewport = Surface.rectTransform.rect;
            Camera.orthographicSize = viewport.height * .5f;
            Camera.aspect = viewport.width / viewport.height;
            ((RectTransform)Content).sizeDelta = viewport.size;
            foreach (var button in buttons)
            {
                var cell = button.Button.transform;
                var instance = button.Flash.Root.transform;
                instance.gameObject.SetActive(cell.gameObject.activeInHierarchy);
                if (!instance.gameObject.activeSelf) continue;
                instance.localPosition = Surface.transform.InverseTransformPoint(cell.position);
                instance.localRotation = Quaternion.Inverse(Surface.transform.rotation) * cell.rotation;
                var x = Surface.transform.InverseTransformVector(cell.TransformVector(Vector3.right));
                var y = Surface.transform.InverseTransformVector(cell.TransformVector(Vector3.up));
                instance.localScale = new Vector3(x.magnitude, y.magnitude, 1f);
            }
            if (GraphicsSettings.currentRenderPipeline)
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(Camera, request);
            else
            {
                Camera.targetTexture = Texture; Camera.Render(); Camera.targetTexture = null;
            }
        }

        internal void SetVisible(bool visible) => Surface.gameObject.SetActive(visible);

        public void Dispose()
        {
            buttons.Clear(); Surface.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(Surface.gameObject);
            UnityEngine.Object.Destroy(Camera.gameObject);
            Texture.Release(); UnityEngine.Object.Destroy(Texture); UnityEngine.Object.Destroy(composite);
        }
    }
}
