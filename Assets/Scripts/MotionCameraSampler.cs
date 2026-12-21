using System;
using UnityEngine;
using Object = UnityEngine.Object;

// Maya camera clips encode the field of view in scale X. Keep the animated
// transform separate so its scale never propagates to the render camera.
internal sealed class MotionCameraSampler : IDisposable
{
    private readonly Animator animator;
    private readonly AnimatorOverrideController controller;

    public MotionCameraSampler(Transform parent)
    {
        var motion = new GameObject("Camera motion");
        motion.transform.SetParent(parent, false);
        animator = motion.AddComponent<Animator>();
        controller = Object.Instantiate(UmaViewerBuilder.Instance.CameraOverrideController);
        animator.runtimeAnimatorController = controller;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.speed = 0f;
    }

    public void Bind(AnimationClip clip)
    {
        animator.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        animator.transform.localScale = Vector3.one;
        controller["clip_1"] = clip;
    }

    public (Vector3 Position, Quaternion Rotation, float Fov) Sample(float normalizedTime)
    {
        animator.Play("motion_1", 0, normalizedTime);
        animator.Update(0f);
        var source = animator.transform;
        return (source.localPosition, source.localRotation * Quaternion.Euler(0f, 180f, 0f),
            Mathf.Clamp(source.localScale.x, 1f, 179f));
    }

    public void Dispose()
    {
        Object.Destroy(controller);
        if (animator) Object.Destroy(animator.gameObject);
    }
}
