using System;
using System.Collections.Generic;
using System.Linq;
using Cute.UI;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    internal sealed class RaceStoryChoiceController : IDisposable
    {
        internal static readonly Vector2 ButtonGroupArea = new Vector2(1008f, 792f);
        private readonly StoryRacePlayback playback;
        private readonly StoryRaceResources resources;
        private readonly Action<bool, int> sound;
        private readonly GameObject host;
        private readonly RectTransform group;
        private readonly VerticalLayoutGroup layout;
        private readonly StoryChoicePresentation presentation;
        private readonly Image[] masks;
        private readonly List<StoryChoiceButton> buttons = new List<StoryChoiceButton>();
        private readonly Dictionary<string, AtlasReference> atlases = new Dictionary<string, AtlasReference>();
        private int activeCount, previousKey = -1;
        private bool closing, visible;
        internal bool IsVisible => visible && group.gameObject.activeSelf;

        internal RaceStoryChoiceController(Transform parent, bool landscape, StoryRaceResources resources, Action<bool, int> sound)
        {
            this.resources = resources; playback = resources.Playback; this.sound = sound;
            int maximum = (resources.Performance.choiceParam ?? Array.Empty<StoryRaceTypes.CourseChoiceParam>())
                .Max(k => k?.WordArray?.Length ?? 0);
            host = new GameObject("Story race choice UI", typeof(RectTransform), typeof(RectMask2D));
            host.layer = parent.gameObject.layer; host.transform.SetParent(parent, false);
            var rect = (RectTransform)host.transform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            var font = Resources.Load<Font>("Fonts/NotoSansCJKsc-Bold");
            var data = JObject.Parse(Resources.Load<TextAsset>("Story/racechoicelayout").text)[landscape ? "landscape" : "portrait"];
            var mask = StoryUIBuilder.Build((JObject)data["ChoiceMask"], host.transform, font, Sprite);
            var maskCanvas = mask.gameObject.AddComponent<Canvas>();
            maskCanvas.overrideSorting = true; maskCanvas.sortingOrder = 1600;
            masks = mask.GetComponentsInChildren<Image>(true);
            var attachment = StoryUIBuilder.Build((JObject)data["ChoiceAttachment"], host.transform, font, Sprite);
            group = new GameObject("ChoiceRoot", typeof(RectTransform), typeof(Canvas), typeof(VerticalLayoutGroup)).GetComponent<RectTransform>();
            group.gameObject.layer = host.layer; group.SetParent(attachment, false); group.sizeDelta = ButtonGroupArea;
            var canvas = group.GetComponent<Canvas>(); canvas.overrideSorting = true; canvas.sortingOrder = 1800;
            group.gameObject.AddComponent<GraphicRaycaster>();
            layout = group.GetComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter; layout.spacing = 48f;
            layout.childControlHeight = false; layout.childForceExpandHeight = false;
            presentation = new StoryChoicePresentation(host.transform, landscape);
            for (int i = 0; i < maximum; ++i)
            {
                int row = i;
                var button = new StoryChoiceButton(group, "Race choice " + row, font,
                    resources.Load<GameObject>(StoryChoiceButton.FlashPath), presentation, Sprite, row, maximum,
                    () => playback.State == StoryRacePlayback.PlaybackState.Choice && !closing,
                    () => OnChoiceClick(row), () => sound?.Invoke(false, row));
                buttons.Add(button);
            }
            Clear();
        }

        private Sprite Sprite(string atlas, string name)
        {
            if (!atlases.TryGetValue(atlas, out var reference))
            {
                string lower = atlas.ToLowerInvariant();
                atlases.Add(atlas, reference = resources.Load<AtlasReference>("atlas/" + lower + "/" + lower));
            }
            return reference.GetSprite(name) ?? throw new InvalidOperationException("Native Story choice sprite is unavailable: " + name);
        }

        internal void SetChoice(int keyIndex, StoryRaceTypes.CourseChoiceParam param)
        {
            if (keyIndex == previousKey) return;
            previousKey = keyIndex; closing = false;
            activeCount = System.Math.Min(buttons.Count, param.WordArray.Length);
            visible = true; group.gameObject.SetActive(true); presentation.SetVisible(true); SetMask(true);
            group.localPosition = new Vector3(param.PositionX, param.PositionY, 0f);
            for (int i = 0; i < buttons.Count; ++i)
            {
                if (i >= activeCount) { buttons[i].Button.gameObject.SetActive(false); continue; }
                buttons[i].Open(resources.DisplayLine(param.WordArray[i]));
            }
            layout.enabled = true;
            LayoutRebuilder.ForceRebuildLayoutImmediate(group);
            foreach (var button in buttons) button.Position = ((RectTransform)button.Button.transform).anchoredPosition;
            presentation.Render();
        }

        private void OnChoiceClick(int index)
        {
            if (closing || playback.State != StoryRacePlayback.PlaybackState.Choice || index >= activeCount || !buttons[index].Ready) return;
            closing = true;
            playback.ResolveChoice(index);
            sound?.Invoke(true, index);
            for (int i = 0; i < activeCount; ++i) buttons[i].Close(i == index);
            SetMask(false);
        }

        internal void Advance(float delta)
        {
            if (!visible || playback.State == StoryRacePlayback.PlaybackState.Paused) return;
            for (int i = 0; i < activeCount; ++i) buttons[i].Advance(delta);
            if (closing && buttons.Take(activeCount).All(b => b.Closed)) Clear(false);
            else presentation.Render();
        }

        internal void Synchronize(StoryRacePlayback.PlaybackState state)
        {
            if (state == StoryRacePlayback.PlaybackState.Ready || state == StoryRacePlayback.PlaybackState.Finished ||
                state == StoryRacePlayback.PlaybackState.Disposed) { Clear(); return; }
            if (playback.PendingChoice == null && !closing) { Clear(false); return; }
            group.gameObject.SetActive(visible && state != StoryRacePlayback.PlaybackState.Paused);
            presentation.SetVisible(visible && state != StoryRacePlayback.PlaybackState.Paused);
            SetMask(visible && !closing && state == StoryRacePlayback.PlaybackState.Choice);
        }

        private void SetMask(bool show) { foreach (var image in masks) image.enabled = show; }
        internal void Clear(bool resetKey = true)
        {
            visible = closing = false; activeCount = 0;
            if (resetKey) previousKey = -1;
            group.gameObject.SetActive(false); presentation.SetVisible(false); SetMask(false);
            foreach (var button in buttons) button.Button.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            Clear(); foreach (var button in buttons) button.Dispose();
            buttons.Clear(); presentation.Dispose(); atlases.Clear(); host.SetActive(false); UnityEngine.Object.Destroy(host);
        }
    }
}
