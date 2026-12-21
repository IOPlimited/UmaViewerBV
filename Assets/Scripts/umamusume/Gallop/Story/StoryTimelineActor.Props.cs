using System;
using System.Collections.Generic;
using System.Linq;
using Gallop.Live;
using Prize = Gallop.StoryTimelineTypes.CraneGamePrizeSettingData;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        private static readonly string[] PropBones =
        {
            "Hand_Attach_R", "Hand_Attach_L", "Shoulder_R", "Shoulder_L", "Head_attach", "Head_attach_R",
            "Head_attach_L", "Head_height", "Nose", "Position", "Elbow_R", "Elbow_L", "Waist", "Mouth_Root", "Head", "Chest"
        };

        private sealed class StoryProp
        {
            public Transform Node;
            public GameObject Instance;
            public StoryTimelineCharaPropClipData Clip;
            public AnimationClip Motion;
            public StoryTimelineCharaPropClipData MotionKey, PreviousKey;
            public float MotionOffset, LastMotionFrame, PreviousFrame;
            public PlayableGraph BlendGraph;
            public AnimationMixerPlayable BlendMixer;
            public Puppet Puppet;
            public LivePropHandBoneLink HandLink;
            public LivePropPhysics Physics;
            public UmaContainerCharacter Doll;
            public List<Prize> Prizes;
            public List<(GameObject Model, AnimationClip Motion)> PrizeModels;
            public float PrizeTime;
            public Transform Rider, MouthSource;
            public Renderer[] Renderers;
            public Material Material;
            public float FadeAlpha = 1f;
            public int KeyBlock;
            public float ColorProgress;
        }

        private readonly Dictionary<int, StoryProp> props = new Dictionary<int, StoryProp>();
        private readonly List<(int Slot, StoryTimelineCharaPropClipData Clip)> propKeys =
            new List<(int, StoryTimelineCharaPropClipData)>();
        private int nextPropKey;
        private Action<float, CySpringController> stepPropPhysics;
        public int HeadSubId { get; internal set; }
        private readonly List<(int Slot, StoryTimelineCharaPropClipData Clip)> pendingPropKeys =
            new List<(int, StoryTimelineCharaPropClipData)>();

        internal static IEnumerable<(int Slot, StoryTimelineCharaPropClipData Clip)> PropKeys(
            StoryTimelineTypes.StoryTimelineCharaTrackData track)
        {
            if (track?.Enable != true)
                yield break;
            var tracks = new[] { track.StoryTimelineCharaPropTrackData, track.StoryTimelineCharaProp2TrackData,
                track.StoryTimelineCharaProp3TrackData, track.StoryTimelineCharaProp4TrackData };
            for (int slot = 0; slot < tracks.Length; slot++)
                if (tracks[slot]?.Enable == true && tracks[slot].ClipList != null)
                    foreach (var clip in tracks[slot].ClipList.OfType<StoryTimelineCharaPropClipData>())
                        if (clip && clip.IsEnableClip)
                            yield return (slot, clip);
        }

        private static string PropPath(StoryTimelineCharaPropClipData clip)
        {
            if (clip.PropMainId <= 0 || clip.Type != 0 && clip.Type != 2 && clip.Type != 3 && clip.Type != 5)
                return null;
            string id = $"prop{clip.PropMainId:D4}_{clip.PropSubId:D2}";
            return clip.Type == 5 ? $"3d/chara/toonprop/toon_{id}/pfb_toon_{id}" : $"3d/chara/prop/{id}/pfb_chr_{id}";
        }

        private static string PropMotionPath(StoryTimelineCharaPropClipData clip, int charaId)
        {
            if (clip.Type == 2 || string.IsNullOrEmpty(clip.MotionName))
                return null;
            string state = clip.StateType == 0 ? "_s" : clip.StateType == 1 ? "_loop" : clip.StateType == 2 ? "_e" : "";
            if (clip.Type == 4 && clip.UsingDollMotionType == 1)
                return $"3d/motion/mini/event/body/type00/doll/anm_min_eve_type00_{clip.MotionName}{state}_doll".ToLowerInvariant();
            string mirror = clip.MirrorMotion ? "_mirror" : "";
            string ending = clip.Type == 3 ? $"{clip.MotionName}{clip.Suffix}_prop{mirror}" :
                $"{clip.MotionName}{state}_prop{mirror}{clip.Suffix}";
            string path = clip.UniqueMotion && clip.Type != 3
                ? $"3d/motion/event/prop/chara/chr{charaId:D4}_00/anm_eve_chr{charaId:D4}_00_{ending}"
                : $"3d/motion/event/prop/type00/anm_eve_type00_{ending}";
            return path.ToLowerInvariant();
        }

        private static bool IsRiderProp(StoryTimelineCharaPropClipData clip) =>
            clip.Type == 5 && clip.SubType == 1 && clip.Bone == -4;

        internal static IEnumerable<string> PropResourcePaths(StoryTimelineData timeline)
        {
            foreach (var path in PuppetResourcePaths(timeline).Distinct()) yield return path;
            if (timeline.BlockList.SelectMany(block => block.RuntimeCharacterTracks).SelectMany(PropKeys).Any(key => key.Clip.UseOffsetPreset))
                yield return StoryCharaPropOffsetScriptableObject.ResourcePath;
            var cast = timeline.BlockList.SelectMany(block => block.RuntimeCharacterTracks)
                .Where(member => member.Enable && member.CharaId > 0).GroupBy(member => member.GroupIndex)
                .ToDictionary(group => group.Key, group => group.First().CharaId);
            foreach (var block in timeline.BlockList)
                foreach (var member in block.RuntimeCharacterTracks)
                    foreach (var key in PropKeys(member))
                    {
                        string path = PropPath(key.Clip);
                        if (!key.Clip.Show) continue;
                        if (key.Clip.Type != 4)
                        {
                            if (path == null || (key.Clip.SubType != 0 && !IsRiderProp(key.Clip)) ||
                                !UmaViewerMain.Instance.AbList.ContainsKey(path)) continue;
                            yield return path;
                            string cloth = LivePropPhysics.ClothPath(path);
                            if (UmaViewerMain.Instance.AbList.ContainsKey(cloth)) yield return cloth;
                        }
                        cast.TryGetValue(member.GroupIndex, out int charaId);
                        string motion = PropMotionPath(key.Clip, charaId);
                        if (motion != null && UmaViewerMain.Instance.AbList.ContainsKey(motion))
                            yield return motion;
                    }
        }

        private void EnterPropBlock(int index)
        {
            if (index == 0)
            {
                // A replay must start with empty slots until the opening keys fire.
                pendingPropKeys.Clear();
                foreach (var prop in props.Values) HideProp(prop);
            }
            propKeys.Clear();
            nextPropKey = 0;
        }

        private void QueuePropKeys(float frame)
        {
            if (nextPropKey == 0 && propKeys.Count == 0)
            {
                propKeys.AddRange(PropKeys(track).OrderBy(key => key.Clip.StartFrame));
                if (propKeys.Count == 0)
                {
                    nextPropKey = 1;
                    return;
                }
            }
            while (nextPropKey < propKeys.Count && propKeys[nextPropKey].Clip.StartFrame <= frame)
                pendingPropKeys.Add(propKeys[nextPropKey++]);
        }

        private void ApplyProp(int slot, StoryTimelineCharaPropClipData clip)
        {
            props.TryGetValue(slot, out var prop);
            resources.CranePrizes.TryGetValue(clip, out var prizes);
            if (!clip.Show || clip.Type == 2 && prizes == null)
            {
                if (prop != null)
                    HideProp(prop);
                if (clip.Type == 1)
                    FindPropNode(Model.transform, "M_Obj" + clip.ObjectId)?.gameObject.SetActive(false);
                return;
            }
            if (clip.Type == 1)
            {
                if (prop != null)
                    HideProp(prop);
                FindPropNode(Model.transform, "M_Obj" + clip.ObjectId)?.gameObject.SetActive(true);
                return;
            }
            string path = PropPath(clip);
            bool doll = clip.Type == 4 && clip.DollCharaId > 0 && clip.DollDressId > 0;
            bool rider = IsRiderProp(clip);
            if (!doll && (path == null || (clip.SubType != 0 && !rider)))
                return;
            if (!doll && !UmaViewerMain.Instance.AbList.ContainsKey(path))
            {
                // JP LoadProp_Normal drops the previous slot before trying the new prefab.
                if (prop != null)
                {
                    DestroyProp(prop);
                    props.Remove(slot);
                }
                Debug.LogWarning("Story prop is missing from the game index: " + path);
                return;
            }
            Transform parent = clip.Bone == -2 ? OtherPropParent(clip, slot) : PropParent(clip);
            if (!parent || prop != null && parent.IsChildOf(prop.Node))
            {
                if (prop != null)
                    HideProp(prop);
                return;
            }
            bool reuse = prop != null && (doll
                ? prop.Doll && prop.Clip.DollCharaId == clip.DollCharaId && prop.Clip.DollDressId == clip.DollDressId
                : PropPath(prop.Clip) == path && prop.Clip.SubType == clip.SubType && SamePrizes(prop.Prizes, prizes));
            if (!reuse)
            {
                if (prop != null)
                    DestroyProp(prop);
                var node = new GameObject("Story prop " + slot).transform;
                node.SetParent(parent, false);
                var mini = doll ? resources.CreateMini(node, clip.DollCharaId, clip.DollDressId, 0, RenderLayer) : null;
                if (doll && !mini)
                {
                    props.Remove(slot);
                    UnityEngine.Object.Destroy(node.gameObject);
                    return;
                }
                var instance = mini ? mini.gameObject : UnityEngine.Object.Instantiate(resources.Load<GameObject>(path), node, false);
                if (!mini)
                {
                    foreach (var child in instance.GetComponentsInChildren<Transform>(true))
                        child.gameObject.layer = RenderLayer;
                    foreach (var mesh in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        mesh.forceMatrixRecalculationPerRender = true;
                }
                foreach (var animator in instance.GetComponentsInChildren<Animator>(true))
                    animator.enabled = false;
                // Capture only the prop meshes, before an attachable prop can acquire its rider.
                prop = new StoryProp { Node = node, Instance = instance, Doll = mini,
                    Renderers = instance.GetComponentsInChildren<Renderer>(true) };
                // The first renderer belongs to the prop. Dolls and ToonProp use their own shaders.
                if (!mini && clip.Type != 5 && prop.Renderers.Length > 0 &&
                    prop.Renderers[0].sharedMaterial && prop.Renderers[0].sharedMaterial.shader.name.StartsWith("Gallop/3D/Prop/"))
                    prop.Material = prop.Renderers[0].material;
                props[slot] = prop;
                if (prizes != null) AttachPrizes(prop, prizes);
            }
            if (rider)
            {
                var seat = string.IsNullOrEmpty(clip.AttachablePropAttachNode) ? prop.Instance.transform :
                    FindPropNode(prop.Instance.transform, clip.AttachablePropAttachNode);
                if (!seat)
                {
                    HideProp(prop);
                    prop.Clip = clip;
                    return;
                }
                prop.Rider = Model.transform;
                prop.Rider.SetParent(seat, false);
            }
            if (doll && (!reuse || clip.DollFace != prop.Clip.DollFace))
                ApplyDollFace(prop.Doll, clip.DollFace);
            AttachProp(prop, parent, clip, reuse);
            if (!reuse && !doll && LivePropPhysics.Requested(prop.Instance))
            {
                prop.Physics = new LivePropPhysics(prop.Instance, path, null, resources.Load<GameObject>);
                stepPropPhysics ??= StepPropPhysics;
            }
            if (prop.Physics != null)
            {
                // Story allows a prop motion and its spring chains to run together.
                prop.Physics.SetEnabled(clip.EnableCySpring);
                if (!reuse || clip.WarmUpCySpring) prop.Physics.ReserveWarming(1f);
            }
            if (clip.SwapTextureKey >= 0 && (!reuse || prop.Clip.SwapTextureKey != clip.SwapTextureKey))
                SwapPropTexture(prop, clip.SwapTextureKey);
            if (clip.IsResetRootTransform)
            {
                prop.Instance.transform.localPosition = Vector3.zero;
                prop.Instance.transform.localRotation = Quaternion.identity;
                prop.Instance.transform.localScale = Vector3.one;
            }
            string motionPath = prizes != null ? StoryTimelineResources.CraneMotion(prizes.Count) : PropMotionPath(clip, CharacterId);
            var motion = motionPath != null && UmaViewerMain.Instance.AbList.ContainsKey(motionPath)
                ? resources.Load<AnimationClip>(motionPath) : null;
            bool visible = reuse && prop.Instance.activeSelf;
            if (!visible) prop.PrizeTime = -1f;
            prop.Instance.SetActive(true);
            SetPropMotion(prop, clip, motion, visible);
            prop.Clip = clip;
            prop.KeyBlock = blockIndex;
            prop.ColorProgress = -1f;
        }

        private static bool SamePrizes(List<Prize> a, List<Prize> b)
        {
            if (a == b) return true;
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i].CharaId != b[i].CharaId || a[i].DressId != b[i].DressId ||
                    a[i].Face != b[i].Face || a[i].Motion != b[i].Motion || a[i].Scale != b[i].Scale) return false;
            return true;
        }

        private void AttachPrizes(StoryProp prop, List<Prize> prizes)
        {
            prop.Prizes = prizes;
            prop.PrizeModels = new List<(GameObject, AnimationClip)>(prizes.Count);
            for (int i = 0; i < prizes.Count; i++)
            {
                var prize = prizes[i];
                var parent = prop.Instance.transform.Find($"Root/pos{i + 1:D2}");
                if (!parent) continue;
                var model = resources.CreateMini(parent, prize.CharaId, prize.DressId, 0, RenderLayer,
                    prizeOrder: prizes.Count - i);
                if (!model) continue;
                model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                model.transform.localScale = Vector3.one * prize.Scale;
                foreach (var animator in model.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
                ApplyDollFace(model, prize.Face);
                prop.PrizeModels.Add((model.gameObject, resources.Load<AnimationClip>(StoryTimelineResources.CatchMotion(prize))));
            }
        }

        private static void ApplyDollFace(UmaContainerCharacter model, string label)
        {
            var face = UmaDatabaseController.Instance.MiniFaceTypeData.FirstOrDefault(row => row.label == label);
            if (face == null) return;
            foreach (var part in model.GetComponentsInChildren<MeshRenderer>(true))
                switch (part.name)
                {
                    case "M_Eye":
                        new LiveMiniGridTexture(part.material, .25f, .125f, 4, true, true).SetId(face.eye_l);
                        new LiveMiniGridTexture(part.material, .25f, .125f, 4, true).SetId(face.eye_r);
                        break;
                    case "M_Mayu_L":
                    case "M_Mayu_R":
                        new LiveMiniGridTexture(part.material, .25f, .25f, 4)
                            .SetId(part.name == "M_Mayu_L" ? face.eyebrow_l : face.eyebrow_r);
                        break;
                    case "M_Mouth":
                        new LiveMiniGridTexture(part.material, .25f, .125f, 4).SetId(face.mouth);
                        break;
                    case "M_Cheek":
                        part.enabled = face.cheek > 0;
                        break;
                }
        }

        private void ApplyPropDrawOrder(bool main, int body, int alpha, int hair)
        {
            foreach (var prop in props.Values)
            {
                if (!prop.Material || !prop.Instance.activeInHierarchy) continue;
                var shader = ShaderManager.GetShader(IsFading ? ShaderManager.ShaderKinds.PropTransparentToonOutline :
                    ShaderManager.ShaderKinds.PropToonR);
                if (shader && prop.Material.shader != shader) prop.Material.shader = shader;
                SetStoryStencil(prop.Material, main);
                // CharaModelUtil.HeadNodeNameArray covers Head_attach, Head_height and Nose.
                bool head = prop.Clip.Bone >= 4 && prop.Clip.Bone <= 8;
                prop.Material.renderQueue = IsFading ? (head ? alpha : body) :
                    head && prop.Clip.IsOverridePropPriority ? hair : 1999;
            }
        }

        private readonly MaterialPropertyBlock propProperties = new MaterialPropertyBlock();

        private void SwapPropTexture(StoryProp prop, int key)
        {
            var holder = prop.Instance.GetComponent<AssetHolder>();
            var texture = holder ? holder.Get<Texture>($"texture{key:D2}") : null;
            if (!texture || prop.Renderers.Length == 0) return;
            var renderer = prop.Renderers[0];
            renderer.GetPropertyBlock(propProperties);
            propProperties.SetTexture("_MainTex", texture);
            renderer.SetPropertyBlock(propProperties);
        }

        private StoryTimelineTypes.TimelineKeyCharacterColorData propLighting;
        private Vector3 propLightDirection;
        private Color? propLightProbe;

        internal void SetPropLighting(StoryTimelineTypes.TimelineKeyCharacterColorData color, Vector3 direction, Color? probe)
        {
            propLighting = color;
            propLightDirection = direction;
            propLightProbe = probe;
            foreach (var prop in props.Values)
                if (!prop.Doll) prop.ColorProgress = -1f;
        }

        private void ApplyPropColors(StoryProp prop, float frame)
        {
            var clip = prop.Clip;
            var fill = clip.PropColorOverrideData?.FillColorData;
            var outline = clip.PropColorOverrideData?.OutlineData;
            bool tint = fill?.IsValid == true, edge = outline?.IsValid == true;
            bool animate = tint && fill.IsInterpolate || edge && outline.IsInterpolate;
            float progress = !animate || prop.KeyBlock != blockIndex ? 1f :
                Mathf.Clamp01((frame - clip.StartFrame) / Mathf.Max(1, clip.ClipLength));
            bool fade = prop.Material && (fadeAlpha != 1f || prop.FadeAlpha != 1f);
            if (prop.ColorProgress == progress && (!fade || prop.FadeAlpha == fadeAlpha)) return;
            bool lit = !prop.Doll && propLighting != null;

            for (int index = 0; index < prop.Renderers.Length; index++)
            {
                var renderer = prop.Renderers[index];
                if (!renderer) continue;
                bool emissive = index == 0 && prop.ColorProgress < 0f && renderer.sharedMaterial &&
                    renderer.sharedMaterial.HasProperty("_EmissiveIntensity");
                bool probe = index == 0 && !prop.Doll && propLightProbe.HasValue;
                if (!lit && !probe && !emissive && !tint && !edge && !(index == 0 && fade)) continue;
                renderer.GetPropertyBlock(propProperties);
                if (lit)
                {
                    StoryTimelineScene.ApplyBaseColor(propProperties, propLighting, toon: clip.Type == 5, prop: true);
                    propProperties.SetVector("_OriginalDirectionalLightDir", propLightDirection);
                }
                if (probe)
                    propProperties.SetColor("_LightProbeColor", propLightProbe.Value);
                if (emissive) propProperties.SetFloat("_EmissiveIntensity", clip.IsUseEmissive ? 1f : 0f);
                if (tint || index == 0 && fade)
                {
                    Color color = !tint ? (lit ? propProperties.GetColor("_CharaColor") : Color.white) : fill.IsInterpolate
                        ? Color.Lerp(fill.FillColor, fill.FillColorEnd, progress) : fill.FillColor;
                    if (index == 0 && fade) color.a *= fadeAlpha;
                    propProperties.SetColor("_CharaColor", color);
                }
                if (edge)
                {
                    propProperties.SetFloat("_OutlineWidth", outline.IsInterpolate
                        ? Mathf.Lerp(outline.OutlineWidth, outline.OutlineWidthEnd, progress) : outline.OutlineWidth);
                    propProperties.SetColor("_OutlineColor", outline.IsInterpolate
                        ? Color.Lerp(outline.OutlineColor, outline.OutlineColorEnd, progress) : outline.OutlineColor);
                }
                renderer.SetPropertyBlock(propProperties);
            }
            prop.ColorProgress = progress;
            prop.FadeAlpha = fadeAlpha;
        }

        private Transform OtherPropParent(StoryTimelineCharaPropClipData clip, int slot)
        {
            // JP numbers the four tracks from zero. Legacy -1 picks the other of the first pair.
            int other = clip.OtherPropNumber == -1 ? (slot == 0 ? 1 : 0) : clip.OtherPropNumber;
            return other != slot && !string.IsNullOrEmpty(clip.OtherPropTargetBone) &&
                props.TryGetValue(other, out var source)
                ? FindPropNode(source.Instance.transform, clip.OtherPropTargetBone) : null;
        }

        private Transform PropParent(StoryTimelineCharaPropClipData clip)
        {
            if (IsRiderProp(clip)) return TimelineParent;
            // JP GetAttachTransform parents mouth props to the model. Only their pose follows the mouth.
            if (clip.Bone == -3 || clip.Bone == 13) return Model.transform;
            if (clip.Bone == -1) return TimelineParent.parent;
            return clip.Bone >= 0 && clip.Bone < PropBones.Length
                ? FindPropNode(Model.transform, PropBones[clip.Bone]) : null;
        }

        private void AttachProp(StoryProp prop, Transform parent, StoryTimelineCharaPropClipData clip, bool reuse)
        {
            prop.MouthSource = clip.Bone == 13 ? FindPropNode(Model.transform, PropBones[13]) : null;
            // JP links the character reference skeleton only for elbow attachments.
            // Rebind on a head/model change even if the prop slot is reused.
            if (!clip.IsLinkAttachHandBone || (clip.Bone != 10 && clip.Bone != 11))
                prop.HandLink = null;
            else if (prop.HandLink == null || prop.Node.parent != parent)
            {
                var arm = new Dictionary<string, Transform>();
                foreach (var bone in parent.GetComponentsInChildren<Transform>(true))
                    if (!bone.IsChildOf(prop.Node)) arm.TryAdd(bone.name, bone);
                var targets = new Dictionary<string, Transform>();
                foreach (var bone in prop.Instance.GetComponentsInChildren<Transform>(true))
                    targets.TryAdd(bone.name, bone);
                prop.HandLink = new LivePropHandBoneLink(arm, targets, clip.Bone == 11);
            }
            if (prop.Node.parent != parent)
                prop.Node.SetParent(parent, clip.WorldPositionStays && reuse);
            if (!clip.WorldPositionStays || !reuse)
            {
                bool useOffset = clip.Bone == -1 || clip.UseOffset && !clip.UseOffsetPreset;
                prop.Node.localPosition = useOffset ? clip.Position : Vector3.zero;
                prop.Node.localRotation = useOffset ? Quaternion.Euler(clip.Rotation) : Quaternion.identity;
                prop.Node.localScale = useOffset ? clip.Scale : Vector3.one;
                if (clip.UseOffset && clip.UseOffsetPreset)
                {
                    var preset = resources.Load<StoryCharaPropOffsetScriptableObject>(StoryCharaPropOffsetScriptableObject.ResourcePath)
                        .Find(resources.Timeline.name.StartsWith("hometimeline_", StringComparison.Ordinal) ? 1 : 0,
                            CharacterId, clip.UseCommonOffsetPreset ? -1 : HeadSubId,
                            clip.UseCommonOffsetPreset ? -1 : motionDressId, clip);
                    if (preset != null)
                    {
                        prop.Node.localPosition = preset.Position;
                        prop.Node.localRotation = Quaternion.Euler(preset.Rotation);
                        prop.Node.localScale = preset.Scale;
                    }
                }
            }
        }

        private static AnimationMixerPlayable CreatePropMixer(GameObject target, string name,
            AnimationClip current, AnimationClip previous, out PlayableGraph graph)
        {
            var animator = target.GetComponent<Animator>() ?? target.AddComponent<Animator>();
            animator.enabled = true;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var mixer = AnimationMixerPlayable.Create(graph, 2);
            graph.Connect(AnimationClipPlayable.Create(graph, current), 0, mixer, 0);
            graph.Connect(AnimationClipPlayable.Create(graph, previous), 0, mixer, 1);
            AnimationPlayableOutput.Create(graph, name, animator).SetSourcePlayable(mixer);
            graph.Play();
            return mixer;
        }

        private static void EndPropBlend(StoryProp prop)
        {
            if (!prop.BlendGraph.IsValid()) return;
            prop.BlendGraph.Destroy();
            prop.Instance.GetComponent<Animator>().enabled = false;
            prop.PreviousKey = null;
        }

        private void SetPropMotion(StoryProp prop, StoryTimelineCharaPropClipData clip, AnimationClip motion, bool visible)
        {
            EndPropBlend(prop);
            var previous = prop.MotionKey;
            if (!motion && string.IsNullOrEmpty(clip.MotionName) && previous && prop.Motion)
            {
                // JP holds the last named motion at its authored endpoint on an empty key.
                prop.LastMotionFrame = previous.ClipLength;
                return;
            }

            float offset = 0f;
            if (visible && motion && prop.Motion && previous && prop.Clip == previous)
            {
                // The preceding key has played through the tick before this key, even on a skipped frame.
                float played = prop.KeyBlock == blockIndex
                    ? prop.MotionOffset + Mathf.Max(0, clip.StartFrame - previous.StartFrame - 1)
                    : Mathf.Floor(prop.LastMotionFrame);
                if (previous.MotionName == clip.MotionName && previous.StateType == clip.StateType)
                {
                    if (clip.StateType != 3) offset = played;
                }
                else if (clip.BlendTime > 0f && !motion.legacy && !prop.Motion.legacy)
                {
                    prop.PreviousKey = previous;
                    prop.PreviousFrame = played;
                    prop.BlendMixer = CreatePropMixer(prop.Instance, "Story prop motion", motion, prop.Motion, out prop.BlendGraph);
                }
            }
            prop.MotionKey = clip;
            prop.Motion = motion;
            prop.MotionOffset = prop.LastMotionFrame = offset;
        }

        private static float PropSeconds(StoryTimelineCharaPropClipData clip, float elapsed)
        {
            if (clip.PauseStartFrame >= 0 && clip.PauseLength > 0)
                elapsed -= Mathf.Clamp(elapsed - clip.PauseStartFrame, 0f, clip.PauseLength);
            return elapsed / StoryTimelinePlayback.FramesPerSecond;
        }

        private static double PropTime(StoryTimelineCharaPropClipData clip, AnimationClip motion, float seconds) =>
            StoryTimelineMotionResolver.AnimationTime(seconds * clip.MotionSpeed, motion.length, clip.StateType);

        private static void SamplePropMotion(StoryProp prop)
        {
            var clip = prop.MotionKey;
            float seconds = PropSeconds(clip, prop.LastMotionFrame);
            double time = PropTime(clip, prop.Motion, seconds);
            if (prop.BlendGraph.IsValid())
            {
                if (prop.LastMotionFrame <= clip.BlendTime * StoryTimelinePlayback.FramesPerSecond)
                {
                    float ratio = seconds / clip.BlendTime;
                    float weight = clip.Curve != null && clip.Curve.length > 0 ? clip.Curve.Evaluate(ratio) : ratio;
                    var previous = (AnimationClipPlayable)prop.BlendMixer.GetInput(1);
                    // JP advances the outgoing pose by one tick at blend start. Hold that tick at 60 Hz.
                    float previousFrame = prop.PreviousFrame + (ratio == 0f ? prop.LastMotionFrame + 1f : Mathf.Max(1f, prop.LastMotionFrame));
                    previous.SetTime(PropTime(prop.PreviousKey, previous.GetAnimationClip(),
                        PropSeconds(prop.PreviousKey, previousFrame)));
                    prop.BlendMixer.GetInput(0).SetTime(time);
                    prop.BlendMixer.SetInputWeight(0, weight);
                    prop.BlendMixer.SetInputWeight(1, 1f - weight);
                    prop.BlendGraph.Evaluate(0f);
                    return;
                }
                EndPropBlend(prop);
            }
            prop.Motion.SampleAnimation(prop.Instance, (float)time);
        }

        private void StepPropPhysics(float delta, CySpringController owner)
        {
            foreach (var prop in props.Values)
            {
                if (prop.Physics == null || !prop.Clip.EnableCySpring || !prop.Instance.activeInHierarchy) continue;
                prop.Physics.Begin(delta, owner);
                prop.Physics.End();
            }
        }

        private void ApplyPendingProps()
        {
            foreach (var key in pendingPropKeys)
                ApplyProp(key.Slot, key.Clip);
            pendingPropKeys.Clear();
        }

        private void PresentProps(float frame, float eventFrame, float delta)
        {
            ApplyPendingProps();
            foreach (var prop in props.Values)
            {
                if (!prop.Instance.activeSelf) continue;
                // Sample the single-source parent constraint even during manual seeks.
                if (prop.MouthSource)
                    prop.Node.SetPositionAndRotation(prop.MouthSource.position, prop.MouthSource.rotation);
                ApplyPropColors(prop, frame);
                if (prop.PrizeModels != null)
                {
                    prop.PrizeTime = prop.PrizeTime < 0f
                        ? Mathf.Max(0f, frame - prop.Clip.StartFrame) / StoryTimelinePlayback.FramesPerSecond
                        : prop.PrizeTime + delta;
                    if (prop.Motion) prop.Motion.SampleAnimation(prop.Instance, prop.PrizeTime % prop.Motion.length);
                    foreach (var (model, motion) in prop.PrizeModels)
                        motion.SampleAnimation(model, motion.isLooping ? prop.PrizeTime % motion.length : Mathf.Min(prop.PrizeTime, motion.length));
                    continue;
                }
                if (!prop.Motion) continue;
                if (prop.KeyBlock == blockIndex && prop.Clip == prop.MotionKey)
                    prop.LastMotionFrame = prop.MotionOffset + Mathf.Max(0f, frame - prop.MotionKey.StartFrame);
                SamplePropMotion(prop);
            }
            foreach (var pair in props)
            {
                var prop = pair.Value;
                PresentPuppet(prop, pair.Key, eventFrame, delta);
                if (prop.Instance.activeSelf) prop.HandLink?.Apply();
            }
        }

        internal Transform PropAttachment(int id, string attachment, string node)
        {
            // JP first selects a prop by ID and parent bone, then searches inside it.
            // Node is the viewer's extra transform between that bone and the prefab.
            if (string.IsNullOrEmpty(node)) return null;
            foreach (var prop in props.Values)
                if (prop.Instance.activeSelf && prop.Clip.PropMainId * 100 + prop.Clip.PropSubId == id &&
                    prop.Node.parent && prop.Node.parent.name == attachment)
                    return FindPropNode(prop.Instance.transform, node);
            return null;
        }

        private static Transform FindPropNode(Transform root, string node)
        {
            if (root.name == node)
                return root;
            foreach (Transform child in root)
            {
                var found = FindPropNode(child, node);
                if (found)
                    return found;
            }
            return null;
        }

        private static void HideProp(StoryProp prop)
        {
            EndPropBlend(prop);
            if (prop.Rider)
            {
                prop.Rider.SetParent(prop.Node.parent, false);
                prop.Rider = null;
            }
            prop.Instance.SetActive(false);
        }

        private void DestroyProp(StoryProp prop)
        {
            HideProp(prop);
            // A slot can be replaced independently of the props attached to it.
            foreach (var child in props.Values)
                if (child != prop && child.Clip.Bone == -2 && child.Node.IsChildOf(prop.Instance.transform))
                {
                    HideProp(child);
                    child.Node.SetParent(TimelineParent, false);
                }
            prop.Physics?.Dispose();
            if (prop.Material) UnityEngine.Object.Destroy(prop.Material);
            if (prop.Puppet != null && prop.Puppet.Graph.IsValid()) prop.Puppet.Graph.Destroy();
            prop.Node.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(prop.Node.gameObject);
        }

        private void DisposeProps()
        {
            foreach (var prop in props.Values)
                DestroyProp(prop);
            props.Clear();
        }
    }
}
