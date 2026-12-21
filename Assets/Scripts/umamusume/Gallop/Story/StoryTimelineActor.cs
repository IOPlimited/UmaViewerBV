using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Rendering;
using Gallop.Live;
using Part = Gallop.Live.LiveModelRenderQueue.Part;
using UnityEngine.Playables;

namespace Gallop
{
    public sealed partial class StoryTimelineActor : IDisposable
    {
        private sealed class MotionInput
        {
            public StoryTimelineMotionClipDataBase Data;
            public AnimationClip Clip;
            public string MotionSePath;
            public AnimationClipPlayable Playable, HipPlayable;
            public float Frame;
            public int StateType;
            public int BlockIndex;
            public bool IsFK, ForceIK;
            public StoryTimelineMotionClipDataBase PreviousData;
            public double PreviousElapsedTime;
            public double ElapsedTime;
        }

        private readonly StoryTimelineResources resources;
        private readonly StoryTimelineMotionResolver resolver;
        private readonly PlayableGraph graph;
        private readonly AnimationLayerMixerPlayable layers;
        private readonly AnimationMixerPlayable[] mixers = new AnimationMixerPlayable[18];
        private readonly MotionInput[,] inputs = new MotionInput[18, 6];
        private readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
        private readonly List<AvatarMask> masks = new List<AvatarMask>();
        private StoryTimelineTypes.StoryTimelineCharaTrackData track;
        private int blockIndex = -1;
        private StoryTimelinePlayback playback;
        private readonly Transform initialParent;
        private bool disposed;
        private readonly StoryTimelineScene scene;
        private readonly AnimationPlayableOutput bodyOutput;
        private readonly float? homeHipOffset;
        private StoryTimelineCharaClipData previousVisibility;
        private bool visibilityCompleted;
        private StoryTimelineCharaOffsetTransformClipData offset;
        private bool offsetEnded;
        private Transform cancelBone;
        private StoryTimelineCharaOffsetTransformClipData cancelSettings;
        private StoryTimelineCharaEnvClipData previousEnvironment;
        private int lightingRevision = -1;
        private const int TurnLayer = 7;
        private Transform turnPosition => rig.Position;
        private Transform spotlightHip;
        internal Transform SpotlightHip => spotlightHip ? spotlightHip :
            spotlightHip = Model.transform.Find("Position/Hip");
        private readonly float heightAdjustment;
        private bool adjustPositionY;
        private Transform turnHead => rig.Head;
        private StoryTimelineCharaTurnClipData turn;
        private float heldTurnAngle;
        private AnimationClipPlayable turnMotion;
        private Quaternion headCompensation = Quaternion.identity;

        private void RestoreHeadRotation()
        {
            if (turnHead && headCompensation != Quaternion.identity)
                turnHead.localRotation *= Quaternion.Inverse(headCompensation);
            headCompensation = Quaternion.identity;
        }
        private readonly HashSet<StoryTimelineClipData> partsKeys = new HashSet<StoryTimelineClipData>();

        public UmaContainerCharacter Model => rig.Model;
        internal Renderer[] ModelRenderers => rig.Renderers;
        public int CharacterId { get; }
        private readonly int motionDressId;
        public Transform TimelineParent { get; }
        public int GroupIndex { get; }
        internal int RenderLayer => GroupIndex == 20 ? StoryTimelineScene.FaceCutoutLayer : StoryTimelineScene.CharacterLayer;
        internal bool IsFadingOut => !visibilityCompleted && previousVisibility && !previousVisibility.IsFadeIn;
        private readonly MaterialPropertyBlock fadeBlock = new MaterialPropertyBlock();
        private float fadeAlpha = 1f;
        private readonly Dictionary<Material, (Shader Shader, int Queue)> fadeMaterials = new Dictionary<Material, (Shader, int)>();
        private bool fadeShadersActive;

        private static void SetStoryStencil(Material material, bool main)
        {
            if (!material.HasProperty("_StencilMask")) return;
            material.SetInt("_StencilMask", 100);
            material.SetInt("_StencilComp", (int)(main ? CompareFunction.NotEqual : CompareFunction.Always));
            material.SetInt("_StencilOp", (int)(main ? StencilOp.IncrementSaturate : StencilOp.Replace));
        }

        // JP EventTimelineModelController.UpdateGraphicSettings and SetupRenderer.
        internal void ApplyDrawOrder(LiveModelRenderQueue.ActorBinding actor, int order)
        {
            bool single = actor.depthOverride.HasValue;
            bool sub = actor.depthOverride == 2f;
            bool main = single && !sub && !PairMotion;
            if (single && !PairMotion && (!sub || IsFading)) order += 9;
            int b = LiveModelRenderQueue.BaseQueue(order);
            int body = IsFading ? (resources.Hall != null ? 3000 : 2300) - 1 - b : single ? 2000 - b : 2000;
            int tail = IsFading || single && !sub ? body + 1 : 2000;
            int alpha = (sub ? tail : body) + 2;
            Model.LiveSweat?.SetRenderQueue(alpha - 1);
            foreach (var binding in actor.materials)
            {
                var material = binding.material;
                if (!material) continue;
                // Droplets are spawned outside the model's RendererHolder and keep their own stencil test.
                if (single && binding.part != Part.TearDrop) SetStoryStencil(material, main);
                material.renderQueue = binding.part switch
                {
                    Part.Body => body,
                    Part.Tail => tail,
                    Part.Alpha => alpha + binding.queueOffset,
                    Part.FaceEffect or Part.TearDrop => alpha - 1,
                    Part.HairBillboard when IsFading => body - 5,
                    Part.BodyBillboard when IsFading => body - 1,
                    Part.Head or Part.Eye or Part.Jaw or Part.Hair or Part.HairProp when IsFading => body - 1,
                    Part.FaceSkin or Part.FaceProp or Part.HeadObj or Part.HeadWithoutHair when IsFading => body - 2,
                    Part.Mayu or Part.Attachment when IsFading => body,
                    _ => LiveModelRenderQueue.Queue(binding.part, order, binding.queueOffset)
                };
            }
            ApplyPropDrawOrder(main, body, alpha, 1998 - b);
        }

        private void SetFadeAlpha(float alpha)
        {
            bool fading = alpha < 1f;
            if (fading != fadeShadersActive)
            {
                if (fading)
                {
                    foreach (var material in Model.Renderers.Where(renderer => renderer).SelectMany(renderer => renderer.sharedMaterials).Where(material => material).Distinct())
                    {
                        string kind = "Character" + material.shader.name.Replace("Gallop/3D/Chara/", "").Replace("/", "");
                        string alphaKind = kind.Contains("TSER") ? kind.Replace("TSER", "TSERA") :
                            kind == "CharacterToonEyeT" ? "CharacterToonEyeTA" :
                            kind.StartsWith("CharacterToonMayu", StringComparison.Ordinal) ? kind.Replace("ToonMayu", "ToonMayuA") : null;
                        if (alphaKind == null || !Enum.TryParse(alphaKind, out ShaderManager.ShaderKinds shaderKind)) continue;
                        var shader = ShaderManager.GetShader(shaderKind);
                        if (!shader) continue;
                        int queue = material.renderQueue;
                        fadeMaterials[material] = (material.shader, queue);
                        material.shader = shader;
                        material.renderQueue = queue + 1000;
                    }
                }
                else
                {
                    foreach (var entry in fadeMaterials)
                        if (entry.Key)
                        {
                            entry.Key.shader = entry.Value.Shader;
                            entry.Key.renderQueue = entry.Value.Queue;
                        }
                    fadeMaterials.Clear();
                }
                fadeShadersActive = fading;
            }
            fadeAlpha = alpha;
            foreach (var renderer in Model.Renderers)
            {
                if (!renderer) continue;
                renderer.GetPropertyBlock(fadeBlock);
                var tint = fadeBlock.HasColor("_CharaColor") ? fadeBlock.GetColor("_CharaColor") : Color.white;
                tint.a = alpha;
                fadeBlock.SetColor("_CharaColor", tint);
                renderer.SetPropertyBlock(fadeBlock);
            }
            Model.SetLiveSweatCharacterFade(alpha < 1f, alpha);
        }

        public StoryTimelineActor(UmaContainerCharacter model, int groupIndex, StoryTimelineResources owner,
            StoryTimelineMotionResolver motionResolver, StoryTimelineScene nativeScene, bool useAnkleIK = false, bool useWristIK = false,
            StoryTimelineTypes.StoryTimelineCharaTrackData source = null)
        {
            CharacterId = source?.CharaId ?? (model.CharaEntry.IsMob ? 1 : model.CharaEntry.Id);
            motionDressId = source?.DressId ?? model.LiveMasterDressId;
            GroupIndex = groupIndex;
            resources = owner;
            resolver = motionResolver;
            scene = nativeScene;
            if (owner.Hall != null)
            {
                homeHipOffset = UmaDatabaseController.Instance.HomeHipOffset(owner.Timeline.name, model.CharaEntry.IsMob ? 1 : model.CharaEntry.Id);
            }
            InitializeWind();
            InitializeLighting();
            TimelineParent = new GameObject("Story Timeline Parent").transform;
            initialParent = model.transform.parent;
            TimelineParent.SetParent(initialParent, false);
            rig = new ActorRig(model, this, useAnkleIK, useWristIK);
            if (useWristIK)
                fkGroup = EventCharaFKAnimationGroup.Runtime.Create(owner.Load<EventCharaFKAnimationGroup>(FKGroupPath),
                    CharacterId, motionDressId);
            float height = Live.Cutt.LiveTimelineCharaLocator.ResolveLoadedCharacterHeight(model.CharaData, model.IsMob);
            heightAdjustment = (height - Live.Cutt.LiveTimelineControl.BaseCharaHeight) * -.005f;
            graph = PlayableGraph.Create("Story " + model.CharaEntry.Id);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            layers = AnimationLayerMixerPlayable.Create(graph, 18);
            for (int index = 0; index < mixers.Length; index++)
            {
                mixers[index] = AnimationMixerPlayable.Create(graph, index == 1 ? RandomTailPort + 1 : 6);
                layers.ConnectInput(index, mixers[index], 0, 0f);
                if (index >= 8 && index <= 11 || index == 7)
                    layers.SetLayerAdditive((uint)index, true);
            }
            upperMasks = new BodyMasks(this, 3, "3d/animator/upperbodyanimationmask");
            lowerMasks = new BodyMasks(this, 5, "3d/animator/lowerbodyanimationmask");
            bodyOutput = AnimationPlayableOutput.Create(graph, "Story body", Model.UmaAnimator);
            bodyOutput.SetSourcePlayable(layers);
            graph.Play();
        }

        public void EnterBlock(StoryTimelineTypes.StoryTimelineCharaTrackData value, int index, StoryTimelinePlayback playback = null)
        {
            this.playback = playback;
            if (index == 0 && blockIndex >= 0)
                ResetForReplay();
            else
            {
                CompletePreviousVisibility();
                if (offset && !offsetEnded)
                    ApplyOffset(0f, true);
                if (turn) heldTurnAngle = turn.EndAngle;
            }
            offset = null;
            offsetEnded = false;
            SetTurn(null);
            EnterSpringBlock(value);
            partsKeys.Clear();
            faceEffectKeys.Clear();
            EnterPropBlock(index);
            track = value;
            // UpdateNonClip restores the preceding gaze once on an empty block prefix.
            if (gaze && track?.StoryTimelineCharaMoveEyeTrackData?.Enable == true)
                refreshGaze = true;
            BindMotionLayers();
            blockIndex = index;
            windBlockStart = resources.Timeline.BlockList.TakeWhile(block => block.BlockIndex != index).Sum(block => block.BlockLength);
        }

        private void ResetForReplay()
        {
            // Only ordinary block changes inherit placement, turns and motion blends.
            previousVisibility = null;
            if (headRigs != null && HeadSubId != costumeTrack.HeadId)
                SelectHead(costumeTrack.HeadId);
            else
                DeactivateRig();
            ResetFaceForReplay();
            TimelineParent.SetParent(initialParent, false);
            TimelineParent.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            ConfigureCanceler(null);
            pairOffsetApplied = PairMotion = false;
            heldTurnAngle = 0f;
            if (turnPosition) turnPosition.localRotation = Quaternion.identity;
            for (int layer = 0; layer < mixers.Length; layer++)
                if (layer != 4 && layer != 6 && layer != TurnLayer)
                    ClearMotionLayer(layer);
            randomTailPlaying = false;
            randomTailIndex = -1;
            randomTailDynamics = 1f;
            springCarePending = false;
            springCareFrames = 0;
            lastSpringCareFrame = -1;
            windKey = null;
            motionSeInputs.Clear();
            motionSeVolume = 1f;
            motionSeRange = new Vector2(15f, 40f);
        }

        private void CompletePreviousVisibility()
        {
            if (visibilityCompleted || !previousVisibility || previousVisibility._isUpdateOverBlock)
                return;
            scene.SetActorVisible(this, previousVisibility.IsFadeIn);
            SetFadeAlpha(1f);
            visibilityCompleted = true;
        }

        internal bool IsAtStation(string position, float frame)
        {
            var placement = track?.Enable == true ? Latest<StoryTimelineCharaClipData>(track.ClipList, frame) : null;
            return placement && !string.IsNullOrEmpty(placement.Position)
                ? placement.Position == position : scene.IsAtStation(this, position);
        }

        private List<(Material Material, string Property, Texture Dry, Texture Wet, int Part)> wetTextures => rig.WetTextures;
        private int wetParts;

        internal System.Collections.IEnumerator PrepareWetTextures(bool downloadMissing, int headId)
        {
            var target = headRigs == null ? rig : headRigs[headId];
            target.WetTextures = new();
            var materials = target.Model.Renderers.Where(renderer => renderer)
                .SelectMany(renderer => RenderPipeline.RenderUtils.GetMaterialArray(renderer))
                .Where(material => material).Distinct();
            return UmaContainerCharacter.LoadWetTextures(materials, downloadMissing,
                entry => resources.Load<Texture2D>(entry.Name), (material, property, wet, path) =>
                {
                    int part = path.Contains("/body/") ? 2 : path.Contains("/tail/") ? 4 :
                        path.Contains("/attach/") ? 8 : 1;
                    target.WetTextures.Add((material, property, material.GetTexture(property), wet, part));
                });
        }

        private Live.Cutt.LiveDirtController dirt;
        internal StoryTimelineCharaClipData CustomDirt { get; private set; }

        private void SetDirt(StoryTimelineCharaClipData key)
        {
            CustomDirt = null;
            if (Model.LiveDirtBindings?.IsUseDirtTexture != true) return;
            if (key && key.IsDirt && key.IsDirtAdjust) CustomDirt = key;
            dirt ??= new Live.Cutt.LiveDirtController { Enabled = true };
            bool enabled = key && key.IsDirt;
            // JP SetTemplateDirtRate uses foot, lower body, upper body in this order.
            dirt.Rates[0] = !enabled ? 0f : key.IsDirtAdjust ? key.DirtEnergyB : .75f;
            dirt.Rates[1] = !enabled ? 0f : key.IsDirtAdjust ? key.DirtEnergyG : .3f;
            dirt.Rates[2] = !enabled ? 0f : key.IsDirtAdjust ? key.DirtEnergyR : .1f;
            dirt.ApplyMaterial(false);
            int id = ShaderManager.GetPropertyId(ShaderManager.PropertyId._DirtRate);
            foreach (var renderer in Model.Renderers)
            {
                if (!renderer) continue;
                renderer.GetPropertyBlock(fadeBlock);
                fadeBlock.SetVector(id, dirt.Block.GetVector(id));
                renderer.SetPropertyBlock(fadeBlock);
            }
        }

        private void SetWetParts(int parts)
        {
            if (wetTextures == null || parts == wetParts) return;
            foreach (var binding in wetTextures)
                if (binding.Material && ((parts ^ wetParts) & binding.Part) != 0)
                    binding.Material.SetTexture(binding.Property, (parts & binding.Part) != 0 ? binding.Wet : binding.Dry);
            wetParts = parts;
        }

        public void Sample(float frame, float waitingFrame, float elapsed)
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(StoryTimelineActor));
            if (track == null || !track.Enable)
            {
                for (int layer = 1; layer < mixers.Length; layer++)
                    if (layer != 4 && layer != 6 && layer != TurnLayer)
                        ClearMotionLayer(layer);
                return;
            }
            var visibility = Latest<StoryTimelineCharaClipData>(track.ClipList, frame);
            if (headRigs != null && visibility && visibility != previousVisibility)
                SelectHead(visibility.IsOverrideHeadId ? visibility.HeadId : costumeTrack.HeadId);
            SampleSpring(frame);
            SampleParts(frame);
            var turnTrack = track.StoryTimelineCharaTurnTrackData;
            SetTurn(turnTrack?.Enable == true ? Latest<StoryTimelineCharaTurnClipData>(turnTrack.ClipList, frame) : null);
            if (visibility && visibility != previousVisibility)
            {
                SetDirt(visibility);
                SetWetParts(!visibility.IsWet ? 0 :
                    (visibility.IsWetHead ? 1 : 0) | (visibility.IsWetBody ? 2 : 0) |
                    (visibility.IsWetTail ? 4 : 0) | (visibility.IsWetAttachment ? 8 : 0));
                ApplyCostume(visibility);
                bool placementChanged = !previousVisibility || !Model.gameObject.activeSelf ||
                    !string.IsNullOrEmpty(visibility.Position) && !scene.IsAtStation(this, visibility.Position);
                // A visibility key can reuse a station after its authored offset
                // has finished. Do not erase that pose merely to show/hide it.
                // Native placement distinguishes station changes and explicit
                // parent-transform resets from an unchanged placement.
                if (!string.IsNullOrEmpty(visibility.Position) &&
                    (!scene.IsAtStation(this, visibility.Position) ||
                     visibility.ForceResetCharaParentTransform || visibility.ResetCharaParentTransformToOriginal))
                {
                    TimelineParent.SetParent(scene.Station(visibility.Position), false);
                    TimelineParent.localPosition = Vector3.zero;
                    TimelineParent.localRotation = Quaternion.identity;
                }
                if (visibility.IsFadeIn && placementChanged && Model.LiveCySpringController)
                {
                    bool longWarmup = visibility.ShowImmediately && visibility.LongWarmingUpCySpring;
                    if (longWarmup)
                        Model.LiveCySpringController.Reset();
                    Model.LiveCySpringController.ReserveWarmingUpCySpring(longWarmup ? 2f : 1f);
                }
                // JP InitStartFade hides an immediate position-only placement. The
                // character track shows it when the placement clip has ended.
                scene.SetActorVisible(this, !visibility.ShowImmediately ||
                    visibility.IsFadeIn && !visibility.IsPositionChangeOnly);
                previousVisibility = visibility;
                visibilityCompleted = visibility.ShowImmediately &&
                    !(visibility.IsFadeIn && visibility.IsPositionChangeOnly);
                SetFadeAlpha(visibility.ShowImmediately || !visibility.IsFadeIn ? 1f : 0f);
            }
            if (visibility && !visibilityCompleted && frame >= visibility.StartFrame + visibility.ClipLength)
            {
                scene.SetActorVisible(this, visibility.IsFadeIn);
                SetFadeAlpha(1f);
                visibilityCompleted = true;
            }
            var offsetTrack = track.StoryTimelineOffsetTransformTrackData;
            var nextOffset = offsetTrack?.Enable == true
                ? Latest<StoryTimelineCharaOffsetTransformClipData>(offsetTrack.ClipList, frame) : null;
            if (nextOffset != offset)
            {
                offset = nextOffset;
                offsetEnded = false;
                if (offset)
                    ConfigureCanceler(offset);
            }
            if (offset && !offsetEnded && frame >= offset.StartFrame + offset.ClipLength)
            {
                ApplyOffset(frame, true);
                offsetEnded = true;
            }
            if (offset && offsetEnded && visibility && visibility.ResetCharaParentTransformToOriginal &&
                visibility.StartFrame >= offset.StartFrame + offset.ClipLength)
            {
                TimelineParent.localPosition = Vector3.zero;
                TimelineParent.localRotation = Quaternion.identity;
                if (cancelSettings)
                    ConfigureCanceler(null);
            }
            if (offset && !offsetEnded)
                ApplyOffset(frame, false);
            QueuePropKeys(frame);
            if (!Model.gameObject.activeSelf)
                return;
            for (int layer = 0; layer < motionLayers.Length; layer++)
                if (layer != 4 && layer != 6 && layer != TurnLayer)
                    SampleLayer(layer, motionLayers[layer], frame, waitingFrame, elapsed);
        }

        private readonly List<StoryTimelineClipData>[] motionLayers = new List<StoryTimelineClipData>[18];

        private void BindMotionLayers()
        {
            Array.Clear(motionLayers, 0, motionLayers.Length);
            if (track?.Enable == true)
                foreach (var (layer, clips) in MotionTracks(track))
                {
                    if (clips == null || clips.Count == 0) continue;
                    // Empty sibling slots must not clear a redirected layer.
                    motionLayers[layer] = motionLayers[layer] == null ? clips : motionLayers[layer].Concat(clips).ToList();
                }
        }

        // Preloading and playback share the inherited enable flags and local group indices.
        internal static IEnumerable<(int Layer, List<StoryTimelineClipData> Clips)> MotionTracks(
            StoryTimelineTypes.StoryTimelineCharaTrackData track)
        {
            if (track.StoryTimelineCharaMotionTrackData is { Enable: true } body) yield return (0, body.ClipList);
            if (track.StoryTimelineCharaTailMotionTrackData is { Enable: true } tail) yield return (1, tail.ClipList);
            if (track.StoryTimelineCharaHeightMotionTrackData is { Enable: true } height) yield return (2, height.ClipList);
            if (track.StoryTimelineCharaUpperMotionTrackData is { Enable: true } upper) yield return (3, upper.ClipList);
            if (track.StoryTimelineCharaLowerMotionTrackData is { Enable: true } lower) yield return (5, lower.ClipList);
            foreach (var add in new[] { track.StoryTimelineCharaAddMotionTrackData, track.StoryTimelineCharaAddSubMotionTrackData,
                track.StoryTimelineCharaAddSub2MotionTrackData, track.StoryTimelineCharaAddSub3MotionTrackData })
                if (add?.Enable == true)
                    yield return (AddLayer(add.GroupIndex), add.ClipList);
            foreach (var replace in new[] { track.StoryTimelineCharaRightOverrideMotionTrackData, track.StoryTimelineCharaLeftOverrideMotionTrackData,
                track.StoryTimelineCharaRightShoulderMotionTrackData, track.StoryTimelineCharaLeftShoulderMotionTrackData,
                track.StoryTimelineCharaHairOverrideMotionTrackData, track.StoryTimelineCharaBodyOverrideMotionTrackData })
                if (replace?.Enable == true && replace.GroupIndex is >= 0 and <= 5)
                    yield return (12 + replace.GroupIndex, replace.ClipList);
        }

        private static int AddLayer(int group) => group is >= 1 and <= 3 ? 8 + group : 8;

        private void ApplyOffset(float frame, bool end)
        {
            offset.Apply(TimelineParent, frame, end);
            if (offset.UpdateCharaEyeMove) refreshGaze = true;
        }

        private void ConfigureCanceler(StoryTimelineCharaOffsetTransformClipData clip)
        {
            Model.transform.localPosition = Vector3.zero;
            cancelSettings = clip && clip.UseTransformCanceler ? clip : null;
            if (!cancelSettings)
                cancelBone = null;
            else if (!string.IsNullOrEmpty(clip.TargetNodeName))
            {
                var target = Model.GetComponentsInChildren<Transform>(true).FirstOrDefault(node => node.name == clip.TargetNodeName);
                if (target) cancelBone = target;
            }
        }

        private void SampleParts(float frame)
        {
            var sequence = track.StoryTimelinePartsTrackData;
            if (sequence?.Enable != true || sequence.ClipList == null)
                return;
            foreach (var clip in sequence.ClipList.OfType<StoryTimelineCharaPartsClipData>()
                .Where(clip => clip && clip.IsEnableClip && clip.StartFrame <= frame).OrderBy(clip => clip.StartFrame))
            {
                if (!partsKeys.Add(clip) || clip.IsCutInModel || clip.CharaPartsArray == null)
                    continue;
                foreach (var part in clip.CharaPartsArray)
                {
                    var renderer = Model.Renderers.FirstOrDefault(value => value && value.name == part._rendererName);
                    if (!renderer)
                        continue;
                    renderer.enabled = part.IsVisible;
                    renderer.gameObject.SetActive(true);
                }
            }
        }

        // StoryCharacter3D.AdjustCharaPositionY changes Position, not the station or motion parent.
        internal void AdjustPositionY(bool enabled)
        {
            if (adjustPositionY == enabled) return;
            adjustPositionY = enabled;
            if (turnPosition) turnPosition.localPosition = enabled ? Vector3.up * heightAdjustment : Vector3.zero;
            if (Model.gameObject.activeSelf && Model.LiveCySpringController)
            {
                Model.LiveCySpringController.Reset();
                Model.LiveCySpringController.ReserveWarmingUpCySpring(1f);
            }
        }

        private bool springCarePending;
        private int springCareFrames, lastSpringCareFrame = -1;
        internal void RequestSpringCare() => springCarePending = true;

        internal void Present(float frame, float presentationFrame, float motionOffset, float deltaTime, bool waitingForInput, float waitingFrames = 0f)
        {
            if (offset && !offsetEnded)
                ApplyOffset(presentationFrame, false);
            additiveFace?.Restore();
            SampleWind(frame);
            // Prop show/hide keys also run during a position-only placement.
            if (!Model.gameObject.activeSelf) ApplyPendingProps();
            foreach (var prop in props.Values)
                if (prop.Rider && prop.Instance.activeSelf != Model.gameObject.activeSelf)
                    prop.Instance.SetActive(Model.gameObject.activeSelf);
            if (!Model.gameObject.activeSelf)
                return;
            // Reset writes the bind pose. A seek that ends the story has no next
            // presentation to restore the animated pose during the exit fade.
            if (springCarePending)
            {
                springCarePending = false;
                Model.LiveCySpringController?.Reset();
                springCareFrames = 3;
            }
            if (cancelSettings || pairOffsetApplied)
                Model.transform.localPosition = Vector3.zero;
            pairOffsetApplied = false;
            rig.HomeShoes?.Restore();
            rig.BodyExpressions?.Restore();
            rig.HeadExpressions?.Restore();
            RestoreHeadRotation();
            float turnProgress = SampleTurnMotion(presentationFrame);
            float bodyBlend = 1f, wristBlend = 0f;
            for (int layer = 0; layer < mixers.Length; layer++)
            {
                var active = inputs[layer, 0];
                if (active == null)
                    continue;
                for (int port = 0; port < 6; port++)
                {
                    var input = inputs[layer, port];
                    if (input == null)
                        continue;
                    double time = port < 2 ? PresentationTime(input, motionOffset) :
                        PresentationTime(inputs[layer, port % 2], motionOffset);
                    SetPlayableTime(input, time);
                }
                float weight = SetLayerWeights(layer, active, motionOffset);
                if (layer == 0) bodyBlend = weight;
                if (layer == 3 || layer == 0 && active.Data.Category != 3)
                    wristBlend = WristBlend(active, inputs[layer, 1], weight);
                if (layer == 0 || layer == 2 || layer == 3 || layer == 5)
                    ApplyMotionWind(layer, layer == 0 ? weight : 1f);
            }
            var speedKey = StoryTimelineCharaSpeedClipData.At(track?.StoryTimelineCharaSpeedTrackData, frame);
            float speed = speedKey ? speedKey.OriginalModelSpeed : 1f;
            float modelDelta = deltaTime * speed;
            float randomDelta = speedKey && speedKey.UseDefaultRandomWaitTime ? deltaTime : modelDelta;
            PresentRandomTail(modelDelta, randomDelta);
            graph.Evaluate(0f);
            rig.HomeShoes?.Apply(homeHipOffset);
            ApplyTurn(turnProgress, presentationFrame);
            if (rig.FootNodes != null || rig.WristNodes != null) SolveLimbs(presentationFrame, bodyBlend, wristBlend);
            if (!visibilityCompleted && previousVisibility && !previousVisibility.ShowImmediately)
            {
                float progress = Mathf.Clamp01((presentationFrame - previousVisibility.StartFrame) /
                    Mathf.Max(1, previousVisibility.ClipLength));
                SetFadeAlpha(previousVisibility.IsFadeIn ? progress : 1f - progress);
            }
            if (track?.Enable == true)
            {
                SampleFace(frame, presentationFrame + waitingFrames, deltaTime, modelDelta, randomDelta, waitingForInput);
                SampleFaceEffects(frame);
            }
            UpdateEyeEffects(modelDelta);
            rig.BodyExpressions?.Sample(true);
            rig.HeadExpressions?.Sample(true);
            SampleAdditiveFace(frame, presentationFrame, waitingFrames);
            PresentProps(presentationFrame + waitingFrames, frame, deltaTime);
            var spring = Model.LiveCySpringController;
            if (spring)
            {
                CaptureSpringMotion(spring, presentationFrame);
                spring.TimeScale = Mathf.Clamp01(speed);
                spring.StiffnessRate = Mathf.Max(1f, speed);
            }
            // StorySceneController.PreventCySpringAccident (JP 0x482D860):
            // settle the new animated posture, never integrate the skipped movement
            // as if it were a series of ordinary rendered frames.
            if (spring && springCareFrames > 0 && lastSpringCareFrame != Time.frameCount)
            {
                spring.ResetParts(CySpringController.Parts.Head);
                spring.ResetParts(CySpringController.Parts.Body);
                spring.ReserveWarmingUpCySpring(1.6f);
                foreach (var prop in props.Values) prop.Physics?.ReserveWarming(1f);
                spring.TryUpdateWarmUp();
                lastSpringCareFrame = Time.frameCount;
                springCareFrames--;
            }
            if (deltaTime <= 0f && Model.EnablePhysics)
                Model.LiveCySpringController?.TryUpdateWarmUp();
            Model.StepPlaybackPhysics(modelDelta, stepPropPhysics);
            rig.HairBlend?.Apply();
            rig.BodyBlend?.Apply();
            if (cancelSettings && cancelBone)
            {
                Vector3 bone = TimelineParent.InverseTransformPoint(cancelBone.position);
                Vector3 fix = TimelineParent.InverseTransformPoint(cancelSettings.FixPosition);
                Model.transform.localPosition = Vector3.Lerp(bone, fix, cancelSettings.CancelRate) - bone;
            }
            ApplyPairOffset(frame);
            scene.UpdateActorLighting(Model);
        }

        private void SetTurn(StoryTimelineCharaTurnClipData clip)
        {
            if (turn == clip)
                return;
            if (turnMotion.IsValid())
            {
                graph.Disconnect(mixers[TurnLayer], 0);
                turnMotion.Destroy();
                mixers[TurnLayer].SetInputWeight(0, 0f);
                layers.SetInputWeight(TurnLayer, 0f);
            }
            turn = clip;
        }

        private float SampleTurnMotion(float frame)
        {
            bool active = turn && frame < turn.StartFrame + turn.ClipLength;
            float progress = 1f;
            if (active)
            {
                float time = Mathf.Clamp01((frame - turn.StartFrame) / Mathf.Max(1, turn.ClipLength));
                progress = Mathf.Clamp01(turn.TurnAnimationCurve?.Evaluate(time) ?? time);
            }
            string name = active ? StoryTimelineMotionResolver.TurnMotionName(turn) : null;
            if (!string.IsNullOrEmpty(name))
            {
                if (!turnMotion.IsValid())
                {
                    string path = resolver.ResolveTurn(name);
                    if (!clips.TryGetValue(path, out var animation))
                    {
                        animation = resources.Load<AnimationClip>(path);
                        clips.Add(path, animation);
                    }
                    turnMotion = AnimationClipPlayable.Create(graph, animation);
                    turnMotionSePath = StoryMotionSe.PathForMotion(path);
                    turnMotion.SetSpeed(0);
                    graph.Connect(turnMotion, 0, mixers[TurnLayer], 0);
                    mixers[TurnLayer].SetInputWeight(0, 1f);
                }
                var source = turnMotion.GetAnimationClip();
                turnMotion.SetTime(System.Math.Min(progress * source.length, source.length - 0.00001));
                layers.SetInputWeight(TurnLayer, turn.Weight);
            }
            else
                layers.SetInputWeight(TurnLayer, 0f);
            return progress;
        }

        private void ApplyTurn(float progress, float frame)
        {
            float yaw = turn ? Mathf.Lerp(turn.StartAngle, turn.EndAngle, progress) : heldTurnAngle;
            if (turnPosition)
                turnPosition.localRotation = Quaternion.Euler(0f, yaw, 0f);
            headCompensation = Quaternion.identity;
            if (turnHead && turn && turn.WithHead && frame < turn.StartFrame + turn.ClipLength)
            {
                float factor = (1f - Mathf.Exp(-5f * progress)) / (1f + Mathf.Exp(-5f * progress));
                factor *= (1f + Mathf.Exp(-5f)) / (1f - Mathf.Exp(-5f));
                float headYaw = Mathf.Clamp(Mathf.Lerp(turn.StartAngle, turn.EndAngle, factor) - yaw, -30f, 30f);
                headCompensation = Quaternion.Euler(0f, headYaw, 0f);
                turnHead.localRotation *= headCompensation;
            }
        }

        private static double PresentationTime(MotionInput input, float offset) =>
            StoryTimelineMotionResolver.ElapsedTime(input.Data, input.Frame + offset, input.PreviousData, input.PreviousElapsedTime);

        private void SampleLayer(int layer, List<StoryTimelineClipData> sequence, float frame, float waitingFrame, float elapsed)
        {
            var current = Latest<StoryTimelineMotionClipDataBase>(sequence, frame);
            if (layer != 0 && (!current || frame >= current.StartFrame + current.ClipLength))
            {
                ClearMotionLayer(layer);
                return;
            }
            var active = inputs[layer, 0];
            bool carrying = !current;
            if (carrying)
            {
                if (active == null)
                    return;
                current = active.Data;
            }
            if (string.IsNullOrEmpty(current.MotionName) && current.Category != 3)
            {
                ClearMotionLayer(layer);
                return;
            }
            if (active == null || active.Data != current)
            {
                for (int port = 0; port < 6; port += 2)
                {
                    ReleaseInput(layer, port + 1);
                    var previousInput = inputs[layer, port];
                    inputs[layer, port + 1] = previousInput;
                    inputs[layer, port] = null;
                    if (previousInput == null)
                        continue;
                    graph.Disconnect(mixers[layer], port);
                    graph.Connect(previousInput.Playable, 0, mixers[layer], port + 1);
                    mixers[layer].SetInputWeight(port, 0f);
                    if (previousInput.HipPlayable.IsValid())
                    {
                        graph.Disconnect(mixers[layer + 1], port);
                        graph.Connect(previousInput.HipPlayable, 0, mixers[layer + 1], port + 1);
                        mixers[layer + 1].SetInputWeight(port, 0f);
                    }
                }
                CreateInput(layer, 0, current, resolver.Resolve(CharacterId, 0, current, layer, motionDressId), current.StateType);
                CreateInput(layer, 2, current, resolver.ResolveMix(CharacterId, 0, current, layer, motionDressId), current.StateType);
                CreateInput(layer, 4, current, resolver.ResolvePose(CharacterId, 0, current, layer, motionDressId), 4);
            }
            active = inputs[layer, 0];
            for (int port = 0; port < 6; port++)
            {
                var input = inputs[layer, port];
                if (input == null)
                    continue;
                input.Frame = port % 2 == 0 && !carrying ? frame + waitingFrame : input.Frame + elapsed;
                SetTime(input, port < 2 ? null : inputs[layer, port % 2]?.ElapsedTime);
            }
            float weight = SetLayerWeights(layer, active, 0f);
            if (weight >= 1f)
                for (int port = 1; port < 6; port += 2)
                    ReleaseInput(layer, port);
        }

        private float SetLayerWeights(int layer, MotionInput active, float offset)
        {
            var current = active.Data;
            var previous = inputs[layer, 1];
            float seconds = StoryTimelineMotionResolver.FixedTime(current, active.Frame + offset);
            bool needsBlend = previous != null && seconds <= current.BlendTime &&
                (current.MotionName != previous.Data.MotionName || current.StateType != previous.Data.StateType || current.StateType == 3);
            float weight = needsBlend && current.BlendTime > 0f ? current.Curve.Evaluate(seconds / current.BlendTime) : 1f;
            float mixedWeight = MixWeight(inputs[layer, 2], active, false, offset);
            float previousMixedWeight = MixWeight(inputs[layer, 3], active, true, offset);
            float poseWeight = inputs[layer, 4] == null ? 0f : resolver.PoseWeight(current);
            float previousPoseWeight = inputs[layer, 5] == null ? 0f : resolver.PoseWeight(inputs[layer, 5].Data);
            mixers[layer].SetInputWeight(0, (1f - mixedWeight) * (1f - poseWeight) * weight);
            mixers[layer].SetInputWeight(1, (1f - previousMixedWeight) * (1f - previousPoseWeight) * (1f - weight));
            mixers[layer].SetInputWeight(2, mixedWeight * weight);
            mixers[layer].SetInputWeight(3, previousMixedWeight * (1f - weight));
            mixers[layer].SetInputWeight(4, (1f - mixedWeight) * poseWeight * weight);
            mixers[layer].SetInputWeight(5, (1f - previousMixedWeight) * previousPoseWeight * (1f - weight));
            float layerWeight = current is StoryTimelineCharaAddMotionClipData additive ? additive.BlendWeight :
                current is StoryTimelineCharaHeightMotionClipData height ? height.BlendRate :
                current is StoryTimelineCharaOverrideMotionClipData replacement ? replacement.InputWeightCurve.Evaluate(Mathf.Clamp01((active.Frame + offset - current.StartFrame) / Mathf.Max(1, current.ClipLength))) : 1f;
            if (current is StoryTimelineCharaUpperMotionClipData upper)
                layerWeight = SetBodyWeights(layer, upper.HipBlend, upper.StartBlendTime, upper.EndBlendTime, seconds, weight);
            else if (current is StoryTimelineCharaLowerMotionClipData lower)
                layerWeight = SetBodyWeights(layer, lower.HipBlend, lower.StartBlendTime, lower.EndBlendTime, seconds, weight);
            layers.SetInputWeight(layer, layerWeight);
            return weight;
        }

        private AnimationClipPlayable CreateClip(AnimationClip clip)
        {
            var playable = AnimationClipPlayable.Create(graph, clip);
            playable.SetSpeed(0);
            playable.SetApplyFootIK(false);
            playable.SetApplyPlayableIK(false);
            return playable;
        }

        private void CreateInput(int layer, int port, StoryTimelineMotionClipDataBase data, string path, int stateType)
        {
            if (path == null)
                return;
            if (!clips.TryGetValue(path, out var clip))
            {
                clip = resources.Load<AnimationClip>(path);
                clips.Add(path, clip);
            }
            var playable = CreateClip(clip);
            var previous = inputs[layer, port + 1];
            inputs[layer, port] = new MotionInput { Data = data, Clip = clip, MotionSePath = StoryMotionSe.PathForMotion(path), Playable = playable, StateType = stateType, BlockIndex = blockIndex,
                PreviousData = previous?.Data, PreviousElapsedTime = previous?.ElapsedTime ?? 0 };
            if (port == 0 && (layer == 0 || layer == 3) && fkGroup != null)
                SetMotionFK(layer, inputs[layer, port], previous);
            graph.Connect(playable, 0, mixers[layer], port);
        }

        private static void SetTime(MotionInput input, double? elapsedTime = null)
        {
            input.ElapsedTime = elapsedTime ?? StoryTimelineMotionResolver.ElapsedTime(input.Data, input.Frame, input.PreviousData, input.PreviousElapsedTime);
        }

        private static void SetPlayableTime(MotionInput input, double elapsedTime)
        {
            float length = input.Clip.length;
            if (input.StateType != 1 && input.Clip.isLooping && elapsedTime >= length)
                elapsedTime = System.Math.Max(0d, length - System.Math.Max(0.00001d, length * 0.000001d));
            double time = StoryTimelineMotionResolver.AnimationTime(elapsedTime, length, input.StateType);
            input.Playable.SetTime(time);
            if (input.HipPlayable.IsValid()) input.HipPlayable.SetTime(time);
        }

        private bool pairOffsetApplied;
        internal bool PairMotion { get; private set; }
        internal bool IsFading => fadeShadersActive;

        private void ApplyPairOffset(float frame)
        {
            PairMotion = false;
            var input = inputs[0, 0];
            if (input == null) return;
            var current = input.Data;
            var selected = current.Category != 2 && current.BlendTime > 0f && input.PreviousData?.Category == 2
                ? input.PreviousData : current;
            if (!(selected is StoryTimelineCharaMotionClipData pair) || pair.Category != 2) return;
            // The renderer switches at the authored frame, independently of the position blend.
            float elapsed = (selected == current ? input.Frame : inputs[0, 1]?.Frame ?? frame) - pair.StartFrame;
            PairMotion = pair.StateType == 1 || (pair.StateType == 0
                ? elapsed >= pair.PairMotionFrame : elapsed < pair.PairMotionFrame);
            // StoryTimelinePairMotionHelper uses world-space offsets in both Story display modes.
            float weight = pair.StateType == 0 ? Mathf.Clamp01((frame - pair.StartFrame) / 15f) :
                pair.StateType == 2 ? Mathf.Clamp01((pair.StartFrame + pair.ClipLength - frame) / 15f) : 1f;
            Model.transform.position = TimelineParent.position + Vector3.right * ((pair.PairPosition == 0 ? .09f : -.09f) * weight);
            pairOffsetApplied = true;
        }

        private float MixWeight(MotionInput input, MotionInput active, bool previous, float offset)
        {
            if (input == null || !(input.Data is StoryTimelineCharaMotionClipData data))
                return 0f;
            // ResolveMix already checks OutGame paths and MixMotionType. Both current
            // and previous inputs use GetHeightRate in EventTimelineModelController.
            if (data.Category == 2 || data.Category == 3)
                return CharacterRig.GetHeightRate(Model.LiveTotalScale);
            float duration = Mathf.Max(1, data.ClipLength);
            float normalized = previous ? input.BlockIndex != active.BlockIndex ? 1f :
                (duration - (active.Frame + offset - active.Data.StartFrame)) / duration :
                (input.Frame + offset - data.StartFrame) / duration;
            return data.MixMotionWeightCurve.Evaluate(normalized);
        }

        private void ReleaseInput(int layer, int port)
        {
            var input = inputs[layer, port];
            if (input == null)
                return;
            graph.Disconnect(mixers[layer], port);
            input.Playable.Destroy();
            if (input.HipPlayable.IsValid())
            {
                graph.Disconnect(mixers[layer + 1], port);
                input.HipPlayable.Destroy();
                mixers[layer + 1].SetInputWeight(port, 0f);
            }
            inputs[layer, port] = null;
            mixers[layer].SetInputWeight(port, 0f);
        }

        private void ClearMotionLayer(int layer)
        {
            for (int port = 0; port < 6; port++)
                ReleaseInput(layer, port);
            layers.SetInputWeight(layer, 0f);
            if (layer == 3 || layer == 5) layers.SetInputWeight(layer + 1, 0f);
        }

        internal static T Latest<T>(List<StoryTimelineClipData> sequence, float frame) where T : StoryTimelineClipData =>
            sequence?.OfType<T>().Where(clip => clip && clip.IsEnableClip && clip.StartFrame <= frame)
                .OrderBy(clip => clip.StartFrame).LastOrDefault();

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            DisposeCostume();
            SetWetParts(0);
            SetFadeAlpha(1f);
            if (graph.IsValid())
                graph.Destroy();
            foreach (var mask in masks)
                UnityEngine.Object.Destroy(mask);
            earPlayer?.Dispose();
            storyFacePlayer?.Dispose();
            additiveFace?.Dispose();
            DisposeProps();
            if (headRigs == null) Model.ReleaseLiveSweat();
            else foreach (var variant in headRigs.Values) variant.Model.ReleaseLiveSweat();
            UmaAssetManager.ReleaseTracked(faceEffectLoads);
            if (earLocator)
                UnityEngine.Object.Destroy(earLocator);
            UnityEngine.Object.Destroy(TimelineParent.gameObject);
        }
    }
}
