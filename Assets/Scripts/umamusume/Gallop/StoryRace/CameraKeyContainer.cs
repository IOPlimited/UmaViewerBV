using System;
using System.Collections.Generic;
using UnityEngine;
using static Gallop.StoryRaceTypes;

namespace Gallop
{
    public sealed class CameraKeyContainer : MonoBehaviour
    {
        [Serializable] public class Key { public float startTime; public int interpolationType; }
        [Serializable] public class Pivot : Key { public Vector3 offset; public bool IsNear; public float NearClipPlane; }
        [Serializable] public class Target : Key { public int targetType; public Vector3 offset; public bool fixLayout; }
        [Serializable] public class Fov : Key { public float fov; }
        [Serializable] public class Roll : Key { public float roll; }
        [Serializable] public class Shake : Key { public float selfScale, selfFrequency, targetScale, targetFrequency; }
        [Serializable] public class Eye : Key
        {
            public bool IsStopFacialSystem, IsEnable, IsPupli;
            public float DurationTime;
            public FacePartsString[] EyeRArray, EyeLArray;
        }
        [Serializable] public class Brow : Key
        {
            public bool IsEnable;
            public float DurationTime;
            public FacePartsString[] EyeBlowRArray, EyeBlowLArray;
        }
        [Serializable] public class Mouth : Key
        {
            public bool IsEnable;
            public float DurationTime;
            public FacePartsString[] MouthArray;
        }
        [Serializable] public class Gaze : Key
        {
            [Serializable] public class Weights { public Vector2 EyeLeftWeight, EyeRightWeight; }
            public bool IsEnable, IsRunningDirectionFlip, IsConditional;
            public int Type;
            public Weights[] ConditionalDataArray;
        }
        [Serializable] public class NodeKey : Key
        {
            [Serializable] public class Pose { public Vector3[] Angle; public Quaternion[] Rotation; }
            public bool[] Node;
            public bool IsRunningDirectionFlip, IsConditional, IsEnableOffsetData;
            public Pose[] ConditionalDataArray;
        }
        [Serializable] public class Effect : Key
        {
            public bool IsVisible, Play, Stop, IsParticleParam, IsDrawOrder, IsDrawPostEffectAfter;
            public Vector3 Position, Scale, Angle;
            public Quaternion Rotation;
            public int AttachTarget, CharaAttachTarget, ParticleParamNum;
            public ParticleParam[] ParticleParamArray;
        }
        [Serializable] public class Effects { public List<Effect> Key; }
        public float playTime;
        public bool disableDither;
        public List<Pivot> pivotKeyList;
        public List<Target> targetKeyList;
        public List<Fov> fovKeyList;
        public List<Roll> rollKeyList;
        public List<Shake> shakeKeyList;
        public List<Eye> CharacterFacialEyeList;
        public List<Brow> CharacterFacialEyebrowList;
        public List<Mouth> CharacterFacialMouthList;
        public List<Gaze> CharacterFacialEyeTrackList;
        public List<NodeKey> CharacterNodeList;
        public List<Effects> PrefabList;
        public List<GameObject> PrefabObjectList;
        [Serializable] public class Ground : Key { public bool IsEnable; public float BlurRate; }
        [Serializable] public class Bloom : Key
        {
            public bool useBloom, IsDiffusion;
            public float threshHold, intensity, blurSize, dofWeight, DiffusionBlurSize, DiffusionBright,
                DiffusionSaturation, DiffusionContrast, DiffusionThreshold;
            public int BloomBlendMode;
        }
        [Serializable] public class Dof : Key
        {
            public bool useDOF;
            public float focalDistance, focalSize, maxBlurSpread, smoothness, ForegroundSize;
            public Vector3 focalPosition;
            public int DofQuality, DofFocalType, DofBlurType;
        }
        [Serializable] public class Radial : Key
        {
            public int BlurType, Downsample, BlurIteration;
            public Vector2 CenterOffset, EllipseDirScale;
            public float RollEulerAngles, BlurPower, BlurStartArea, BlurEndArea,
                DepthPowerFront, DepthPowerBack, DepthCancelBlendLength;
            public bool IsEnableDepth, IsEnableDepthCancelRect, IsExpandCancelRect;
            public Vector4 DepthCancelRect;
        }
        [Serializable] public class Film : Key
        {
            [Serializable] public class Layer
            {
                public float postFilmPower, DepthPower, DepthClip, FilmRoll;
                public Vector2 postFilmOffsetParam, FilmScale;
                public Vector4 postFilmOptionParam;
                public bool inverseVignette;
                public int BlendMode;
                public Color[] Color;
            }
            public Layer[] screenOverlayParam;
            public bool OverridePostFilmSet;
        }
        public List<Bloom> bloomKeyList;
        public List<Dof> dofKeyList;
        public List<Radial> postRadialBlurKeyList;
        public List<Film> postFilmKeyList;
        public List<Ground> GroundBlurList;
    }
}
