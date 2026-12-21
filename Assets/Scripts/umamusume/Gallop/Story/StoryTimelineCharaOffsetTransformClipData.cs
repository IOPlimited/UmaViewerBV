using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public partial class StoryTimelineCharaOffsetTransformClipData : StoryTimelineClipData
    {
        public Vector3 StartPos;
        public Vector3 EndPos;
        public Vector3 StartRotation;
        public Vector3 EndRotation;
        public AnimationCurve Curve;
        public bool IsWorld;
        public bool UseTransformCanceler;
        public float CancelRate;
        public string TargetNodeName;
        public Vector3 FixPosition;
        public bool UpdateCharaEyeMove;

        internal void Apply(Transform target, float frame, bool forceEnd)
        {
            float weight = forceEnd ? 1f : Curve.Evaluate(Mathf.Clamp01((frame - StartFrame) / Mathf.Max(1, ClipLength)));
            var position = Vector3.Lerp(StartPos, EndPos, weight);
            var angles = Vector3.Lerp(StartRotation, EndRotation, weight);
            var basis = target.parent;
            var rotation = Quaternion.Euler(IsWorld ? angles : basis.eulerAngles + angles);
            target.SetPositionAndRotation(IsWorld ? position : basis.position + rotation * position, rotation);
        }
    }
}
