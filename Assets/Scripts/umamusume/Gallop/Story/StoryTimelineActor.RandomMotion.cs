using System;
using System.Collections.Generic;
using System.Linq;
using Gallop.Live;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private readonly Dictionary<int, string[]> randomEars = new Dictionary<int, string[]>();
        private string[] randomTails;
        private int randomEarIndex = -1, randomTailIndex = -1, randomEarType;
        private float randomEarWait, randomTailWait, randomTailTime;
        private bool randomEarEnabled = true, randomTailPlaying;
        private AnimationClipPlayable randomTailPlayable;
        private float randomTailDynamics = 1f;
        private readonly List<(CySpringBoneBase Bone, float Ratio)> randomTailSprings = new List<(CySpringBoneBase, float)>();

        internal static IEnumerable<string> RandomMotionPaths()
        {
            var database = UmaDatabaseController.Instance;
            for (int type = 0; type < 17; type++)
                foreach (string name in database.ReadLiveRandomEarMotionNames((EarType)type))
                {
                    string path = ("3d/motion/event/facial/type00/anm_eve_type00_" + name + "_driven").ToLowerInvariant();
                    if (UmaViewerMain.Instance.AbList.ContainsKey(path)) yield return path;
                }
            foreach (string name in database.ReadStoryRandomMotionNames(2))
            {
                string path = ("3d/motion/event/body/type00/tail/anm_eve_type00_" + name).ToLowerInvariant();
                if (UmaViewerMain.Instance.AbList.ContainsKey(path)) yield return path;
            }
        }

        private float RandomMotionInterval(string part)
        {
            float Seconds(string suffix, float fallback)
            {
                var row = Model.CharaData;
                string column = part + "_random_time_" + suffix;
                return row != null && row.Table.Columns.Contains(column) && !row.IsNull(column)
                    ? Convert.ToSingle(row[column]) / 100f : fallback;
            }
            return UnityEngine.Random.Range(Seconds("min", .8f), Seconds("max", 1.5f));
        }

        private static int NextRandomMotion(int count, int previous)
        {
            if (count == 1) return 0;
            int index = UnityEngine.Random.Range(0, count - (previous >= 0 ? 1 : 0));
            return previous >= 0 && index >= previous ? index + 1 : index;
        }

        private void EnsureEarPlayer()
        {
            if (earPlayer != null) return;
            earLocator = UnityEngine.Object.Instantiate(resources.Load<GameObject>("3d/animator/drivenkeylocator"), Model.transform);
            earPlayer = new LiveEarAnimationPlayer(earLocator);
            randomEarWait = RandomMotionInterval("ear");
        }

        private void PresentEars(StoryTimelineCharaFaceEarClipData ear, float deltaTime, float waitDelta)
        {
            var weights = Model.FaceDrivenKeyTarget.LiveEarState.Weights;
            EnsureEarPlayer();
            if (ear && previousEar != ear)
            {
                randomEarEnabled = !ear.IsImmediate && ear.IsRandomEarMotion;
                if (ear.FaceInfoList1.Count > 0)
                {
                    string path = StoryTimelineEarMotion.Path(ear.FaceInfoList1[0].Name);
                    float duration = ear.IsImmediate ? 0f : .2f;
                    if (path == null)
                    {
                        earPlayer.Clear();
                        weights.Set(0, 0, 1f, duration);
                        weights.Set(0, 1, 1f, duration);
                        randomEarType = 0;
                    }
                    else
                    {
                        var animation = resources.Load<DrivenKeyAnimation>(path);
                        earPlayer.Play(animation, weights, duration);
                        randomEarType = animation.animationEarType?.FirstOrDefault()?.faceType?.FirstOrDefault() is EarType type ? (int)type : 0;
                    }
                    randomEarIndex = -1;
                    randomEarWait = RandomMotionInterval("ear");
                }
                previousEar = ear;
            }
            if (randomEarEnabled && !earPlayer.Playing && (randomEarWait -= waitDelta) <= 0f)
            {
                if (!randomEars.TryGetValue(randomEarType, out var names))
                {
                    names = UmaDatabaseController.Instance.ReadLiveRandomEarMotionNames((EarType)randomEarType)
                        .Select(name => ("3d/motion/event/facial/type00/anm_eve_type00_" + name + "_driven").ToLowerInvariant())
                        .Where(path => UmaViewerMain.Instance.AbList.ContainsKey(path)).ToArray();
                    randomEars.Add(randomEarType, names);
                }
                if (names.Length > 0)
                {
                    randomEarIndex = NextRandomMotion(names.Length, randomEarIndex);
                    earPlayer.Play(resources.Load<DrivenKeyAnimation>(names[randomEarIndex]), weights, .2f);
                }
                randomEarWait = RandomMotionInterval("ear");
            }
            earPlayer.Tick(deltaTime, weights);
            weights.Advance(deltaTime, DrivenKeyComponent.InterpolateType.Linear);
        }

        // Keep the idle motion on the tail layer alongside the six authored inputs.
        private const int RandomTailPort = 6;

        private void PresentRandomTail(float deltaTime, float waitDelta)
        {
            if (randomTails == null)
            {
                randomTails = UmaDatabaseController.Instance.ReadStoryRandomMotionNames(2)
                    .Select(name => ("3d/motion/event/body/type00/tail/anm_eve_type00_" + name).ToLowerInvariant())
                    .Where(path => UmaViewerMain.Instance.AbList.ContainsKey(path)).ToArray();
                var springs = new List<CySpringBoneBase>();
                Model.LiveCySpringController?.FindSpring(springs,
                    name => name == "Sp_Hi_Tail0_B_00" || name == "Sp_Hi_Tail0_B_01", CySpringController.Parts.Tail, false);
                foreach (var spring in springs) randomTailSprings.Add((spring, spring.DynamicsRatio));
                randomTailWait = RandomMotionInterval("tail");
            }
            if (randomTails.Length == 0) return;
            var authored = inputs[1, 0];
            bool authoredTail = authored != null;
            bool blendWithRandom = authored?.Data is StoryTimelineCharaTailMotionClipData tailClip &&
                tailClip.RandomTailBlendTime > 0f && StoryTimelineMotionResolver.FixedTime(tailClip, authored.Frame) <= tailClip.RandomTailBlendTime;
            if (authoredTail && !blendWithRandom)
                randomTailPlaying = false;
            if (!randomTailPlaying && !authoredTail && waitDelta > 0f)
            {
                randomTailWait -= waitDelta;
                if (randomTailWait <= 0f)
                {
                    randomTailIndex = NextRandomMotion(randomTails.Length, randomTailIndex);
                    if (randomTailPlayable.IsValid())
                    {
                        graph.Disconnect(mixers[1], RandomTailPort);
                        randomTailPlayable.Destroy();
                    }
                    randomTailPlayable = AnimationClipPlayable.Create(graph, resources.Load<AnimationClip>(randomTails[randomTailIndex]));
                    randomTailPlayable.SetSpeed(0);
                    randomTailPlayable.SetApplyFootIK(false);
                    graph.Connect(randomTailPlayable, 0, mixers[1], RandomTailPort);
                    randomTailTime = 0f;
                    randomTailPlaying = true;
                }
            }
            if (randomTailPlaying)
            {
                float length = randomTailPlayable.GetAnimationClip().length;
                randomTailTime = Mathf.Min(randomTailTime + deltaTime, length);
                randomTailPlayable.SetTime(Mathf.Min(randomTailTime, length - .00001f));
                if (randomTailTime >= length)
                {
                    randomTailPlaying = false;
                    randomTailWait = RandomMotionInterval("tail");
                }
            }
            float weight = randomTailPlaying ? blendWithRandom ?
                1f - Mathf.Clamp01(StoryTimelineMotionResolver.FixedTime(authored.Data, authored.Frame) /
                    ((StoryTimelineCharaTailMotionClipData)authored.Data).RandomTailBlendTime) : 1f : 0f;
            mixers[1].SetInputWeight(RandomTailPort, weight);
            if (authoredTail && weight > 0f)
                for (int port = 0; port < RandomTailPort; port++)
                    mixers[1].SetInputWeight(port, mixers[1].GetInputWeight(port) * (1f - weight));
            layers.SetInputWeight(1, authoredTail || weight > 0f ? 1f : 0f);
            randomTailDynamics = Mathf.MoveTowards(randomTailDynamics, randomTailPlaying || authoredTail ? 0f : 1f, deltaTime / .5f);
            foreach (var spring in randomTailSprings)
                spring.Bone.DynamicsRatio = spring.Ratio * randomTailDynamics;
        }
    }
}
