using System;
using UnityEngine;

namespace Gallop
{
    public sealed class AttachmentTextureSwapSetting : ScriptableObject
    {
        public Data[] DataArray;

        [Serializable]
        public sealed class Data
        {
            public int CharaId;
            public Detail[] DetailArray;

            [Serializable]
            public sealed class Detail
            {
                public int ColorId;
                public bool IsHide;
                public string SwapName;
            }
        }
    }
}
