using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryEnvParam : ScriptableObject
    {
        public ImageEffect.DofDiffusionBloomOverlayParam DofDiffusionBloomOverlayParam;
        public StoryTimelineTypes.TimelineKeyCharacterColorData CharacterColorData;
        public StoryTimelineTypes.DirectionalLightParam DirectionalLightParam;
        [SerializeField] private int _bgId;
        [SerializeField] private int _bgSubId;
        public bool IsTreeSunbeams;
        public int AdditiveBgId;
        public Color TreeSunbeamsColor;

        internal bool HasSameBackground(StoryEnvParam other) => other && _bgId == other._bgId && _bgSubId == other._bgSubId &&
            IsTreeSunbeams == other.IsTreeSunbeams && AdditiveBgId == other.AdditiveBgId && TreeSunbeamsColor == other.TreeSunbeamsColor;
    }
}
