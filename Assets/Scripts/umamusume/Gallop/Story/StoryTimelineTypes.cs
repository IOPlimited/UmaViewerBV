using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public static class StoryTimelineTypes
    {
        [Serializable]
        public partial class AdditionalGradient
        {
            public string ColorText;
            public int GradientColorColorType;
        }

        [Serializable]
        public partial class AnimationClipCameraAnimation
        {
            public string PresetName;
        }

        [Serializable]
        public partial class BgInfo
        {
            public bool IsEnable;
            public int MainBgId;
            public int SubBgId;
            public int OffsetId;
            public bool IsLoop;
            public float LoopSpeed;
            public bool IsFlowBg;
            public bool IsVerticalBg;
            public bool IsVerticalBgTexturePortrait;
            public int TransformId;
            public int VariationId;
            public bool IsStoryStill;
            public bool IsLayered;
        }

        [Serializable]
        public partial class BgmInfo
        {
            public bool PlayEnvBgm;
            public string CueName;
            public bool UseCommonCueSheet;
        }

        [Serializable]
        public partial class ChoiceData
        {
            public string Text;
            public int NextBlock;
            public int LoopExitNextBlock;
            public int DifferenceType;
            public int DifferenceFlag;
            public int CharaIconId;
            public int PropItemId;
            public int CharaIconId2;
            public int DressIconId;
            public int SelectActionType;
        }

        [Serializable]
        public partial class ColorTextInfo
        {
            public string Text;
            public int FontColor;
        }

        [Serializable]
        public partial class CraneGamePrizeSettingData
        {
            public int CharaId;
            public int DressId;
            public string Motion;
            public string Face;
            public float Scale;
        }

        [Serializable]
        public partial class DirectionalLightParam
        {
            public Color LightProbeColor;
            public Color LightProbeShadowColor;
            public Vector3 LightRotation;
        }

        [Serializable]
        public partial class FaceInfo
        {
            public string Name;
            public float Weight;
            public string FaceTypeCategory;
        }

        [Serializable]
        public partial class HeadIdList
        {
            [SerializeField] public List<int> _headIdList;
        }

        [Serializable]
        public partial class ImageSize
        {
            public Vector2 Size;
        }

        [Serializable]
        public partial class InterpolateParameter
        {
            [SerializeField] public int _interpolateType;
            [SerializeField] public AnimationCurve _curve;
            [SerializeField] public int _easingType;
            [SerializeField] public bool _isPrevCurveLink;
            [SerializeField] public bool _isNextCurveLink;
            [SerializeField] public bool _isUseTimeUpdate;
        }

        [Serializable]
        public partial class KeyBool
        {
            [SerializeField] public bool _isValid;
            [SerializeField] public bool _value;
        }

        [Serializable]
        public partial class KeyColor
        {
            [SerializeField] public bool _isValid;
            [SerializeField] public Color _value;
        }

        [Serializable]
        public partial class KeyEnum
        {
            [SerializeField] public bool _isValid;
            [SerializeField] public int _intValue;
            [SerializeField] public string _typeName;
        }

        [Serializable]
        public partial class KeyFloat
        {
            [SerializeField] public bool _isValid;
            [SerializeField] public float _value;
        }

        [Serializable]
        public partial class KeyFloatSlider
        {
            [SerializeField] public bool _isValid;
            [SerializeField] public float _value;
        }

        [Serializable]
        public partial class KeyString
        {
            [SerializeField] public bool _isValid;
            [SerializeField] public string _value;
        }

        [Serializable]
        public partial class KeyVector3
        {
            [SerializeField] public bool _isValid;
            [SerializeField] public Vector3 _value;
        }

        [Serializable]
        public partial class LoopCountSetting
        {
            public int CountType;
            public List<StoryTimelineTypes.MaxLoopCountSetting> MaxLoopCountArray;
        }

        [Serializable]
        public partial class ManualCameraControl
        {
            public Vector3 CameraPosition;
            public Vector3 CameraRotation;
            public float FieldOfView;
        }

        [Serializable]
        public partial class MaxLoopCountSetting
        {
            public int Key;
            public int MaxCount;
        }

        [Serializable]
        public partial class MotionCameraControl
        {
            public string Path;
            public float Speed;
        }

        [Serializable]
        public partial class NoSpineStillImageFile
        {
            [SerializeField] public string _fileName;
            [SerializeField] public StoryTimelineTypes.ImageSize _imageSize;
        }

        [Serializable]
        public partial class PresetCameraControl
        {
            public int PresetIndex;
            public AnimationCurve CurveFov;
            public int BlurInterpolationType;
            public float MinSmoothness;
            public bool ForcedBlur;
            public float ForcedBlurPower;
        }

        [Serializable]
        public partial class ResourcePathItem
        {
            public int TrackType;
            public string Path;
        }

        [Serializable]
        public partial class SerializableContext
        {
            public int CommandId;
            public int SubId;
            public int Time;
            public int Weather;
            public int Season;
            public int GroupId;
            public int CharaNum;
            public int ResultType;
            public int TrainingLevel;
            public List<int> CharaIdList;
            public StoryTimelineTypes.HeadIdList HeadIdList;
            public int CuttIndex;
            public bool IsPlayFixedSe;
            public List<int> OverrideDressIdList;
            public bool IsPrologueCutt;
            public bool IsStoryLandScapeCutt;
            public string StoryLabel;
            public bool UseBandPassFilter;
            public int RandomSeed;
            public int Mode;
            public UnityEngine.Object OverrideCharacterImageEffectParameter;
            public int DebugResultType;
        }

        [Serializable]
        public partial class SimpleCameraAnimation
        {
            public float Duration;
            public int StartCameraPositionOrigin;
            public int EndCameraPositionOrigin;
            public int InterpolationType;
            public AnimationCurve CurveX;
            public AnimationCurve CurveY;
            public AnimationCurve CurveZ;
            public AnimationCurve CurveRotX;
            public AnimationCurve CurveRotY;
            public AnimationCurve CurveRotZ;
            public AnimationCurve CurveFov;
            public int BlurInterpolationType;
            public float MinSmoothness;
            public bool ForcedBlur;
            public float ForcedBlurPower;
        }

        [Serializable]
        public partial class StillCharaTrackContainer
        {
            public StoryTimelineTypes.StoryTimelineStillCharaSkinTrackData SkinTrackData;
            public StoryTimelineTypes.StoryTimelineStillEyeTrackData EyeTrackData;
            public StoryTimelineTypes.StoryTimelineStillMouthTrackData MouthTrackData;
            public StoryTimelineTypes.StoryTimelineStillAlphaTrackData AlphaTrackData;
        }

        [Serializable]
        public partial class StoryStillTimelineSettings
        {
            public int StillObjectControlTrackCount;
        }

        [Serializable]
        public partial class StoryTimelineAudienceColorData
        {
            public StoryTimelineTypes.KeyColor BodyDiffColorR1;
            public StoryTimelineTypes.KeyColor BodyDiffColorR2;
            public StoryTimelineTypes.KeyColor BodyDiffColorG1;
            public StoryTimelineTypes.KeyColor BodyDiffColorG2;
            public StoryTimelineTypes.KeyColor BodyDiffColorB1;
            public StoryTimelineTypes.KeyColor BodyDiffColorB2;
            public StoryTimelineTypes.KeyColor BodyShadColorR1;
            public StoryTimelineTypes.KeyColor BodyShadColorR2;
            public StoryTimelineTypes.KeyColor BodyShadColorG1;
            public StoryTimelineTypes.KeyColor BodyShadColorG2;
            public StoryTimelineTypes.KeyColor BodyShadColorB1;
            public StoryTimelineTypes.KeyColor BodyShadColorB2;
            public StoryTimelineTypes.KeyColor HairDiffColorR1;
            public StoryTimelineTypes.KeyColor HairDiffColorR2;
            public StoryTimelineTypes.KeyColor HairDiffColorG1;
            public StoryTimelineTypes.KeyColor HairDiffColorG2;
            public StoryTimelineTypes.KeyColor HairDiffColorB1;
            public StoryTimelineTypes.KeyColor HairDiffColorB2;
            public StoryTimelineTypes.KeyColor HairShadColorR1;
            public StoryTimelineTypes.KeyColor HairShadColorR2;
            public StoryTimelineTypes.KeyColor HairShadColorG1;
            public StoryTimelineTypes.KeyColor HairShadColorG2;
            public StoryTimelineTypes.KeyColor HairShadColorB1;
            public StoryTimelineTypes.KeyColor HairShadColorB2;
            public StoryTimelineTypes.KeyColor FaceColorR1;
            public StoryTimelineTypes.KeyColor FaceColorR2;
            public StoryTimelineTypes.KeyColor FaceColorG1;
            public StoryTimelineTypes.KeyColor FaceColorG2;
            public StoryTimelineTypes.KeyColor FaceColorB1;
            public StoryTimelineTypes.KeyColor FaceColorB2;
            public StoryTimelineTypes.KeyColor FaceToonColorR1;
            public StoryTimelineTypes.KeyColor FaceToonColorR2;
            public StoryTimelineTypes.KeyColor FaceToonColorG1;
            public StoryTimelineTypes.KeyColor FaceToonColorG2;
            public StoryTimelineTypes.KeyColor FaceToonColorB1;
            public StoryTimelineTypes.KeyColor FaceToonColorB2;
            public StoryTimelineTypes.KeyColor EyeDiffColorR1;
            public StoryTimelineTypes.KeyColor EyeDiffColorR2;
            public StoryTimelineTypes.KeyColor EyeDiffColorG1;
            public StoryTimelineTypes.KeyColor EyeDiffColorG2;
            public StoryTimelineTypes.KeyColor EyeDiffColorB1;
            public StoryTimelineTypes.KeyColor EyeDiffColorB2;
        }

        [Serializable]
        public partial class StoryTimelineBg3DTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int SelectBgType;
            public int MainId;
            public int Season;
            public int Weather;
            public int BgTime;
            public int SubWeather;
        }

        [Serializable]
        public partial class StoryTimelineBgOffsetTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineBgTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public StoryTimelineTypes.StoryTimelineBgOffsetTrackData StoryTimelineBgOffsetTrackData;
        }

        [Serializable]
        public partial class StoryTimelineBgmAisacTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineBgmTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineBgmVolumeTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public StoryTimelineTypes.StoryTimelineEnvVolumeTrackData EnvVolumeTrackData;
        }

        [Serializable]
        public partial class StoryTimelineBlockData
        {
            public int BlockIndex;
            public int BlockLength;
            public bool IsForceAuto;
            public bool IsEnableTapOnForceAuto;
            public StoryTimelineTypes.StoryTimelineTextTrackData TextTrack;
            public List<StoryTimelineTypes.StoryTimelineCharaTrackData> CharacterTrackList;
            public IEnumerable<StoryTimelineCharaTrackData> RuntimeCharacterTracks
            {
                get
                {
                    foreach (var member in CharacterTrackList) yield return member;
                    if (FaceCutoutTrack?.Enable == true && FaceCutoutTrack.CharaTrack?.Enable == true)
                        yield return FaceCutoutTrack.CharaTrack;
                }
            }
            public StoryTimelineTypes.StoryTimelineBgTrackData BgTrack;
            public StoryTimelineTypes.StoryTimelineBg3DTrackData Bg3DTrack;
            public StoryTimelineTypes.StoryTimelineStillTrackData StillTrack;
            public StoryTimelineTypes.StoryTimelineCameraTrackData CameraTrack;
            public StoryTimelineTypes.StoryTimelineImageEffectTiltShiftTrackData ImageEffectTrack;
            public List<StoryTimelineTypes.StoryTimelineScreenEffectTrackData> ScreenEffectTrackList;
            public StoryTimelineTypes.StoryTimelineWipeTrackData WipeTrack;
            public StoryTimelineTypes.StoryTimelineFaceCutoutTrackData FaceCutoutTrack;
            public List<StoryTimelineTypes.StoryTimelineObjectControlTrackData> ObjectControlTrackList;
            public StoryTimelineTypes.StoryTimelineLiveStreamingTrackData LiveStreamingTrack;
            public StoryTimelineTypes.StoryTimelineBgmTrackData BgmTrack;
            public StoryTimelineTypes.StoryTimelineBgmAisacTrackData BgmAisacTrack;
            public StoryTimelineTypes.StoryTimelineSeTrackData SeTrack;
            public List<StoryTimelineTypes.StoryTimelineDspBgmTrackData> DspBgmTrackList;
            public StoryTimelineTypes.StoryTimelineDebugTrackData DebugTrack;
            public StoryTimelineTypes.StoryTimelineWarpTrackData WarpTrack;
            public StoryTimelineTypes.StoryTimelineBgmVolumeTrackData BgmVolumeTrack;
            public StoryTimelineTypes.StoryTimelineBusParamTrackData BusParamTrack;
            public List<StoryTimelineTypes.StoryTimelineDspBgmVolumeTrackData> DspBgmVolumeTrackList;
            public List<StoryTimelineTypes.StoryTimelineLoopSeTrackData> LoopSeTrackList;
            public List<StoryTimelineTypes.StoryTimelineLoopSeVolumeTrackData> LoopSeVolumeTrackList;
            public StoryTimelineTypes.StoryTimelineLoopSeAisacTrackData LoopSeAisacTrack;
            public StoryTimelineTypes.StoryTimelineTrainingCuttTrackData TrainingCuttTrack;
            public StoryTimelineTypes.StoryTimelineSingleImageTrackData SingleImageTrack;
            public List<StoryTimelineTypes.StoryTimelineUIAnimationTrackData> UIAnimationTrackList;
            public StoryTimelineTypes.StoryTimelineCameraTransitionTrackData CameraTransitionTrack;
            public List<StoryTimelineTypes.StoryTimelineCameraTrackData> MultiCameraTrackList;
            public List<StoryTimelineTypes.StoryTimelineImageEffectTiltShiftTrackData> MultiCameraImageEffectTrackList;
            public StoryTimelineTypes.StoryTimelineMultiControlTrackData MultiControlTrack;
        }

        [Serializable]
        public partial class StoryTimelineBusParamTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCameraTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int TargetCamera;
        }

        [Serializable]
        public partial class StoryTimelineCameraTransitionTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaAddMotionTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaFaceAddMotionTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaFaceEarTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaFaceEffectTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaFaceEyeTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaFaceEyebrowTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaFaceMotionTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaFaceMouthTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaHeightMotionTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaLowerMotionTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaMotionTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaMouthTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaMoveEyeTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaNodeTransformTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaOverrideMotionTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaPropPuppetTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaPropTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaSpeedTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaTailMotionTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int CharaType;
            public int CharaId;
            public int MobId;
            public int DressId;
            public int DressColorId;
            public int HeadId;
            public int CharaDressColorSetId;
            public int ZekkenNumber;
            public string ZekkenName;
            public bool IsBoldFont;
            public int ZekkenColor;
            public int ZekkenFontColor;
            public int TrackSuitColor;
            public bool IsTrainingOverride;
            public bool IsTrainingDressOverride;
            public bool IsEventDressOverride;
            public bool IsSeasonDressOverride;
            public bool IsSwimsuitOverride;
            public bool IsSupportCharaOverride;
            public bool IsPropIdOverride;
            public bool DynamicCharaZekken;
            public StoryTimelineTypes.StoryTimelineCharaMotionTrackData StoryTimelineCharaMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaAddMotionTrackData StoryTimelineCharaAddMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaAddMotionTrackData StoryTimelineCharaAddSubMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaAddMotionTrackData StoryTimelineCharaAddSub2MotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaAddMotionTrackData StoryTimelineCharaAddSub3MotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaTailMotionTrackData StoryTimelineCharaTailMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaUpperMotionTrackData StoryTimelineCharaUpperMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaLowerMotionTrackData StoryTimelineCharaLowerMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaHeightMotionTrackData StoryTimelineCharaHeightMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaOverrideMotionTrackData StoryTimelineCharaRightOverrideMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaOverrideMotionTrackData StoryTimelineCharaLeftOverrideMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaOverrideMotionTrackData StoryTimelineCharaRightShoulderMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaOverrideMotionTrackData StoryTimelineCharaLeftShoulderMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaOverrideMotionTrackData StoryTimelineCharaHairOverrideMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaOverrideMotionTrackData StoryTimelineCharaBodyOverrideMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaFaceEyebrowTrackData StoryTimelineCharaFaceEyebrowTrackData;
            public StoryTimelineTypes.StoryTimelineCharaFaceEyeTrackData StoryTimelineCharaFaceEyeTrackData;
            public StoryTimelineTypes.StoryTimelineCharaFaceMouthTrackData StoryTimelineCharaFaceMouthTrackData;
            public StoryTimelineTypes.StoryTimelineCharaFaceEarTrackData StoryTimelineCharaFaceEarTrackData;
            public StoryTimelineTypes.StoryTimelineCharaFaceEffectTrackData StoryTimelineCharaFaceEffect1TrackData;
            public StoryTimelineTypes.StoryTimelineCharaFaceEffectTrackData StoryTimelineCharaFaceEffect2TrackData;
            public StoryTimelineTypes.StoryTimelineCharaFaceEffectTrackData StoryTimelineCharaFaceEffect3TrackData;
            public StoryTimelineTypes.StoryTimelineCharaFaceEffectTrackData StoryTimelineCharaFaceEffect4TrackData;
            public StoryTimelineTypes.StoryTimelineCharaFaceEffectTrackData StoryTimelineCharaFaceEffect5TrackData;
            public StoryTimelineTypes.StoryTimelineCharaMoveEyeTrackData StoryTimelineCharaMoveEyeTrackData;
            public StoryTimelineTypes.StoryTimelineCharaMouthTrackData StoryTimelineCharaMouthTrackData;
            public StoryTimelineTypes.StoryTimelineCharaFaceMotionTrackData StoryTimelineCharaFaceMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaFaceAddMotionTrackData StoryTimelineCharaFaceAddMotionTrackData;
            public StoryTimelineTypes.StoryTimelineCharaTurnTrackData StoryTimelineCharaTurnTrackData;
            public StoryTimelineTypes.StoryTimelineCharaPropTrackData StoryTimelineCharaPropTrackData;
            public StoryTimelineTypes.StoryTimelineCharaPropTrackData StoryTimelineCharaProp2TrackData;
            public StoryTimelineTypes.StoryTimelineCharaPropTrackData StoryTimelineCharaProp3TrackData;
            public StoryTimelineTypes.StoryTimelineCharaPropTrackData StoryTimelineCharaProp4TrackData;
            public StoryTimelineTypes.StoryTimelineCySpringResetTrackData StoryTimelineCySpringResetTrackData;
            public StoryTimelineTypes.StoryTimelineOffsetTransformTrackData StoryTimelineOffsetTransformTrackData;
            public StoryTimelineTypes.StoryTimelineCharacterEnvTrackData StoryTimelineCharacterEnvTrackData;
            public StoryTimelineTypes.StoryTimelineMotionSeVolumeTrackData StoryTimelineMotionSeVolumeTrackData;
            public StoryTimelineTypes.StoryTimelineMotionSeCameraRangeTrackData StoryTimelineMotionSeCameraRangeTrackData;
            public StoryTimelineTypes.StoryTimelinePartsTrackData StoryTimelinePartsTrackData;
            public StoryTimelineTypes.StoryTimelineCharaWindTrackData StoryTimelineCharaWindTrackData;
            public StoryTimelineTypes.StoryTimelineCharaSpeedTrackData StoryTimelineCharaSpeedTrackData;
            // Keep JP constructor defaults when loading tracks authored before these flags.
            public bool IsShowZekkenNumber = true;
            public bool IsShowZekkenText = true;
            public bool IsReuseCharaObjectEnabled;
            public StoryTimelineTypes.StoryTimelineCharaPropPuppetTrackData StoryTimelineCharaPropPuppetTrackData;
            public StoryTimelineTypes.StoryTimelineCharaPropPuppetTrackData StoryTimelineCharaPropPuppet2TrackData;
            public StoryTimelineTypes.StoryTimelineCharaPropPuppetTrackData StoryTimelineCharaPropPuppet3TrackData;
            public StoryTimelineTypes.StoryTimelineCharaPropPuppetTrackData StoryTimelineCharaPropPuppet4TrackData;
            public bool IsHomeMyPageCharaOverride;
            public int FaceKindId;
            public int HairKindId;
            public int BustType;
            public int SkinType;
            public int BodySize;
            public bool IsUseHeightValue;
            public float HeightValueMeter;
            public StoryTimelineTypes.StoryTimelineAudienceColorData ColorData;
            public StoryTimelineTypes.StoryTimelineCharaNodeTransformTrackData StoryTimelineCharaNodeTransformTrackData;
        }

        [Serializable]
        public partial class StoryTimelineCharaTurnTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaUpperMotionTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharaWindTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCharacterEnvTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineCySpringResetTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineDebugTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineDspBgmTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineDspBgmVolumeTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineEnvVolumeTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineFaceCutoutTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public bool EnableFaceCutout;
            public StoryTimelineTypes.StoryTimelineCharaTrackData CharaTrack;
        }

        [Serializable]
        public partial class StoryTimelineIKData
        {
            public bool IsEnable;
            public bool IsLocal;
            public bool IsUseAnimationBlendAlpha;
            public float StartValue;
            public float EndValue;
        }

        [Serializable]
        public partial class StoryTimelineImageEffectChromaticAberrationTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int TargetCamera;
        }

        [Serializable]
        public partial class StoryTimelineImageEffectColorCorrectionTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int TargetCamera;
        }

        [Serializable]
        public partial class StoryTimelineImageEffectDiffusionBloomTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int TargetCamera;
        }

        [Serializable]
        public partial class StoryTimelineImageEffectDofTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public bool UseWithSimpleCamera;
            public int TargetCamera;
        }

        [Serializable]
        public partial class StoryTimelineImageEffectExposureTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int TargetCamera;
        }

        [Serializable]
        public partial class StoryTimelineImageEffectFluctuationTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int TargetCamera;
        }

        [Serializable]
        public partial class StoryTimelineImageEffectLensDistortionTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int TargetCamera;
        }

        [Serializable]
        public partial class StoryTimelineImageEffectOverlayTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int TargetCamera;
        }

        [Serializable]
        public partial class StoryTimelineImageEffectRadialBlurTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int TargetCamera;
        }

        [Serializable]
        public partial class StoryTimelineImageEffectTiltShiftTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public StoryTimelineTypes.StoryTimelineImageEffectRadialBlurTrackData StoryTimelineImageEffectRadialBlurTrackData;
            public StoryTimelineTypes.StoryTimelineImageEffectDofTrackData StoryTimelineImageEffectDofTrackData;
            public StoryTimelineTypes.StoryTimelineImageEffectDiffusionBloomTrackData StoryTimelineImageEffectDiffusionBloomTrackData;
            public StoryTimelineTypes.StoryTimelineImageEffectOverlayTrackData StoryTimelineImageEffectOverlayTrackData;
            public StoryTimelineTypes.StoryTimelineImageEffectColorCorrectionTrackData StoryTimelineImageEffectColorCorrectionTrackData;
            public StoryTimelineTypes.StoryTimelineImageEffectLensDistortionTrackData StoryTimelineImageEffectLensDistortionTrackData;
            public StoryTimelineTypes.StoryTimelineImageEffectFluctuationTrackData StoryTimelineImageEffectFluctuationTrackData;
            public StoryTimelineTypes.StoryTimelineImageEffectChromaticAberrationTrackData StoryTimelineImageEffectChromaticAberrationTrackData;
            public StoryTimelineTypes.StoryTimelineImageEffectToneCurveTrackData StoryTimelineImageEffectToneCurveTrackData;
            public StoryTimelineTypes.StoryTimelineImageEffectExposureTrackData StoryTimelineImageEffectExposureTrackData;
            public int TargetCamera;
        }

        [Serializable]
        public partial class StoryTimelineImageEffectToneCurveTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int TargetCamera;
        }

        [Serializable]
        public partial class StoryTimelineLiveStreamingTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public bool EnableLiveStreaming;
        }

        [Serializable]
        public partial class StoryTimelineLoopSeAisacTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineLoopSeTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineLoopSeVolumeTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineMotionSeCameraRangeTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineMotionSeVolumeTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineMultiControlTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int Category;
        }

        [Serializable]
        public partial class StoryTimelineObjectControlTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public int Category;
            public int RefType;
            public int EventStoryId;
            public int ObjectId;
            public bool HideEventStoryEffectHighSpeed;
            public bool IsRain;
            public bool IsSpotLight;
            public bool SetUILayer;
            public int OrderInLayer;
            public int ScenarioId;
        }

        [Serializable]
        public partial class StoryTimelineOffsetTransformTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelinePartsTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelinePropColorOverrideData
        {
            public StoryTimelineTypes.StoryTimelinePropFillColorData FillColorData;
            public StoryTimelineTypes.StoryTimelinePropOutlineData OutlineData;
        }

        [Serializable]
        public partial class StoryTimelinePropFillColorData
        {
            public bool IsValid;
            public bool IsInterpolate;
            public Color FillColor;
            public Color FillColorEnd;
        }

        [Serializable]
        public partial class StoryTimelinePropOutlineData
        {
            public bool IsValid;
            public bool IsInterpolate;
            public float OutlineWidth;
            public Color OutlineColor;
            public float OutlineWidthEnd;
            public Color OutlineColorEnd;
        }

        [Serializable]
        public partial class StoryTimelineScreenEffectTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineScreenNoiseEffectData
        {
            public float Seed;
            public bool FadeIn;
            public int FadeInTime;
            public AnimationCurve FadeInCurve;
            public bool FadeOut;
            public int FadeOutTime;
            public AnimationCurve FadeOutCurve;
            public bool UseRollPos;
            public float RollPosX_MinValue;
            public float RollPosX_MaxValue;
            public float RollPosY_MinValue;
            public float RollPosY_MaxValue;
            public bool UseNoiseRange;
            public float NoiseRangeMinValue;
            public float NoiseRangeMaxValue;
            public float NoisePowerValue;
            public bool UseScanLineSize;
            public float ScanLineSizeMinValue;
            public float ScanLineSizeMaxValue;
            public bool UseScanBlurSize;
            public float ScanlineBlurSizeXMinValue;
            public float ScanlineBlurSizeXMaxValue;
            public float ScanlineBlurSizeYMinValue;
            public float ScanlineBlurSizeYMaxValue;
            public bool UseSaturation;
            public float SaturationMinValue;
            public float SaturationMaxValue;
            public bool UseAberrationPower;
            public float AberrationPowerMinValue;
            public float AberrationPowerMaxValue;
            public Vector2 ROffsetValue;
            public Vector2 GOffsetValue;
            public Vector2 BOffsetValue;
            public int ChromaticAberrationType;
            public bool UseDiffusionContrast;
            public float DiffusionContrastMinValue;
            public float DiffusionContrastMaxValue;
        }

        [Serializable]
        public partial class StoryTimelineSeTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineSingleImageOffsetTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineSingleImageScaleTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineSingleImageTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            [SerializeField] public StoryTimelineTypes.StoryTimelineSingleImageScaleTrackData _scaleTrack;
            [SerializeField] public StoryTimelineTypes.StoryTimelineSingleImageOffsetTrackData _offsetTrack;
        }

        [Serializable]
        public partial class StoryTimelineStillAlphaTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineStillAnimationTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineStillCameraTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineStillCharaSkinTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineStillEyeTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineStillMouthTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineStillObjectControlTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineStillSkinTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineStillTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
            public List<StoryTimelineTypes.StoryTimelineStillAnimationTrackData> StillAnimationTrackArray;
            public StoryTimelineTypes.StoryTimelineStillSkinTrackData StoryTimelineStillSkinTrackData;
            public List<StoryTimelineTypes.StoryTimelineStillObjectControlTrackData> StillObjectControlTrackArray;
            public List<StoryTimelineTypes.StillCharaTrackContainer> StillCharaTrackArray;
            public StoryTimelineTypes.StoryTimelineStillCameraTrackData StoryTimelineStillCameraTrackData;
        }

        [Serializable]
        public partial class StoryTimelineTextTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineTrainingCuttTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineUIAnimationTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineWarpTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class StoryTimelineWipeTrackData
        {
            public int GroupIndex;
            public List<StoryTimelineClipData> ClipList;
            public bool Enable;
        }

        [Serializable]
        public partial class TimelineCharaPartsData
        {
            [SerializeField] public string _rendererName;
            [SerializeField] public int _rendererHash;
            public bool IsVisible;
        }

        [Serializable]
        public partial class TimelineKeyCharacterColorData
        {
            [SerializeField] public int _frame;
            [SerializeField] public int _attribute;
            [SerializeField] public List<StoryTimelineTypes.InterpolateParameter> _params;
            public StoryTimelineTypes.KeyVector3 LightDir;
            public StoryTimelineTypes.KeyColor RimColor;
            public StoryTimelineTypes.KeyFloatSlider RimStep;
            public StoryTimelineTypes.KeyFloatSlider RimFeather;
            public StoryTimelineTypes.KeyFloatSlider RimSpecRate;
            public StoryTimelineTypes.KeyFloat GlobalRimShadowRate;
            public StoryTimelineTypes.KeyBool CameraFollow;
            public StoryTimelineTypes.KeyFloat RimHorizonOffset;
            public StoryTimelineTypes.KeyFloat RimVerticalOffset;
            public StoryTimelineTypes.KeyFloat RimHorizonOffset2;
            public StoryTimelineTypes.KeyFloat RimVerticalOffset2;
            public StoryTimelineTypes.KeyColor RimColor2;
            public StoryTimelineTypes.KeyFloatSlider RimStep2;
            public StoryTimelineTypes.KeyFloatSlider RimFeather2;
            public StoryTimelineTypes.KeyFloatSlider RimSpecRate2;
            public StoryTimelineTypes.KeyFloat GlobalRimShadowRate2;
            public StoryTimelineTypes.KeyColor CharaColor;
            public StoryTimelineTypes.KeyFloat ColorPower;
            public StoryTimelineTypes.KeyFloatSlider ToonFeather;
            public StoryTimelineTypes.KeyFloatSlider ToonStep;
            public StoryTimelineTypes.KeyColor ToonDarkColor;
            public StoryTimelineTypes.KeyColor ToonBrightColor;
            public StoryTimelineTypes.KeyFloat VertexColorToonPower;
            public StoryTimelineTypes.KeyFloatSlider EnvRate;
            public StoryTimelineTypes.KeyFloatSlider EnvBias;
            public StoryTimelineTypes.KeyFloatSlider Silhouette;
            public StoryTimelineTypes.KeyFloatSlider Saturation;
            public StoryTimelineTypes.KeyFloat OutlineWidthPower;
            public StoryTimelineTypes.KeyColor OutlineColor;
            public StoryTimelineTypes.KeyEnum OutlineColorBlendType;
            public StoryTimelineTypes.KeyColor SpecularColor;
            public StoryTimelineTypes.KeyBool RestoreSpecularColor;
            public StoryTimelineTypes.KeyFloat SpecularPower;
            public StoryTimelineTypes.KeyBool RestoreSpecularPower;
            public StoryTimelineTypes.KeyFloatSlider CheekPretenseThreshold;
            public StoryTimelineTypes.KeyFloatSlider NosePretenseThreshold;
            public StoryTimelineTypes.KeyFloatSlider CylinderBlend;
            public StoryTimelineTypes.KeyFloatSlider HairNormalBlend;
            public StoryTimelineTypes.KeyEnum UseOriginalDirectionalLight;
            public StoryTimelineTypes.KeyVector3 OriginalDirectionalLightDir;
            public StoryTimelineTypes.KeyFloatSlider EyeToonStep;
            public StoryTimelineTypes.KeyFloatSlider EyeToonFeather;
            public StoryTimelineTypes.KeyFloatSlider EyeSilhouette;
            public StoryTimelineTypes.KeyFloatSlider EyeSaturation;
            public StoryTimelineTypes.KeyColor CharacterShadowColor;
            public StoryTimelineTypes.KeyFloatSlider EmissiveScrollTimeScale;
            public StoryTimelineTypes.KeyFloatSlider EmissiveScrollEnergyScale;
            public StoryTimelineTypes.KeyFloatSlider EmissiveIntensity;
            public StoryTimelineTypes.KeyFloatSlider EmissiveRimPower;
            public StoryTimelineTypes.KeyFloatSlider EmissiveRimIntensity;
            public StoryTimelineTypes.KeyBool IsEmissiveCenter;
            public StoryTimelineTypes.KeyBool IsUseModelGradient;
            public StoryTimelineTypes.KeyEnum GradientInputMode;
            public StoryTimelineTypes.KeyVector3 GradientStartWorldPosition;
            public StoryTimelineTypes.KeyVector3 GradientEndWorldPosition;
            public StoryTimelineTypes.KeyColor GradientTopColor;
            public StoryTimelineTypes.KeyColor GradientBottomColor;
            public StoryTimelineTypes.KeyString GradientStartNodeName;
            public StoryTimelineTypes.KeyVector3 GradientStartNodeOffset;
            public StoryTimelineTypes.KeyString GradientEndNodeName;
            public StoryTimelineTypes.KeyVector3 GradientEndNodeOffset;
            public StoryTimelineTypes.KeyFloat GradientScale;
            public StoryTimelineTypes.KeyFloat GradientOffset;
            public StoryTimelineTypes.KeyFloatSlider GradientBlendAlpha;
            public StoryTimelineTypes.KeyEnum GradientBlendMode;
            public StoryTimelineTypes.KeyBool IsGradientScreenMode;
            public StoryTimelineTypes.KeyBool IsGradientOutline;
        }

        [Serializable]
        public partial class ViewportSize
        {
            public Vector2 Size;
            public Vector2 CoreSize;
        }

    }
}
