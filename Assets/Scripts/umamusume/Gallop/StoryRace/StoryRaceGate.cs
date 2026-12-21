using System;
using System.Collections.Generic;
using UnityEngine;

namespace Gallop
{
    internal sealed class StoryRaceGate
    {
        private sealed class Doors
        {
            private readonly List<GameObject> targets = new();
            private AnimationClip open, close, previous;
            private float previousTime = -1;

            internal void Add(Transform door, string prefix)
            {
                targets.Add(door.gameObject);
                var animation = door.GetComponent<Animation>();
                if (!animation) return;
                animation.enabled = false;
                open ??= animation.GetClip(prefix + "door_open_bg");
                close ??= animation.GetClip(prefix + "door_close_bg");
            }

            internal void Sample(bool visible, bool opened, float seconds)
            {
                var clip = opened ? open : close;
                float time = clip ? Mathf.Min(seconds, clip.length) : 0f;
                foreach (var door in targets)
                {
                    if (door.activeSelf != visible) door.SetActive(visible);
                    if (clip && (previous != clip || previousTime != time)) clip.SampleAnimation(door, time);
                }
                previous = clip;
                previousTime = time;
            }
        }

        private readonly GameObject gate;
        private readonly Doors front = new(), back = new();
        private readonly List<GameObject> lamps = new();
        private readonly StoryRaceTrack<StoryRaceTypes.CourseGateParam> keys;
        private readonly StoryRacePlayback playback;

        internal StoryRaceGate(StoryRaceResources resources, Transform parent)
        {
            playback = resources.Playback;
            keys = new(resources.Performance.GateParamArray, k => k._startDistance);
            gate = UnityEngine.Object.Instantiate(resources.GateBase, parent, false);
            gate.name = resources.GateBase.name;
            resources.Course.Sample(0f, out var position, out var rotation);
            // CourseManagerReplay.Start uses GetLaneTransform, not the runner's forward rotation.
            if (resources.CourseInfo.Turn != 2) rotation *= Quaternion.Euler(0f, 180f, 0f);
            gate.transform.SetLocalPositionAndRotation(position, rotation);

            const string prefix = "anm_rac_race00000_gate000_";
            foreach (Transform child in gate.transform)
            {
                if (child.name.StartsWith("startgate_door_", StringComparison.Ordinal)) front.Add(child, prefix);
                else if (child.name.StartsWith("back_door_", StringComparison.Ordinal)) back.Add(child, prefix + "back_");
                else if (child.name == "pos_name_plate" && resources.GatePanel)
                    UnityEngine.Object.Instantiate(resources.GatePanel, child, false);
            }
            var plates = new SortedDictionary<int, (Transform plate, Vector3 position)>();
            foreach (var node in gate.GetComponentsInChildren<Transform>(true))
            {
                if (node.name.StartsWith("number_", StringComparison.Ordinal) &&
                    int.TryParse(node.name.Substring(7), out int number))
                    plates[number] = (node, node.position);
                if (resources.GateLamp && node.name.StartsWith("lamp_", StringComparison.Ordinal))
                {
                    var effect = UnityEngine.Object.Instantiate(resources.GateLamp, node, false);
                    effect.SetActive(false);
                    lamps.Add(effect);
                }
            }
            // RaceInfo.CreateHorseNumberArray skips withdrawn numbers. The
            // remaining plates occupy consecutive slots in the original order.
            var ignored = resources.Replay.ignore_horse_number_array ?? Array.Empty<int>();
            int slot = 0;
            foreach (var pair in plates)
            {
                bool show = slot < resources.GateHorseCount && Array.IndexOf(ignored, pair.Key) < 0;
                pair.Value.plate.gameObject.SetActive(show);
                if (!show) continue;
                ++slot;
                if (slot != pair.Key && plates.TryGetValue(slot, out var anchor))
                    pair.Value.plate.position = anchor.position;
            }
            gate.SetActive(false);
        }

        internal void Sample(float frame)
        {
            int index = keys.LastIndex(frame);
            var key = keys.At(index);
            bool visible = key?.IsVisibleStartGate == true;
            if (gate.activeSelf != visible) gate.SetActive(visible);
            if (key == null) return;
            foreach (var effect in lamps)
                if (effect.activeSelf != key.IsVisibleLamp) effect.SetActive(key.IsVisibleLamp);

            // CourseStartGate starts closed. A zero action or a repeated
            // command leaves the current clip running, even across a seek.
            bool frontOpen = false, backOpen = false;
            float frontStart = 0f, backStart = 0f;
            for (int i = 0; i <= index; ++i)
            {
                var change = keys.At(i);
                if (change.StartGateFrontActionType is 1 or 2 && frontOpen != (change.StartGateFrontActionType == 1))
                {
                    frontOpen = !frontOpen;
                    frontStart = change._startDistance;
                }
                if (change.StartGateBackActionType is 1 or 2 && backOpen != (change.StartGateBackActionType == 1))
                {
                    backOpen = !backOpen;
                    backStart = change._startDistance;
                }
            }
            front.Sample(key.IsVisibleStartGateFrontDoor, frontOpen, playback.ScaledSeconds(frontStart, frame));
            back.Sample(key.IsVisibleStartGateBackDoor, backOpen, playback.ScaledSeconds(backStart, frame));
        }
    }
}
