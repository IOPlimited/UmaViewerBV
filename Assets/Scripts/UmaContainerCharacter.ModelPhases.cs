using System;
using Gallop;
using Gallop.Live;
using UnityEngine;

public partial class UmaContainerCharacter
{
    private int _liveSpringPhaseFrame = -1;
    private bool _springSimulationBegun;
    private bool CanSimulateSpring => EnablePhysics && _cySpringLoaded && _cySpringController != null
        && !(IsLive && LiveModelComponentsPaused);

    public LiveModelPhaseOwner LiveModelPhaseOwner { get; internal set; }

    private LiveModelPhaseRegistry liveModelPhaseRegistry;

    private void OnEnable()
    {
        if (LiveModelPhaseOwner != null)
            liveModelPhaseRegistry?.AddItem(LiveModelPhaseOwner);
    }

    private void UnregisterLivePhases()
    {
        if (LiveModelPhaseOwner != null)
            liveModelPhaseRegistry?.RemoveItem(LiveModelPhaseOwner);
    }

    // Live runs each phase across the entire formation. The director owns
    // the registry and stage effects, the model owns its component order.
    internal void RegisterLivePhases(LiveModelPhaseRegistry registry, Action updateContact)
    {
        if (LiveModelPhaseOwner == null)
        {
            var shoes = IsMini ? null : new ShoeOffset(this);
            LiveModelPhaseOwner = new LiveModelPhaseOwner(
                () => this != null, () => gameObject.activeSelf,
                phase => RunLivePhase(phase, shoes, updateContact));
        }
        registry.AddItem(LiveModelPhaseOwner);
        liveModelPhaseRegistry = registry;
    }

    private int RunLivePhase(LiveModelCallback phase, ShoeOffset shoes, Action updateContact)
    {
        var model = LiveModelIK;
        switch (phase)
        {
            case LiveModelCallback.UpdatePre:
                shoes?.Restore();
                LiveMotionCanceler?.PreUpdate();
                break;
            case LiveModelCallback.PreLate:
                shoes?.Apply();
                LiveMicStand.PreLateUpdate();
                updateContact();
                break;
            case LiveModelCallback.IK1:
                model.Limb.Tick(LiveLimbIKRuntime.UpdatePhase.PreLateUpdateIK1);
                if (model.Enabled) model.PreLateUpdateIK1();
                break;
            case LiveModelCallback.IK2:
                if (model.Enabled) model.PreLateUpdateIK2();
                break;
            case LiveModelCallback.Late:
                model.Limb.Tick(LiveLimbIKRuntime.UpdatePhase.LateUpdate);
                LiveSystemTextLimbIK?.Tick(LiveLimbIKRuntime.UpdatePhase.LateUpdate);
                if (!IsMini)
                {
                    _liveSpringPhaseFrame = Time.frameCount;
                    BeginModelPhysics();
                }
                break;
            case LiveModelCallback.AfterLate:
                LiveMotionCanceler?.AfterLateUpdate();
                if (!IsMini) FinishScenePose();
                break;
        }
        return 0;
    }

    private void LateUpdate()
    {
        AdvancePreviewLegacy(Time.deltaTime);
        AdvancePreviewIdle(Time.deltaTime);
        if (IsMini)
            return;
        if (IsManuallyDriven)
        {
            UpdateFaceLightRuntime();
            return;
        }
        if (IsLive)
            Gallop.Live.Director.instance?.ApplyDeferredLiveTimelineLateUpdate();
        if (IsLive && _liveSpringPhaseFrame == Time.frameCount)
        {
            // The registry already completed this model's spring pair. Camera
            // publication completes in the shared scene/model LateUpdate phase.
            ApplyLiveEyeTraceAfterSpring();
            return;
        }

        BeginModelPhysics();
        FinishScenePose();
        ApplyLiveEyeTraceAfterSpring();
    }

    private void FinishScenePose()
    {
        EndModelPhysics();
        UpdateFaceLightRuntime();
        _liveModelOriginalDeltaTime = null;
    }

    // Story, Race, audience and CutIn finish one model per sample. A seek
    // may sample it repeatedly in one Unity frame. A held pose still needs
    // the ear attachments, but must not advance the spring or skirt.
    internal void StepPlaybackPhysics(float deltaTime, Action<float, CySpringController> stepProps = null)
    {
        if (deltaTime > 0f)
        {
            BeginModelPhysics(deltaTime);
            try
            {
                // JP CySpringUpdater runs attached props before restoring the owner transform.
                if (_springSimulationBegun) stepProps?.Invoke(deltaTime, _cySpringController);
            }
            finally
            {
                EndModelPhysics();
            }
        }
        else if (CanSimulateSpring)
            stepProps?.Invoke(0f, _cySpringController);
        FaceDrivenKeyTarget?.ApplyLiveEarVirtualParents();
    }

    private void BeginModelPhysics(float? deltaOverride = null)
    {
        _springSimulationBegun = false;
        if (CanSimulateSpring)
        {
            _cySpringController.TryUpdateWarmUp();
            float delta = deltaOverride ?? (IsLive ? LiveModelOriginalDeltaTime ?? Time.smoothDeltaTime : Time.deltaTime);
            // CySpringUpdater.BeginSimulation (0x5310bc0): a held model clock
            // must not advance native history while PostSpring holds its pose.
            if (!IsLive || delta > 1e-6f)
            {
                bool parallel = IsLive && LiveCpuScheduling.Enabled && Gallop.Live.Director.instance != null
                    && Gallop.Live.Director.instance.CharaContainerScript.Count >= 4 && Environment.ProcessorCount >= 4;
                _cySpringController.BeginSimulation(delta, parallel);
                _springSimulationBegun = true;
            }
        }
    }

    private void EndModelPhysics()
    {
        if (CanSimulateSpring)
        {
            if (_springSimulationBegun)
            {
                _cySpringController.EndSimulation();
                if (IsLive)
                    FaceDrivenKeyTarget?.ApplyLiveEarVirtualParents();
                _springSimulationBegun = false;
            }

            _cySpringController.TryUpdateWarmUp();
            // Linked skirt chains are solved by NativeClothSkirtUpdate. This
            // post pass handles only skirt columns without an active spring.
            _skirtController?.UpdateSkirt();
        }
    }

    private void ApplyLiveEyeTraceAfterSpring()
    {
        // Original EyeTraceController.AfterEndCySpringSimulation writes the eye
        // nodes after physics. Director queued the elapsed time after camera
        // sampling; resolve its final selected camera here, after UpdateMainCamera.
        if (IsLive)
            FaceDrivenKeyTarget?.LiveEyeTrace?.AfterEndCySpringSimulation();
    }
}
