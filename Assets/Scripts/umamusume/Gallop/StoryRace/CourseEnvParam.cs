using UnityEngine;

namespace Gallop
{
    // The course's character probes are independent of its lightmap colors.
    public sealed class CourseEnvParam : ScriptableObject
    {
        public TrainingEnvParam.LightmapSettings GlobalLightMapParam;
        public StoryTimelineTypes.DirectionalLightParam DirectionalLightParam;
        public Color characterTurfShadow;
        public Color characterDirtShadow;
        public int courseStartGateReourceId;
        public int audienceTextureId;
        public int audiencePrefabId;
        public bool IsUseCar;
        public int CarPrefabId;
        public int treeResourceId;
        public int lightProbeId;
        public string courseEffectName;
        public Vector3 courseEffectOffset;
        public string courseAttachEffectName;
        public string CourseAttachEffectNameOnlyRace;
    }
}
