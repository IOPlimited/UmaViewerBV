using System;
using System.Collections.Generic;
using System.Linq;
using AnimateToUnity;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gallop
{
    // Shared StoryChoiceButton subset used by StoryTimeline and RaceStoryChoiceController.
    // Keep layout/hit testing on the prefab root; native Flash owns the visual children.
    internal sealed class StoryChoiceButton : IDisposable
    {
        internal const string FlashPath = "uianimation/flash/common/pf_fl_cmn_selectballoon00";
        internal readonly Button Button;
        internal readonly FlashPlayer Flash;
        internal readonly AnObjectInstance Balloon;
        internal readonly CanvasGroup Group;
        internal readonly Sprite Normal, Pressed;
        internal Vector2 Position;
        internal bool Ready { get; private set; }
        internal bool Closed { get; private set; }
        internal float CloseDuration { get; private set; }
        private readonly int row;
        private readonly bool compact;
        internal readonly ImageCommon NormalImage, PushImage;
        internal readonly CanvasGroup PushGroup;
        internal readonly AnObjectInstance Caption;
        private readonly Func<bool> canInteract;
        private readonly Action clicked, opened;
        private readonly List<GameObject> taps = new List<GameObject>();
        private bool didOpen, closing;
        private float delay, closeRemaining;

        internal StoryChoiceButton(Transform parent, string objectName, Font font, GameObject flashPrefab, StoryChoicePresentation presentation,
            Func<string, string, Sprite> sprite, int row, int count, Func<bool> canInteract, Action clicked, Action opened, bool compact = false)
        {
            this.row = row; this.compact = compact; this.canInteract = canInteract; this.clicked = clicked; this.opened = opened;
            var layout = JObject.Parse(Resources.Load<TextAsset>("Story/storyviewchoicebutton").text);
            var rect = StoryUIBuilder.Build(layout, parent, font, sprite);
            rect.name = objectName;
            rect.Find("StoryAnalyzeResult").gameObject.SetActive(false);
            rect.Find("recommendIcon").gameObject.SetActive(false);
            Button = rect.gameObject.AddComponent<Button>();
            var image = rect.GetComponent<Image>();
            Button.targetGraphic = image;
            Button.transition = Selectable.Transition.None;
            Vector2 imageSize = rect.sizeDelta;
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, compact ? 116f : 120f);
            string variant = (compact ? "6_" : "") + row.ToString("D2") + "_sl";
            Normal = sprite("Story", "utx_frm_storyballoon_" + variant);
            Pressed = sprite("Story", "utx_frm_storyballoon_push_" + variant);
            // Original transparent ImageCommon is the stable collision target.
            image.color = Color.clear;
            bool first = row == 0, last = row == count - 1;
            float extra = first && last ? 200 : first || last ? 80 : 50;
            float shift = first && !last ? 20 : last && !first ? -10 : 10;
            image.raycastPadding = new Vector4(0, shift - extra * .5f, 0, -shift - extra * .5f);
            var instance = UnityEngine.Object.Instantiate(flashPrefab, presentation.Content, false);
            instance.name = objectName + " native Flash";
            Flash = new FlashPlayer(instance);
            // JP sets the stencil offset per button. All rows share one depth/stencil target.
            foreach (var node in Flash.Root.Objects)
                if (node.Plane != null && node.LocalStencilRef != 0)
                    node.Plane.Renderer.sharedMaterial.SetInt("_Stencil", node.StencilRef + row);
            Balloon = Flash.Root.FindObject("OBJ_select_balloon");
            Caption = Flash.Root.FindObject("TXT_txt_select00");
            if (Balloon == null || Caption?.Text == null)
                throw new InvalidOperationException("Native choice Flash has no balloon or text object.");
            NormalImage = CreateImage("NormalImage", Normal, imageSize, out Group);
            PushImage = CreateImage("PushImage", Pressed, imageSize, out PushGroup);
            PushImage.enabled = false;
            Caption.Text.SetSortOrder(1854);
            // Until a choice supplies an icon the child stays at time zero.
            Balloon.ChildMotion.PlayAtTime(0f, true, true);
            foreach (var node in instance.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
            foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                foreach (var material in renderer.sharedMaterials)
                    if (material && material.HasProperty("_BlendSecondSrc"))
                    {
                        material.SetInt("_BlendSecondSrc", (int)UnityEngine.Rendering.BlendMode.One);
                        material.SetInt("_BlendSecondDst", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    }
            presentation.Add(this);
            var events = rect.gameObject.AddComponent<EventTrigger>();
            AddPointer(events, EventTriggerType.PointerEnter, () => Hover(true));
            AddPointer(events, EventTriggerType.PointerExit, () => Hover(false));
            Button.onClick.AddListener(() => { if (Ready && !closing && canInteract()) clicked(); });
            rect.gameObject.SetActive(false);
        }

        private ImageCommon CreateImage(string name, Sprite sprite, Vector2 size, out CanvasGroup group)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(ImageCommon), typeof(CanvasGroup)).GetComponent<ImageCommon>();
            image.transform.SetParent(Balloon.Transform, false);
            image.rectTransform.sizeDelta = size; image.type = Image.Type.Sliced;
            image.sprite = sprite; image.raycastTarget = false;
            image.SetDefaultColor(Color.white); image.SetMulColor(Color.white); image.UpdateColor();
            group = image.GetComponent<CanvasGroup>(); group.alpha = 0f;
            return image;
        }

        internal enum IconKind { Character, Item, Dress }

        internal void Open(string text, Texture icon = null, Texture second = null, bool paired = false, IconKind kind = IconKind.Character)
        {
            ClearTaps();
            Flash.Reset();
            if (icon)
            {
                string motion = second ? (compact ? "in01_petit03" : "in01_petit02") :
                    paired ? (compact ? "in01_petit01" : "in01_petit00") : compact ? "in_petit01" : "in_petit00";
                var first = Flash.Root.FindObject("PLN_object1");
                if (first?.Plane == null || !Balloon.ChildMotion.Play(motion))
                    throw new InvalidOperationException("Native choice Flash is missing its icon or motion: " + motion);
                first.Plane.SetTexture(icon, true, kind == IconKind.Character ? 1f : .7f);
                if (kind != IconKind.Character)
                    first.Parent.Transform.localPosition = new Vector3(-14f, kind == IconKind.Dress ? 16f : 14f, 0f);
                if (second)
                    Flash.Root.FindObject("PLN_dum_petit01").Plane.SetTexture(second);
            }
            else Balloon.ChildMotion.PlayAtTime(0f, true, true);
            Flash.Root.Evaluate(0f);
            Caption.Text.SetText(text.Replace("\\n", "\n"));
            Button.gameObject.SetActive(true);
            NormalImage.enabled = true; PushImage.enabled = false; Button.interactable = false;
            Group.alpha = PushGroup.alpha = 0f; didOpen = closing = Ready = Closed = false;
            delay = row / 30f; closeRemaining = CloseDuration = 0f;
            var rect = (RectTransform)Button.transform;
            rect.localScale = Vector3.one; rect.localRotation = Quaternion.identity;
            rect.anchoredPosition = Position;
        }

        private static void AddPointer(EventTrigger events, EventTriggerType type, Action callback)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(_ => callback()); events.triggers.Add(entry);
        }

        private void Hover(bool inside)
        {
            if (!Ready || closing || !canInteract()) return;
            NormalImage.enabled = !inside; PushImage.enabled = inside;
            Flash.Root.RootMotion.Play(inside ? "button_rollover" : "button_rollout");
        }

        internal void Close(bool selected)
        {
            if (closing || Closed) return;
            closing = didOpen = true; Ready = false; Button.interactable = false;
            NormalImage.enabled = !selected; PushImage.enabled = selected;
            string label = selected ? "button_click" : "button_out";
            Flash.Root.RootMotion.Play(label);
            var range = Flash.Root.RootMotion.Parameter._labelParamList.Single(item => item._name == label)._timeRange;
            closeRemaining = CloseDuration = range.y - range.x;
            if (!selected) return;
            for (int side = -1; side <= 1; side += 2)
            {
                var effect = new GameObject("Choice tap flash " + side, typeof(RectTransform), typeof(Image));
                effect.layer = 30; taps.Add(effect);
                var rect = (RectTransform)effect.transform; rect.SetParent(NormalImage.transform, false);
                rect.anchorMin = rect.anchorMax = new Vector2(side < 0 ? 0f : 1f, 1f);
                rect.sizeDelta = new Vector2(96f, 96f); rect.anchoredPosition = new Vector2(side * 6f, 4f);
                rect.localScale = new Vector3(-side, 1f, 1f);
                var image = effect.GetComponent<Image>(); image.sprite = Resources.Load<Sprite>("Story/ChoiceTap");
                image.raycastTarget = false; image.preserveAspect = true;
            }
        }

        internal void Advance(float delta)
        {
            if (Closed) return;
            float step = delta;
            if (!didOpen)
            {
                delay -= delta; if (delay > 0f) return;
                step = Mathf.Min(delta, -delay); didOpen = true;
                opened?.Invoke(); Flash.Root.RootMotion.Play("button_in");
            }
            Flash.Root.Evaluate(step);
            if (!Ready && !closing && Flash.Root.RootMotion.Clock.State == 1)
                Ready = Button.interactable = true;
            // Setup's AnText update callback forwards the balloon alpha only
            // while fading; once open JP pins both CanvasGroups to one.
            Group.alpha = PushGroup.alpha = !Balloon.Visible ? 0f : Ready ? 1f : Balloon.State.CurrentColor.a;
            if (closing && (closeRemaining -= delta) <= 0f) Closed = true;
        }

        private void ClearTaps()
        {
            foreach (var tap in taps) if (tap) { tap.SetActive(false); UnityEngine.Object.Destroy(tap); }
            taps.Clear();
        }

        public void Dispose()
        {
            ClearTaps(); Button.onClick.RemoveAllListeners();
            Flash.Root.gameObject.SetActive(false); UnityEngine.Object.Destroy(Flash.Root.gameObject);
            Button.gameObject.SetActive(false); UnityEngine.Object.Destroy(Button.gameObject);
        }
    }
}
