using UnityEngine;

namespace Gallop
{
    public sealed class PoolBgBase : MonoBehaviour
    {
        public float waterPlaneY;
        public Material outsideWaterMaterial, insideWaterMaterial;
        private Material instance;
        private bool underWater;

        internal void SetUnderWater(bool inside)
        {
            if (underWater == inside) return;
            var source = inside ? insideWaterMaterial : outsideWaterMaterial;
            if (!source) throw new System.InvalidOperationException($"Missing pool material: {name}");
            if (!instance)
            {
                var surface = GetComponent<Renderer>();
                instance = new Material(surface.sharedMaterial);
                surface.sharedMaterial = instance;
            }
            // Keep the actual season textures bound by TrainingBg.TextureSwap.
            string[] names = instance.GetTexturePropertyNames();
            var textures = System.Array.ConvertAll(names, instance.GetTexture);
            RenderPipeline.RenderUtils.CopyMaterial(source, instance);
            for (int i = 0; i < names.Length; i++)
                if (instance.HasProperty(names[i])) instance.SetTexture(names[i], textures[i]);
            underWater = inside;
        }

        private void OnDestroy()
        {
            if (instance) Destroy(instance);
        }
    }
}
