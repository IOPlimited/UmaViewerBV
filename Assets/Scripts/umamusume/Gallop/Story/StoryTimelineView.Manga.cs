using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private StoryTimelineMultiControlClipData mangaKey;
        private RawImage mangaSurface;
        private RenderTexture mangaFrame;
        private bool mangaCapturePending;

        private void UpdateManga(StoryTimelineTypes.StoryTimelineBlockData block, int frame)
        {
            var track = block.MultiControlTrack;
            var key = track?.Enable == true && session.Timeline.BlockList[0].MultiControlTrack?.Category == 1
                ? StoryTimelineActor.Latest<StoryTimelineMultiControlClipData>(track.ClipList, frame) : null;
            if (key && key != mangaKey)
            {
                ReleaseManga();
                mangaKey = key;
                mangaCapturePending = key.IsEnable;
                if (key.IsEnable && key.MangaEffectParam?.IsStopMove == true) return;
            }
            if (!mangaKey || !mangaKey.IsEnable || mangaKey.MangaEffectParam == null) return;
            var param = mangaKey.MangaEffectParam;
            if (!mangaCapturePending && param.IsStopMove) return;
            var camera = session.Scene.Camera;
            if (!mangaSurface)
            {
                var node = new GameObject("Story manga capture", typeof(RectTransform), typeof(Canvas), typeof(RawImage));
                node.layer = root.layer;
                var rect = (RectTransform)node.transform;
                rect.SetParent(root.transform, false);
                rect.anchorMin = rect.offsetMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMax = Vector2.zero;
                var canvas = node.GetComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = -1;
                mangaSurface = node.GetComponent<RawImage>();
                mangaSurface.raycastTarget = false;
            }
            if (!mangaFrame)
            {
                mangaFrame = new RenderTexture(Mathf.Max(1, camera.pixelWidth), Mathf.Max(1, camera.pixelHeight), 24);
                mangaFrame.Create();
            }
            session.Scene.RenderManga(param, mangaFrame, root.layer);
            mangaSurface.texture = mangaFrame;
            mangaSurface.enabled = true;
            mangaCapturePending = false;
        }

        private void ReleaseManga()
        {
            mangaKey = null;
            mangaCapturePending = false;
            if (mangaSurface) { mangaSurface.enabled = false; mangaSurface.texture = null; }
            if (!mangaFrame) return;
            mangaFrame.Release();
            Object.Destroy(mangaFrame);
            mangaFrame = null;
        }
    }
}
