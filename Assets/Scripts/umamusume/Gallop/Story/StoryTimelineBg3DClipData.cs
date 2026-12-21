using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineBg3DClipData : StoryTimelineClipData
    {
        public string BgPath;
        public List<ChildTransformValueBg3dClip> ChildTransformValueList = new List<ChildTransformValueBg3dClip>();
        public string EnvPath;
        public int FloorMaterialId;
        public bool IsDestory;
        public Vector3 BgPosition;
        public Vector3 BgRotation;
        public Vector3 BgScale = Vector3.one;
        public bool IsBgLocalPosition;
        public int ShadowType;
        public float ShadowIntensity = 1f;
        public Color ShadowColor = Color.white;
        public float ShadowPosY = .001f;
        public Vector3 ShadowDirectionalLightRotation;
        public bool Is3DBgParentIndependent;
        public bool IsApplyFillColor;
        public Color FillColor = Color.white;

        [Serializable]
        public sealed class ChildTransformValueBg3dClip
        {
            public int KeyNameHash;
            public string KeyName;
            public Vector3 ChildPositionOffset;
            public Vector3 ChildRotationOffset;
            public Vector3 ChildScaleOffset = Vector3.one;
        }
    }
}
