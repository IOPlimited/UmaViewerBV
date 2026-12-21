using System;
using UnityEngine;

namespace Gallop
{
    public sealed class TransformParentConstraintData : ScriptableObject
    {
        public TransformParentConstraintDataElement[] Data;
    }

    [Serializable]
    public sealed class TransformParentConstraintDataElement
    {
        public string TargetNodeName;
        public string ParentPositionNodeName;
        public string ParentRotationNodeName;
        public bool IsEnabled = true;
    }
}
