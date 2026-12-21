using System.Collections.Generic;
using Gallop;
using UnityEngine;
using UnityEngine.UI;

internal static class StoryGallery
{
    internal static IEnumerable<string> Bank(string folder, string sheet)
    {
        string path = $"sound/{folder}/{sheet.ToLowerInvariant()}";
        yield return path + ".acb";
        if (UmaViewerMain.Instance.AbList.ContainsKey(path + ".awb")) yield return path + ".awb";
    }

    internal static RawImage Cursor(Transform viewport, StoryTimelineResources resources)
    {
        var cursor = new GameObject("NextCursor", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        cursor.transform.SetParent(viewport, false);
        // The viewport's opaque overlay material otherwise draws over the arrow.
        var overlay = cursor.gameObject.AddComponent<Canvas>();
        overlay.overrideSorting = true;
        overlay.sortingOrder = 500;
        cursor.raycastTarget = false;
        cursor.texture = resources.Load<Texture2D>(StoryTimelineView.DialogueCursorPath(1));
        cursor.rectTransform.anchorMin = cursor.rectTransform.anchorMax = new Vector2(.92f, .06f);
        cursor.rectTransform.anchoredPosition = Vector2.zero;
        cursor.SetNativeSize();
        cursor.enabled = false;
        return cursor;
    }

    internal static Camera FlashCamera(Transform root, RenderTexture target)
    {
        var flashCamera = new GameObject("Gallery A2U").AddComponent<Camera>();
        flashCamera.transform.SetParent(root, false);
        flashCamera.transform.localPosition = Vector3.back * 3000f;
        flashCamera.enabled = false;
        flashCamera.orthographic = true;
        flashCamera.orthographicSize = 5f;
        flashCamera.nearClipPlane = .01f;
        flashCamera.farClipPlane = 30f;
        flashCamera.targetTexture = target;
        flashCamera.cullingMask = 1 << LayerMask.NameToLayer("UI");
        flashCamera.clearFlags = CameraClearFlags.Nothing;
        flashCamera.allowHDR = false;
        flashCamera.useOcclusionCulling = false;
        return flashCamera;
    }

    internal static FlashPlayer LoadFlash(Camera flashCamera, StoryTimelineResources resources, string path, out FlashActionPlayer action)
    {
        var node = Object.Instantiate(resources.Load<GameObject>(path), flashCamera.transform, false);
        action = node.GetComponent<FlashActionPlayer>();
        if (action) action.LoadFlashPlayer(resources.Load<GameObject>);
        var flash = action ? action.FlashPlayer : new FlashPlayer(node);
        var size = flash.Root._parameter._baseScreenFixSize;
        // Fit the authored portrait frame on tall phones and keep edge anchors on screen.
        var target = flashCamera.targetTexture;
        float aspect = target ? (float)target.width / target.height : flashCamera.aspect;
        float height = size.y * Mathf.Max(1f, (9f / 16f) / aspect);
        node.transform.localScale = Vector3.one * (2f * flashCamera.orthographicSize / height);
        node.transform.localPosition = Vector3.forward * 10f;
        flash.Root.SetViewportSize(Mathf.Approximately(aspect, 9f / 16f) ? size : new Vector2(height * aspect, height));
        flash.SetVisible(false);
        return flash;
    }
}
