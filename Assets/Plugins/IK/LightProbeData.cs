using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Gallop
{
    // Serialized JP race/probe asset. Its mesh belongs to the course, not the
    // Unity scene. Each moving model keeps its own last tetrahedron index.
    public sealed class LightProbeData : ScriptableObject
    {
        [Serializable] public struct IntFixedSerialize { public int[] ElementArray; }
        [Serializable] public struct FloatFixedSerialize { public float[] ElementArray; }
        [Serializable] public struct SphericalHarmonicsL2Data { public FloatFixedSerialize SHParam; }
        [Serializable] public struct Matrix3x4
        {
            public float[] Data;

            internal Vector3 Multiply(Vector3 p, bool point)
            {
                var m = Data;
                var v = new Vector3(
                    m[0] * p.x + m[3] * p.y + m[6] * p.z,
                    m[1] * p.x + m[4] * p.y + m[7] * p.z,
                    m[2] * p.x + m[5] * p.y + m[8] * p.z);
                return point ? v + new Vector3(m[9], m[10], m[11]) : v;
            }
        }

        [Serializable] public struct Tetrahedron
        {
            public IntFixedSerialize Indices, Neighbors;
            public Matrix3x4 Matrix;
        }

        [Serializable] public sealed class ProbeSetTetrahedralization
        {
            public Tetrahedron[] Tetrahedra;
            public Vector3[] HullRayArray;
        }

        public ProbeSetTetrahedralization Tetrahedralization;
        public SphericalHarmonicsL2Data[] BakeProbeArray;
        public Vector3[] PositionArray;

        public SphericalHarmonicsL2 Interpolate(Vector3 position, ref int cell)
        {
            var cells = Tetrahedralization?.Tetrahedra;
            if (cells == null || cells.Length == 0) return RenderSettings.ambientProbe;
            if (cell < 0 || cell >= cells.Length) cell = 0;
            int previous = -1, older = -1;
            for (int step = 0; ; ++step)
            {
                var tet = cells[cell];
                var w = Coordinates(tet, position);
                int least = 0;
                for (int i = 1; i < 4; ++i)
                    if (w[i] <= w[least]) least = i;
                // At shared faces roundoff can alternate between two cells.
                if (w[least] >= 0f || cell == older || step >= cells.Length)
                {
                    var sh = new SphericalHarmonicsL2();
                    var indices = tet.Indices.ElementArray;
                    int count = indices[3] < 0 ? 3 : 4;
                    for (int i = 0; i < count; ++i)
                    {
                        var values = BakeProbeArray[indices[i]].SHParam.ElementArray;
                        for (int channel = 0; channel < 3; ++channel)
                            for (int j = 0; j < 9; ++j)
                                sh[channel, j] += values[9 * channel + j] * w[i];
                    }
                    return sh;
                }
                older = previous;
                previous = cell;
                cell = tet.Neighbors.ElementArray[least];
            }
        }

        private Vector4 Coordinates(Tetrahedron tet, Vector3 p)
        {
            var ids = tet.Indices.ElementArray;
            if (ids[3] >= 0)
            {
                var v = tet.Matrix.Multiply(p - PositionArray[ids[3]], false);
                return new Vector4(v.x, v.y, v.z, 1f - v.x - v.y - v.z);
            }

            // Outer cells extrude a hull triangle along three baked rays.
            // A point behind the hull must walk back through the fourth face.
            var a = PositionArray[ids[0]];
            var b = PositionArray[ids[1]];
            var c = PositionArray[ids[2]];
            if (Vector3.Dot(Vector3.Cross(c - a, b - a), p - a) < 0f)
                return new Vector4(0, 0, 0, -1);
            var coefficients = tet.Matrix.Multiply(p, true);
            float distance = ids[3] == -1 ? CubicRoot(coefficients) : QuadraticRoot(coefficients);
            var rays = Tetrahedralization.HullRayArray;
            a += distance * rays[ids[0]];
            b += distance * rays[ids[1]];
            c += distance * rays[ids[2]];
            var normal = Vector3.Cross(b - a, c - a);
            int axis = Mathf.Abs(normal.x) > Mathf.Abs(normal.y) ? 0 : 1;
            if (Mathf.Abs(normal.z) > Mathf.Abs(normal[axis])) axis = 2;
            float x = Vector3.Cross(b - p, c - p)[axis] / normal[axis];
            float y = Vector3.Cross(c - p, a - p)[axis] / normal[axis];
            return new Vector4(x, y, 1f - x - y, 0f);
        }

        private static float QuadraticRoot(Vector3 v)
        {
            if (Mathf.Abs(v.x) < 1e-6f) return Mathf.Abs(v.y) > 1e-6f ? -v.z / v.y : 0f;
            float d = v.y * v.y - 4f * v.x * v.z;
            return d < 0f ? 0f : (Mathf.Sqrt(d) - v.y) * (.5f / v.x);
        }

        // x^3 + a*x^2 + b*x + c. Pick the nearest nonnegative intersection
        // of the extruded triangle, or the largest root if all are negative.
        private static float CubicRoot(Vector3 v)
        {
            float a = v.x / 3f;
            float p = v.y / 3f - a * a;
            float q = a * a * a - .5f * a * v.y + .5f * v.z;
            float d = q * q + p * p * p;
            if (d > 0f)
            {
                float u = Mathf.Pow(Mathf.Abs(q) + Mathf.Sqrt(d), 1f / 3f);
                return (q > 0f ? -1f : 1f) * (u - p / u) - a;
            }
            if (p >= 0f) return -a;
            float radius = Mathf.Sqrt(-p);
            float angle = Mathf.Acos(Mathf.Clamp(-q / (radius * radius * radius), -1f, 1f));
            float root = float.NegativeInfinity;
            for (int i = 0; i < 3; ++i)
            {
                float x = 2f * radius * Mathf.Cos((angle + i * 2f * Mathf.PI) / 3f) - a;
                if (root < 0f ? x > root : x >= 0f && x < root) root = x;
            }
            return root;
        }
    }
}
