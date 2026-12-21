using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineFaceCutoutClipData : StoryTimelineClipData
    {
        public bool IsShowFaceCutout, IsFaceTracking;
        public Texture BaseTexture, MaskTexture;
        public SpriteAlignment PivotAndAnchorAlignment;
        public Vector3 ImageSize, ImagePositionOffset, CameraPosition, CameraRotation;
        public float CameraFov, CameraNear, CameraFar;
        public int RTSizeType;
    }
}
