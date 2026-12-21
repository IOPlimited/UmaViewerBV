using UnityEngine;

namespace Gallop
{
    public sealed class TimelineLiveStreamingController : MonoBehaviour
    {
        [SerializeField] private RectTransform[] _settingParentRectTransformArray;
        [SerializeField] private GameObject[] _stampParticleObjArray;
        internal GameObject[] StampPrefabs => _stampParticleObjArray;
        [SerializeField] private GameObject[] _tapFlashObjArray;
        internal GameObject[] TapPrefabs => _tapFlashObjArray;
        private bool portraitLayout;
        private const float PortraitScale = 9f / 16f;

        // Same order as the rich filter prefab's settings array.
        private static readonly Vector2[] PortraitOffsets =
        {
            new Vector2(24, -24), new Vector2(76, -29), new Vector2(-146, -24), new Vector2(-62, -24),
            new Vector2(21, 56.5f), new Vector2(24, 47.5f), new Vector2(-24, 22.5f), new Vector2(-187, -9)
        };

        internal void ApplyPortraitLayout()
        {
            portraitLayout = true;
            UpdatePortraitLayout();
        }

        private void OnRectTransformDimensionsChange()
        {
            if (portraitLayout) UpdatePortraitLayout();
        }

        private void UpdatePortraitLayout()
        {
            var rect = ((RectTransform)transform).rect;
            float bottom = rect.height - rect.width * PortraitScale;
            for (int i = 0; i < _settingParentRectTransformArray.Length; i++)
            {
                var target = _settingParentRectTransformArray[i];
                var position = PortraitOffsets[i];
                if (i >= 4 && i <= 6) position.y += bottom;
                target.localScale = new Vector3(PortraitScale, PortraitScale, 1f);
                target.anchoredPosition = position;
            }
        }
    }
}
