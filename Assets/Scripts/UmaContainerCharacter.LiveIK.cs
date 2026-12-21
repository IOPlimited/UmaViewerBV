using System;
using Gallop.Live;
using Gallop.Live.Cutt;
using UnityEngine;

public partial class UmaContainerCharacter
{
    public LiveModelIKRuntime LiveModelIK { get; private set; }
    public LiveMicStandRuntime LiveMicStand { get; private set; }
    public LiveIKTimelineActor LiveIKActor { get; private set; }

    [NonSerialized]
    public AnimationState LiveMSQCurrentAnimState;
    [NonSerialized]
    public float LiveMSQCurrentAnimStartTime;

    public void InstallLiveModelIK()
    {
        if (!IsLive || IsMini || LiveModelIK != null)
            return;
        var cache = CharacterRig.Index(transform);
        // MergeModel moves the source body children to this active model root;
        // Body remains the inactive asset-holder shell. Native BodyTransform's
        // loaded-model counterpart is therefore this merged root.
        LiveMicStand = new LiveMicStandRuntime(cache, transform, Position, () => BodyScale);
        LiveMicStand.ResetOffsets(); // InitializeModelComponent disables both processes.

        var body = CharacterRig.CollisionData(Body);
        var head = CharacterRig.CollisionData(Head);
        LiveModelIK = new LiveModelIKRuntime(Position, cache, body, head, LiveTotalScale, BodyScale, () => LiveTotalScale);
        // LiveModelController.InitializeModelComponent disables the newly
        // registered LiveIK after OnInitialize; a timeline mode enables it.
        LiveModelIK.Enabled = false;
        LiveIKActor = new LiveIKTimelineActor(LiveModelIK, LiveMicStand, () => LiveLocator);
        if (Director.instance != null)
            Director.instance.RegisterLiveModelIK(this);
    }
}
