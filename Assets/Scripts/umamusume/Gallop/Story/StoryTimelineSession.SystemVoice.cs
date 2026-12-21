using System;
using System.Collections.Generic;
using System.Linq;
using Gallop.Live.Cutt;
using UnityEngine;
using static Gallop.StoryTimelineTypes;

namespace Gallop
{
    public sealed partial class StoryTimelineSession
    {
        // StorySystemVoiceMotionModifier expands a voice request before normal
        // resource discovery. Only the session owns the synthesized keys.
        private readonly List<StoryTimelineClipData> voiceClips = new();
        private readonly List<(StoryTimelineBlockData Block, StoryTimelineCharaMotionClipData Start, StoryTimelineCharaMotionClipData Loop, string Path)> voiceStarts = new();

        private void ExpandSystemVoice(StoryTimelineBlockData block, StoryTimelineCharaTrackData track, int character, int dress)
        {
            var keys = track.StoryTimelineCharaMotionTrackData?.ClipList;
            if (keys == null) return;
            for (int i = keys.Count - 1; i >= 0; --i)
            {
                if (!(keys[i] is StoryTimelineCharaMotionClipData key) || !key || !key.IsEnableClip || !key.IsUseSystemVoiceMotion) continue;
                var master = UmaDatabaseController.Instance.LiveSystemTextMasterData;
                var text = master.GetText(character, key.SystemVoiceId);
                var set = text == null ? null : master.GetMotionSet(text.MotionSet);
                if (set == null || string.IsNullOrEmpty(set.BodyMotion))
                {
                    Debug.LogWarning($"Story system voice has no motion for character {character}, voice {key.SystemVoiceId}");
                    keys.RemoveAt(i);
                    continue;
                }

                StoryTimelineCharaMotionClipData Body(int state)
                {
                    var body = UnityEngine.Object.Instantiate(key);
                    voiceClips.Add(body);
                    body.IsUseSystemVoiceMotion = false;
                    body.MotionName = set.BodyMotion;
                    body.StateType = state;
                    return body;
                }
                if (key.IsSystemVoiceMotionStartClip && set.BodyMotionPlayType == 2)
                {
                    var start = Body(0);
                    var loop = Body(1);
                    keys[i] = start;
                    keys.Insert(i + 1, loop);
                    voiceStarts.Add((block, start, loop, motions.Resolve(character, 0, start, 0, dress)));
                }
                else
                {
                    keys[i] = Body(key.IsSystemVoiceMotionEndClip ? 2 : set.BodyMotionPlayType == 1 ? 3 : 1);
                }
                AddVoiceFace(track, key.StartFrame, set);
            }
        }

        private void BindSystemVoiceLengths()
        {
            foreach (var (block, start, loop, path) in voiceStarts)
            {
                int frames = (int)(resources.Load<AnimationClip>(path).length * StoryTimelinePlayback.FramesPerSecond);
                start.OriginalClipLength = frames;
                start.ClipLength = Mathf.Min(frames, loop.ClipLength);
                loop.StartFrame += start.ClipLength;
                loop.ClipLength -= start.ClipLength;
                ExtendSystemVoiceText(block, start);
            }
            voiceStarts.Clear();
        }

        private void ExtendSystemVoiceText(StoryTimelineBlockData block, StoryTimelineCharaMotionClipData start)
        {
            if (start.IsSystemVoiceMotionEndClip) return;
            var text = StoryTimelinePlayback.Texts(block).FirstOrDefault();
            if (!text) return;
            int length = start.StartFrame + start.OriginalClipLength + 45 - text.StartFrame;
            if (length <= text.ClipLength) return;

            // Leave shared assets untouched. Bind translations to the local copy afterwards.
            var local = UnityEngine.Object.Instantiate(text);
            voiceClips.Add(local);
            local.WaitFrame += length - text.ClipLength;
            local.ClipLength = length;
            var keys = block.TextTrack.ClipList;
            keys[keys.IndexOf(text)] = local;
            block.BlockLength = Mathf.Max(block.BlockLength, local.StartFrame + length + 1);
        }

        private void AddVoiceFace(StoryTimelineCharaTrackData track, int frame, LiveSystemTextMotionSet set)
        {
            T Add<T>(List<StoryTimelineClipData> list) where T : StoryTimelineClipData
            {
                var clip = ScriptableObject.CreateInstance<T>();
                voiceClips.Add(clip);
                clip.IsEnableClip = true;
                clip.StartFrame = frame;
                list.Add(clip);
                return clip;
            }

            var gazeTrack = track.StoryTimelineCharaMoveEyeTrackData;
            gazeTrack.Enable = true;
            var gaze = Add<StoryTimelineCharaMoveEyeClipData>(gazeTrack.ClipList ??= new());
            gaze.Type = set.EyeDefault == 1 ? 1 : 0;
            gaze.Direction = 4;
            gaze.Target = "0";

            var faces = UmaDatabaseController.Instance.LiveSystemTextFaceParts;
            if (string.IsNullOrEmpty(set.FaceType)) return;
            var face = faces.GetFace(set.FaceType);
            if (face == null) return;
            var parts = faces.GetParts(face.label);
            var reverse = string.IsNullOrEmpty(face.inverce_face_type) ? parts : faces.GetParts(face.inverce_face_type);
            List<FaceInfo> Parts<T>(FaceParts[] values) where T : Enum => values.Select(value =>
                new FaceInfo { Name = Enum.GetName(typeof(T), value._faceParts), Weight = value._weight }).ToList();

            var brow = Add<StoryTimelineCharaFaceEyebrowClipData>(track.StoryTimelineCharaFaceEyebrowTrackData.ClipList ??= new());
            brow.FaceInfoList1 = Parts<LiveTimelineDefine.FacialEyebrowId>(parts._eyebrowL);
            brow.FaceInfoList2 = Parts<LiveTimelineDefine.FacialEyebrowId>(parts._eyebrowR);
            var eye = Add<StoryTimelineCharaFaceEyeClipData>(track.StoryTimelineCharaFaceEyeTrackData.ClipList ??= new());
            eye.FaceInfoList1 = Parts<LiveTimelineDefine.FacialEyeId>(parts._eyeL);
            eye.FaceInfoList2 = Parts<LiveTimelineDefine.FacialEyeId>(parts._eyeR);
            eye.IsPupli = eye.IsEyeBlinkEnabled = eye.AutoBlink = true;
            var mouth = Add<StoryTimelineCharaFaceMouthClipData>(track.StoryTimelineCharaFaceMouthTrackData.ClipList ??= new());
            mouth.IsOpenDefault = face.mouth_shape_type == 2;
            mouth.FaceInfoList1 = Parts<LiveTimelineDefine.FacialMouthId>(face.mouth_shape_type == 1 ? reverse._mouth : parts._mouth);
            mouth.FaceInfoList2 = Parts<LiveTimelineDefine.FacialMouthId>(face.mouth_shape_type == 2 ? reverse._mouth : parts._mouth);
        }
    }
}
