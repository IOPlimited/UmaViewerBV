using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Counterpart of the game's CourseBillboardController: the course ships foliage
/// cards whose materials rely on being turned towards the camera every frame.
/// Without this the grass/leaf cards stay in their authored orientation and read
/// as flat paper when the camera orbits.
///
/// Only renderers that actually use a billboard-style shader are rotated, so real
/// geometry (fences, stands) keeps its authored transform.
/// </summary>
internal sealed class CourseBillboardRuntime : MonoBehaviour
{
    private readonly List<Transform> billboards = new List<Transform>();
    private Camera viewer;

    internal void Bind(Transform courseRoot, Camera camera)
    {
        viewer = camera;
        billboards.Clear();

        foreach (var renderer in courseRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (!UsesBillboardShader(renderer))
                continue;

            // Rotate the object that owns the mesh, but skip anything that is
            // clearly part of a prefab hierarchy with its own animation.
            if (renderer.GetComponent<Animator>() || renderer.GetComponentInParent<Animator>())
                continue;

            // The course prefab names the camera-facing container "_billboard":
            // every foliage card under it must turn with the viewer, while the
            // "alpha" materials outside that container belong to fixed scenery
            // (signage, background boards, halon) that has to keep its authored
            // orientation. An earlier attempt skipped large sibling groups, which
            // excluded the very trees_pack cards that need billboarding.
            if (!UnderBillboardParent(renderer.transform))
                continue;

            var target = renderer.transform;
            if (billboards.Contains(target))
                continue;

            billboards.Add(target);
        }

        var names = new List<string>();
        for (int i = 0; i < billboards.Count && i < 12; i++) names.Add(billboards[i].name);
        Debug.LogWarning($"[RaceExplorer] 纸片 billboard 绑定 {billboards.Count} 个: {string.Join(",", names)}");
    }

    private static bool UnderBillboardParent(Transform target)
    {
        for (var parent = target.parent; parent != null; parent = parent.parent)
            if (parent.name.IndexOf("_billboard", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        return false;
    }

    private static bool UsesBillboardShader(Renderer renderer)
    {
        var materials = renderer.sharedMaterials;
        for (int i = 0; i < materials.Length; i++)
        {
            var material = materials[i];
            if (!material)
                continue;

            // Only the foliage carried by the *_6000_* course group is authored as
            // camera-facing cards. The *_0000_* group also has an "alpha" material
            // but that one is used by billboards/signs that must keep their
            // authored orientation; rotating those made the signage and background
            // boards spin with the camera.
            string materialName = material.name;
            bool isFoliageGroup =
                materialName.IndexOf("_6000_", System.StringComparison.OrdinalIgnoreCase) >= 0;
            bool isAlphaMaterial =
                materialName.IndexOf("_alpha", System.StringComparison.OrdinalIgnoreCase) >= 0;

            if (isFoliageGroup && isAlphaMaterial)
                return true;

            if (material.shader)
            {
                string shaderName = material.shader.name;
                if (shaderName.IndexOf("Billboard", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            if (material.HasProperty("_Billboard") && material.GetFloat("_Billboard") > 0.5f)
                return true;
        }

        return false;
    }

    private void LateUpdate()
    {
        if (billboards.Count == 0)
            return;

        if (!viewer)
            viewer = Camera.main;
        if (!viewer)
            return;

        // Match the camera's yaw only: tilting the cards with the pitch would make
        // them clip through the ground when looking down.
        Vector3 forward = viewer.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
            return;

        Quaternion facing = Quaternion.LookRotation(-forward, Vector3.up);
        for (int i = 0; i < billboards.Count; i++)
        {
            var board = billboards[i];
            if (board)
                board.rotation = facing;
        }
    }
}