using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryTimelineObjectControlClipData : StoryTimelineClipData
    {
        public bool IsShowObject;
        public bool IsNeedPlayPartilce;
        public Vector3 Position;
        public Vector3 Rotation;
        public Vector3 Scale;
        public bool IsWorld;
        public bool IsAttachChara;
        public int CharaId;
        public string AttachNode;
        public bool IsAttachProp;
        public int AttachPropIdAndSubId;
        public string PropAttachNode;
        public bool ShowParticleWithLayeredBg;
        public int EventStoryId;
        public int ScenarioId;
        public int ObjectId;
        public bool IsFollow;
        public int FollowCharaId;
        public Color SpotlightColor;
        public bool UseSpotLightColorList;
        public List<string> SpotlightRendererTargetPathList;
        public List<Color> SpotlightRendererTargetColorList;
        public bool IsAutoPlaySe;
        public float Volume;
        public float Pan3dAngle;
        public bool IsOverrideLayer;
        public int OverrideLayerIndex;
        public int OverrideOrderInLayer;
        public bool IsSimulate;
        public bool IsSimulateFixedTimeStep;
        public bool IsDrawEffectAfterPostProcess;
    }
}
