using System;
using UnityEngine;

namespace Gallop
{
    public static class StoryRaceTypes
    {
        [Serializable]
        public sealed class AudienceGroupParam
        {
            public int GroupId;
            public bool Visible;
        }

        [Serializable]
        public sealed class AudienceModelParam
        {
            public int AudienceId;
        }

        [Serializable]
        public sealed class AudienceOffset
        {
            public int TargetIndex;
            public bool Visible;
            public bool ResetCyspring;
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
            public float ScaleRate;
            public string FaceTypeName;
            public int AnimationType;
            public float AnimationHeadTime;
            public float AnimationSpeed;
            public bool IsEnabledEnvToonColor;
            public Color ToonBrightColor;
            public Color ToonDarkColor;
            public float OutlineWidthPower;
        }

        [Serializable]
        public sealed class ChildTransformValue
        {
            public string ChildName;
            public int ChildIndex;
            public Vector3 ChildPositionOffset;
            public Quaternion ChildRotationOffset;
            public Vector3 ChildScaleOffset;
        }

        [Serializable]
        public sealed class CourseAudienceParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public Vector3 RootPosition;
            public Quaternion RootRotation;
            public StoryRaceTypes.AudienceOffset[] AudienceOffsetArray;
        }

        [Serializable]
        public sealed class CourseAudioGroup
        {
            public StoryRaceTypes.CourseAudioParam[] param;
        }

        [Serializable]
        public sealed class CourseAudioParam
        {
            [SerializeField] public float _startDistance;
            public string cueName;
            public float playPosition;
        }

        [Serializable]
        public sealed class CourseBloomGroup
        {
            public StoryRaceTypes.CourseBloomParam[] CourseBloomParamArray;
        }

        [Serializable]
        public sealed class CourseBloomParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool isEnable;
            public bool isDiffution;
            public int BloomBlendMode;
            public float BloomIntensity;
            public float BloomThreshold;
            public float BloomBlurSize;
            public float BloomDofWeight;
            public float DiffutionBlurSize;
            public float DiffutionBright;
            public float DiffutionSaturation;
            public float DiffutionContrast;
            public float DiffutionThreshold;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseCameraCollectionParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsEnable;
            public bool[] IgnoreCharacterArray;
            public AnimationCurve RedChannel;
            public AnimationCurve GreenChannel;
            public AnimationCurve BlueChannel;
            public float Saturation;
            public bool IsBlendColorChannel;
            public int MaskType;
            public float MaskPower;
            public Vector2 MaskOffset;
            public float MaskRollAngle;
            public Vector2 MaskScale;
            public Vector4 MaskCornerPower;
            public Vector4 MaskVignetteOption;
            public bool IsInverseMaskVignette;
        }

        [Serializable]
        public sealed class CourseCameraColorCollectionGroup
        {
            public StoryRaceTypes.CourseCameraCollectionParam[] CameraColorCollectionParamArray;
        }

        [Serializable]
        public sealed class CourseCameraFovGroup
        {
            public StoryRaceTypes.CourseCameraFovParam[] CameraFovParamArray;
        }

        [Serializable]
        public sealed class CourseCameraFovParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public float Fov;
        }

        [Serializable]
        public sealed class CourseCameraMotionGroup
        {
            public StoryRaceTypes.CourseCameraMotionParam[] CameraMotionParamArray;
        }

        [Serializable]
        public sealed class CourseCameraMotionParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public AnimationClip AnimationClip;
            public int ParentType;
            public int ParentIndex;
            public Vector3 PositionOffset;
            public Quaternion RotationOffset;
            public float HeadTime;
            public float TimeLength;
            public float PlaySpeed;
            public float NearClipPlane;
            public float FarClipPlane;
            public float FieldOfView;
            public bool IsValidFieldOfView;
            public bool IsAddFieldOfView;
            public bool IsContinuePrevParam;
            public bool IsParentCharacterPosition;
        }

        [Serializable]
        public sealed class CourseCameraRollGroup
        {
            public StoryRaceTypes.CourseCameraRollParam[] CameraRollParamArray;
        }

        [Serializable]
        public sealed class CourseCameraRollParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public float Roll;
        }

        [Serializable]
        public sealed class CourseCameraShakeGroup
        {
            public StoryRaceTypes.CourseCameraShakeParam[] CameraShakeParamArray;
        }

        [Serializable]
        public sealed class CourseCameraShakeParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public int ActionModeValue;
            public Vector3 SelfScale;
            public float SelfFrequency;
            public float SelfRotZScale;
            public float SelfRotZFrequency;
            public Vector3 TargetScale;
            public float TargetFrequency;
            public float HandShakePower;
            public float HandShakeFrequency = 1f;
        }

        [Serializable]
        public sealed class CourseCameraSwitchParam
        {
            [SerializeField] public float _startDistance;
            public bool enableMainCamera;
            public bool[] enableMultiCamera;
            public bool EnableFadeCamera;
            public bool EnableMonitorCamera;
            public int FadeFrame;
            public int FadeCameraInterpolationType;
            public bool EnableTransparentCamera;
            public int TransparentSplitScreenType;
            public StoryRaceTypes.TransparentParam[] TransparentParamArray;
            public bool IsEffectCameraOrthographic;
            public float EffectCameraOrthographicSize;
            public bool IsDrawMaskIn;
            public bool IsDrawAfterPostEffectWithStencil;
            public bool StencilLightMode;
            public bool IsDelayReleaseAntiAliasingTextureEnabled;
            public bool IsMainCameraImmediateReleaseAntiAliasingTexture;
            public bool[] IsMultiCameraImmediateReleaseAntiAliasingTextureArray;
        }

        [Serializable]
        public sealed class CourseCameraTargetInfoGroup
        {
            public StoryRaceTypes.CourseCameraTargetInfoParam[] CameraTargetInfoParamArray;
        }

        [Serializable]
        public sealed class CourseCameraTargetInfoParam
        {
            [SerializeField] public float _startDistance;
            public int TargetType;
            public int TargetIndexDirect;
            public int TargetCenterPositionFirstWeight;
        }

        [Serializable]
        public sealed class CourseCameraTargetOffsetGroup
        {
            public StoryRaceTypes.CourseCameraTargetOffsetParam[] CameraTargetOffsetParamArray;
        }

        [Serializable]
        public sealed class CourseCameraTargetOffsetParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public Vector3 TargetOffset;
            public Vector3[] BezierPointArray;
        }

        [Serializable]
        public sealed class CourseCameraTypeMultiGroup
        {
            public StoryRaceTypes.CourseCameraTypeMultiParam[] MultiCameraParamArray;
        }

        [Serializable]
        public sealed class CourseCameraTypeMultiParam : CourseCameraTypeParam
        {
            public Vector3 MaskPosition;
            public Quaternion MaskRotation;
            public Vector3 MaskScale;
            public Color MaskColor;
            public bool IsBgDraw;
            public StoryRaceTypes.IndexVisiblePair[] IsDrawPrefabArray;
        }

        [Serializable]
        public class CourseCameraTypeParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public int ControlType;
            public Vector3 Vec_0;
            public Vector3 Vec_1;
            public bool IsTargetOffsetEnabled;
            public Vector3[] BezierPoint0Array;
            public Vector3[] BezierPoint1Array;
            public bool IsNearFar;
            public float NearClip;
            public float FarClip;
            public bool IsOverrideBackgroundColor;
            public Color BackgroundColor;
            public bool IsRachiHide;
            public int[] RachiHideNoArray;
            public float GroundBlurRate;
        }

        [Serializable]
        public sealed class CourseCharacterAfterGrowGroup
        {
            public StoryRaceTypes.CourseCharacterAfterGrowParam[] AfterGrowParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterAfterGrowParam
        {
            [SerializeField] public float _startDistance;
            public StoryRaceTypes.SnapshotData SnapData;
            public bool IsAllStop;
            public int FadeFrame;
            public Color FadeColor;
        }

        [Serializable]
        public sealed class CourseCharacterAuraGroup
        {
            public StoryRaceTypes.CourseCharacterAuraParam[] AuraParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterAuraParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsEnable;
            public int AuraMode;
            public float Fresnel;
            public float Threshold;
            public float Intensity;
            public float Spread;
            public float Distortion;
            public float Fluctuation;
            public float Speed;
            public Color Color;
            public Vector3 OffsetViewDir;
            public float AuraWidth;
            public bool IsDrawMainCamera;
            public bool IsDrawMultiCamera;
            public int IndexMultiCamera;
        }

        [Serializable]
        public sealed class CourseCharacterColorGroup
        {
            public StoryRaceTypes.CourseCharacterColorParam[] colorParam;
        }

        [Serializable]
        public sealed class CourseCharacterColorParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool isEnabledProbeColor;
            public Color ProbeColor;
            public bool IsTransparent;
            public bool isEnabledRim;
            public bool isUsePostFilmSetRim;
            public bool isEnabledRim1;
            public float globalRimShadowRate;
            public Color rimColor;
            public float rimStep;
            public float rimFeather;
            public float rimSpecRate;
            public float rimHorizonOffset;
            public float rimVerticalOffset;
            public bool isEnabledRim2;
            public float globalRimShadowRate2;
            public Color rimColor2;
            public float rimStep2;
            public float rimFeather2;
            public float rimSpecRate2;
            public float rimHorizonOffset2;
            public float rimVerticalOffset2;
            public bool isEnabledToon;
            public bool IsEnabledFaceDirectionalLight;
            public Color toonBrightColor;
            public Color toonDarkColor;
            public float vertexColorToonPower;
            public float cheekPretenseThreshold;
            public float nosePretenseThreshold;
            public float cylinderBlend;
            public float hairNormalBlend;
            public int useOriginalDirectionalLight;
            public Vector3 originalDirectionalLightDir;
            public float EyeToonStep;
            public float EyeToonFeather;
            public float Saturation;
            public bool IsEnabledOutline;
            public float OutlineWidthPower;
            public Color OutlineColor;
            public int OutlineColorBlend;
            public bool IsEnableEmissiveColor;
            public Color EmissiveColor;
            public float EmissiveScrollTimeScale;
            public float EmissiveScrollEnergyScale;
        }

        [Serializable]
        public sealed class CourseCharacterDirtGroup
        {
            public StoryRaceTypes.CourseCharacterDirtParam[] DirtParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterDirtParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public float DirtEnergyR;
            public float DirtEnergyG;
            public float DirtEnergyB;
            public Color DirtColor;
            public Color DirtRimSpecularColor;
            public Color DirtToonColor;
        }

        [Serializable]
        public sealed class CourseCharacterEyeCameraFovParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public float Fov;
        }

        [Serializable]
        public sealed class CourseCharacterEyeCameraGroup
        {
            public StoryRaceTypes.CourseCharacterEyeCameraPositionParam[] EyeCameraPositionParamArray;
            public StoryRaceTypes.CourseCharacterEyeCameraRotationParam[] EyeCameraRotationParamArray;
            public StoryRaceTypes.CourseCharacterEyeCameraFovParam[] EyeCameraFovParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterEyeCameraPositionParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public Vector3 Position;
            public float Power;
            public bool IsEnable;
            public bool IsWorldSpace;
            public float NearClip;
            public float FarClip;
            public int CullingMask;
            public Texture2D MaskTexture;
            public bool IsHighReso;
            public bool IsShakeReduction;
            public int CurrentReductionMode;
            public int TargetIndex;
        }

        [Serializable]
        public sealed class CourseCharacterEyeCameraRotationParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            [SerializeField] public Vector3 _angle;
        }

        [Serializable]
        public sealed class CourseCharacterFacialEarGroup
        {
            public StoryRaceTypes.CourseCharacterFacialParamEar[] FacialEarParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterFacialEffectGroup
        {
            public StoryRaceTypes.CourseCharacterFacialParamEffect[] EffectParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterFacialEyeGroup
        {
            public StoryRaceTypes.CourseCharacterFacialParamEye[] FacialEyeParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterFacialEyeTrackGroup
        {
            public StoryRaceTypes.CourseCharacterFacialParamEyeTrack[] EyeTrackParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterFacialEyebrowGroup
        {
            public StoryRaceTypes.CourseCharacterFacialParamEyebrow[] FacialEyebrowParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterFacialMouthGroup
        {
            public StoryRaceTypes.CourseCharacterFacialMouthParam[] FacialMouthParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterFacialMouthParam
        {
            [SerializeField] public float _startDistance;
            public StoryRaceTypes.FacePartsStringSet FacePartsStringSet;
            public bool IsEnableMouth;
            public int DurationFrame;
            public int InterpolationType;
            public StoryRaceTypes.InterpolationParam Interpolation;
        }

        [Serializable]
        public sealed class CourseCharacterFacialParamEar
        {
            [SerializeField] public float _startDistance;
            public StoryRaceTypes.FacePartsStringSet FacePartsStringSet;
            public bool IsEnableEar;
            public int EarType;
            public int DurationFrame;
            public int InterpolationType;
            public StoryRaceTypes.InterpolationParam EarInterpolation;
        }

        [Serializable]
        public sealed class CourseCharacterFacialParamEffect
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool EnableSweat;
            public bool[] IsShowSweat;
            public StoryRaceTypes.SweatParam[] SweatParamArray;
            public int CheekVisibleIndex;
            public StoryRaceTypes.InterpolationParamSimple CheekInterpolation;
            public bool TearVisible;
            public StoryRaceTypes.InterpolationParamSimple TearInterpolation;
            public int EyeHighlightType;
            public float EyeHighlightPlaySpeed;
            public int TwinkleTimeComparisonType;
            public bool FaceShadowVisible;
            public Color FaceShadowColor;
            public StoryRaceTypes.InterpolationParamSimple FaceShadowInterpolation;
        }

        [Serializable]
        public sealed class CourseCharacterFacialParamEye
        {
            [SerializeField] public float _startDistance;
            public StoryRaceTypes.FacePartsStringSet FacePartsStringSet;
            public bool IsEnableEye;
            public int DurationFrame;
            public int InterpolationType;
            public StoryRaceTypes.InterpolationParam Interpolation;
            public bool IsEyePupli;
        }

        [Serializable]
        public sealed class CourseCharacterFacialParamEyeTrack
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsEnableEyeTarget;
            public int Type;
            public Vector2 EyeLeftWeight;
            public Vector2 EyeRightWeight;
            public float EyeRange;
        }

        [Serializable]
        public sealed class CourseCharacterFacialParamEyebrow
        {
            [SerializeField] public float _startDistance;
            public StoryRaceTypes.FacePartsStringSet FacePartsStringSet;
            public bool IsEnableEyeBlow;
            public bool IsMayuVisible;
            public int DurationFrame;
            public int InterpolationType;
            public StoryRaceTypes.InterpolationParam Interpolation;
            public bool UsePartsScale;
        }

        [Serializable]
        public sealed class CourseCharacterMotionGroup
        {
            public StoryRaceTypes.CourseCharacterMotionParam[] MotionParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterMotionParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsAlwaysAnimateOnce;
            public bool isRunMotion;
            public int runMotionId;
            public float runMotionSpeed;
            public float runBlendRate;
            public AnimationClip specialMotion;
            public int PlayFrame;
            public bool IsUpdatePlayFrame;
            public bool IsFarMotionBlendDisable;
            public bool IsMotionTimescaleDisabled;
            public bool IsCyspringTimescaleDisabled;
            public AnimationClip SecondaryMotion;
            public float SecondaryMotionSpeed;
            public int SecondaryMotionPlayFrame;
            public bool IsUpdateSecondaryMotionPlayFrame;
            public bool IsCancelX;
            public bool IsCancelY;
            public bool IsCancelZ;
            public bool IsInterpCancel;
            public float CancelRate;
            public Vector3 CancelFixPos;
            public int CancelOffsetCheckTarget;
            public bool IsValidTransformExpression;
            public bool IsEnableBodyExpression;
            public bool IsEnableHeadExpression;
            public bool DoWarmupCyspring;
            public bool IsDisableAffectOwnerRotationCySpring;
            public bool EnableTailCySpring;
            public bool EnableBodyCySpring;
            public bool EnableHeadCySpring;
            public bool EnableSpecifyIndividualBone;
            public string[] TargetCySpringBornNameList;
            public bool[] TargetCySpringBornEnableList;
            public bool IsEnableWind;
            public CySpringWindParam WindParam;
            public bool IsEnableRaceWind;
        }

        [Serializable]
        public sealed class CourseCharacterNodeGroup
        {
            public StoryRaceTypes.CourseCharacterNodeParam[] NodeParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterNodeParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public int addLocalRotationFlag;
            public Quaternion[] addLocalRotation;
            public StoryRaceTypes.NameNodeParam[] NameNodeParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterPartsGroup
        {
            public StoryRaceTypes.CourseCharacterPartsParam[] PartsParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterPartsParam
        {
            [SerializeField] public float _startDistance;
            public StoryRaceTypes.TimelineCharaPartsData[] PartsDataArray;
        }

        [Serializable]
        public sealed class CourseCharacterTransformGroup
        {
            public StoryRaceTypes.CourseCharacterTransformParam[] TransformParamArray;
        }

        [Serializable]
        public sealed class CourseCharacterTransformParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool visible;
            public bool IsUpdateInvisible;
            public bool IsInvisibleMonitorCamera;
            public bool isLocalSpace;
            public int basePositionType;
            public int basePositionValue;
            public Vector3 positionOffset;
            public Quaternion rotationOffset;
            public bool IsBank;
            public bool DoWarmupCyspring;
            public bool IsClipAnimation;
            public bool IsShadowOverride;
            public int ShadowOverrideRunningType;
            public Color ShadowColor;
            public Vector3 ShadowAngle;
            public Vector3 ShadowScale;
            public Vector3 ShadowOffset;
        }

        [Serializable]
        public sealed class CourseChoiceParam
        {
            [SerializeField] public float _startDistance;
            public float PositionX;
            public float PositionY;
            public int[] WordArray;
            public bool UseLoop;
        }

        [Serializable]
        public sealed class CourseChromaticAberrationGroup
        {
            public StoryRaceTypes.CourseChromaticAberrationParam[] CourseChromaticAberrationParamArray;
        }

        [Serializable]
        public sealed class CourseChromaticAberrationParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsEnable;
            public Vector2 RedOffset;
            public Vector2 GreenOffset;
            public Vector2 BlueOffset;
            public float Power;
            public float Clip;
            public int Type;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseCollectionGroup
        {
            public StoryRaceTypes.CourseCollectionParam[] CourseColorCollectionParamArray;
        }

        [Serializable]
        public sealed class CourseCollectionParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool useColorCorrection;
            public AnimationCurve colorCorrectionRedChannel;
            public AnimationCurve colorCorrectionGreenChannel;
            public AnimationCurve colorCorrectionBlueChannel;
            public float ColorCorrectionSaturation;
            public bool IsBlendColorChannel;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseColorGradingGroup
        {
            public StoryRaceTypes.CourseColorGradingParam[] CourseColorGradingParamArray;
        }

        [Serializable]
        public sealed class CourseColorGradingParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsEnable;
            public Texture2D LookupTexture;
            public float LutRate;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseDOFGroup
        {
            public StoryRaceTypes.CourseDOFParam[] CourseDOFParamArray;
        }

        [Serializable]
        public sealed class CourseDOFParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool useDOF;
            public int DofQuality;
            public int DofFocalType;
            public float DofFocalDistance;
            public float DofFocalSize;
            public Vector3 DofFocalPosition;
            public int DofFocalTargetType;
            public float DofMaxBlurSpread;
            public float DofSmoothness;
            public float DofForegroundSize;
            public int DofBlurType;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseEpisodeEventParam
        {
            [SerializeField] public float _startDistance;
            public int eventType;
            public string eventParamString;
        }

        [Serializable]
        public sealed class CourseExposureGroup
        {
            public StoryRaceTypes.CourseExposureParam[] CourseExposureParamArray;
        }

        [Serializable]
        public sealed class CourseExposureParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsEnable;
            public float DepthMask;
            public float Gain;
            public float Lift;
            public float MaskGain;
            public float MaskLift;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseFlucturationGroup
        {
            public StoryRaceTypes.CourseFlucturationParam[] CourseFlucturationParamArray;
        }

        [Serializable]
        public sealed class CourseFlucturationParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsEnable;
            public Vector2 MoveDirection;
            public float MovePower;
            public float Power;
            public float DepthClip;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseGateParam
        {
            [SerializeField] public float _startDistance;
            public bool IsVisibleStartGate;
            public bool IsVisibleStartGateFrontDoor;
            public bool IsVisibleStartGateBackDoor;
            public bool IsVisibleLamp;
            public int StartGateFrontActionType;
            public int StartGateBackActionType;
        }

        [Serializable]
        public sealed class CourseGlobalFogGroup
        {
            public StoryRaceTypes.CourseGlobalFogParam[] CourseGlobalFogParamArray;
        }

        [Serializable]
        public sealed class CourseGlobalFogParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool DistanceFog;
            public bool UseRadialDistance;
            public bool HeightFog;
            public float FogHeight;
            public float FogHeightDensity;
            public float StartDistance;
            public Color FogColor;
            public int SceneFogMode;
            public float SceneFogDensity;
            public float SceneFogStart;
            public float SceneFogEnd;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseGrassParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool UseGrassFur;
            public StoryRaceTypes.GrassControlParam GrassControlParam;
            public bool IsUseRealTimeShadow;
            public Quaternion DirRotation;
            public Vector2 ShadowOffset;
            public bool IsSoftShadow;
            public float ShadowDistance;
            public bool[] UseCircleShadowArray;
            public bool IsEnabledShadowIntensity;
            public float ShadowIntensity;
        }

        [Serializable]
        public sealed class CourseHatchingParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public int BlendMode;
            public float BlendAlpha;
            public Texture2D NoiseTexture;
            public float StrokeTiling;
            public float StrokeHeight;
            public float StrokeAngle;
            public float StrokeLength;
            public Vector2 CircleMaskOffset;
            public float CircleMaskSize;
            public Vector2 CircleMaskStretchRatio;
            public float CircleMaskAngle;
            public float CircleMaskInnerRatio;
            public float CircleMaskInnerEffect;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseLensDistortionGroup
        {
            public StoryRaceTypes.CourseLensDistortionParam[] CourseLensDistortionParamArray;
        }

        [Serializable]
        public sealed class CourseLensDistortionParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public float Intensity;
            public float IntensityX;
            public float IntensityY;
            public float CenterX;
            public float CenterY;
            public float Scale;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseLightParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool isEnabledLight;
            public Quaternion lightRotation;
            public int UseFaceDirectionalLight;
            public Vector3 FaceDirectionalLightAngle;
            public bool isEnabledProbeColor;
            public Color ProbeColor;
            public bool isEnabledRim;
            public bool isUsePostFilmSetRim;
            public bool isEnabledRim1;
            public float globalRimShadowRate;
            public Color rimColor;
            public float rimStep;
            public float rimFeather;
            public float rimSpecRate;
            public float rimHorizonOffset;
            public float rimVerticalOffset;
            public bool isEnabledRim2;
            public float globalRimShadowRate2;
            public Color rimColor2;
            public float rimStep2;
            public float rimFeather2;
            public float rimSpecRate2;
            public float rimHorizonOffset2;
            public float rimVerticalOffset2;
        }

        [Serializable]
        public sealed class CoursePostFilmGroup
        {
            public StoryRaceTypes.CoursePostFilmParam[] CoursePostFilmParamArray;
        }

        [Serializable]
        public sealed class CoursePostFilmParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public StoryRaceTypes.ScreenOverlayParam[] screenOverlayParam;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CoursePrefabGroup
        {
            public StoryRaceTypes.CoursePrefabParam[] prefabParam;
            public GameObject prefabObject;
            public GameObject GrassFurPrefab;
            public bool IsIgnoreGrandchildren;
        }

        [Serializable]
        public sealed class CoursePrefabParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool play;
            public bool stop;
            public bool localScape;
            public int attachNo;
            public bool attachChara;
            public int CharaAttachTarget;
            public bool cameraAttach;
            public string AttachBoneName;
            public bool visible;
            public bool IsVisibleRichOnly;
            public bool IsInvisibleMonitorCamera;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
            public bool IsTopChildTransform;
            public bool IsChildTransform;
            public Vector3 ChildTopPosition;
            public Quaternion ChildTopRotation;
            public Vector3 ChildTopScale;
            public StoryRaceTypes.ChildTransformValue[] ChildTransformValueList;
            public int ChildParamNum;
            public Color Color;
            public bool IsColorLerp;
            public float ColorPower;
            public int ColorProperty;
            public bool IsTransparent;
            public bool IsIgnoreColorCorrectionLayer;
            public bool IsUpdateUVScroll;
            public Vector2 UVScrollSpeed;
            public Vector2 TextureTiling;
            public bool IsDisableGlobalLightmap;
            public bool IsDisableGlobalFog;
            public AnimationClip AnimationClip;
            public float AnimationHeadTime;
            public float AnimationTimeLength;
            public float AnimationSpeed;
            public bool IsOneShot;
            public float OneShotDuration;
            public bool IsParticleParam;
            public int ParticleParamNum;
            public StoryRaceTypes.ParticleParam[] ParticleParamArray;
            public bool IsDrawOrder;
            public bool IsDrawPostEffectAfter;
            public bool IsDrawPostEffectAfterAndEnableDepth;
            public bool IsMultiCameraDepth;
            public int DepthMultiCameraIndex;
            public bool IsSmoke;
            public int SmokeTargetCharacterIndex;
            public float SmokeHeightOffset;
            public bool UseUILayer;
            public int ScreenAlignmentValue;
            public bool IsScaleByAspectRatio;
            public bool IsIgnoreTimeScale;
            public bool IsUseFixedUpdate;
            public float NearClipPlane;
            public float FarClipPlane;
            public float FieldOfView;
            public float AspectRatio;
            public bool Orthographic;
            public float OrthographicSize;
            public int IgnoreLayers;
            public int BlendType;
            public Texture2D MaskTexture;
            public Color ProjectorSecondColor;
            public bool IsPixelOnce;
            public int StencilRefId;
            public bool IsCutoffProjector;
            public bool IsCutoffTargetHorse;
            public bool IsCutoffTargetTree;
            public bool UseMirrorReflection;
            public float MirrorReflectionRate;
            public bool IsToonMirror;
            public bool IsBgWave;
            public float WaveLength;
            public float WaveAmplitude;
            public StoryRaceTypes.GrassParameter[] GrassParameterArray;
        }

        [Serializable]
        public sealed class CourseRaceProgressParam
        {
            [SerializeField] public float _startDistance;
            public float progressStartPer;
            public float progressEndPer;
            public float time;
            public int Type;

            // CourseRaceProgressParam.GetProgressRate (JP 2.33.0 RVA 0x42BF3C0).
            // Both _startDistance and time are performance frames, not seconds.
            public float ProgressRate(float frame)
            {
                float elapsed = frame - _startDistance;
                float percent = elapsed < 1e-6f ? progressStartPer : time < 1e-6f ? progressEndPer :
                    elapsed / time * (progressEndPer - progressStartPer) + progressStartPer;
                return Mathf.Clamp01(percent / 100f);
            }
        }

        [Serializable]
        public sealed class CourseRacecourseParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool Visible;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
            public float MonitorColorIntensity;
            public bool IsOverrideMonitorFilmGrain;
            public Vector2 MonitorFilmGrainParam;
            public bool DefaultFilmGrainParamEnable;
            public StoryRaceTypes.ReplaceValueParam[] ReplaceShaderList;
            public StoryRaceTypes.AudienceGroupParam[] AudienceGroupParamArray;
            public StoryRaceTypes.ObjectParam[] ObjectParamArray;
            public bool IsChangeLightMap;
            public UnityEngine.Object LightMapTex;
            public string[] ChangeLightMapObjNameArray;
        }

        [Serializable]
        public sealed class CourseRadialBlurGroup
        {
            public StoryRaceTypes.CourseRadialBlurParam[] CourseRadialBlurParamArray;
        }

        [Serializable]
        public sealed class CourseRadialBlurParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public int blurType;
            public int downsample;
            public int blurIteration;
            public bool isEnabledDepth;
            public bool isEnabledDepthCancelRect;
            public bool isExpandDepthCancelRect;
            public float BlurPower;
            public float BlurStartArea;
            public float BlurEndArea;
            public Vector2 CenterOffset;
            public Vector2 EllipseDirScale;
            public float RollEulerAngles;
            public float DepthPowerFront;
            public float DepthPowerBack;
            public Vector4 DepthCancelRect;
            public float DepthCancelBlendLength;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseResultBoardParam
        {
            [SerializeField] public float _startDistance;
            public bool IsVisibleBoard;
            public bool IsVisibleRaceNo;
            public int RaceNo;
            public bool IsVisibleConfirmIcon;
            public int ConfirmIconType;
            public bool[] IsVisibleFinishOrderHorseIndexArray;
            public int[] FinishOrderHorseIndexArray;
            public bool[] IsVisibleFinishDiffArray;
            public int[] FinishDiffArray;
            public bool IsVisibleFinishTime;
            public int FinishTimeMinute;
            public int FinishTimeSecond;
            public int FinishTimeMiliSec;
            public bool IsVisibleGroundCondition;
            public int GroundConditionTurf;
            public int GroundConditionDirt;
        }

        [Serializable]
        public sealed class CourseSkyParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsVisible;
            public bool isControll;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
        }

        [Serializable]
        public sealed class CourseStillParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsVisible;
            public int Id;
            public Vector2 Offset;
            public float Scale;
            public bool IsCharaBack;
            public int TargetIndex;
            public float Padding;
            public Color PaddingColor;
            public Color BackGroundColor;
        }

        [Serializable]
        public sealed class CourseSunShaftsParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsEnable;
            public Vector3 SunPosition;
            public float SunShaftBlurRadius;
            public Color SunColor;
            public float Power;
            public float SunPower;
            public float KomorebiRate;
            public bool IsEnabledBorderClear;
            public float ColorLerpRate;
            public float ScreenColorPower;
            public float EffectColorPower;
            public bool IsEnabledBlurAlpha;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseTiltShiftGroup
        {
            public StoryRaceTypes.CourseTiltShiftParam[] CourseTiltShiftParamArray;
        }

        [Serializable]
        public sealed class CourseTiltShiftParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public int Mode;
            public int Quality;
            public float BlurArea;
            public float MaxBlurSize;
            public int Downsample;
            public Vector2 Offset;
            public float Roll;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseTimescaleParam
        {
            [SerializeField] public float _startDistance;
            public float timescale = 1f;
        }

        [Serializable]
        public sealed class CourseToneCurveGroup
        {
            public StoryRaceTypes.CourseToneCurveParam[] CourseToneCurveParamArray;
        }

        [Serializable]
        public sealed class CourseToneCurveParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsEnable;
            public float DepthMask;
            public AnimationCurve ToneAnimationCurve;
            public Color MinCorrectionLevel;
            public Color MaxCorrectionLevel;
            public AnimationCurve MaskToneCurve;
            public Color MaskMinCorrectionLevel;
            public Color MaskMaxCorrectionLevel;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseTransmittedLightParam
        {
            [SerializeField] public float _startDistance;
            public int InterpolationType;
            public AnimationCurve InterpolationCurve;
            public bool IsEnable;
            public int Iterations;
            public float Intensity;
            public float Threshold;
            public float BlurSpread;
            public int BlendMode;
            public bool IsOverrideCommonParam;
        }

        [Serializable]
        public sealed class CourseWordGroup
        {
            public StoryRaceTypes.CourseWordParam[] param;
        }

        [Serializable]
        public sealed class CourseWordParam
        {
            [SerializeField] public float _startDistance;
            public int wordNo;
            public bool IsNotPlayVoice;
            public bool IsDisplayFrameDirect;
            public int DisplayFrame;
        }

        [Serializable]
        public sealed class DebugParameter
        {
            public StoryRaceTypes.ParameterMultiply ParameterMultiply;
        }

        [Serializable]
        public sealed class FacePartsString
        {
            [SerializeField] public string _faceParts;
            [SerializeField] public float _weight;
        }

        [Serializable]
        public sealed class FacePartsStringSet
        {
            [SerializeField] public StoryRaceTypes.FacePartsString[] _eyeR;
            [SerializeField] public StoryRaceTypes.FacePartsString[] _eyeL;
            [SerializeField] public StoryRaceTypes.FacePartsString[] _eyebrowR;
            [SerializeField] public StoryRaceTypes.FacePartsString[] _eyebrowL;
            [SerializeField] public StoryRaceTypes.FacePartsString[] _mouth;
        }

        [Serializable]
        public sealed class GrassControlParam
        {
            public int ShellAmount;
            public float ShellStepScale;
            public UnityEngine.Object NoiseTex;
            public Vector2 NoiseTexSize;
            public float AlphaCutout;
            public float Occlusion;
            public Color Brightness;
            public float GrassFadeBeginDistPortrait;
            public float GrassFadeEndDistPortrait;
            public float GrassFadeOffsetPowerPortrait;
            public float GrassFadeBeginDistLandscape;
            public float GrassFadeEndDistLandscape;
            public float GrassFadeOffsetPowerLandscape;
            public Vector4 BaseMove;
            public Vector4 WindFreq;
            public Vector4 WindMove;
        }

        [Serializable]
        public sealed class GrassParameter
        {
            public float SpeedScale;
            public Material TargetMaterial;
            public Texture2D WindTexture;
            public float WindScale;
            public Vector2 WindParam;
        }

        [Serializable]
        public sealed class IndexVisiblePair
        {
            public int Index;
            public bool Visible;
        }

        [Serializable]
        public sealed class InterpolationParam
        {
            [SerializeField] public int _type;
            [SerializeField] public float _startTime;
            [SerializeField] public float _time;
            [SerializeField] public AnimationCurve _curve;
        }

        [Serializable]
        public sealed class InterpolationParamSimple
        {
            [SerializeField] public int _type;
            [SerializeField] public float _startTime;
            [SerializeField] public float _time;
        }

        [Serializable]
        public sealed class Key
        {
            public int key;
            public string cueName;
            public int typeId;
            public int typeParam;
            public string text;
        }

        [Serializable]
        public sealed class NameNodeParam
        {
            public string Name;
            public int NameHash;
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
            public bool AddTransformPosition;
            public bool AddTransformRotation;
            public bool AddTransformScale;
        }

        [Serializable]
        public sealed class ObjectParam
        {
            public string Name;
            public bool Visible;
        }

        [Serializable]
        public sealed class OtherCharaParam
        {
            public int CharaId;
            public int DressId;
            public int HeadId;
            public int CharaDressColorSetId;
            public int SrcCharaIndex;
            public int ClothCategory;
            public bool IsUseDirtTexture;
            public bool IsUseWetTexture;
        }

        [Serializable]
        public sealed class ParameterMultiply
        {
            public bool IsEnabled;
            public float MultiplyValue;
        }

        [Serializable]
        public sealed class ParticleParam
        {
            public string ObjectName;
            public int ObjectNameHash;
            public bool IsEnabled;
            public float MainDuration;
            public bool MainLooping;
            public bool IsUpdateMainSimulationSpace;
            public bool IsSetAllMainSimulationSpace;
            public int MainSimulationSpace;
            public Color MainStartColorMin;
            public Color MainStartColorMax;
            public float EmissionRateOverTimeMultiplier;
            public Vector3 ShapeScale;
            public bool IsUpdateRandomSeed;
            public bool IsSetAllRandomSeed;
            public int RandomSeed;
            public bool UseOnlyEnabled;
        }

        [Serializable]
        public sealed class PostureData
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;
        }

        [Serializable]
        public sealed class RaceHorseScenarioData
        {
            public int type;
            public int value;
        }

        [Serializable]
        public sealed class RaceSerializedHorseParam
        {
            public bool is_user;
            public long viewer_id;
            public int single_mode_chara_id;
            public int card_id;
            public int CharaId;
            public int MobId;
            public int FrameOrder;
            public StoryRaceTypes.RaceSerializedSkillParam[] skill_array;
            public int stamina;
            public int speed;
            public int pow;
            public int guts;
            public int wiz;
            public int running_style;
            public int race_dress_id;
            public int npc_type;
            public int final_grade;
            public int proper_distance_short;
            public int proper_distance_mile;
            public int proper_distance_middle;
            public int proper_distance_long;
            public int proper_running_style_nige;
            public int proper_running_style_senko;
            public int proper_running_style_sashi;
            public int proper_running_style_oikomi;
            public int proper_ground_turf;
            public int proper_ground_dirt;
            public int Motivation;
            public StoryRaceTypes.RaceSerializedRaceResult[] RaceResultArray;
            public int[] WinSaddleIdArray;
            public int TeamId;
            public int TeamMemberId;
            public int TeamRank;
            public int[] ItemIdArray;
            public int Popularity;
            public int[] PopularityMarkRankArray;
            public int CharaColorType;
            public StoryRaceTypes.RaceHorseScenarioData[] scenario_data_array;
            public int fan_count;
            public StoryRaceTypes.DebugParameter DebugParam;
        }

        [Serializable]
        public sealed class RaceSerializedRaceResult
        {
            public int Turn;
            public int ProgramId;
            public int ResultRank;
        }

        [Serializable]
        public sealed class RaceSerializedSkillParam
        {
            public int skill_id;
            public int level;
        }

        [Serializable]
        public sealed class ReplaceValueParam
        {
            public string MaterialName;
            public bool Replace;
            public Shader ReplaceShader;
        }

        [Serializable]
        public sealed class RuntimeCharaParam
        {
            public bool IsEyeReflection;
            public int AfterGrowSize;
            public int ClothCategory;
            public bool IsLoadSkip;
        }

        [Serializable]
        public sealed class RuntimeSetting
        {
            public float gateOpenWaitTime;
            public UnityEngine.Object gateEvent;
            public int prefabLayerNum;
            public float maxFocalSize;
            public bool IsEnabledTransparent;
            public bool IsEnabledCourseEffect;
            public StoryRaceTypes.OtherCharaParam[] OtherCharaParamArray;
            public StoryRaceTypes.RuntimeCharaParam[] RuntimeCharaParamArray;
            public StoryRaceTypes.AudienceModelParam[] AudienceModelParamArray;
            public float MonitorTexSizeRatio;
            public bool IsEnableColorCorrectionCamera;
            public string ReplacedFootEffectPath;
            public bool IsOverrideFurCreateSettings;
            public int FurShellAmountMax;
            public float FurShellStep;
            public bool IsOverrideAddedFurCreateSettings;
            public int AddedFurShellAmountMax;
            public float AddedFurShellStep;
            public bool IsUseLegacySkydome;
            public GameObject UniqueSkydomePrefab;
            public bool IsDefaultFovFactor;
            public StoryRaceTypes.SettingSunShaftsParam SettingSunShaftsParam;
            public Color StartFadeColor;
            public bool IsResetDisableKeyEar;
        }

        [Serializable]
        public sealed class ScreenOverlayParam
        {
            public int postFilmMode;
            public float PostFilmPower;
            public float DepthPower;
            public float DepthClip;
            public Vector2 PostFilmOffsetParam;
            public Vector4 PostFilmOptionParam;
            public Color[] PostFilmColor;
            public bool inverseVignette;
            public float RollAngle;
            public Vector2 FilmScale;
        }

        [Serializable]
        public sealed class SettingSunShaftsParam
        {
            public int Resolution;
            public int ScreenBlendMode;
            public float CenterBrightness;
            public float CenterMultiplex;
            public float SunShaftIntensity;
            public float BlackLevel;
            public int BlurIterations;
            public float FadeStart;
            public float FadeMix;
        }

        [Serializable]
        public sealed class SnapshotData
        {
            public StoryRaceTypes.PostureData[] PostureArray;
        }

        [Serializable]
        public sealed class SweatParam
        {
            public Color Color;
            public float ColorPower;
            public float Strength;
            public float Threshold;
            public Vector3 Offset;
        }

        [Serializable]
        public sealed class TimelineCharaPartsData
        {
            [SerializeField] public string _rendererName;
            [SerializeField] public int _rendererHash;
            public bool IsVisible;
        }

        [Serializable]
        public sealed class TransparentParam
        {
            public bool Enable;
            public float StartAlpha;
            public float EndAlpha;
            public int InterpolationFrame;
            public int InterpolationType;
        }

    }
}
