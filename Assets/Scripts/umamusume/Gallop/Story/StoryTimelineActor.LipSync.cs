using System;
using System.Collections.Generic;
using System.Linq;
using Gallop.Live;
using Gallop.Live.Cutt;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private sealed class LipOwner : ILiveLipSyncOwner
        {
            private readonly StoryTimelineActor actor;
            public float Delta;
            public LipOwner(StoryTimelineActor owner) { actor = owner; }
            public bool HasOwner => actor.Model;
            public float DeltaTime => Delta;
            public float EngineDeltaTime => Delta;
            public FaceParts[] StoredMouth { get; set; } = new[] { new FaceParts { _faceParts = 0, _weight = 1f } };
            public void SetMouth(FaceParts[] parts, float weight, float duration) =>
                actor.Model.FaceDrivenKeyTarget.SubmitLiveSystemTextMouth(parts, weight, duration);
        }

        private LipOwner lipOwner;
        private LiveLipSyncRuntime lipPlayer;
        private LipSyncDataFile lipFile;
        private StoryTimelineTextClipData lipText;
        private int lipBlock;
        private float lipSampleFrame = -1f;
        private StoryTimelineCharaFaceMouthClipData lipMouth;
        private StoryTimelineCharaMouthClipData lipShape;
        private bool lipOverride;

        private void EnsureLipSync()
        {
            if (lipOwner != null)
                return;
            lipOwner = new LipOwner(this);
            lipPlayer = new LiveLipSyncRuntime(lipOwner);
        }

        private void SetStoryMouth(StoryTimelineCharaFaceMouthClipData mouth, bool restoring)
        {
            if (mouth == lipMouth)
                return;
            EnsureLipSync();
            var open = MouthParts(mouth.FaceInfoList1);
            var close = MouthParts(mouth.FaceInfoList2);
            lipOwner.StoredMouth = mouth.IsOpenDefault ? open : close;
            lipPlayer.SetMouthType(lipOwner.StoredMouth, mouth.IsOpenDefault, mouth.IsOpenDefault ? close : open);
            lipOwner.SetMouth(lipOwner.StoredMouth, 1f, mouth.IsImmediate && !restoring ? 0f : .2f);
            lipMouth = mouth;
        }

        private FaceParts[] MouthParts(List<StoryTimelineTypes.FaceInfo> values)
        {
            if (values == null)
                return Array.Empty<FaceParts>();
            return values.Select(value =>
            {
                int index = value.Name == "Base" ? 0 : Model.FaceDrivenKeyTarget.MouthMorphs
                    .FirstOrDefault(morph => morph.tag == value.Name)?.index ?? -1;
                if (index < 0)
                    throw new InvalidOperationException("Story mouth part is not mapped: " + value.Name);
                return new FaceParts { _faceParts = index, _weight = value.Weight };
            }).ToArray();
        }

        public void StartLipSync(LipSyncDataFile file, StoryTimelineTextClipData text = null)
        {
            if (lipOwner == null && file == null)
                return;
            EnsureLipSync();
            if (lipFile != null)
            {
                lipPlayer.Stop(false);
                lipOverride = false;
            }
            var open = lipPlayer.OpenMouth;
            var close = lipPlayer.CloseMouth;
            lipPlayer = new LiveLipSyncRuntime(lipOwner) { OpenMouth = open, CloseMouth = close };
            lipFile = file;
            lipText = text;
            lipBlock = blockIndex;
            lipSampleFrame = -1f;
        }

        private void SampleLipSync(float frame, float delta, bool drivenMouth)
        {
            if (lipOwner == null)
                return;
            lipOwner.Delta = delta;
            var mouthTrack = track.StoryTimelineCharaMouthTrackData;
            var shape = mouthTrack?.Enable == true ? Latest<StoryTimelineCharaMouthClipData>(mouthTrack.ClipList, frame) : null;
            if (shape && frame >= shape.StartFrame + shape.ClipLength)
                shape = null;
            if (shape != lipShape)
            {
                lipShape = shape;
                lipOverride = shape;
            }
            if (lipFile != null && (lipSampleFrame != frame || lipBlock != blockIndex))
            {
                float elapsedFrames = frame - (lipText ? lipText.StartFrame : 0);
                int milliseconds = (int)(elapsedFrames * (1000.0 / StoryTimelinePlayback.FramesPerSecond));
                int index = Array.FindLastIndex(lipFile.datas, row => row.Time <= milliseconds);
                bool completed = lipBlock != blockIndex || (lipText && lipText.VoiceLength >= 0
                    ? elapsedFrames > lipText.VoiceLength : milliseconds >= lipFile.voiceTime);
                if (completed)
                {
                    lipPlayer.Stop(false);
                    lipFile = null;
                    lipOverride = false;
                }
                else if (index >= 0 && milliseconds > 0)
                {
                    lipOwner.Delta = 1f / StoryTimelinePlayback.FramesPerSecond;
                    if (lipOverride)
                    {
                        var row = lipFile.datas[index];
                        int volume = lipFile.version == 2
                            ? (int)(UnityEngine.Mathf.Pow(10f, row.Decibel / 20f) * 10000f) : row.Volume;
                        lipPlayer.Play(shape.Type, volume, enableSync: shape.Type != 1);
                    }
                    else
                        lipPlayer.Play(lipFile, index);
                }
                lipSampleFrame = frame;
            }
            if (!drivenMouth || lipFile != null)
                Model.FaceDrivenKeyTarget.AdvanceStoryLipSync(delta);
        }
    }
}
