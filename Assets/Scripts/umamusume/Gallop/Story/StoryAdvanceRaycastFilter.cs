using UnityEngine;
using UnityEngine.EventSystems;

namespace Gallop
{
    public sealed class StoryAdvanceRaycastFilter : MonoBehaviour, ICanvasRaycastFilter,
        IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        internal RectTransform HeartButton;
        private PointerEventData press;
        private double nextTap;

        public void OnPointerDown(PointerEventData data)
        {
            if (press != null || data.button != PointerEventData.InputButton.Left) return;
            press = data;
            nextTap = Time.unscaledTimeAsDouble + .4; // ButtonCommon.LongTapTime
        }

        public void OnPointerUp(PointerEventData data)
        {
            if (press == data) press = null;
        }

        public void OnPointerExit(PointerEventData data)
        {
            if (press == data) CancelPress();
        }

        internal bool RepeatDue(double now)
        {
            if (press == null || now < nextTap) return false;
            // Consume the release click and issue at most one tap per rendered frame.
            // JP OnClickedStoryScene blocks the next touch for four story frames.
            press.eligibleForClick = false;
            nextTap = now + 4 * StoryTimelinePlayback.FrameDuration;
            return true;
        }

        internal void CancelPress()
        {
            if (press != null) press.eligibleForClick = false;
            press = null;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) CancelPress();
        }

        private void OnDisable() => CancelPress();

        public bool IsRaycastLocationValid(Vector2 position, Camera eventCamera) =>
            !HeartButton || !HeartButton.gameObject.activeInHierarchy ||
            !RectTransformUtility.RectangleContainsScreenPoint(HeartButton, position, eventCamera);
    }
}
