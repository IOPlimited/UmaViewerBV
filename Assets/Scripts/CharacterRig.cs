using System;
using System.Collections.Generic;
using Gallop;
using Gallop.Live;
using Gallop.Live.Cutt;
using IK;
using UnityEngine;

// Bind the merged hierarchy at the caller's initialization point. Costumes and
// attachments can change the hierarchy, so never share a cache between builds.
internal static class CharacterRig
{
    internal static Dictionary<string, Transform> Index(Transform root,
        Dictionary<string, Transform> existing = null, HashSet<string> springDuplicates = null)
    {
        var bones = existing ?? new Dictionary<string, Transform>();
        if (!root) return bones;
        foreach (var bone in root.GetComponentsInChildren<Transform>(true))
        {
            // Only CySpring filters unnamed nodes and reports duplicate names.
            if (springDuplicates != null && (!bone || string.IsNullOrEmpty(bone.name))) continue;
            if (!bones.TryAdd(bone.name, bone)) springDuplicates?.Add(bone.name);
        }
        return bones;
    }

    internal static IKCollisionData CollisionData(GameObject part) =>
        part ? part.GetComponent<AssetHolder>()?.Get<IKCollisionData>("ikcol") : null;

    private static readonly string[] FootNames = { "Foot_L_Pole", "Foot_R_Pole", "Foot_L_Target", "Foot_R_Target" };

    internal static Transform[] AddFootNodes(Transform parent, IDictionary<string, Transform> cache)
    {
        var result = new Transform[FootNames.Length];
        for (int i = 0; i < FootNames.Length; i++)
        {
            string name = FootNames[i];
            var node = result[i] = new GameObject(name).transform;
            node.SetParent(parent, false);
            node.localPosition = Vector3.zero;
            node.localRotation = Quaternion.identity;
            node.localScale = Vector3.one;
            if (!cache.ContainsKey(name)) cache.Add(name, node);
        }
        return result;
    }

    internal static LiveGallopTwoBoneIKRuntime BindLimb(Transform end, Transform pole, Transform target)
    {
        var limb = new LiveGallopTwoBoneIKRuntime();
        limb.Initialize(end, pole, target);
        return limb;
    }

    internal static LiveGallopTwoBoneIKRuntime BindLeftAnkle(Func<string, Transform> find) =>
        BindLimb(find("Ankle_L"), find("Foot_L_Pole"), find("Foot_L_Target"));

    internal static LiveGallopTwoBoneIKRuntime BindRightAnkle(Func<string, Transform> find) =>
        BindLimb(find("Ankle_R"), find("Foot_R_Pole"), find("Foot_R_Target"));

    internal static float GetHeightRate(float totalScale)
    {
        float minimum = BitConverter.Int32BitsToSingle(unchecked((int)0x3f53b646));
        float range = BitConverter.Int32BitsToSingle(unchecked((int)0x3ead0e54));
        return Mathf.Clamp01(LiveTimelineControl.MonitorFloat32(
            LiveTimelineControl.MonitorFloat32(totalScale - minimum) / range));
    }

    // Locator heights and race hips read the first value, including zero.
    // ShoeOffset separately applies nonzero joint corrections to the sampled pose.
    internal static bool TryGetLoadedHipOffsetY(Gallop.AssetHolder holder, out float value)
    {
        value = 0f;
        if (holder == null || holder._assetTableValue?.list == null) return false;
        foreach (var item in holder._assetTableValue.list)
        {
            if (item == null || item.Key != "root_offset_ty_value") continue;
            value = item.Value;
            return true;
        }
        return false;
    }
}
