using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineTextClipData : StoryTimelineClipData
    {
        public int CharaId;
        public string SubCharaId;
        public int SubIconId;
        public string VoiceSheetId;
        public int CueId;
        public bool UseVoiceSelector;
        public string Name;
        public string Text;
        public int Size;
        public bool IsCustomFontStyle;
        public int OutlineSizeType;
        public int GradientColorType;
        public int OutlineColorType;
        public int NextBlock;
        public int DifferenceType;
        public int DifferenceFlag;
        public bool IsTypewriteAnimation;
        public int WaitFrame;
        public int VoiceLength;
        public float Pan3dAngle;
        public int Type;
        public int IconMode;
        public int GainTypeOnExitLoop;
        public List<StoryTimelineTypes.ChoiceData> ChoiceDataList;
        public StoryTimelineTypes.LoopCountSetting LoopCountSettingData;
        public List<StoryTimelineTypes.ColorTextInfo> ColorTextInfoList;
        public List<StoryTimelineTypes.AdditionalGradient> AdditionalGradientList;
        public int FeaturesFlag;
        public bool EnableClipEndSpace;
        public bool IsOverrideTypewriteSecond;
        public float OverrideTypewriteSecond;
        public float SingleChoiceAutoSelectDuration;
        public bool ShowChoiceTextToComment;
        public string TalkerPosition;
        public string ForceCharaIconId;
        public string VoiceSubSheetId;
        public string VoiceSelector;
        public int PartVoiceOverrideType;

        internal bool VoiceOnly => (FeaturesFlag & (1 << 17)) != 0;
        internal bool IgnoreTypewrite => !VoiceOnly && (FeaturesFlag & (1 << 2)) != 0;
        internal bool DefersChoice => Type == 2;
        internal bool UsesDeferredChoice => (DifferenceFlag & (1 << 12)) != 0;
        internal bool UsesHomeVoice => (FeaturesFlag & (1 << 16)) != 0 && PartVoiceOverrideType == 1;

        // JP AdjustClipLengthRuntimeIfNeed leaves short replacements and their
        // authored wait intact. Longer cues compete with the typewriter duration.
        internal void AdjustVoiceLength(int milliseconds, int charactersPerSecond)
        {
            int frames = Mathf.CeilToInt(milliseconds * .001f * StoryTimelinePlayback.FramesPerSecond);
            if (frames + 12 <= ClipLength) return;
            const float frame = .0333333f;
            int typewrite = IsOverrideTypewriteSecond ? (int)(OverrideTypewriteSecond / frame) :
                charactersPerSecond > 0 ? (int)((Text?.Length ?? 0) / (charactersPerSecond * frame)) : 0;
            VoiceLength = frames;
            WaitFrame = frames + 12 > typewrite + 45 ? 12 : 45;
            ClipLength = (WaitFrame == 12 ? frames : typewrite) + WaitFrame;
        }

        internal (string Name, string Label) VoiceSelection(int playbackFlags)
        {
            // JP InitVoiceSelector fills a missing name only. Explicit names survive
            // regardless of the initialization flag.
            string name = VoiceSelector;
            if (UseVoiceSelector && string.IsNullOrEmpty(name)) name = "Trainer_Selector";
            if (string.IsNullOrEmpty(name)) return default;
            int flags = DifferenceFlag;
            if (name != "Second_Voice" && UsesHomeVoice && (playbackFlags & 6) != 0)
                flags = playbackFlags;
            if ((flags & 2) != 0) return (name, "man");
            if ((flags & 4) != 0) return (name, "female");
            return name == "Second_Voice" ? (name, "second") : default;
        }
    }
}
