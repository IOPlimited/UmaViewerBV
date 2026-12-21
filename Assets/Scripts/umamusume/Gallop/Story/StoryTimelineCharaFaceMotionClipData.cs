using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineCharaFaceMotionClipData : StoryTimelineClipData
    {
        [SerializeField] internal DrivenKeyAnimation _drivenKeyAnimation;
        [SerializeField] internal int _endClipAction;
        [SerializeField] internal bool _isEyeBlinkEnabled = true;
        [SerializeField] internal float _speed = 1f;
        [SerializeField] internal float _blendTime;
    }
}
