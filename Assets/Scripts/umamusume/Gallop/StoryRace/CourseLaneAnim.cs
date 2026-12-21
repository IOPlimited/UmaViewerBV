using System;
using UnityEngine;

namespace Gallop
{
    [Serializable]
    public sealed class CourseLaneAnim : ScriptableObject
    {
        [Serializable]
        public struct Key
        {
            public float[] valueX;
            public float[] valueY;
            public float[] valueZ;
            public Quaternion[] rotation;
        }

        public float length;
        public int Distance;
        public Key key;

        public float Distance2Time(float distance)
        {
            return distance / Distance * 1000f;
        }

        public void Sample(float time, out Vector3 position, out Quaternion rotation)
        {
            if (float.IsNaN(time) || float.IsInfinity(time)) throw new ArgumentOutOfRangeException(nameof(time));
            // Native Sample receives a fractional sample index, not seconds.
            // length is the exported animation duration and does not scale it.
            int index = (int)time; // IL2CPP cvttss2si truncates toward zero.
            if (key.valueX == null || key.valueZ == null || index < 0 ||
                index >= key.valueX.Length || index >= key.valueZ.Length ||
                key.valueY != null && index >= key.valueY.Length)
                position = Vector3.zero;
            else if (index == key.valueX.Length - 1)
                position = Position(index);
            else
                position = Vector3.Lerp(Position(index), Position(index + 1), time - index);
            if (key.rotation == null || key.rotation.Length == 0)
                rotation = default;
            else if (index >= key.rotation.Length - 1)
                rotation = Rotation(key.rotation.Length - 1);
            else
                rotation = Quaternion.Lerp(Rotation(index), Rotation(index + 1), time - index);
        }

        private Vector3 Position(int index) => new Vector3(key.valueX[index],
            key.valueY == null ? 0f : key.valueY[index], key.valueZ[index]);
        private Quaternion Rotation(int index) => index < 0 || index >= key.rotation.Length ? default : key.rotation[index];
    }
}
