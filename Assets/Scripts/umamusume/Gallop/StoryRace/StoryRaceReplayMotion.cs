using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    // HorseMotionSelectorStory always selects RunBlend. Its speed and blend
    // come from the simulation when the performance supplies no override.
    internal sealed class StoryRaceReplayMotion
    {
        private readonly StoryRaceReplayData replay;
        private readonly StoryRaceCourseInfo course;
        private readonly StoryRaceCourse lane;
        private readonly int horse;
        private readonly CommercialRace commercial;
        private readonly Func<float, float> replayTime;
        private readonly float speedCoefficient;
        private readonly float baseSpeed;
        private readonly float startDashThreshold;
        private readonly float minimumSpeed;
        private bool startDash = true;
        private float lastDistance;
        private readonly List<(float speed, float blend, float bank, float raceSpeed)> samples = new();
        private readonly List<float> phase = new() { 0f };

        internal float CommercialTime(float frame, float exit)
        {
            // Pause between RacePlay and the next visible race segment. Retain
            // the running phase across the seek instead of playing through the CutIn.
            int tick = Mathf.FloorToInt(frame);
            while (phase.Count <= tick)
            {
                int at = phase.Count - 1;
                phase.Add(phase[at] + (commercial.Running(at) ? At(at).speed / 30f : 0f));
            }
            float time = phase[tick] + (frame - tick) * At(frame).speed / 30f;
            return commercial.At(frame) == commercial.At(0) ? time : Mathf.Max(0, time - exit);
        }

        internal StoryRaceReplayMotion(StoryRaceResources resources, int horse, int runningType,
            Func<float, float> replayTime)
        {
            commercial = resources.Commercial;
            replay = resources.ReplayData;
            course = resources.CourseInfo;
            lane = resources.Course;
            this.horse = horse;
            this.replayTime = replayTime;
            speedCoefficient = runningType == 3 ? .8f : 1f;
            baseSpeed = 20f - (course.DistanceWithRunUp - 2000f) / 1000f;
            startDashThreshold = baseSpeed * .85f;
            // Story replays supply the roster stats, without live skill modifiers.
            int guts = Mathf.Clamp(resources.Roster.Slots[horse].Horse.guts, 1, 2000);
            minimumSpeed = startDashThreshold + Mathf.Sqrt(guts * 200f) * .001f;
        }

        internal (float speed, float blend) At(float frame)
        {
            var sample = Sample(frame);
            return (sample.speed, sample.blend);
        }

        internal float BankAt(float frame) => Sample(frame).bank;

        internal float RaceSpeedAt(float frame) => Sample(frame).raceSpeed;

        private (float speed, float blend, float bank, float raceSpeed) Sample(float frame)
        {
            // The previous blend contributes to the next tick. Retain the
            // 30 Hz history so seeking and resuming visit the same samples.
            int tick = Mathf.Max(0, Mathf.FloorToInt(frame));
            while (samples.Count <= tick)
            {
                if (commercial != null && !commercial.Running(samples.Count))
                {
                    samples.Add(samples.Count > 0 ? samples[samples.Count - 1] : default);
                    continue;
                }
                var state = replay.Sample(replayTime(samples.Count), horse, out var recorded);
                var previous = samples.Count > 0 ? samples[samples.Count - 1] : default;
                // SetCurveRotZ precedes UpdateMotion and uses the previous
                // distance and blend even when the performance overrides RunBlend.
                float target = lane.BankAngle(lastDistance) * 2f * (.6f + .4f * previous.blend);
                float bank = Mathf.MoveTowards(previous.bank, target, 3f / 30f);
                // GetLastSpeed is the simulation speed after the start-dash floor,
                // independent of animation playback rates and authored overrides.
                float speed = Mathf.Max(recorded.Speed, startDash ? 3f : minimumSpeed);
                var motion = Calculate(recorded, state.Distance, previous.blend, speed);
                samples.Add((motion.speed, motion.blend, bank, speed));
                lastDistance = state.Distance;
            }
            return samples[tick];
        }

        private (float speed, float blend) Calculate(StoryRaceReplayData.Horse recorded, float distance, float previous, float speed)
        {
            // ast_race_paramdefine v20180828, HorseMotionSpeedCalculator and
            // HorseMotionBlendRateCalculator. Speed and HP use the cached frame,
            // while the phase and last spurt use interpolated distance.
            float length = course.DistanceWithRunUp;
            if (distance > length) return (.9f, previous > 0f ? Mathf.Max(0f, previous - 1.02f / 30f) : previous);
            // UpdateMinSpeed runs before UpdateStartDash. The higher floor
            // takes effect on the tick after crossing the threshold.
            if (speed >= startDashThreshold) startDash = false;
            float rate = (1.1f + .3f * (speed - 18f) / 4.5f) * 1.05f * speedCoefficient;
            rate = Mathf.Clamp(rate, 1.1f, 1.4f);
            if (recorded.Hp <= 0f) return (rate, Mathf.Max(-1f, previous - 1f / 30f));

            float target = Mathf.Max(0f, speed - (baseSpeed - 1.5f)) / 3.5f;
            if (distance < course.RunUp && course.RunUp > 0)
                target = Mathf.Max(target, distance / course.RunUp);
            else if (distance < course.RunUp + course.Distance / 6f)
                target += Mathf.Max(.025f, 1f - distance / (length * .25f));
            float spurt = replay.HorseResult(horse).LastSpurtStartDistance;
            target = spurt > 0f && distance >= spurt ? Mathf.Clamp(target, 1f, 1.5f) : Mathf.Clamp01(target);
            return (rate, Mathf.Lerp(previous, target, .2f));
        }
    }
}
