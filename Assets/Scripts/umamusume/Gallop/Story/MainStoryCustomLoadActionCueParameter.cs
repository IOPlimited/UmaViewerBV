using UnityEngine;

namespace Gallop
{
    public sealed class MainStoryCustomLoadActionCueParameter : ScriptableObject
    {
        [SerializeField] private long _startMarker;
        public long StartMarker => _startMarker;
    }
}
