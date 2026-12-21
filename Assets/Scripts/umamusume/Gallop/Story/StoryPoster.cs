using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Gallop;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Layout = Gallop.SingleModeScenarioLegendReputationPosterTextParam;

internal sealed class StoryPoster : StoryRaceCutIn
{
    private const string Folder = "single/scenariolegend/";
    private const string Capture = Folder + "ast_single_mode_scenario_legend_reputation_poster_capture_param";
    private const string TextLayout = Folder + "ast_single_mode_scenario_legend_reputation_poster_param";
    private const string Atlas = "atlas/singlemodescenariolegend/singlemodescenariolegend";
    private const string Frame = Folder + "mat_single_mode_scenario_legend_reputaion_poster_white_frame";
    private readonly string path, slogan;
    private readonly Font font;
    private readonly IReadOnlyDictionary<string, int> retained;
    private RenderTexture poster;


    internal static string Slogan(string replay)
    {
        // PhotoStudio passes the same sub-ID to CaptureRace and CatchCopyId.
        int id = int.Parse(replay.Substring(replay.LastIndexOf('_') + 1)) - 1000;
        return Folder + $"utx_txt_legend_poster_catchphrase_{id - 1:D2}";
    }

    internal StoryPoster(StoryTimelineResources assets, IReadOnlyDictionary<string, int> retained,
        LiveCharacterLoadData trainee, LiveCharacterLoadData model, string replay, Font font) : base(assets, trainee, model, replay)
    {
        this.retained = retained;
        this.font = font;
        slogan = Slogan(replay);
        int type = UmaDatabaseController.Instance.LegendPosterType(trainee.CharaEntry.Id);
        path = $"cutt/cutin/set/set_008_01_legend_reputa01_poster/set_008_01_legend_reputa01_poster_{type:D2}";
    }

    internal override IEnumerator Warm(bool download, Action<int, int, string> progress)
    {
        var paths = new[] { Capture, TextLayout, Frame, Atlas, path, replay, slogan, StoryCommercial.Dither };
        yield return StoryTimelineResources.PreparePaths(paths.Concat(StoryGallery.Bank("s", "snd_sfx_training_010")), download, progress);
    }

    internal override IEnumerator Prepare(Camera template, RenderTexture texture, UmaViewerBuilder builder, Action<int, int, string> progress)
    {
        poster = new RenderTexture(728, 1030, 24) { name = "Legend Poster", wrapMode = TextureWrapMode.Clamp };
        poster.Create();
        var goal = RenderTexture.GetTemporary(poster.descriptor);
        try
        {
            // Capture only the finish. Release the track and its cast before loading the CutIn.
            using (var race = new StoryRaceResources(retained))
            {
                var shot = new CommercialRace(assets, assets.Load<SingleModeScenarioLegendReputationPosterCaptureParam>(Capture));
                yield return race.WarmCommercial(shot, assets.Load<RaceSerializedParam>(replay), trainee, model,
                    Config.Instance.CanDownloadMissingResources, progress);
                using var scene = new StoryRaceView(race, builder, false);
                scene.BindCommercial(goal, null);
                yield return scene.Prepare();
                scene.ShowCommercial(true);
                scene.SampleCommercial(shot.CaptureFrame);
                yield return null;
                scene.FramePoster();
                yield return null;
                scene.ShowCommercial(false);
            }
            yield return Compose(goal);
        }
        finally { RenderTexture.ReleaseTemporary(goal); }
        LoadCut(template, texture, path);
        cut.SetExternalPropTexture(0, poster);
    }

    private IEnumerator Compose(RenderTexture goal)
    {
        var layout = assets.Load<Layout>(TextLayout).VerticalLayoutParam;
        var atlas = assets.Load<Cute.UI.AtlasReference>(Atlas);
        var camera = new GameObject("Poster layout").AddComponent<Camera>();
        camera.transform.SetParent(Root, false);
        camera.transform.position = new Vector3(0, -10000, 0);
        camera.targetTexture = poster;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.white;
        camera.orthographic = true;
        camera.cullingMask = 1 << 5;
        camera.farClipPlane = 10;
        var canvas = new GameObject("Print", typeof(RectTransform), typeof(Canvas)).GetComponent<Canvas>();
        canvas.gameObject.layer = 5;
        canvas.transform.SetParent(camera.transform, false);
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = camera;
        canvas.planeDistance = 1;
        canvas.scaleFactor = poster.width / 2000f;
        T Add<T>(string label, Layout.RectTransformInfo info) where T : Graphic
        {
            var obj = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer)) { layer = 5 };
            var rect = (RectTransform)obj.transform;
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = info.AnchorMin;
            rect.anchorMax = info.AnchorMax;
            rect.anchoredPosition = info.AnchorPos;
            rect.sizeDelta = info.SizeDelta;
            rect.localScale = info.Scale;
            return obj.AddComponent<T>();
        }
        var mat = new Material(assets.Load<Material>(Frame));
        // The race target uses alpha as an effect mask. The saved finish is RGB.
        var photo = RenderTexture.GetTemporary(goal.width, goal.height, 0, RenderTextureFormat.RGB111110Float);
        try
        {
            goal.wrapMode = TextureWrapMode.Clamp;
            mat.SetVector("_UVAdjust", new Vector4(1, 1, 0, 0));
            Graphics.Blit(goal, photo, mat);
            Add<RawImage>("Finish", layout.CopyTextTopRectInfo).texture = photo;
            Add<RawImage>("Caption", layout.CopyTextTopRectInfo).texture = assets.Load<Texture2D>(slogan);
            var text = Add<Text>("Name", layout.NameTextBottomRectInfo);
            text.font = font;
            text.color = new Color32(121, 64, 22, 255); // FontColorType.Brown
            text.fontSize = 108; // TextFormat.FontSize.Size_108
            text.alignment = (TextAnchor)layout.NameTextBottomTextInfo.Alignment;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.text = name;
            Add<Image>("URA", layout.URAIconRectInfo).sprite = atlas.GetSprite("utx_img_ura_white_m_01");
            Add<Image>("Mark", layout.TextIconRectInfo).sprite = atlas.GetSprite("utx_frm_legend_poster_00");
            Canvas.ForceUpdateCanvases();
            yield return null;
        }
        finally
        {
            camera.enabled = false;
            camera.targetTexture = null;
            Object.Destroy(camera.gameObject);
            Object.Destroy(mat);
            RenderTexture.ReleaseTemporary(photo);
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        if (poster) { poster.Release(); Object.Destroy(poster); }
    }
}
