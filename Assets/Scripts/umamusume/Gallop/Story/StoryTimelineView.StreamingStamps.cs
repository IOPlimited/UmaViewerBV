using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private Camera stampCamera;
        private RawImage stampSurface;
        private RenderTexture stampTexture;
        private Material stampComposite;
        private UnityEngine.Rendering.RenderPipeline.StandardRequest stampRequest;
        private RectTransform stampAnchor, stampOrigin;
        private ParticleSystem[][] stampGroups;
        private int stampLevel;
        private Button stampButton;
        private FlashActionPlayer[] tapActions;
        private float particleScale = 1f;

        private void InitializeStreamingStamps()
        {
            var controller = streamingFilter.GetComponent<TimelineLiveStreamingController>();
            var prefabs = controller.StampPrefabs;
            if (prefabs == null || prefabs.Length == 0) return;
            foreach (var node in controller.GetComponentsInChildren<RectTransform>(true))
                if (node.name == "TapHeartButton") { stampAnchor = node; break; }
            CreateFlashSurface("Story Streaming Stamps", 20, -3400f, out stampCamera, out stampSurface,
                out stampTexture, out stampRequest, out stampComposite);
            stampSurface.rectTransform.SetParent(streamingFilter.transform, false);
            stampSurface.rectTransform.anchorMin = stampSurface.rectTransform.anchorMax = new Vector2(.5f, .5f);
            stampOrigin = (RectTransform)new GameObject("Stamp origin", typeof(RectTransform)).transform;
            stampOrigin.SetParent(stampCamera.transform, false);
            stampGroups = new ParticleSystem[prefabs.Length][];
            for (int index = 0; index < prefabs.Length; index++)
            {
                var instance = UnityEngine.Object.Instantiate(prefabs[index], stampOrigin, false);
                foreach (var node in instance.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
                var systems = instance.GetComponentsInChildren<ParticleSystem>();
                stampGroups[index] = systems;
                foreach (var system in systems)
                {
                    var main = system.main;
                    main.playOnAwake = false;
                    system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
            stampLevel = 0;
            if (!streamingFilter.GetComponent<GraphicRaycaster>()) streamingFilter.AddComponent<GraphicRaycaster>();
            stampButton = stampAnchor.GetComponent<Button>();
            root.GetComponentInChildren<StoryAdvanceRaycastFilter>(true).HeartButton = stampAnchor;
            if (!stampButton) stampButton = stampAnchor.gameObject.AddComponent<Button>();
            var icon = stampAnchor.GetComponent<Graphic>();
            icon.raycastTarget = true;
            stampButton.targetGraphic = icon;
            stampButton.transition = Selectable.Transition.None;
            stampButton.onClick.AddListener(PlayStreamingTap);
            var taps = controller.TapPrefabs;
            tapActions = new FlashActionPlayer[taps.Length];
            for (int i = 0; i < taps.Length; i++)
            {
                var instance = UnityEngine.Object.Instantiate(taps[i], stampOrigin, false);
                var action = tapActions[i] = instance.GetComponent<FlashActionPlayer>();
                action.LoadFlashPlayer(path => resources.Load<GameObject>(path.ToLowerInvariant()));
                action.SetKeepInstanceAll(true);
                var flash = action.FlashPlayer.Root;
                flash.SetViewportSize(Vector2.zero);
                foreach (var child in instance.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
                foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
                {
                    renderer.sortingLayerName = "UI";
                    renderer.sortingOrder += 10;
                }
                action.OnInstantiatedParticles = systems =>
                {
                    foreach (var system in systems)
                    {
                        system.transform.localScale = Vector3.one * particleScale;
                        system.GetComponent<Renderer>().sortingOrder += 10;
                    }
                };
                flash.RootMotion.SetAction("in", 2, () => stampButton.enabled = true);
                action.Play("end");
                flash.Evaluate(0f);
            }
        }

        private void PlayStreamingTap()
        {
            if (!stampButton.enabled || session.Playback.Paused || session.Playback.IsHighSpeedMode || !stampSurface.isActiveAndEnabled) return;
            stampButton.enabled = false;
            tapActions[Random.Range(0, 100) < 80 ? 0 : 1].Play("in");
        }

        private void SelectStreamingStamps(bool show, int excitement)
        {
            stampSurface.enabled = show;
            if (!show || stampLevel == excitement) return;
            if (stampLevel > 0 && stampLevel <= stampGroups.Length)
                foreach (var system in stampGroups[stampLevel - 1]) system.Stop(false);
            stampLevel = excitement;
            if (stampLevel > 0 && stampLevel <= stampGroups.Length)
                foreach (var system in stampGroups[stampLevel - 1])
                {
                    system.Play(false);
                    system.Pause(false);
                }
        }

        private void AdvanceStreamingStamps(float delta)
        {
            if (!stampSurface || !stampSurface.isActiveAndEnabled) return;
            var canvasRect = (RectTransform)root.transform;
            var rect = canvasRect.rect;
            if (rect.height <= 0 || rect.width <= 0) return;
            stampSurface.rectTransform.sizeDelta = rect.size;
            stampSurface.rectTransform.position = canvasRect.TransformPoint(rect.center);
            stampCamera.orthographicSize = landscape ? 5f * 9f / 16f : 5f;
            stampCamera.aspect = rect.width / rect.height;
            float unit = 2f * stampCamera.orthographicSize / rect.height;
            var center = canvasRect.InverseTransformPoint(stampAnchor.TransformPoint(stampAnchor.rect.center));
            stampOrigin.localPosition = (Vector3)(((Vector2)center - rect.center) * unit) + Vector3.forward * 10f;
            stampOrigin.localScale = stampAnchor.localScale * unit;
            stampOrigin.sizeDelta = stampAnchor.rect.size;
            int aspect = Mathf.Max(1, (int)(rect.height / rect.width));
            float scale = landscape ? 1f : 1f / aspect;
            if (simpleStreaming)
            {
                scale = .7f * (1f + .21875f * Mathf.Clamp01((2.1666667f - aspect) / .38888896f));
                if (aspect > 2.1666667f) scale *= 2.1666667f / aspect;
            }
            particleScale = scale;
            foreach (var action in tapActions)
            {
                action.FlashPlayer.Root.Evaluate(delta);
                foreach (var parameter in action.Actions)
                    if (parameter.ParticleArray != null)
                        foreach (var system in parameter.ParticleArray)
                            if (system && !system.isStopped)
                            {
                                system.Simulate(delta, false, false, false);
                                if (!system.main.loop && system.time >= system.main.duration && system.particleCount == 0)
                                    system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                            }
            }
            for (int index = 0; index < stampGroups.Length; index++)
                foreach (var system in stampGroups[index])
                {
                    system.transform.localScale = Vector3.one * scale;
                    if (index + 1 == stampLevel || system.particleCount > 0)
                        system.Simulate(delta, false, false, false);
                }
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(stampCamera, stampRequest);
        }

        private void ReleaseStreamingStamps()
        {
            if (!stampCamera) return;
            stampButton.onClick.RemoveListener(PlayStreamingTap);
            stampButton.enabled = true;
            tapActions = null;
            UnityEngine.Object.Destroy(stampCamera.gameObject);
            UnityEngine.Object.Destroy(stampSurface.gameObject);
            stampTexture.Release();
            UnityEngine.Object.Destroy(stampTexture);
            UnityEngine.Object.Destroy(stampComposite);
            stampCamera = null;
            stampSurface = null;
            stampGroups = null;
        }
    }
}
