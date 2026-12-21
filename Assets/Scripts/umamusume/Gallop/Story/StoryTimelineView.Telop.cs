using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private sealed class TelopSlot
        {
            internal readonly List<StoryTimelineScreenEffectClipData> Keys = new List<StoryTimelineScreenEffectClipData>();
            internal int Cursor;
            internal RawImage Image;
            internal RectTransform Base;
            internal Canvas Canvas;
            internal StoryTimelineScreenEffectClipData Current;
        }

        private readonly TelopSlot[] telops = new TelopSlot[5];
        private RectTransform telopRoot;
        private static readonly Vector2[] TelopAnchors =
        {
            Vector2.one, Vector2.up, new Vector2(.5f, .5f), new Vector2(1f, .5f),
            new Vector2(0f, .5f), new Vector2(.5f, 0f)
        };

        private void ResetTelops()
        {
            foreach (var slot in telops)
                if (slot?.Base) slot.Base.gameObject.SetActive(false);
        }

        private void BeginTelopBlock()
        {
            foreach (var slot in telops)
            {
                if (slot == null) continue;
                slot.Keys.Clear();
                slot.Cursor = 0;
                slot.Current = null;
            }
        }

        private void AddTelopKey(int group, StoryTimelineScreenEffectClipData clip)
        {
            if (group < 0 || group >= telops.Length) return;
            var slot = telops[group] ?? (telops[group] = new TelopSlot());
            int index = slot.Keys.FindIndex(key => key.StartFrame > clip.StartFrame);
            slot.Keys.Insert(index < 0 ? slot.Keys.Count : index, clip);
        }

        private RectTransform TelopRect(string name, Transform parent)
        {
            var node = new GameObject(name, typeof(RectTransform));
            node.layer = root.layer;
            var rect = (RectTransform)node.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private void StartTelop(int group, TelopSlot slot, StoryTimelineScreenEffectClipData clip)
        {
            slot.Current = clip;
            if (!clip.TelopIn) return;
            string name = $"tex_telop_{clip.TelopTextureFileId:D9}_{clip.TelopSquenceNumber:D3}";
            if (slot.Base && slot.Base.gameObject.activeSelf && slot.Image.texture && slot.Image.texture.name == name)
            {
                slot.Canvas.sortingOrder = clip.TelopSortingOrder;
                return;
            }
            string path = "story/telop/" + name;
            if (!UmaViewerMain.Instance.AbList.ContainsKey(path)) return;
            var texture = resources.Load<Texture2D>(path);
            if (!telopRoot)
            {
                telopRoot = TelopRect("TelopRoot", root.transform);
                telopRoot.anchorMin = Vector2.zero;
                telopRoot.anchorMax = Vector2.one;
                telopRoot.pivot = new Vector2(.5f, 1f);
                telopRoot.sizeDelta = Vector2.zero;
            }
            if (!slot.Base)
            {
                var layer = ClippedScreenLayer("Story telop layer " + group, telopRoot, clip.TelopSortingOrder);
                slot.Base = TelopRect("TelopBase" + (group + 1), layer);
                var child = TelopRect("StoryTelop" + group, slot.Base);
                slot.Canvas = layer.GetComponent<Canvas>();
                slot.Image = child.gameObject.AddComponent<RawImage>();
                slot.Image.raycastTarget = false;
            }
            int anchor = clip.TelopDefaultAnchor;
            var point = TelopAnchors[anchor];
            slot.Base.anchorMin = slot.Base.anchorMax = point;
            slot.Base.pivot = anchor < 5 ? point : new Vector2(.5f, .5f);
            slot.Base.localScale = Vector3.one;
            slot.Base.anchoredPosition = clip.UseTelopOffsetPos ? clip.TelopOffsetPos : Vector2.zero;
            slot.Base.gameObject.SetActive(true);
            slot.Image.texture = texture;
            slot.Image.color = clip.EffectColor;
            slot.Base.sizeDelta = slot.Image.rectTransform.sizeDelta = clip.SetTelopSize ? clip.TelopSize : new Vector2(texture.width, texture.height);
            slot.Canvas.sortingOrder = clip.TelopSortingOrder;
        }

        private void UpdateTelops(int frame)
        {
            for (int group = 0; group < telops.Length; group++)
            {
                var slot = telops[group];
                if (slot == null) continue;
                while (slot.Cursor < slot.Keys.Count && slot.Keys[slot.Cursor].StartFrame <= frame)
                {
                    var next = slot.Keys[slot.Cursor++];
                    if (slot.Current) SampleTelop(slot, next.StartFrame);
                    StartTelop(group, slot, next);
                }
                if (slot.Current) SampleTelop(slot, frame);
            }
        }

        private static void SampleTelop(TelopSlot slot, int frame)
        {
            if (!slot.Base || !slot.Base.gameObject.activeSelf) return;
            var clip = slot.Current;
            float progress = Mathf.Clamp01((frame - clip.StartFrame) / (float)Mathf.Max(1, clip.ClipLength));
            float transformTime = clip.TelopTransformCurve.Evaluate(progress);
            var rect = slot.Image.rectTransform;
            rect.anchoredPosition = clip.PlayTelopMoveAnimation ? Vector2.Lerp(clip.TelopAnimationStartPos, clip.TelopAnimationEndPos, transformTime) : clip.TelopAnimationStartPos;
            rect.localScale = clip.PlayTelopScaleAnimation ? Vector3.Lerp(clip.TelopAnimationStartScale, clip.TelopAnimationEndScale, transformTime) : clip.TelopAnimationStartScale;
            rect.localEulerAngles = clip.PlayTelopRotateAnimation ? Vector3.Lerp(clip.TelopAnimationStartAngle, clip.TelopAnimationEndAngle, transformTime) : clip.TelopAnimationStartAngle;
            var color = slot.Image.color;
            color.a = clip.PlayTelopAlphaAnimation ? Mathf.Lerp(clip.TelopAnimationStartAlpha, clip.TelopAnimationEndAlpha,
                clip.TelopAlphaCurve.Evaluate(progress)) : clip.TelopAnimationStartAlpha;
            slot.Image.color = color;
            if (!clip.TelopIn && progress >= 1f) slot.Base.gameObject.SetActive(false);
        }
    }
}
