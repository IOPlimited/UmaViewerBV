using System;
using System.Collections.Generic;
using System.Linq;
using Gallop.ImageEffect;
using UnityEngine;
using static Gallop.CutIn.Cutt.CutInTimelineWorkSheet;

namespace Gallop
{
    public sealed partial class StoryTimelineScene
    {
        private static readonly AnimationCurve mangaIdentity = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        internal void RenderManga(StoryTimelineMultiControlClipData.MangaParam param, RenderTexture destination, int uiLayer)
        {
            var render = Camera.GetComponent<GallopImageEffect>().RenderParameter;
            var color = render.ColorCorrection;
            var bloom = render.DofDiffuionBloomOverlay;
            var mask = Camera.cullingMask;
            var rotation = directionalLight.transform.rotation;
            var restore = new Stack<Action>();
            try
            {
                Camera.cullingMask &= ~(1 << uiLayer);
                render.ColorCorrection.Enabled = true;
                render.ColorCorrection.Saturation = 0f;
                render.ColorCorrection.Red ??= mangaIdentity;
                render.ColorCorrection.Green ??= mangaIdentity;
                render.ColorCorrection.Blue ??= mangaIdentity;
                render.DofDiffuionBloomOverlay.IsEnableBloom = false;
                render.DofDiffuionBloomOverlay.BloomIntensity = 0f;
                if (param.IsOverwriteLightRotate && param.DirectionalLightParam != null)
                    directionalLight.transform.rotation = Quaternion.Euler(param.DirectionalLightParam.LightRotation);
                if (param.IsBgCAdjustToneEnable)
                {
                    var shader = ShaderManager.GetShader(ShaderManager.ShaderKinds.SpriteUV);
                    foreach (var backgroundRenderer in backgrounds)
                    {
                        if (!backgroundRenderer.enabled || !shader) continue;
                        var original = backgroundRenderer.sharedMaterial;
                        var material = new Material(shader) { mainTexture = original.mainTexture, renderQueue = original.renderQueue };
                        material.EnableKeyword(ShaderManager.SPRITE_UV_ADJUST_TONE);
                        material.SetFloat("_Brightness", param.Brightness);
                        material.SetFloat("_Contrast", param.Contrast);
                        material.SetFloat("_Gamma", param.Gamma);
                        backgroundRenderer.sharedMaterial = material;
                        restore.Push(() => { backgroundRenderer.sharedMaterial = original; UnityEngine.Object.Destroy(material); });
                    }
                }
                var key = param.CharacterScreenMappingData;
                foreach (var actor in actors)
                {
                    var model = actor.Model;
                    if (!model || !model.gameObject.activeInHierarchy) continue;
                    var face = model.FaceDrivenKeyTarget;
                    var blink = model.LiveEyeBlink;
                    if (param.IsStopMove && face && blink != null && blink.IsBlinking)
                    {
                        var weights = face.EyeMorphs.Select(morph => morph.weight).ToArray();
                        foreach (var morph in face.EyeMorphs)
                        {
                            var stored = morph.direction ? blink.Owner.StoredLeft : blink.Owner.StoredRight;
                            morph.weight = stored?.Where(part => part._faceParts == morph.index).Sum(part => part._weight) ?? 0f;
                        }
                        face.ChangeMorphEye();
                        restore.Push(() =>
                        {
                            for (int index = 0; index < weights.Length; index++) face.EyeMorphs[index].weight = weights[index];
                            face.ChangeMorphEye();
                        });
                    }
                    var targets = model.Renderers.Where(item => item && item.enabled).ToArray();
                    if (key != null)
                    {
                        var shading = new GachaCharacterShading(targets, Array.Empty<HologramKey>(), new[] { key });
                        restore.Push(shading.Dispose);
                        float factor = Mathf.Min(1f, Landscape ? (13f / 6f) / Camera.aspect : Camera.aspect * (13f / 6f));
                        shading.Sample(key._frame, 0f, factor > 1e-6f ? factor : 1f);
                    }
                    foreach (var target in targets)
                    {
                        var original = new MaterialPropertyBlock();
                        target.GetPropertyBlock(original);
                        target.GetPropertyBlock(lightingBlock);
                        lightingBlock.SetColor("_RimColor", Color.clear);
                        lightingBlock.SetColor("_RimColor2", Color.clear);
                        lightingBlock.SetColor("_OutlineColor", new Color(0f, 0f, 0f, 0f));
                        if (param.ToonDarkColor?._isValid == true) lightingBlock.SetColor("_ToonDarkColor", param.ToonDarkColor._value);
                        if (param.OutlineWidthPower?._isValid == true) lightingBlock.SetFloat("_OutlineWidth", .325f * param.OutlineWidthPower._value);
                        target.SetPropertyBlock(lightingBlock);
                        restore.Push(() => target.SetPropertyBlock(original));
                    }
                }
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(Camera,
                    new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = destination });
            }
            finally
            {
                while (restore.Count > 0) restore.Pop()();
                directionalLight.transform.rotation = rotation;
                render.ColorCorrection = color;
                render.DofDiffuionBloomOverlay = bloom;
                Camera.cullingMask = mask;
            }
        }
    }
}
