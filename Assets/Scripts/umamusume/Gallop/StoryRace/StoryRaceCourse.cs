using System;
using UnityEngine;

namespace Gallop
{
    public sealed class StoryRaceCourse
    {
        public readonly int TrackId;
        public readonly int Distance;
        public readonly int Ground;
        public readonly int Around;
        public readonly CourseLaneAnim Lane;
        public readonly CourseLaneAnim OverRun;
        private readonly float[] bankAngles;

        public StoryRaceCourse(int trackId, int distance, int ground, int around, CourseLaneAnim lane, CourseLaneAnim overRun,
            int runUp = 0)
        {
            if (!lane || lane.Distance <= 0) throw new ArgumentException("A valid authored course lane is required.", nameof(lane));
            TrackId = trackId; Distance = distance; Ground = ground; Around = around;
            Lane = lane; OverRun = overRun;
            int length = distance + runUp;
            bankAngles = new float[Mathf.Max(0, length / 10 - 1)];
            // CourseLane.InitCourseBankAngle compares successive chords spanning
            // the samples on either side of a 10 m marker. Slot zero is unused.
            Lane.Sample(0f, out var previous, out _);
            Vector3 before = previous, direction = Vector3.zero;
            for (int i = 0; i < bankAngles.Length; i++)
            {
                Lane.Sample((i + 1) * 10000f / length, out var point, out _);
                var next = point - before;
                float angle = Vector3.Angle(direction, next);
                bankAngles[i] = next.x * direction.z > next.z * direction.x ? -angle : angle;
                before = previous;
                previous = point;
                direction = next;
            }
        }

        internal float BankAngle(float distance)
        {
            int index = (int)(distance / 10f);
            return index > 0 && index < bankAngles.Length ? bankAngles[index] : 0f;
        }

        public void Sample(float distance, out Vector3 position, out Quaternion rotation)
        {
            if (float.IsNaN(distance) || float.IsInfinity(distance)) throw new ArgumentOutOfRangeException(nameof(distance));
            if (distance <= Lane.Distance)
            {
                Lane.Sample(Lane.Distance2Time(Mathf.Max(0f, distance)), out position, out rotation);
                return;
            }
            float overDistance = distance - Lane.Distance;
            if (OverRun && OverRun.Distance > 0)
            {
                // CourseLane.GetLaneTransform wraps the post-finish lane (0x4349948).
                OverRun.Sample(OverRun.Distance2Time(overDistance % OverRun.Distance), out position, out rotation);
            }
            else
            {
                Lane.Sample(Lane.Distance2Time(Lane.Distance - 10f), out var beforeGoal, out _);
                Lane.Sample(1000f, out var goal, out rotation);
                position = goal + (goal - beforeGoal) * (.1f * overDistance);
            }
        }
    }
}
