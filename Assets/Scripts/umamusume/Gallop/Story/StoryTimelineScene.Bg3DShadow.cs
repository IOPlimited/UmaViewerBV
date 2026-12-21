using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineScene
    {
        private const string Bg3DCircleShadowPrefab = "3d/effect/chara/pfb_eff_chr_shadow_01";
        private const string Bg3DCircleShadowMaterial = "3d/effect/chara/mtl_eff_chr_shadow_circle";
        private static readonly int Bg3DCircleShadowColor = Shader.PropertyToID("_ShadowColor");
        private readonly Dictionary<StoryTimelineActor, GameObject> bg3dCircleShadows = new Dictionary<StoryTimelineActor, GameObject>();
        private StoryTimelineBg3DClipData bg3dShadowKey;
        private Material bg3dCircleMaterial;

        private static bool UsesBg3DCircleShadow(StoryTimelineBg3DClipData key) =>
            key && key.IsEnableClip && !key.IsDestory && key.ShadowType == 1;

        private void SampleBg3DCircleShadows(StoryTimelineBg3DClipData key)
        {
            if (!resources.Timeline.Use3DBg)
                return;

            if (key && key != bg3dShadowKey)
            {
                bg3dShadowKey = key;
                if (bg3dCircleMaterial && UsesBg3DCircleShadow(key))
                    bg3dCircleMaterial.SetColor(Bg3DCircleShadowColor, key.ShadowColor);
            }

            bool useCircle = UsesBg3DCircleShadow(bg3dShadowKey);
            if (!useCircle && bg3dCircleShadows.Count == 0)
                return;

            foreach (var actor in actors)
            {
                var model = actor.Model;
                bool visible = useCircle && model.gameObject.activeInHierarchy && !actor.IsFadingOut;
                if (!bg3dCircleShadows.TryGetValue(actor, out var shadow))
                {
                    if (!visible)
                        continue;
                    if (!bg3dCircleMaterial)
                    {
                        var source = resources.Load<Material>(Bg3DCircleShadowMaterial);
                        bg3dCircleMaterial = new Material(source);
                        bg3dCircleMaterial.SetColor(Bg3DCircleShadowColor, bg3dShadowKey.ShadowColor);
                    }
                    shadow = UnityEngine.Object.Instantiate(resources.Load<GameObject>(Bg3DCircleShadowPrefab), model.transform, false);
                    shadow.name = "Story Circle Shadow";
                    foreach (var node in shadow.GetComponentsInChildren<Transform>(true))
                        node.gameObject.layer = CharacterLayer;
                    foreach (var renderer in shadow.GetComponentsInChildren<Renderer>(true))
                    {
                        var slots = renderer.sharedMaterials;
                        for (int index = 0; index < slots.Length; index++)
                            slots[index] = bg3dCircleMaterial;
                        renderer.sharedMaterials = slots;
                    }
                    shadow.transform.localScale = Vector3.one * .8f;
                    bg3dCircleShadows.Add(actor, shadow);
                }
                if (visible)
                {
                    Vector3 position = model.Position ? model.Position.position : model.transform.position;
                    position.y = bg3dShadowKey.ShadowPosY;
                    shadow.transform.position = position;
                }
                if (shadow.activeSelf != visible)
                    shadow.SetActive(visible);
            }
        }

        private void DisposeBg3DCircleShadows()
        {
            foreach (var shadow in bg3dCircleShadows.Values)
                if (shadow)
                {
                    shadow.SetActive(false);
                    UnityEngine.Object.Destroy(shadow);
                }
            bg3dCircleShadows.Clear();
            if (bg3dCircleMaterial)
                UnityEngine.Object.Destroy(bg3dCircleMaterial);
            bg3dCircleMaterial = null;
            bg3dShadowKey = null;
        }
    }
}
