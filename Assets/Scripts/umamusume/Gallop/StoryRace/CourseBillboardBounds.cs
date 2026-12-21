using UnityEngine;

namespace Gallop
{
    public sealed class CourseBillboardBounds : MonoBehaviour
    {
        [SerializeField] private Bounds _bounds;
        private (Transform node, float height)[] boards;

        internal void Initialize()
        {
            var group = transform;
            boards = new (Transform, float)[group.childCount];
            for (int i = 0; i < boards.Length; ++i)
            {
                var node = group.GetChild(i);
                boards[i] = (node, node.position.y);
                if (!node.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
                    !node.TryGetComponent<Renderer>(out var renderer)) continue;

                // Allow the plane to turn without changing the bundle's shared mesh.
                var bounds = filter.sharedMesh.bounds;
                var extents = bounds.extents;
                extents.z = extents.x;
                bounds.extents = extents;
                renderer.localBounds = bounds;
            }
        }

        internal void FaceCamera(Plane[] sidePlanes, Vector3 target)
        {
            if (!GeometryUtility.TestPlanesAABB(sidePlanes, _bounds)) return;
            foreach (var (node, height) in boards)
            {
                target.y = height;
                node.LookAt(target);
            }
        }
    }
}
