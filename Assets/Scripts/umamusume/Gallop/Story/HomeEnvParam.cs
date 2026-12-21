using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public sealed class HomeEnvParam : ScriptableObject
    {
        public Color _lightmapDensityColor;
        public float _lightmapDensity, _lightmapMinDensity;
        public Vector3 _LightRotation;
        public Color _lightProbeColor, _characterRimColor;
        public float _characterRimStep, _characterRimFeather, _characterRimSpecRate, _skydomeRotationAngle;
        public int _mainEventId, _mainEnvId, _additionEventId, _additionEnvId;
        public int _middleEventId, _middleEnvId, _skyEventId, _skyEnvId;
        [Serializable]
        public sealed class SwapTexture { public string materialName, textureName; }
        public SwapTexture[] _swapTextures;

        private const string Hall = "3d/env/home/home10001/";
        internal IEnumerable<string> Parts()
        {
            yield return $"{Hall}main/pfb_env_home10001_main{_mainEventId:D3}_{_mainEnvId:D3}";
            yield return $"{Hall}addition/pfb_env_home10001_add{_additionEventId:D3}_{_additionEnvId:D3}";
            yield return $"{Hall}middle/pfb_env_home10001_mid{_middleEventId:D3}_{_middleEnvId:D3}";
            yield return $"{Hall}sky/pfb_env_home10001_sky{_skyEventId:D3}_{_skyEnvId:D3}";
        }

        internal static string TexturePath(SwapTexture swap)
        {
            string dir = swap.materialName.StartsWith("material_main_") ? "main" :
                swap.materialName.StartsWith("material_mid_") ? "middle" : "sky";
            return Hall + dir + "/textures/" + swap.textureName;
        }
    }
}
