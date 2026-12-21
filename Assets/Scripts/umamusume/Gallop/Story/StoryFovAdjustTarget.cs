using System;
using System.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryFovAdjustTarget : ScriptableObject
    {
        internal const string ResourcePath = "story/setting/fovadjusttarget";

        [Serializable]
        public class TargetData
        {
            [Serializable]
            public class IgnoreIdData
            {
                public int Type;
                public int Id;
            }

            public int CategoryId;
            public IgnoreIdData[] IgnoreIdDataArray;
        }

        public TargetData[] Aspect4By3;

        internal bool IsTarget(int category, int directory) =>
            Aspect4By3.Any(target => target.CategoryId == category &&
                !target.IgnoreIdDataArray.Any(rule => rule.Type == 0 && rule.Id == directory ||
                    rule.Type == 1 && rule.Id == directory / 100));
    }
}
