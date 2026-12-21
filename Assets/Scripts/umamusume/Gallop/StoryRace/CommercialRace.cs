using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using static Gallop.StoryRaceTypes;

namespace Gallop
{
    // The CutIn owns time. Only RacePlay..CutInPlay windows consume the replay.
    internal sealed partial class CommercialRace
    {
        internal sealed class Shot
        {
            internal int Start, End;
            internal float Time, SeekOffset;
            internal bool Flip;
            internal CameraKeyContainer Camera;
            internal float Seconds(float frame) => Mathf.Clamp(frame - Start, 0f, End - Start) / 30f;
        }

        private readonly Shot[] shots;
        private readonly int frames;
        private readonly StoryTimelineResources assets;
        private int player;
        internal LiveCharacterLoadData Model { get; private set; }
        internal Texture2D Dither { get; private set; }
        internal readonly Dictionary<int, float> HideFence = new();
        private readonly SingleModeScenarioLegendReputationPosterCaptureParam capture;
        internal float? CapturePhase { get; private set; }
        internal int CaptureFrame { get; private set; }

        internal CommercialRace(StoryTimelineResources assets, SingleModeScenarioLegendReputationPosterCaptureParam capture)
        {
            this.assets = assets;
            this.capture = capture;
            frames = 30;
            shots = new[] { new Shot { End = frames } };
        }

        internal CommercialRace(StoryTimelineResources assets, (int Frame, string Command)[] events,
            float duration)
        {
            this.assets = assets;
            shots = new Shot[3];
            frames = Mathf.RoundToInt(duration * 30f);
            int previous = 0;
            for (int i = 0; i < shots.Length; ++i)
            {
                int start = events.Single(e => e.Command == "RacePlay" + i).Frame;
                int end = events.First(e => e.Frame > start && e.Command == "CutInPlay").Frame;
                if (start < previous || end > frames) throw new InvalidDataException("Overlapping CM shots");
                shots[i] = new Shot { Start = start, End = end };
                previous = end;
            }
        }

        internal bool IsPoster => shots.Length == 1;
        internal Shot At(float frame) => IsPoster ? shots[0] : frame >= shots[2].Start ? shots[2] :
            frame >= shots[1].Start ? shots[1] : shots[0];

        internal float ReplayTime(float frame)
        {
            var shot = At(frame);
            return shot.Time + shot.SeekOffset + shot.Seconds(frame);
        }

        // RacePlay asks the simulation for the player's distance at the
        // crossed frame. ForceSetDistance(distance, true) seeks once, before
        // resuming the whole field. Do not invert the curve on every sample.
        internal void Enter(StoryRaceReplayData data, float frame)
        {
            var shot = At(frame);
            float time = shot.Time + shot.Seconds(frame);
            float distance = data.Sample(time, player).Distance;
            shot.SeekOffset = data.TimeByDistance(player, distance) - time;
        }

        internal bool Running(float frame)
        {
            var shot = At(frame);
            return frame >= shot.Start && frame < shot.End;
        }

        internal IEnumerator Bind(StoryRaceResources race, LiveCharacterLoadData trainee, LiveCharacterLoadData model, bool download,
            Action<int, int, string> progress)
        {
            Dither = assets.Load<Texture2D>(StoryCommercial.Dither);
            var info = race.CourseInfo;
            var replay = race.Replay;
            var data = race.ReplayData;
            var horses = replay.race_horse_data;
            player = Array.FindIndex(horses, h => h.is_user);
            if (player < 0 || horses.Length != data.HorseCount)
                throw new InvalidDataException("CM replay has no player or mismatched runner count");
            var hero = horses[player];
            // Replay motion and capture timing belong to the trainee even with a model override.
            hero.CharaId = trainee.CharaEntry.Id;
            hero.MobId = hero.card_id = 0;
            Model = model;
            hero.race_dress_id = trainee.MasterDressId;
            var timing = capture ? null : assets.Load<CommercialCutInSettingParam>(StoryCommercial.Settings).TimingDataList;
            float length = info.DistanceWithRunUp;

            string path = $"race/course/{info.TrackId:D4}/camera/pfb_cam_race{info.TrackId:D4}_00_{info.Distance:D4}_{info.Ground - 1:D2}_{info.Around - 1}_000";
            yield return StoryTimelineResources.PreparePaths(new[] { path }, download, progress);
            var course = assets.Load<GameObject>(path).GetComponentInChildren<CourseCameraTable>(true);
            var keys = course.Merge(replay.race_instance_id, info.EnableHalfGate && race.GateHorseCount <= 9);
            var paths = new string[shots.Length];
            for (int i = 0; i < shots.Length; ++i)
            {
                var shot = shots[i];
                shot.Time = capture ? data.TimeByDistance(player, length) - .5f : data.TimeByDistance(player, timing[i].Distance(length));
                float Remaining(float frame)
                {
                    float t = shot.Time + shot.Seconds(frame);
                    float leader = 0;
                    for (int j = 0; j < data.HorseCount; j++)
                        leader = Mathf.Max(leader, data.Sample(t, j).Distance);
                    return length - leader;
                }
                float rest = capture ? 0f : Remaining(shot.Start);
                var active = keys.LastOrDefault(k => k._startDistance >= rest) ?? keys[0];
                shot.Flip = course.FlipAt(rest);
                string direction = (active._runningDirection == 0) ^ shot.Flip ? "ltr" : "rtl";
                if (capture)
                {
                    var state = UnityEngine.Random.state;
                    UnityEngine.Random.InitState(replay.random_seed);
                    int id = UnityEngine.Random.Range(0, 7);
                    UnityEngine.Random.state = state;
                    var motion = UmaDatabaseController.Instance.ReadLiveRunMotionIdentity(trainee.CharaEntry);
                    var offset = capture.GoalCaptureCameraInfoArray.FirstOrDefault(k => k.CameraId == id && k.PersonalityType == motion.Personality);
                    CaptureFrame = 15 + (offset?.OffsetFrame ?? 0);
                    CapturePhase = capture.FixedRunMotionTimeInfoArray.FirstOrDefault(k => k.CameraId == id &&
                        k.PersonalityType == motion.Personality && k.RunningType == motion.RunningType)?.AnimationTime;
                    paths[i] = $"race/event/000000/pfb_cam_race00000_07_00_000_{id:D2}_{direction}";
                }
                else
                {
                    int variant = UnityEngine.Random.Range(0, 3);
                    paths[i] = $"race/event/000000/pfb_cam_race00000_06_{(i + 1) * 10}_{variant:D3}_00_{direction}";
                }
                foreach (var key in keys.Where(k => k._rachiHide))
                    for (int f = shot.Start; f < shot.End; ++f)
                    {
                        if (Remaining(f) > key._startDistance) continue;
                        foreach (int rail in key._rachiHideNo) HideFence.TryAdd(rail, f);
                        break;
                    }
            }
            yield return StoryTimelineResources.PreparePaths(paths, download, progress);
            for (int i = 0; i < shots.Length; ++i)
            {
                var shot = shots[i];
                shot.Camera = assets.Load<GameObject>(paths[i]).GetComponentInChildren<CameraKeyContainer>(true);
                if (!shot.Camera || shot.Camera.playTime < shot.Seconds(shot.End))
                    throw new InvalidDataException("CM camera unavailable or too short: " + paths[i]);
            }
            BindTracks(race.Performance, horses.Length);
        }
    }
}
