using UnityEngine;

namespace Gallop.CutIn.Cutt
{
    public sealed class CutInTimelineData : ScriptableObject
    {
        public SetCuttSetting SetCuttSettings;
        [System.Serializable]
        public class SetCuttSetting
        {
            public CharaTypeIdentifier _cutInCharaTypeIdentifier;
        }

        [System.Serializable]
        public class CharaTypeIdentifier
        {
            public int _targetScene, _targetCut;
        }

        public float _timeLength;
        public int _footSmokeType;
        [SerializeField] private bool _isNewCutEndFormat;
        internal float TrainingGroupEndTime => _isNewCutEndFormat ? StoryEndTime : Mathf.Floor(_timeLength * 30f) / 30f;
        internal float StoryEndTime
        {
            get
            {
                float frames = _timeLength * 30f;
                return (_isNewCutEndFormat && Mathf.Approximately(frames, Mathf.Round(frames))
                    ? Mathf.Round(frames) : Mathf.Ceil(frames)) / 30f;
            }
        }
        public float maxForcalSize;
        public CutInTimelineWorkSheet[] _worksheetList;
        public Vector3 _backgroundPosOffset;
        public Vector3 _backgroundRotationOffset;
        public MonitorCameraSettings _monitorCameraSettings;

        [System.Serializable]
        public class MonitorCameraSettings
        {
            public bool IsUseCustomResolution, UseMSAA_MonitorCamera;
            public Vector2Int TextureCustomResolution;
        }
    }
}
