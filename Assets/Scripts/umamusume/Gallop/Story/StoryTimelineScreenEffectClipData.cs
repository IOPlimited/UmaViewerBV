using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineScreenEffectClipData : StoryTimelineClipData
    {
        public int Type;
        public Color EffectColor;
        public Color FrameColor;
        public bool IsFadeOut;
        public bool KeepWindow;
        public bool ControlDspBusEffect;
        public bool IsPlayMotionSe;
        public bool ShowRecordingMark;
        public int Target;
        public bool KeepShake;
        public int PictureFileId;
        public int PictureSequenceNumber;
        public Vector2 PicturePos;
        public Vector2 PictureSize;
        public int TelopTextureFileId;
        public int TelopSquenceNumber;
        public bool UseTelopOffsetPos;
        public Vector2 TelopOffsetPos;
        public bool SetTelopSize;
        public Vector2 TelopSize;
        public int TelopDefaultAnchor;
        public Vector2 TelopAnimationStartPos;
        public Vector2 TelopAnimationEndPos;
        public Vector3 TelopAnimationStartAngle;
        public Vector3 TelopAnimationEndAngle;
        public Vector3 TelopAnimationStartScale;
        public Vector3 TelopAnimationEndScale;
        public AnimationCurve TelopTransformCurve;
        public float TelopAnimationStartAlpha;
        public float TelopAnimationEndAlpha;
        public AnimationCurve TelopAlphaCurve;
        public bool TelopIn;
        public bool PlayTelopMoveAnimation;
        public bool PlayTelopRotateAnimation;
        public bool PlayTelopScaleAnimation;
        public bool PlayTelopAlphaAnimation;
        public int TelopSortingOrder;
        public StoryTimelineTypes.StoryTimelineScreenNoiseEffectData NoiseEffectData;
        public float CharacterShakeIntensity;
    }
}
