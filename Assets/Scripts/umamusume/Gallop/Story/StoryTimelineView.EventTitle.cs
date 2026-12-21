using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        internal const string EventTitlePath = "uianimation/flash/singlemode/pf_fl_singlemode_eventtitle00";
        private FlashPlayer eventTitleFlash;
        private Camera eventTitleCamera;
        private RawImage eventTitleSurface;
        private RenderTexture eventTitleTexture;
        private Material eventTitleComposite;
        private UnityEngine.Rendering.RenderPipeline.StandardRequest eventTitleRequest;
        public string EventTitle { get; private set; }

        public void ShowEventTitle(string title, string category, Texture icon, int style = 1, int supportRarity = 0, Sprite dressIcon = null)
        {
            ReleaseEventTitle();
            EventTitle = title ?? string.Empty;
            if (style == 0) return;
            CreateFlashSurface("Story Event Title", 499, -3600f, out eventTitleCamera, out eventTitleSurface,
                out eventTitleTexture, out eventTitleRequest, out eventTitleComposite);
            var instance = Object.Instantiate(resources.Load<GameObject>(EventTitlePath), eventTitleCamera.transform, false);
            eventTitleFlash = new FlashPlayer(instance);
            foreach (var node in eventTitleFlash.Root.Objects)
            {
                if (node.Text == null) continue;
                var mesh = node.Text.Main;
                var originalFont = mesh.font;
                node.Text.SetFont(chineseFont);
                // The native title fields use top anchors and the JP font's baseline.
                // Preserve that baseline when substituting the localized font, so the
                // category stays above the foreground story-title strip.
                mesh.transform.localPosition += Vector3.up * mesh.fontSize *
                    ((float)chineseFont.ascent / chineseFont.fontSize -
                     (float)originalFont.ascent / originalFont.fontSize);
            }
            eventTitleFlash.SetText(EventTitle, "TXT_txt_header_storytitle00", true, null);
            eventTitleFlash.SetText(category, "TXT_txt_header_eventtitle00", true, null);
            var portrait = eventTitleFlash.Root.FindObject(style == 2 ? "PLN_dum_ico_supportcard00" :
                style == 3 ? "PLN_dum_ico_logo00" : "PLN_dum_ico_chara00");
            if (icon) portrait?.Plane?.SetTexture(icon);
            else portrait?.Transform.gameObject.SetActive(false);
            if (style == 2)
            {
                var badge = eventTitleFlash.Root.FindObject("PLN_dum_ico_rare00");
                if (icon && supportRarity >= 1 && supportRarity <= 3)
                    badge?.Plane?.SetSprite(Sprite("Common", $"utx_ico_rarity_{supportRarity - 1:D2}"));
                else badge?.Transform.gameObject.SetActive(false);
            }
            if (style == 4)
            {
                var outfit = eventTitleFlash.Root.FindObject("PLN_dum_ico_dress00");
                if (dressIcon) outfit?.Plane?.SetSprite(dressIcon);
                else outfit?.Transform.gameObject.SetActive(false);
            }
            FitFlash(instance, eventTitleFlash, eventTitleCamera);
            eventTitleFlash.Root.transform.localScale = Vector3.one;
            eventTitleFlash.Root.transform.localPosition = Vector3.zero;
            instance.transform.localPosition = new Vector3(-5f * eventTitleCamera.aspect, 5f - 120f * 10f / 1920f, 10f);
            eventTitleFlash.Root.RootMotion.Play(style == 2 ? "in_card" : style == 3 ? "in_logo" :
                style == 4 ? "in_chara_dress" : "in_chara");
            AdvanceEventTitle(0f);
        }

        private void AdvanceEventTitle(float deltaTime)
        {
            if (eventTitleFlash == null) return;
            eventTitleFlash.Root.Evaluate(deltaTime);
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(eventTitleCamera, eventTitleRequest);
        }

        private void ReleaseEventTitle()
        {
            eventTitleFlash = null;
            if (eventTitleCamera)
            {
                eventTitleCamera.gameObject.SetActive(false);
                Object.Destroy(eventTitleCamera.gameObject);
            }
            if (eventTitleSurface) Object.Destroy(eventTitleSurface.gameObject);
            if (eventTitleTexture)
            {
                eventTitleTexture.Release();
                Object.Destroy(eventTitleTexture);
            }
            if (eventTitleComposite) Object.Destroy(eventTitleComposite);
            eventTitleCamera = null;
            eventTitleSurface = null;
            eventTitleTexture = null;
            eventTitleComposite = null;
        }
    }
}
