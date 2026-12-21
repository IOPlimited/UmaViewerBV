using UnityEngine;

namespace Gallop.Live
{
    // FaceShadowController, shared by story clips and race context keys.
    internal sealed class LiveFaceShadowController
    {
        private const float FadeSeconds = .2f;
        private readonly Renderer face;
        private readonly Transform head, locator;
        private readonly float endY, length;
        private bool visible;
        private float elapsed = FadeSeconds;

        // StaticVariableDefine.CG3D.FaceShadowController.SHADOW_DEFAULT_COLOR
        internal Color Color = new Color(.6f, .6f, 1f, 1f);

        internal LiveFaceShadowController(UmaContainerCharacter model)
        {
            if (!model.FaceRenderer || !model.HeadBone) return;
            head = model.HeadBone.transform;
            var start = head.Find("Head_shade_start");
            if (!start) return;
            face = model.FaceRenderer;
            locator = model.FaceDrivenKeyTarget?.DrivenKeyLocator?.Find("Shade_Ctrl");
            length = start.localScale.y * .01f;
            endY = start.localPosition.y - length;
        }

        internal void SetVisible(bool show, bool immediate = false, float age = 0f)
        {
            if (immediate) elapsed = FadeSeconds;
            else if (show != visible) elapsed = Mathf.Min(age, FadeSeconds);
            visible = show;
        }

        internal void Advance(float delta) => elapsed = Mathf.Min(FadeSeconds, elapsed + delta);

        internal void Apply(MaterialPropertyBlock block)
        {
            if (!face || !head) return;
            float alpha = visible ? elapsed / FadeSeconds : 1f - elapsed / FadeSeconds;
            if (locator && locator.localScale.x > 1e-6f)
            {
                alpha = locator.localScale.x;
                SetVisible(false, true);
            }
            face.GetPropertyBlock(block);
            block.SetColor("_faceShadowColor", Color);
            block.SetFloat("_faceShadowAlpha", Color.a * alpha);
            block.SetFloat("_faceShadowEndY", endY);
            block.SetFloat("_faceShadowLength", length);
            block.SetMatrix("_faceShadowHeadMat", head.worldToLocalMatrix);
            face.SetPropertyBlock(block);
        }
    }
}
