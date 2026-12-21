using UnityEngine;

namespace Gallop
{
    public sealed class LiveStreamingSubscriberCounterModel : MonoBehaviour
    {
        [SerializeField] private GameObject _rootObj;
        [SerializeField] private GameObject[] _countTextRootObjArray;
        [SerializeField] private CountupModifier[] _countUpModifierArray;
        [SerializeField] private TweenAnimationTimelineComponent[] _tweenAnimationTimelineComponentArray;
        private TweenAnimationTimelineComponent visibleTween;

        internal void SetVisible(bool visible) => _rootObj.SetActive(visible);

        internal void Apply(StoryTimelineLiveStreamingClipData key, int target, float duration)
        {
            for (int index = 0; index < _countTextRootObjArray.Length; index++)
                _countTextRootObjArray[index].SetActive(index == key.SubscriberCountAnimationIndex);
            TweenAnimationTimelineComponent next = null;
            foreach (var timeline in _tweenAnimationTimelineComponentArray)
                if (timeline && timeline.isActiveAndEnabled) next = timeline;
            if (next && next != visibleTween) next.ShowSubscriber();
            visibleTween = next;
            foreach (var counter in _countUpModifierArray)
            {
                if (key.UseStartValueForViewerCountAnimation)
                    counter.SetCount(key.StartValueForViewerCountAnimation, 0f);
                counter.SetCount(target, key.UseViewerCountAnimation && counter.isActiveAndEnabled ? duration : 0f);
            }
        }

        internal void Advance(float delta)
        {
            if (visibleTween) visibleTween.AdvanceSubscriber(delta);
            foreach (var counter in _countUpModifierArray)
                if (counter.isActiveAndEnabled) counter.Advance(delta);
        }
    }
}
