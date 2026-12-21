using System;
using UnityEngine;

namespace Gallop
{
    public sealed class CourseAudienceGroup : MonoBehaviour
    {
        [Serializable]
        public sealed class Group
        {
            public int _groupId;
            public GameObject _object;
        }

        public Group[] _groupArray;
    }
}
