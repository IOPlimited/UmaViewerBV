using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaClipData : StoryTimelineClipData
    {
        public string Position;
        public bool IsFadeIn;
        public bool ShowImmediately;
        public bool IsPositionChangeOnly;
        public bool IsWet;
        public bool IsWetHead;
        public bool IsWetBody;
        public bool IsWetTail;
        public bool IsWetAttachment;
        public bool IsDirt;
        public bool IsDirtAdjust;
        public float DirtEnergyR;
        public float DirtEnergyG;
        public float DirtEnergyB;
        public Color DirtColor;
        public Color DirtRimSpecularColor;
        public Color DirtToonColor;
        public bool IsSameCharacterOverrideDress;
        public bool UsePastRace;
        public int PastRaceId;
        public int TempOverrideCase;
        public bool IsOverrideZekken;
        public int ZekkenNumber;
        public string ZekkenName;
        public bool IsBoldFont;
        public int ZekkenColor;
        public int ZekkenFontColor;
        public bool IsOverrideTrackSuitColor;
        public int TrackSuitColor;
        public bool IsColorSetIdOverride;
        public int CharaDressColorSetIdOverride;
        public bool IsOverrideHeadId;
        public int HeadId;
        public bool ForceResetCharaParentTransform;
        public bool LongWarmingUpCySpring;
        public bool ResetCharaParentTransformToOriginal;
        // Older bundles omit both flags. JP defaults to printing the number and name.
        public bool IsShowZekkenNumber = true;
        public bool IsShowZekkenText = true;
    }
}
