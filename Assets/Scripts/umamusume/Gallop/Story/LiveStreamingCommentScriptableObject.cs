using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    public sealed class LiveStreamingCommentScriptableObject : ScriptableObject
    {
        public List<CommentSetting> CommentList;
    }

    [Serializable]
    public sealed class CommentSetting
    {
        [field: SerializeField] public int CommentPattern_ID { get; private set; }
        [field: SerializeField] public List<string> CommentList { get; private set; }
    }
}
