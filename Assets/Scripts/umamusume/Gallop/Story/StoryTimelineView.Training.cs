using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private GachaCutInPlayer trainingPlayer;
        private RawImage trainingSurface;
        private Material trainingPresentation;
        private RenderTexture trainingTarget;
        private StoryTimelineTrainingCuttClipData trainingKey;
        private float trainingTime;
        private bool trainingFastForward;
        private int trainingStart;

        private void OnDialogueTap()
        {
            var clock = session.Playback;
            if (BlocksWipeTap || clock.Paused ||
                clock.State == StoryPlaybackState.Stopped || clock.State == StoryPlaybackState.Finished ||
                clock.State == StoryPlaybackState.WaitingForChoice || clock.Block.IsForceAuto && !clock.Block.IsEnableTapOnForceAuto)
                return;
            var key = session.TrainingCut;
            if (key && !key.IsPrologueCutt)
            {
                if (!trainingKey && clock.FrameCount < session.TrainingStart + key.DelayFrame)
                    UpdateTraining(true);
                if (trainingPlayer != null && trainingKey == key)
                {
                    trainingFastForward = true;
                }
                return;
            }
            if (!key && clock.WithinUpcomingTraining()) return;
            if (clock.TapBeforeFirstText())
            {
                if (key && key.IsPrologueCutt && session.TrainingCut == key)
                    session.SyncPrologueTap(false);
                return;
            }
            bool advancingPrologue = key && key.IsPrologueCutt && clock.TextComplete && clock.TextClip;
            if (clock.RequestAdvance() && key && key.IsPrologueCutt)
                session.SyncPrologueTap(advancingPrologue);
        }

        private sealed class PreparedTraining
        {
            internal GachaCutInPlayer Player;
            internal RenderTexture Target;
            internal Camera Camera;
        }
        private readonly Dictionary<StoryTimelineTrainingCuttClipData, PreparedTraining> preparedTraining = new Dictionary<StoryTimelineTrainingCuttClipData, PreparedTraining>();
        private Camera trainingCamera;

        internal static IEnumerable<StoryTimelineTrainingCuttClipData> TrainingCuts(StoryTimelineData timeline) =>
            timeline.BlockList.Select(block => block.TrainingCuttTrack)
                .Where(track => track?.Enable == true && track.ClipList != null)
                .SelectMany(track => track.ClipList.OfType<StoryTimelineTrainingCuttClipData>())
                .Where(key => key && key.IsEnableClip);

        internal IEnumerator PrepareTraining()
        {
            foreach (var key in TrainingCuts(session.Timeline).Distinct())
            {
                var prepared = CreatePreparedTraining(key);
                if (prepared != null) preparedTraining.Add(key, prepared);
                yield return null;
            }
        }

        private PreparedTraining CreatePreparedTraining(StoryTimelineTrainingCuttClipData key)
        {
            var context = key.CutInContextList?.FirstOrDefault();
            if (context == null) return null;
            int command = context.CommandId;
            string path;
            int? worksheet = null;
            if (key.IsPrologueCutt || context.IsPrologueCutt)
            {
                string name = $"prologue{command / 1000000:D3}_c{command / 1000 % 1000:D3}";
                if (command % 1000 != 0) name += $"_c{command % 1000:D3}";
                path = $"cutt/cutin/outgame/{name}/{name}";
            }
            else if (key.IsStoryLandScapeCutt || context.IsStoryLandScapeCutt)
            {
                string name = $"set_{command / 100:D3}_{command % 100:D2}_mainstory_{context.StoryLabel}".ToLowerInvariant();
                path = $"cutt/cutin/set/{name}/{name}";
            }
            else
            {
                path = key.OrdinaryCutPath();
                if (path == null) return null;
                worksheet = context.CuttIndex;
            }
            if (!UmaViewerMain.Instance.AbList.ContainsKey(path)) return null;
            var camera = new GameObject("Prepared Story cut camera", typeof(Camera)).GetComponent<Camera>();
            camera.transform.SetParent(root.transform, false);
            camera.CopyFrom(session.Scene.Camera);
            camera.enabled = false;
            var target = new RenderTexture(Mathf.Max(1,session.Scene.Camera.pixelWidth), Mathf.Max(1,session.Scene.Camera.pixelHeight), 24);
            target.Create();
            GachaCutInPlayer player = null;
            try
            {
                player = new GachaCutInPlayer(camera, target, Array.Empty<int>(), 0);
                player.SetAudioPaused(true);
                var stage = session.TrainingStage(key);
                player.LoadStoryCut(path, context, worksheet, stage.Background, session.TrainingMotions(key),
                    stage.Environment, session.Scene.DirectionalLight);
                player.RenderFrame(target);
                player.SetStoryPreparedActive(false);
                return new PreparedTraining { Player = player, Target = target, Camera = camera };
            }
            catch
            {
                player?.Dispose();
                target.Release(); UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(camera.gameObject);
                throw;
            }
        }

        private void DisposePreparedTraining()
        {
            foreach (var prepared in preparedTraining.Values)
            {
                prepared.Player.Dispose();
                prepared.Target.Release(); UnityEngine.Object.Destroy(prepared.Target);
                UnityEngine.Object.Destroy(prepared.Camera.gameObject);
            }
            preparedTraining.Clear();
        }

        private void UpdateTraining(bool skipping = false)
        {
            var playback = session.Playback;
            var key = session.TrainingCut;
            int start = session.TrainingStart;
            if (!key)
            {
                if (trainingPlayer != null || trainingKey) ReleaseTraining();
                return;
            }
            if (trainingKey != key || trainingStart != start)
            {
                ReleaseTraining();
                if (!skipping && playback.FrameCount < start + key.DelayFrame) return;
                trainingKey = key;
                trainingStart = start;
                if (!preparedTraining.TryGetValue(key, out var prepared)) prepared = CreatePreparedTraining(key);
                if (prepared == null) return;
                preparedTraining.Remove(key);
                trainingPlayer = prepared.Player;
                trainingTarget = prepared.Target;
                trainingCamera = prepared.Camera;
                trainingPlayer.SetStoryPreparedActive(true);
                if (!trainingSurface)
                {
                    var node = new GameObject("Story training cut", typeof(RectTransform), typeof(Canvas), typeof(RawImage));
                    node.layer = root.layer;
                    var rect = (RectTransform)node.transform;
                    rect.SetParent(root.transform, false);
                    rect.anchorMin = rect.offsetMin = Vector2.zero;
                    rect.anchorMax = Vector2.one;
                    rect.offsetMax = Vector2.zero;
                    var canvas = node.GetComponent<Canvas>();
                    canvas.overrideSorting = true;
                    canvas.sortingOrder = -1;
                    trainingSurface = node.GetComponent<RawImage>();
                    trainingPresentation = new Material(Resources.Load<Shader>("GachaPresentation"));
                    trainingSurface.material = trainingPresentation;
                    trainingSurface.raycastTarget = false;
                }
                trainingSurface.texture = trainingTarget;
                trainingSurface.enabled = true;
            }
            if (trainingPlayer == null) return;
            if (trainingFastForward)
            {
                // Native Story's high-speed clock is 8x. Keep the cut's intermediate
                // physics, but spread that work over display frames instead of
                // blocking the click handler until the entire cut has finished.
                float target = Mathf.Min(trainingPlayer.StoryEndTime,
                    trainingTime + Mathf.Min(Time.unscaledDeltaTime, 1f / 60f) * 8f);
                trainingPlayer.SkipStoryToTime(target);
                trainingTime = trainingPlayer.StoryTime;
                if (trainingTime >= trainingPlayer.StoryEndTime || trainingPlayer.Finished)
                {
                    trainingFastForward = false;
                    session.Playback.ScheduleTrainingWarp((trainingStart + key.DelayFrame) *
                        (float)StoryTimelinePlayback.FrameDuration + trainingPlayer.StoryEndTime);
                }
                if (!trainingPlayer.Finished) trainingPlayer.RenderFrame(trainingTarget);
                return;
            }
            float syncTime = (float)session.TrainingSyncTime;
            if (syncTime > trainingTime)
            {
                trainingPlayer.SkipStoryToTime(syncTime);
                trainingTime = syncTime;
            }
            float seconds = Mathf.Max(0f, (float)session.TrainingElapsed);
            trainingPlayer.Tick(Mathf.Max(0f, seconds - trainingTime));
            trainingTime = seconds;
            if (!trainingPlayer.Finished) trainingPlayer.RenderFrame(trainingTarget);
        }

        private void ReleaseTraining()
        {
            if (trainingSurface) { trainingSurface.enabled = false; trainingSurface.texture = null; }
            trainingPlayer?.Dispose();
            trainingPlayer = null;
            if (trainingCamera) UnityEngine.Object.Destroy(trainingCamera.gameObject);
            trainingCamera = null;
            trainingKey = null;
            trainingTime = 0f;
            trainingFastForward = false;
            if (trainingTarget)
            {
                trainingTarget.Release();
                UnityEngine.Object.Destroy(trainingTarget);
                trainingTarget = null;
            }
        }
    }
}
