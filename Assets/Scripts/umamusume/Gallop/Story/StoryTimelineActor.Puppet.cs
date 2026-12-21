using System.Collections.Generic;
using System.Linq;
using Gallop.Live.Cutt;
using Gallop.Model.Component;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private const string PuppetPoses = "3d/motion/simpledummy/anm_facial_prop7002_00_";
        private static string PuppetSettings(StoryTimelineCharaPropClipData clip) =>
            $"3d/chara/prop/prop{clip.PropMainId:D4}_{clip.PropSubId:D2}/ast_lipsync_param{clip.PropMainId:D4}_{clip.PropSubId:D2}";

        private static IEnumerable<string> PuppetResourcePaths(StoryTimelineData timeline)
        {
            foreach (var block in timeline.BlockList)
                foreach (var track in block.RuntimeCharacterTracks)
                    foreach (var pair in PropKeys(track))
                    {
                        var path = PuppetSettings(pair.Clip);
                        if (!UmaViewerMain.Instance.AbList.ContainsKey(path)) continue;
                        yield return path;
                        yield return PuppetPoses + "01";
                        yield return PuppetPoses + "02";
                    }
        }

        private sealed class Puppet
        {
            public PlayableGraph Graph;
            public AnimationMixerPlayable Mixer;
            public LipSyncForPuppetBehaviourAsset Settings;
            public StoryTimelineCharaPropPuppetClipData Key;
            public float From, Weight, Age;
            public int Duration;
            public StoryTimelineTextClipData Utterance;
            public int VoiceFrame = -1, PoseIndex;
            public LipSyncDataFile VoiceFile;
            public readonly List<VoicePose> Poses = new List<VoicePose>();
            public float VoiceEnd;
            public MouthPhase Phase;
        }

        private enum MouthPhase { Closed, Opening, Open, Closing }
        private readonly Dictionary<int, (LipSyncDataFile File, StoryTimelineTextClipData Text, int Block)> puppetVoices =
            new Dictionary<int, (LipSyncDataFile, StoryTimelineTextClipData, int)>();
        internal void ClearPuppetVoices() => puppetVoices.Clear();
        internal void BindPuppetVoice(int propId, LipSyncDataFile file, StoryTimelineTextClipData text) =>
            puppetVoices[propId] = (file, text, blockIndex);

        private const float PuppetFrameSeconds = 0.0333333f;

        private struct VoicePose
        {
            public float Start, From, To;
            public int Wait;
            public MouthPhase Phase;
        }

        private static void PrepareVoice(Puppet puppet, LipSyncDataFile file)
        {
            var settings = puppet.Settings;
            var rows = file.datas;
            puppet.Poses.Clear();
            puppet.PoseIndex = 0;
            puppet.VoiceEnd = rows.Length == 0 ? 0f : rows[rows.Length - 1].Time / 1000f;
            int row = -1;
            float age = 0f;
            var pose = new VoicePose();
            while (pose.Start < puppet.VoiceEnd && puppet.Poses.Count < 1024)
            {
                if ((int)(age / PuppetFrameSeconds) > pose.Wait)
                {
                    float milliseconds = pose.Start * 1000f;
                    while (row + 1 < rows.Length && rows[row + 1].Time <= milliseconds) row++;
                    int vowel = row < 0 ? 0 : rows[row].MouthId;
                    float target = vowel > 0 && vowel <= settings._maxVowelWeightArray.Length
                        ? settings._maxVowelWeightArray[vowel - 1] : 0f;
                    if (pose.Phase != MouthPhase.Closed || target > 0f)
                    {
                        pose.Phase = (MouthPhase)(((int)pose.Phase + 1) % 4);
                        pose.From = pose.To;
                        if (pose.Phase == MouthPhase.Opening) pose.To = target;
                        else if (pose.Phase == MouthPhase.Closing) pose.To = 0f;
                        pose.Wait = pose.Phase switch
                        {
                            MouthPhase.Closed => target > 0f ? settings._closeWaitFrameBeginEnd.x : 0,
                            MouthPhase.Opening => settings._openingWaitFrameBeginEnd.x,
                            MouthPhase.Open => settings._openWaitFrameBeginEnd.x,
                            _ => settings._closingWaitFrameBeginEnd.x
                        };
                        age = 0f;
                    }
                }
                puppet.Poses.Add(pose);
                float span = (pose.Wait + 1) * PuppetFrameSeconds;
                pose.Start += span;
                age += span;
            }
        }

        private static float VoiceMouth(Puppet puppet, LipSyncDataFile file, StoryTimelineTextClipData text, int frame)
        {
            if (text != puppet.Utterance || file != puppet.VoiceFile)
            {
                puppet.Utterance = text;
                puppet.VoiceFile = file;
                PrepareVoice(puppet, file);
            }
            puppet.VoiceFrame = frame;
            if (puppet.Poses.Count == 0) return 0f;
            float time = frame * PuppetFrameSeconds;
            int lastFrame = Mathf.FloorToInt(puppet.VoiceEnd / PuppetFrameSeconds);
            if (lastFrame * PuppetFrameSeconds > puppet.VoiceEnd) lastFrame--;
            if (text.VoiceLength >= 0) lastFrame = Mathf.Min(lastFrame, text.VoiceLength);
            float sample = Mathf.Min(frame, lastFrame) * PuppetFrameSeconds;
            while (puppet.PoseIndex > 0 && puppet.Poses[puppet.PoseIndex].Start > sample) puppet.PoseIndex--;
            while (puppet.PoseIndex + 1 < puppet.Poses.Count && puppet.Poses[puppet.PoseIndex + 1].Start <= sample)
                puppet.PoseIndex++;
            var pose = puppet.Poses[puppet.PoseIndex];
            if (frame > lastFrame && (pose.Phase == MouthPhase.Opening || pose.Phase == MouthPhase.Open))
            {
                pose = new VoicePose { Phase = MouthPhase.Closing, From = pose.To, Start = (lastFrame + 1) * PuppetFrameSeconds,
                    Wait = puppet.Settings._closingWaitFrameBeginEnd.x };
            }
            int local = (int)((time - pose.Start) / PuppetFrameSeconds);
            puppet.Phase = pose.Phase == MouthPhase.Closing && frame > lastFrame && local > pose.Wait ? MouthPhase.Closed : pose.Phase;
            float progress = pose.Wait > 0 ? Mathf.Clamp01((float)local / pose.Wait) : (pose.From <= pose.To ? 1f : 0f);
            return LiveTimelineEasing.GetValue((LiveTimelineEasing.Type)puppet.Settings._easingType, progress,
                pose.From, pose.To - pose.From, 1f);
        }

        private void PresentPuppet(StoryProp prop, int slot, float frame, float delta)
        {
            if (!prop.Instance.activeSelf || !prop.Clip) return;
            var layer = slot switch { 0 => track?.StoryTimelineCharaPropPuppetTrackData,
                1 => track?.StoryTimelineCharaPropPuppet2TrackData, 2 => track?.StoryTimelineCharaPropPuppet3TrackData,
                _ => track?.StoryTimelineCharaPropPuppet4TrackData };
            var key = layer?.Enable == true ? Latest<StoryTimelineCharaPropPuppetClipData>(layer.ClipList, frame) : null;
            bool hasVoice = puppetVoices.TryGetValue(prop.Clip.PropMainId, out var voice) && voice.Block == blockIndex;
            var puppet = prop.Puppet;
            if (puppet == null)
            {
                if ((!key && !hasVoice) || !UmaViewerMain.Instance.AbList.ContainsKey(PuppetSettings(prop.Clip))) return;
                var node = FindPropNode(prop.Instance.transform, "Object0");
                if (!node) return;
                puppet = new Puppet { Settings = resources.Load<LipSyncForPuppetBehaviourAsset>(PuppetSettings(prop.Clip)) };
                var open = resources.Load<AnimationClip>(PuppetPoses + "01");
                var closed = resources.Load<AnimationClip>(PuppetPoses + "02");
                prop.Puppet = puppet;
                puppet.Mixer = CreatePropMixer(node.gameObject, "Story puppet mouth", open, closed, out puppet.Graph);
            }
            if (key != puppet.Key)
            {
                puppet.Key = key;
                puppet.From = puppet.Weight;
                puppet.Age = 0f;
                puppet.Duration = key && key.IsImmediate && key.IsEnableManualLipSync ? 0 :
                    key && key.IsEnableManualLipSync && key.Weight > puppet.Weight ?
                    puppet.Settings._openingWaitFrameBeginEnd.x : puppet.Settings._closingWaitFrameBeginEnd.x;
            }
            if (puppet.Key && puppet.Key.IsEnableManualLipSync)
            {
                var elapsed = puppet.Duration <= 0 ? 1f : Mathf.Clamp01(Mathf.Floor(puppet.Age * 30f + .0001f) / puppet.Duration);
                puppet.Weight = LiveTimelineEasing.GetValue((LiveTimelineEasing.Type)puppet.Settings._easingType,
                    elapsed, puppet.From, puppet.Key.Weight - puppet.From, 1f);
                puppet.Age += delta;
            }
            else if (hasVoice)
                puppet.Weight = VoiceMouth(puppet, voice.File, voice.Text, Mathf.Max(0, Mathf.FloorToInt(frame - voice.Text.StartFrame)));
            else
            {
                if (puppet.Utterance)
                {
                    puppet.Utterance = null;
                    puppet.Age = 0f;
                    puppet.From = puppet.Weight;
                    puppet.Duration = puppet.Settings._closingWaitFrameBeginEnd.x;
                }
                float progress = puppet.Duration <= 0 ? 1f : Mathf.Clamp01(Mathf.Floor(puppet.Age * 30f + .0001f) / puppet.Duration);
                puppet.Weight = LiveTimelineEasing.GetValue((LiveTimelineEasing.Type)puppet.Settings._easingType,
                    progress, puppet.From, -puppet.From, 1f);
                puppet.Age += delta;
            }
            puppet.Mixer.SetInputWeight(0, Mathf.Clamp01(puppet.Weight));
            puppet.Mixer.SetInputWeight(1, Mathf.Clamp01(1f - puppet.Weight));
            puppet.Graph.Evaluate(0f);
        }
    }
}
