using System.Collections.Generic;
using Gallop.Live.Cutt;
using UnityEngine;
using PartsKey = Gallop.StoryRaceTypes.CourseCharacterPartsParam;

namespace Gallop
{
    // RaceEpisodeCameraEvent.UpdateCharacterPartsTrack -> RaceModelController.SetRendererEnable.
    internal sealed class StoryRacePartsController
    {
        private readonly StoryRaceTrack<PartsKey> track;
        private readonly Dictionary<int, (Renderer Renderer, bool Initial)> targets = new();

        private StoryRacePartsController(PartsKey[] keys)
        {
            track = new StoryRaceTrack<PartsKey>(keys, key => key._startDistance);
        }

        internal static StoryRacePartsController Bind(PartsKey[] keys, Renderer[] renderers)
        {
            if (keys == null || keys.Length == 0) return null;
            var hashes = new HashSet<int>();
            foreach (var key in keys)
                if (key.PartsDataArray != null)
                    foreach (var part in key.PartsDataArray)
                        hashes.Add(part._rendererHash);
            if (hashes.Count == 0) return null;

            var controller = new StoryRacePartsController(keys);
            foreach (var renderer in renderers)
            {
                if (!renderer) continue;
                int hash = FNVHash.Generate(renderer.name);
                if (!hashes.Remove(hash)) continue;
                controller.targets.Add(hash, (renderer, renderer.enabled));
                if (hashes.Count == 0) break;
            }
            return controller.targets.Count == 0 ? null : controller;
        }

        internal void Sample(float previousFrame, float frame, bool seek)
        {
            int last = track.LastIndex(frame);
            int first = track.LastIndex(previousFrame);
            if (seek || previousFrame < 0 || frame < previousFrame)
            {
                foreach (var target in targets.Values)
                    if (target.Renderer) target.Renderer.enabled = target.Initial;
                first = -1;
            }

            // Empty keys stop writing. Reconstruct skipped writes on jumps and
            // reapply the current key while it is active. Last key wins ties.
            if (last < 0) return;
            for (int i = Mathf.Min(first + 1, last); i <= last; ++i)
            {
                var key = track.At(i);
                if (i < last && track.At(i + 1)._startDistance == key._startDistance) continue;
                if (key.PartsDataArray == null) continue;
                foreach (var part in key.PartsDataArray)
                    if (targets.TryGetValue(part._rendererHash, out var target) && target.Renderer)
                        target.Renderer.enabled = part.IsVisible;
            }
        }
    }
}
