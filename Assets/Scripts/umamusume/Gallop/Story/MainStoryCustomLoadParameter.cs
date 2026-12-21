using UnityEngine;

namespace Gallop
{
    public sealed class MainStoryCustomLoadParameter : GallopImageEffectParameter
    {
        [SerializeField] internal float _emissiveIntensity;
        [SerializeField] internal StoryTimelineTypes.KeyVector3 _cameraPosition;
        [SerializeField] internal StoryTimelineTypes.KeyVector3 _cameraRotation;
        [SerializeField] internal StoryTimelineTypes.KeyFloat _cameraFov;
    }
}
