using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryCameraSettingPreset : ScriptableObject
    {
        public const string ResourcePath = "story/setting/data/ast_camera_setting_preset";
        public List<CameraSettingPresetData> PresetList = new List<CameraSettingPresetData>();

        [Serializable]
        public sealed class CameraSettingPresetData
        {
            public string Description;
            public Vector3 CameraPos;
            public float Fov;
            public int CameraPresetType;
            public Vector3 LookAtPosOffset;
            public Vector3 BgOffsetPos;
            public bool IsDataFix;
            public bool IsOverrideCharaEnvPreset;
            public Vector3 LightDir;
            public int UseOriginalDirectionalLight;
            public Vector3 OriginalDirectionalLightDir;
            public int CameraPositionOriginIndex;
            public bool IsCharaHeightOffset;
            public Vector3 LookAtPos;
            public Vector3 CameraRot;
        }
    }
}
