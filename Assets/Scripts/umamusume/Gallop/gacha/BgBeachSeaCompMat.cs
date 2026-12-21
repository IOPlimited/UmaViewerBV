using UnityEngine;

namespace Gallop
{
    public sealed class BgBeachSeaCompMat : MonoBehaviour
    {
        [SerializeField] private Material _matFarSea, _matNearSea;
        private Transform locator;

        internal bool UpdateMaterial(Camera camera, Material surface)
        {
            if (!locator) locator = transform.parent.Find("ChangeMaterialLocator");
            if (!locator || !_matFarSea || !_matNearSea)
                throw new System.InvalidOperationException($"Missing beach material or locator: {name}");
            bool near = Vector3.Dot(camera.transform.position - locator.position, locator.right) > 0f;
            var source = near ? _matNearSea : _matFarSea;
            if (surface.name != source.name)
                RenderPipeline.RenderUtils.CopyMaterial(source, surface);
            return near;
        }
    }
}
