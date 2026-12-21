using System;
using System.Collections.Generic;
using Gallop.Live;
using Gallop.Live.Cutt;
using UnityEngine;

namespace Gallop
{
    // A Race context adapter over the same model block and per-asset scroll
    // components used by Live. Color/scroll sampling does not set TotalTime.
    internal sealed class StoryRaceEmissiveController : IDisposable
    {
        private readonly UmaContainerCharacter model;
        private readonly LiveModelEmissiveSink sink = new LiveModelEmissiveSink();
        internal LiveModelEmissiveSink MaterialSink => sink;
        private readonly List<(Renderer Renderer, Material[] Materials)> originalMaterials
            = new List<(Renderer, Material[])>();
        private readonly HashSet<Material> ownedMaterials = new HashSet<Material>();
        private float pendingMainDelta;
        private bool running;
        private bool disposed;

        internal StoryRaceEmissiveController(UmaContainerCharacter model)
        {
            this.model = model;
            var initialMaterials = new HashSet<Material>();
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                originalMaterials.Add((renderer, materials));
                initialMaterials.UnionWith(materials);
            }
            var previousScroll = model.LiveEmissiveScrollComponents.ToArray();
            var holder = new LiveRendererHolder();
            try
            {
                holder.OnInitialize(model);
                if (model.LiveDirtTextureArray != null)
                {
                    model.InstallLiveDirtMaterials(holder);
                    sink.HasDirtController = sink.Dirt.Enabled = model.LiveDirtBindings?.IsUseDirtTexture == true;
                }
                model.InstallLiveEmissiveScroll(holder);
            }
            catch
            {
                foreach (var component in model.LiveEmissiveScrollComponents)
                    if (Array.IndexOf(previousScroll, component) < 0) component.Paused = true;
                model.LiveEmissiveScrollComponents.Clear();
                model.LiveEmissiveScrollComponents.AddRange(previousScroll);
                CollectOwnedMaterials(initialMaterials);
                ReleaseMaterials();
                throw;
            }
            CollectOwnedMaterials(initialMaterials);
            sink.Renderers.AddRange(holder.RendererArray);
            sink.ScrollComponents.AddRange(model.LiveEmissiveScrollComponents);
            // CharacterParameter constructor initializes these values; ResetColor
            // does not clear them, including when the color track has no key.
            sink.SetColor(Color.white);
            sink.SetScroll(1f, 1f);
            SetRunning(false);
        }

        private void CollectOwnedMaterials(HashSet<Material> initial)
        {
            foreach (var binding in originalMaterials)
                if (binding.Renderer)
                    foreach (var material in binding.Renderer.sharedMaterials)
                        if (material && !initial.Contains(material)) ownedMaterials.Add(material);
        }

        private void ReleaseMaterials()
        {
            foreach (var binding in originalMaterials)
            {
                if (!binding.Renderer) continue;
                var materials = binding.Renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length && i < binding.Materials.Length; ++i)
                    if (ownedMaterials.Contains(materials[i]))
                    {
                        materials[i] = binding.Materials[i];
                        changed = true;
                    }
                if (changed) binding.Renderer.sharedMaterials = materials;
            }
            foreach (var material in ownedMaterials)
                if (material)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(material);
                    else UnityEngine.Object.DestroyImmediate(material);
                }
            ownedMaterials.Clear();
            originalMaterials.Clear();
        }

        internal void Sample(StoryRaceTypes.CourseCharacterColorParam value)
        {
            if (disposed || value == null) return;
            // The shared sampler supplies native black/0/0 for a disabled key.
            sink.SetColor(value.EmissiveColor);
            sink.SetScroll(value.EmissiveScrollTimeScale, value.EmissiveScrollEnergyScale);
        }

        internal void SetRunning(bool value)
        {
            if (disposed) return;
            running = value;
            if (!running) pendingMainDelta = 0f;
            foreach (var scroll in sink.ScrollComponents) scroll.Paused = !running;
        }

        internal void Advance(float mainDelta)
        {
            if (disposed) return;
            // Hidden models have no late phase; never accumulate a catch-up
            // interval to apply when they become visible again.
            if (!running || !model || !model.gameObject.activeInHierarchy)
            {
                pendingMainDelta = 0f;
                return;
            }
            pendingMainDelta += mainDelta;
        }

        internal void Apply()
        {
            if (disposed) return;
            bool evaluate = running && model && model.gameObject.activeInHierarchy;
            foreach (var scroll in sink.ScrollComponents)
            {
                // MainDelta has already received the Race clock multiplier.
                // Applying the component multiplier again would square it.
                scroll.TimeScale = 1f;
                scroll.Paused = !running;
                // Native AfterLateUpdate returns without processing jobs when
                // paused. A seek may change energy while its UV result stays
                // held until the model clock resumes.
                if (evaluate) scroll.AfterLateUpdate(true, pendingMainDelta);
            }
            pendingMainDelta = 0f;
            sink.Reflect();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            pendingMainDelta = 0f;
            foreach (var scroll in sink.ScrollComponents)
            {
                scroll.Paused = true;
                if (model) model.LiveEmissiveScrollComponents.Remove(scroll);
            }
            sink.ScrollComponents.Clear();
            sink.Renderers.Clear();
            ReleaseMaterials();
        }
    }
}
