using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Gallop
{
    public sealed partial class StoryTimelineView
    {
        private Camera cutoutCamera;
        private RawImage cutoutBase, cutoutMask;
        private RenderTexture cutoutTexture;
        private Material cutoutMaterial;
        private UnityEngine.Rendering.RenderPipeline.StandardRequest cutoutRequest;
        private static readonly Vector2[] CutoutAnchors = {
            new Vector2(.5f,.5f), new Vector2(0,1), new Vector2(.5f,1), Vector2.one,
            new Vector2(0,.5f), new Vector2(1,.5f), Vector2.zero, new Vector2(.5f,0), new Vector2(1,0)
        };

        private void UpdateFaceCutout(StoryTimelineTypes.StoryTimelineBlockData block, int frame)
        {
            var track = block.FaceCutoutTrack;
            var key = track?.Enable == true ? StoryTimelineActor.Latest<StoryTimelineFaceCutoutClipData>(track.ClipList,frame) : null;
            if (!key || !key.IsShowFaceCutout)
            {
                if (cutoutBase) cutoutBase.gameObject.SetActive(false);
                return;
            }
            if (!cutoutCamera)
            {
                cutoutCamera = new GameObject("Story Face Cutout Camera").AddComponent<Camera>();
                cutoutCamera.transform.SetParent(root.transform.parent,false);
                cutoutCamera.enabled = false;
                cutoutCamera.clearFlags = CameraClearFlags.SolidColor;
                cutoutCamera.backgroundColor = Color.clear;
                cutoutCamera.allowHDR = cutoutCamera.allowMSAA = false;
                cutoutCamera.aspect = 1f;
                cutoutCamera.cullingMask = 1 << StoryTimelineScene.FaceCutoutLayer;
                cutoutBase = new GameObject("Story Face Cutout", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                cutoutBase.rectTransform.SetParent(root.transform,false);
                cutoutBase.rectTransform.SetAsFirstSibling();
                cutoutMask = new GameObject("MaskTexture", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
                cutoutMask.rectTransform.SetParent(cutoutBase.rectTransform,false);
                cutoutMask.gameObject.layer = cutoutBase.gameObject.layer = root.layer;
                cutoutMask.rectTransform.sizeDelta = cutoutBase.rectTransform.sizeDelta = new Vector2(512f,512f);
                cutoutMask.raycastTarget = cutoutBase.raycastTarget = false;
                cutoutMaterial = new Material(Resources.Load<Shader>("Story/StoryFaceCutout"));
                cutoutMask.material = cutoutMaterial;
            }
            int side = 256 << Mathf.Clamp(key.RTSizeType,0,2);
            if (!cutoutTexture || cutoutTexture.width != side)
            {
                ReleaseCutoutTexture();
                cutoutTexture = new RenderTexture(side,side,24, RenderTextureFormat.ARGB32);
                cutoutTexture.Create();
                cutoutRequest = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination=cutoutTexture };
                cutoutMaterial.SetTexture("_MaskedTex", cutoutTexture);
            }
            var next = key.Lerp == 1 ? track.ClipList.OfType<StoryTimelineFaceCutoutClipData>()
                .FirstOrDefault(other => other && other.IsEnableClip && other.StartFrame > key.StartFrame) : null;
            float rate = next ? Mathf.InverseLerp(key.StartFrame,next.StartFrame,frame) : 0f;
            if (!next) next = key;
            var model = session.Actors.FirstOrDefault(actor => actor.GroupIndex == track.CharaTrack?.GroupIndex)?.Model;
            var origin = !model ? Vector3.zero : key.IsFaceTracking && model.HeadBone ? model.HeadBone.transform.position : model.transform.position;
            cutoutCamera.transform.SetPositionAndRotation(origin + Vector3.Lerp(key.CameraPosition,next.CameraPosition,rate),
                Quaternion.Euler(Vector3.Lerp(key.CameraRotation,next.CameraRotation,rate)));
            cutoutCamera.fieldOfView = Mathf.Lerp(key.CameraFov,next.CameraFov,rate);
            cutoutCamera.nearClipPlane = Mathf.Lerp(key.CameraNear,next.CameraNear,rate);
            cutoutCamera.farClipPlane = Mathf.Lerp(key.CameraFar,next.CameraFar,rate);
            cutoutBase.texture = key.BaseTexture;
            cutoutMask.texture = key.MaskTexture;
            var rect = cutoutBase.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = CutoutAnchors[Mathf.Clamp((int)key.PivotAndAnchorAlignment,0,8)];
            rect.anchoredPosition = Vector3.Lerp(key.ImagePositionOffset,next.ImagePositionOffset,rate);
            rect.localScale = Vector3.Lerp(key.ImageSize,next.ImageSize,rate);
            cutoutBase.gameObject.SetActive(true);
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cutoutCamera,cutoutRequest);
        }

        private void ReleaseCutoutTexture()
        {
            if (!cutoutTexture) return;
            cutoutTexture.Release();
            Object.Destroy(cutoutTexture);
            cutoutTexture = null;
        }

        private void DisposeFaceCutout()
        {
            ReleaseCutoutTexture();
            if (cutoutMaterial) Object.Destroy(cutoutMaterial);
            if (cutoutCamera) Object.Destroy(cutoutCamera.gameObject);
            if (cutoutBase) Object.Destroy(cutoutBase.gameObject);
        }
    }
}
