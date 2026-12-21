using System.Collections.Generic;
using UnityEngine;

namespace Gallop.StoryStill
{
    public sealed class StoryStillPlayer : MonoBehaviour
    {
        [SerializeField] private List<StoryStillSpineController> SpineList;
        public IReadOnlyList<StoryStillSpineController> Spines => SpineList;
    }
}
