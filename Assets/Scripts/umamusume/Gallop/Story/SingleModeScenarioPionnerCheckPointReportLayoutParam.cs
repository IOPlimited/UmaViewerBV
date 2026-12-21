using System;
using UnityEngine;

namespace Gallop
{
    public sealed class SingleModeScenarioPionnerCheckPointReportLayoutParam : ScriptableObject
    {
        [Serializable] public class RectTransformInfo
        {
            public Vector2 AnchorMin, AnchorMax;
            public Vector3 AnchorPos;
            public Vector2 SizeDelta;
            public Vector3 Scale;
        }

        [Serializable] public class ImageCommonInfo
        {
            public string TextureName;
            public bool IsSprite, IsSliced;
        }

        [Serializable] public class ReportDecorationUIInfo
        {
            public int Order;
            public RectTransformInfo RectInfo;
            public ImageCommonInfo ImageInfo;
        }

        [Serializable] public class ReportLayoutInfo
        {
            public Vector2Int PropTextureResolution;
            public RectTransformInfo TrainingPhotoRectInfo1, TrainingPhotoRectInfo2;
            public RectTransformInfo ReportMainContentUIInfo1, ReportMainContentUIInfo2;
            public ReportDecorationUIInfo[] ReportDecorationUIInfoArray;
        }

        [Serializable] public class ReportTitleLayoutInfo
        {
            public Vector2Int PropTextureResolution;
            public RectTransformInfo ReportTitleContentUIInfo, TrainingPhotoRectInfo1;
            public ReportDecorationUIInfo[] ReportDecorationUIInfoArray;
        }

        public ReportLayoutInfo _reportLayoutInfo;
        public ReportTitleLayoutInfo _reportTitleLayoutInfo;
    }
}
