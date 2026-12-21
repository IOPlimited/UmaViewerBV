using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaPropClipData : StoryTimelineClipData
    {
        public int Type;
        public int SubType;
        public int PropMainId;
        public int PropSubId;
        public int VariationId;
        public int ObjectId;
        public bool Show;
        public int Bone;
        public bool WorldPositionStays;
        public bool IsLinkAttachHandBone;
        [SerializeField] public bool _isLinkAttachAnyBone;
        [SerializeField] public int _linkPropBoneSettingIndex;
        public int OtherPropNumber;
        public string OtherPropTargetBone;
        public string Suffix;
        public string MotionName;
        public int StateType;
        public float BlendTime;
        public int OriginalClipLength;
        public float MotionSpeed;
        public int PauseStartFrame;
        public int PauseLength;
        public AnimationCurve Curve;
        public bool MirrorMotion;
        public bool IsResetRootTransform;
        public bool UniqueMotion;
        public int SwapTextureKey;
        public bool IsUseEmissive;
        public bool WarmUpCySpring;
        public bool EnableCySpring;
        public Vector3 Position;
        public Vector3 Rotation;
        public Vector3 Scale;
        public bool UseOffset;
        public int DollCharaId;
        public int DollDressId;
        public string DollFace;
        public int UsingDollMotionType;
        public int CraneGamePrizeCount;
        public List<StoryTimelineTypes.CraneGamePrizeSettingData> CraneGamePrizeInfoList;
        public bool UseOffsetPreset;
        public bool UseCommonOffsetPreset;
        public bool IsOverridePropPriority;
        public string AttachablePropAttachNode;
        public StoryTimelineTypes.StoryTimelinePropColorOverrideData PropColorOverrideData;
    }
}
