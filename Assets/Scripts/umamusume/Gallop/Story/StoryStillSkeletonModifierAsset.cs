using System;
using System.Collections.Generic;
using System.Linq;
using Spine;
using Spine.Unity;
using UnityEngine;
using UnityEngine.Rendering;

namespace Gallop.StoryStill
{
    [UnityEngine.Scripting.Preserve] // Referenced by the game's AssetBundles.
    public sealed class StoryStillSkeletonModifierAsset : SkeletonDataModifierAsset
    {
        public Material fillMaterialTemplate;
        public Material multiplyMaterialTemplate;
        public Material screenMaterialTemplate;
        public Material additiveMaterialTemplate;
        public bool applyAdditiveMaterial;

        private static readonly int StencilComp = Shader.PropertyToID("_StencilComp");

        public override void Apply(SkeletonData skeletonData)
        {
            // JP selects the stencil comparison for the whole skeleton using this slot marker.
            var compare = skeletonData.Slots.Any(s => string.Equals(s.Name, "Mask=True", StringComparison.InvariantCultureIgnoreCase))
                ? CompareFunction.Less : CompareFunction.Always;
            var pages = new Dictionary<(AtlasPage, Material), AtlasPage>();
            var attachments = new List<Attachment>();
            foreach (var slot in skeletonData.Slots)
            {
                var template = slot.BlendMode switch
                {
                    Spine.BlendMode.Screen => screenMaterialTemplate,
                    Spine.BlendMode.Multiply => multiplyMaterialTemplate,
                    Spine.BlendMode.Additive => applyAdditiveMaterial ? additiveMaterialTemplate : null,
                    _ => fillMaterialTemplate
                };
                if (!template) continue;
                attachments.Clear();
                foreach (var skin in skeletonData.Skins)
                    skin.FindAttachmentsForSlot(slot.Index, attachments);
                foreach (var attachment in attachments)
                {
                    if (!(attachment is IHasRendererObject renderable) || !(renderable.RendererObject is AtlasRegion region))
                        continue;
                    var original = region.page;
                    if (!pages.TryGetValue((original, template), out var page))
                    {
                        var source = (Material)original.rendererObject;
                        var material = new Material(template) { name = source.name + " " + template.name, mainTexture = source.mainTexture };
                        material.SetInt(StencilComp, (int)compare);
                        page = original.Clone();
                        page.rendererObject = material;
                        pages.Add((original, template), page);
                    }
                    var replacement = region.Clone();
                    replacement.page = page;
                    renderable.RendererObject = replacement;
                }
            }
        }
    }
}
