using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineCharaFaceAddMotionClipData : StoryTimelineClipData
    {
        [SerializeField] internal FacialAdditiveMotionAsset _facialAdditiveMotionAsset;
        [SerializeField] internal float _motionSpeed = 1f;
        [SerializeField] internal float _blendTime;
        [SerializeField] internal float _endBlendTime;
    }
}
