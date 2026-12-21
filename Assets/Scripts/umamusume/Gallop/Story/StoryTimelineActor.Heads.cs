using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private ActorRig rig;
        private Dictionary<int, ActorRig> headRigs;

        internal void AddHead(int id, UmaContainerCharacter model, bool ankle, bool wrist)
        {
            headRigs ??= new Dictionary<int, ActorRig> { [HeadSubId] = rig };
            headRigs.Add(id, new ActorRig(model, this, ankle, wrist));
        }

        private void DeactivateRig()
        {
            SetFadeAlpha(1f);
            SetWetParts(0);
            rig.HomeShoes?.Restore();
            rig.BodyExpressions?.Restore();
            rig.HeadExpressions?.Restore();
            ResetFaceEffects();
            RestoreHeadRotation();
            Model.gameObject.SetActive(false);
            foreach (var spring in randomTailSprings)
                spring.Bone.DynamicsRatio = spring.Ratio;
            randomTailSprings.Clear();
            randomTails = null;
            ClearFaceAnimation();
        }

        // JP UpdateUsingCharaHeadId reloads the model, including the head cloth.
        // Keep one station, animation graph and voice clock per group across reloads.
        private void SelectHead(int id)
        {
            if (id == HeadSubId || !headRigs.TryGetValue(id, out var next)) return;
            var previous = Model;
            int palette = previous.StoryDressColorSetId;
            DeactivateRig();
            if (earLocator) earLocator.transform.SetParent(next.Model.transform, false);

            spotlightHip = null;
            rig = next;
            HeadSubId = id;
            bodyOutput.SetTarget(Model.UmaAnimator);
            if (turnPosition)
                turnPosition.localPosition = adjustPositionY ? Vector3.up * heightAdjustment : Vector3.zero;
            cancelBone = null;
            ConfigureCanceler(cancelSettings);
            foreach (var prop in props.Values)
            {
                if (prop.Rider)
                {
                    var seat = prop.Rider.parent;
                    prop.Rider.SetParent(TimelineParent, false);
                    prop.Rider = Model.transform;
                    prop.Rider.SetParent(seat, false);
                    continue;
                }
                if (prop.Clip.Bone == -1 || prop.Clip.Bone == -2 || IsRiderProp(prop.Clip)) continue;
                var parent = PropParent(prop.Clip);
                if (parent) AttachProp(prop, parent, prop.Clip, true);
            }
            if (palette != Model.StoryDressColorSetId)
            {
                Model.StoryDressColorSetId = palette;
                Model.RefreshDressColor();
            }
            nextSpringKey = 0;
            partsKeys.Clear();
            faceEffectKeys.Clear();
            lightingRevision = -1;
            scene.BindActorModel(this, previous);
            RequestSpringCare();
        }
    }
}
