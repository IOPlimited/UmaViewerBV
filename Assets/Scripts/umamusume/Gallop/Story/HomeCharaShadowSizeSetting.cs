using UnityEngine;

namespace Gallop
{
    public sealed class HomeCharaShadowSizeSetting : ScriptableObject
    {
        internal const string Path = "3d/extensions/homecharashadowsizesetting";
        [System.Serializable]
        public sealed class ShadowSizeData
        {
            public int CharaId, DressId;
            public float ShadowFov;
        }
        public ShadowSizeData[] _dataList;

        internal float FieldOfView(int character, int dress)
        {
            foreach (var entry in _dataList)
                if (entry.CharaId == character && entry.DressId == dress) return entry.ShadowFov;
            return 20f;
        }
    }
}
