using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineScene
    {
        private Transform homeSky;
        private GallopImageEffectParameter homeCameraEffect;
        private GachaEnvironment.LightmapColors? homeLightmap, savedLightmap;
        private readonly List<RenderPipeline.CustomProjector> homeShadows = new();
        private readonly Dictionary<int, Transform> homeStations = new();
        private readonly Dictionary<UmaContainerCharacter, StoryTimelineTypes.TimelineKeyCharacterColorData> homeLighting = new();
        private HomeBgAreaParam[] homeAreas;
        private CySpringEnvCollisionComponent[] homeCollisions;

        private void CreateHomeHall(JToken layout)
        {
            Camera.farClipPlane = 300f;
            int floor = LayerMask.NameToLayer("Background3D_NotReflect");
            int hallLayer = LayerMask.NameToLayer("BG");
            Camera.cullingMask |= 1 << hallLayer | 1 << floor;
            directionalLight.cullingMask = Camera.cullingMask;
            var hall = resources.Hall;
            var env = hall.Environment;
            var block = new MaterialPropertyBlock();
            foreach (var path in env.Parts())
            {
                var instance = Object.Instantiate(resources.Load<GameObject>(path), root.transform, false);
                var holder = instance.GetComponent<AssetHolder>();
                if (path.Contains("/sky/")) homeSky = instance.transform;
                if (path.Contains("/addition/"))
                    foreach (var pair in holder._assetTable.list)
                        if (pair.Key.StartsWith("prop_") && pair.Value is GameObject prop)
                            Object.Instantiate(prop, instance.transform, false);

                var swaps = new Dictionary<Material, Texture2D>();
                foreach (var swap in env._swapTextures)
                {
                    var material = holder.Get<Material>(swap.materialName);
                    if (material) swaps[material] = resources.Load<Texture2D>(HomeEnvParam.TexturePath(swap));
                }
                foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.gameObject.layer = hallLayer;
                    if (renderer.sharedMaterial && swaps.TryGetValue(renderer.sharedMaterial, out var texture))
                    {
                        block.SetTexture("_MainTex", texture);
                        renderer.SetPropertyBlock(block);
                    }
                }
                foreach (var poster in instance.GetComponentsInChildren<HomePoster>(true)) poster.Bind(resources);
                foreach (var mirror in instance.GetComponentsInChildren<MirrorReflection>(true))
                {
                    mirror.gameObject.layer = floor;
                    mirror.Initialize(Camera, -1, false);
                    mirror.AddCullingMask(1 << CharacterLayer);
                    mirror.SetFovFactorGetter(() => StoryFovFactor(Camera));
                    var blend = layout["mirror"];
                    mirror.MirrorReflectionRate = (float)blend[0];
                    mirror.MirrorReflectionColor = new Color((float)blend[1], (float)blend[2], (float)blend[3], (float)blend[4]);
                    mirror.SetActive(true);
                    // MirrorReflection initializes private material instances on its receiver.
                    materials.AddRange(mirror.GetComponent<Renderer>().sharedMaterials);
                }
            }
            homeAreas = root.GetComponentsInChildren<HomeBgAreaParam>(true);
            homeCollisions = root.GetComponentsInChildren<CySpringEnvCollisionComponent>(true);
            foreach (var item in homeCollisions)
                if (!item.IsInitializeRuntimeData) item.Initialize();
            homeLightmap = GachaEnvironment.LightmapColors.From(new TrainingEnvParam.LightmapSettings
            {
                LightmapColor = Color.white, LightmapShadowColor = Color.white,
                LightmapDensityColor = env._lightmapDensityColor, LightmapDensity = env._lightmapDensity,
                LightmapMinDensity = env._lightmapMinDensity
            });
            if (hall.Effects) homeCameraEffect = hall.Effects.CameraAt(Camera.transform);
        }

        private void BindHomeActor(StoryTimelineActor actor)
        {
            var hall = resources.Hall;
            if (homeAreas == null || !homeStations.TryGetValue(actor.GroupIndex, out var station)) return;
            if (hall.Effects)
                homeLighting[actor.Model] = hall.Effects.LightingAt(station.position);
            if (hall.Shadows)
            {
                var shadow = Object.Instantiate(resources.Load<GameObject>(StoryHomeHall.ShadowPath), actor.Model.transform, false);
                shadow.layer = CharacterLayer;
                var projector = shadow.GetComponent<RenderPipeline.CustomProjector>();
                projector.OverrideIgnoreLayer = true;
                projector.OverrideLayerMask = 1 << LayerMask.NameToLayer("BG");
                if (hall.ShadowSizes)
                    projector.FieldOfView = hall.ShadowSizes.FieldOfView(actor.CharacterId, actor.Model.LiveMasterDressId);
                if (homeLighting.TryGetValue(actor.Model, out var light) && light.CharacterShadowColor?._isValid == true)
                {
                    projector.Material = new Material(projector.Material);
                    materials.Add(projector.Material);
                    projector.Material.SetColor("_ShadowColor", light.CharacterShadowColor._value);
                }
                homeShadows.Add(projector);
            }
            var controller = actor.Model.LiveCySpringController;
            if (!controller) return;
            var seat = homeAreas.FirstOrDefault(a => a._homeArea == hall.Area && a._character == actor.GroupIndex + 1);
            var body = seat ? seat.GetComponents<CySpringEnvCollisionComponent>() : homeCollisions.Where(c => c.TargetParts == 1);
            var tail = homeCollisions.Where(c => c.TargetParts == 2);
            controller.ApplyEnvCySpringCollisionToBody(body.Select(c => c.RuntimeData).ToArray());
            controller.ApplyEnvCySpringCollisionToTail(tail.Select(c => c.RuntimeData).ToArray());
        }

        // HomeCameraLayout10001 and HomeCharacterLayout10001 share the hall's
        // coordinate system. TalkGallery selects actors by track, not by L/C/R labels.
        private void ApplyHomeLayout(JToken layout, bool flatHall)
        {
            var camera = Camera.transform.parent;
            camera.localPosition = new Vector3((float)layout["x"], (float)layout["y"], (float)layout["z"]);
            camera.localRotation = Quaternion.Euler((float)layout["pitch"], (float)layout["yaw"], (float)layout["roll"]);
            Camera.fieldOfView = (float)layout["fov"];
            var slots = (JArray)layout["actors"];
            foreach (var track in resources.Timeline.BlockList.SelectMany(block => block.RuntimeCharacterTracks)
                .Where(track => track.Enable && track.CharaId > 0))
            {
                if (track.ClipList == null || track.GroupIndex < 0 || track.GroupIndex >= slots.Count) continue;
                var slot = slots[track.GroupIndex];
                foreach (var key in track.ClipList.OfType<StoryTimelineCharaClipData>().Where(key => key && key.IsEnableClip))
                {
                    var station = Station(key.Position);
                    homeStations[track.GroupIndex] = station;
                    station.localPosition = new Vector3((float)slot["x"], (float)slot["y"], (float)slot["z"]);
                    station.localRotation = Quaternion.Euler(0, (float)slot["yaw"], 0);
                }
            }
            if (!flatHall) return;
            // Keep the 2D fallback behind all actors in both playback orientations.
            var plane = backgroundShakeNode.Find("Bg1st");
            float distance = plane.localPosition.z;
            float height = 2 * distance * Mathf.Tan(Camera.fieldOfView * Mathf.Deg2Rad * .5f);
            float scale = Mathf.Max(height / plane.localScale.y, height * (16f / 9f) / plane.localScale.x);
            plane.localScale = new Vector3(plane.localScale.x * scale, plane.localScale.y * scale, 1);
            plane.localPosition = Vector3.forward * distance;
            backgroundOffsetNode.SetPositionAndRotation(camera.position, camera.rotation);
        }
    }
}
