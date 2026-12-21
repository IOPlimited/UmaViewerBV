using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Gallop
{
    public sealed partial class StoryTimelineActor
    {
        // The timeline, station and animation clock belong to the actor. Bindings
        // that point into a particular skeleton stay with its prepared model.
        private sealed partial class ActorRig
        {
            internal readonly UmaContainerCharacter Model;
            internal readonly Renderer[] Renderers;
            internal readonly Transform Position, Head, Nose;
            internal readonly UmaContainerCharacter.ShoeOffset HomeShoes;
            internal readonly GachaTransformExpressions BodyExpressions, HeadExpressions;
            internal List<(Material Material, string Property, Texture Dry, Texture Wet, int Part)> WetTextures;

            internal ActorRig(UmaContainerCharacter model, StoryTimelineActor actor, bool useAnkleIK, bool useWristIK)
            {
                Model = model;
                model.transform.SetParent(actor.TimelineParent, false);
                Position = model.transform.Find("Position");
                Head = model.HeadBone ? model.HeadBone.transform : null;
                if (actor.homeHipOffset.HasValue) HomeShoes = new UmaContainerCharacter.ShoeOffset(model);
                if (useAnkleIK || useWristIK) InitializeLimbIK(useAnkleIK, useWristIK);
                foreach (var node in model.GetComponentsInChildren<Transform>(true))
                {
                    if (!Nose && node.name == "Nose") Nose = node;
                    node.gameObject.layer = actor.RenderLayer;
                }
                model.gameObject.SetActive(false);
                model.UmaAnimator.runtimeAnimatorController = null;
                model.UmaAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                model.UmaAnimator.applyRootMotion = false;
                if (model.LiveCySpringController)
                    model.LiveCySpringController.IsAffectOwnerRotation = false;
                // Capture inactive face parts before props, prizes and scene objects can join this rig.
                Renderers = model.GetComponentsInChildren<Renderer>(true);
                foreach (var renderer in Renderers)
                    if (renderer is SkinnedMeshRenderer skin)
                        skin.forceMatrixRecalculationPerRender = true;
                foreach (string path in ModelControlResourcePaths(model))
                {
                    var data = actor.resources.Load<CharaTransformProcessData>(path);
                    if (path.StartsWith("3d/chara/head/", System.StringComparison.Ordinal))
                        HeadExpressions = new GachaTransformExpressions(model, data, model.Head.transform);
                    else
                        BodyExpressions = new GachaTransformExpressions(model, data, model.Body.transform);
                }
            }
        }

        internal static IEnumerable<string> ModelControlResourcePaths(UmaContainerCharacter model)
        {
            foreach (string path in new[] { model.BodyResourceName, model.LiveHeadResourceName })
            {
                string directory = Path.GetDirectoryName(path)?.Replace('\\', '/');
                if (string.IsNullOrEmpty(directory)) continue;
                string resource = directory + "/extensions/ast_" + Path.GetFileName(directory) + "_transform_process_data";
                if (UmaViewerMain.Instance.AbList.ContainsKey(resource)) yield return resource;
            }
        }
    }
}
