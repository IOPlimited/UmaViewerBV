using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineSingleImageClipData : StoryTimelineClipData
    {
        [SerializeField] public StoryTimelineTypes.ViewportSize _viewportSize;
        [SerializeField] public Vector2 _baseOffset;
        [SerializeField] public float _baseScale;
        [SerializeField] public bool _isShow;
        [SerializeField] public bool _isShowCommonParticle;
        [SerializeField] public StoryTimelineTypes.NoSpineStillImageFile _imageFile;
    }
}
