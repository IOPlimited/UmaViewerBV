using System;
using System.Linq;
using UnityEngine;
using ColorKey = Gallop.StoryTimelineTypes.TimelineKeyCharacterColorData;

namespace Gallop
{
    public sealed class HomeImageEffectParameter : ScriptableObject
    {
        [Serializable]
        public sealed class CameraPoint
        {
            public string DispName;
            public Vector3 WorldPos;
            public GallopImageEffectParameter Param;
        }
        [Serializable]
        public sealed class Tab
        {
            public string DispName;
            public int CameraPos;
            public GallopImageEffectParameter Param;
        }
        [Serializable]
        public sealed class LightPoint
        {
            public string DispName;
            public Vector3 WorldPos;
            public ColorKey Param;
        }
        public CameraPoint[] ParamPosArray;
        public Tab[] ParamTabArray;
        public LightPoint[] CharaLightParamArray;

        // Gallery cameras and stations stay fixed for the whole conversation.
        // SpaceImageEffectParameter ranks one point per quadrant, using camera angle
        // for the view and world-space distance for character lighting.
        private static (T A, T B, float Weight) Nearest<T>(T[] points, Func<T, Vector3> delta, bool camera)
        {
            var pair = points.Select(point =>
            {
                Vector3 d = delta(point);
                return (Point: point, Quadrant: (d.x >= 0, camera ? d.y >= 0 : d.z >= 0),
                    Score: camera ? Vector3.Angle(Vector3.forward, d) : d.magnitude);
            }).OrderBy(x => x.Score).GroupBy(x => x.Quadrant).Select(g => g.First()).Take(2).ToArray();
            var a = pair[0];
            var b = pair[pair.Length - 1];
            return (a.Point, b.Point, a.Score / Mathf.Max(.0001f, a.Score + b.Score));
        }

        internal GallopImageEffectParameter CameraAt(Transform camera)
        {
            var pair = Nearest(ParamPosArray, point => camera.InverseTransformPoint(point.WorldPos), true);
            var settings = Instantiate(pair.A.Param);
            settings.Lerp(pair.A.Param, pair.B.Param, pair.Weight);
            return settings;
        }

        internal ColorKey LightingAt(Vector3 position)
        {
            var pair = Nearest(CharaLightParamArray, point => point.WorldPos - position, false);
            var result = JsonUtility.FromJson<ColorKey>(JsonUtility.ToJson(pair.A.Param));
            StoryTimelineActor.LerpLighting(pair.A.Param, pair.B.Param, result, pair.Weight);
            return result;
        }
    }
}
