using Gallop.ImageEffect;
using Gallop.RenderPipeline;
using UnityEngine;

namespace Gallop
{
    /// <summary>Timeline adapter. Rendering is owned by the Gallop renderer feature,
    /// not by an additional URP Bloom volume (which would apply bloom twice).</summary>
    [DisallowMultipleComponent]
    public class GallopImageEffect : MonoBehaviour
    {
        [SerializeField] private DofDiffusionBloomOverlayParam _dofDiffusionBloomOverlayParam =
            new DofDiffusionBloomOverlayParam();

        public DofDiffusionBloomOverlayParam DofDiffusionBloomOverlayParam => _dofDiffusionBloomOverlayParam;
        public bool IsInitialized { get; private set; }
        private CameraData _cameraData;
        public PostImageEffectFeature.Parameter RenderParameter
        {
            get
            {
                if (!IsInitialized) InitializeVolume();
                return _cameraData.Parameter;
            }
        }

        // 原生 get_ExposureParam（0x19a97b0）和 get_ToneCurveParam（0x19a9930）
        // 读取 CameraData + 0x5B0 的参数块。这里分开保存曝光和色调曲线，
        // 由 Director 写入，再通过 ApplyBloomParameter 发布到后处理管线。
        public ExposureParam ExposureParam { get; } = new ExposureParam();
        public ToneCurveParam ToneCurveParam { get; } = new ToneCurveParam();
        public ref GlobalFogPass.Parameter GlobalFogParam=>ref RenderParameter.GlobalFog;
        public ref AuraPass.Parameter AuraParam=>ref RenderParameter.Aura;
        public ref TransmittedLightPass.Parameter TransmittedLightParam=>ref RenderParameter.TransmittedLight;
        public ref RainSplashPass.Parameter RainSplashParam=>ref RenderParameter.RainSplash;

        // The DOF toggle is independent of timeline data and other effects.
        public static bool UserDofEnabled { get; private set; } = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetUserDofEnabled() { UserDofEnabled = true; }

        public static void SetUserDofEnabled(bool enabled)
        {
            UserDofEnabled = enabled;
            var director = Live.Director.instance;
            if (director == null || director.MainRenderCamera == null) return;
            var adapter = director.MainRenderCamera.GetComponent<GallopImageEffect>();
            if (adapter != null) adapter.ApplyBloomParameter();
        }

        protected void Awake() { InitializeVolume(); }

        // Retained for existing callers; no spatial Volume is created.
        public virtual void InitializeVolume()
        {
            if (IsInitialized) return;
            if (!TryGetComponent(out _cameraData))
                _cameraData = gameObject.AddComponent<CameraData>();
            IsInitialized = true;
        }

        public void ApplyBloomParameter()
        {
            var director = Live.Director.instance;
            if (director == null || director.MainRenderCamera == null ||
                director.MainRenderCamera.gameObject != gameObject) return;

            var parameter = RenderParameter;
            PostImageEffectFeature.RuntimeParameter = parameter;
            parameter.DofDiffuionBloomOverlay.Setup(_dofDiffusionBloomOverlayParam);
            if (!UserDofEnabled)
            {
                parameter.DofDiffuionBloomOverlay.IsEnableDof = false;
                parameter.DofDiffuionBloomOverlay.IsEnableOldDof = false;
            }
            _cameraData.UpdateImageEffectParameter();
            parameter.TargetCamera = director.MainRenderCamera;

            // Exposure and tone curves publish into the same camera-owned render state.
            parameter.ExposureParam.Setup(ExposureParam);
            parameter.ToneCurveParam.Setup(ToneCurveParam);
        }
    }
}
