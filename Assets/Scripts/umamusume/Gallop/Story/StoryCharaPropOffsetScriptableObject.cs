using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryCharaPropOffsetScriptableObject : ScriptableObject
    {
        public const string ResourcePath = "story/setting/storycharapropoffset";
        [SerializeField] private Dataset _raw;

        [Serializable] private sealed class Dataset { public List<CharacterOffset> _charaOffsetList; }
        [Serializable] private sealed class CharacterOffset
        {
            public int _charaId;
            public OffsetList _offsetForCharacterRoot;
            public List<HeadOffset> _offsetForHeadList;
            public List<DressOffset> _offsetForDressList;
        }
        [Serializable] private class OffsetList { public List<PerProp> _propOffsetList; }
        [Serializable] private sealed class HeadOffset : OffsetList { public int _headId; }
        [Serializable] private sealed class DressOffset : OffsetList { public int _dressId; }
        [Serializable] private sealed class PerProp
        {
            public Identifier _propIdentifier;
            public List<PerBone> _attachBoneList;
        }
        [Serializable] private sealed class Identifier { public int _propMainId, _propSubId, _characterPropType; }
        [Serializable] private sealed class PerBone
        {
            public int _useSceneType, _targetAttachBone;
            public Offset _propOffset;
        }
        [Serializable] public sealed class Offset { public Vector3 Position, Rotation, Scale; }

        public Offset Find(int sceneType, int charaId, int headId, int dressId, StoryTimelineCharaPropClipData clip)
        {
            var character = _raw?._charaOffsetList?.FirstOrDefault(value => value._charaId == charaId);
            if (character == null) return null;
            OffsetList list = clip.Bone == -3 ? character._offsetForCharacterRoot :
                clip.Bone >= 4 && clip.Bone <= 8 ? character._offsetForHeadList?.FirstOrDefault(value => value._headId == headId) :
                character._offsetForDressList?.FirstOrDefault(value => value._dressId == dressId);
            var prop = list?._propOffsetList?.FirstOrDefault(value => value._propIdentifier._propMainId == clip.PropMainId &&
                value._propIdentifier._propSubId == clip.PropSubId && value._propIdentifier._characterPropType == (clip.Type == 5 ? 2 : 1));
            return prop?._attachBoneList?.FirstOrDefault(value => value._useSceneType == sceneType && value._targetAttachBone == clip.Bone)?._propOffset;
        }
    }
}
