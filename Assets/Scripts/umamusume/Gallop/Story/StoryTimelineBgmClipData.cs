namespace Gallop
{
    public partial class StoryTimelineBgmClipData : StoryTimelineBgmClipDataBase { }

    public abstract class StoryTimelineBgmClipDataBase : StoryTimelineClipData
    {
        public string CueName;
        public string CueSheetName;
        public float FadeInTime;
        public float FadeOutTime;
        public bool IsPlay;
        public bool IgnoreAutoCrossFade;
        public bool ForceIgnoreAutoCrossFade;
        public bool IsPlaySingleModeBgm;
        public int FadeCurveId;
        public float BgmStartTimeOffset;
        public bool IsChangeSelectorEnabled;
        public int SelectorLabel;

        // Gallery resolves training requests to BGM_SINGLE_MODE_DEFAULT_TURN (100000009).
        private const string DefaultTurn = "snd_bgm_GM034";
        internal string Cue => IsPlaySingleModeBgm ? DefaultTurn : CueName;
        internal string Sheet => IsPlaySingleModeBgm ? DefaultTurn :
            this is StoryTimelineBgmClipData && string.IsNullOrEmpty(CueSheetName) ? CueName : CueSheetName;
    }
}
