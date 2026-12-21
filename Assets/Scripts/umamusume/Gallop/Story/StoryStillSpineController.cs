using Spine.Unity;
using UnityEngine;

namespace Gallop.StoryStill
{
    public abstract class StoryStillSpineController : MonoBehaviour
    {
        public int CharaId;
        public SkeletonDataAsset SkeletonDataAsset;
        public SkeletonAnimation Skeleton;
        public Renderer SkeletonRenderer;
        [SerializeField] private float _animationTimeScale;
        protected float AnimationTimeScale => _animationTimeScale;
    }
}
