using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineStillObjectControlClipData : StoryTimelineClipData
    {
        public int Operation;
        public string TargetObjectName;

        internal void Apply(Transform spineRoot)
        {
            if (!spineRoot || string.IsNullOrEmpty(TargetObjectName)) return;
            var target = spineRoot.Find(TargetObjectName);
            if (!target) return;
            switch (Operation)
            {
                case 1:
                case 2:
                    var system = target.GetComponentInChildren<ParticleSystem>(true);
                    if (!system) return;
                    if (Operation == 1) system.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    else system.Play(true);
                    break;
                case 3:
                case 4:
                    target.gameObject.SetActive(Operation == 4);
                    break;
            }
        }
    }
}
