using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Gallop.Live;
using UnityEngine;

public partial class UmaContainerCharacter
{
    // ModelLoader.LoadWetTexture selects the wet counterparts of the resolved
    // costume, skin, hair and tail textures. Not every map has a wet variant.
    internal static System.Collections.IEnumerator LoadWetTextures(IEnumerable<Material> materials,
        bool downloadMissingTextures, Func<UmaDatabaseEntry, Texture2D> load, Action<Material, string, Texture2D, string> bind,
        UmaContainerCharacter trainingActor = null)
    {
        var bindings = new Dictionary<string, List<(Material material, string property)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var material in materials)
        {
            foreach (string property in material.GetTexturePropertyNames())
            {
                var texture = material.GetTexture(property);
                if (!texture || !texture.name.StartsWith("tex_", StringComparison.OrdinalIgnoreCase)) continue;
                // JP LoadWetTexture (0x5F55F40) requests the body area map for regular
                // characters. Face, hair and tail area maps are exclusive to mobs.
                if (trainingActor && !trainingActor.IsMob && property == "_MaskColorTex" &&
                    !texture.name.StartsWith("tex_bdy", StringComparison.OrdinalIgnoreCase)) continue;
                string name = texture.name + "_wet";
                if (!bindings.TryGetValue(name, out var targets))
                    bindings.Add(name, targets = new());
                targets.Add((material, property));
            }
        }
        if (bindings.Count == 0) yield break;
        var entries = UmaViewerMain.Instance.AbChara.Where(e => e.Name.EndsWith("_wet", StringComparison.Ordinal) &&
            bindings.ContainsKey(System.IO.Path.GetFileName(e.Name))).ToList();
        if (trainingActor)
            yield return Gallop.StoryTimelineResources.PreparePaths(entries.Select(e => e.Name), downloadMissingTextures, null);
        else if (downloadMissingTextures) yield return UmaViewerDownload.DownloadAssets(entries, null);
        foreach (var entry in entries)
        {
            if (!trainingActor && !UmaViewerDownload.IsAssetCached(entry))
            {
                Debug.LogWarning("Character wet texture is unavailable: " + entry.Name);
                continue;
            }
            var wet = load(entry);
            foreach (var (material, property) in bindings[System.IO.Path.GetFileName(entry.Name)])
                bind(material, property, wet, entry.Name);
        }
    }

    public LiveDirtMaterialBindings LiveDirtBindings { get; private set; }
    public LiveDirtTextureContext LiveDirtContext { get; internal set; }
    public readonly List<string> LiveDirtResourceRequests=new List<string>();
    public LiveCharacterPlaybackOptions LivePlaybackOptions { get; private set; }

    public void ApplyLivePlaybackOptions(Gallop.Live.Cutt.LiveTimelineCharacterSettings settings,int slot)
    {
        if(LivePlaybackOptions==null)LivePlaybackOptions=new LiveCharacterPlaybackOptions();
        LivePlaybackOptions.Apply(settings,slot);
        // Original LoadCharaModel gates the call before the loader checks the
        // dress capability. Asset availability never enables this song option.
        if(LivePlaybackOptions.IsDirt)LoadLiveDirtTextures();
    }

    public void LoadLiveDirtTextures()
    {
        InitializeDirtContext();
        LiveDirtTextureArray=LiveDirtTextureLoader.Load(LiveDirtContext,LoadLiveDirtResource,LiveDirtTextureArray);
    }

    internal System.Collections.IEnumerator PrepareStoryDirt(bool downloadMissing, Gallop.StoryTimelineResources resources,
        bool training = false)
    {
        InitializeDirtContext();
        if (training) LiveDirtContext.ControllerType = 2;
        var paths = new List<string>();
        LiveDirtTextureLoader.Load(LiveDirtContext, path => { paths.Add(path.ToLowerInvariant()); return null; });
        if (training)
            yield return Gallop.StoryTimelineResources.PreparePaths(paths, downloadMissing, null);
        else if (downloadMissing && paths.Count > 0)
            yield return Gallop.StoryTimelineResources.FetchOptional(paths, null);
        LiveDirtTextureArray = LiveDirtTextureLoader.Load(LiveDirtContext, path =>
        {
            string key = path.ToLowerInvariant();
            if (!training && (!UmaViewerMain.Instance.AbList.TryGetValue(key, out var entry) || !UmaViewerDownload.IsAssetCached(entry)))
                return null;
            return resources.Load<Texture2D>(key);
        });
        if (!IsUseLiveDirtTexture()) yield break;
        var holder = new LiveRendererHolder();
        holder.OnInitialize(this);
        InstallLiveDirtMaterials(holder);
    }

    private void InitializeDirtContext()
    {
        var dress=UmaDatabaseController.Instance.ReadDressData(LiveMasterDressId);
        if(dress==null){LiveDirtContext=new LiveDirtTextureContext{HasDress=false};return;}
        int D(string name)=>Convert.ToInt32(dress[name]);
        bool mob=IsMob;
        LiveDirtContext=new LiveDirtTextureContext
        {
            CharacterId=mob?1:CharaEntry.Id,MobId=mob?CharaEntry.Id:0,HeadSubId=LiveHeadModelSubId,DressId=LiveMasterDressId,
            BodyType=D("body_type"),BodySub=D("body_type_sub"),UseGender=D("use_gender"),BodyShape=D("body_shape"),IsDirt=D("is_dirt"),
            GeneralDress=D("chara_id")==0,
            Gender=Convert.ToInt32(CharaData["sex"]),PersonalDress=!mob&&Convert.ToInt32(CharaData["personal_dress"])!=0,
            AttachmentId=Convert.ToInt32(CharaData["attachment_model_id"]),MobFace=mob?Convert.ToInt32(CharaData["chara_face_model"]):0,
            // Original CharacterBuildPathInfo constructor initializes this to String.Empty.
            AttachmentSwapTextureName=""
        };
    }

    internal Texture LoadLiveDirtResourceForRace(string path)=>LoadLiveDirtResource(path);

    /// <summary>
    /// Rain/snow supply a wet texture set instead of the dirt one. The caller
    /// builds the context (dress row + body ids) and swaps the array here so the
    /// builder never loads the opaque mud images.
    /// </summary>
    internal void ApplyWetTextures(Gallop.Live.LiveDirtTextureContext context)
    {
        LiveDirtContext=context;
        LiveDirtTextureArray=Gallop.Live.LiveWetTextureLoader.Load(context,LoadLiveDirtResource, null);
    }

    Texture LoadLiveDirtResource(string path)
    {
        string key=path.ToLowerInvariant();LiveDirtResourceRequests.Add(path);
        if(!UmaViewerMain.Instance.AbList.TryGetValue(key,out var entry))return null;
        foreach(var dependency in UmaAssetManager.SearchAB(UmaViewerMain.Instance,entry))
            if(!LoadedAssets.Contains(dependency))LoadedAssets.Add(dependency);
        string textureName=key.Substring(key.LastIndexOf('/')+1);
        return entry.GetAll<Texture2D>().SingleOrDefault(t=>string.Equals(t.name,textureName,StringComparison.OrdinalIgnoreCase));
    }

    internal void InstallLiveDirtMaterials(LiveRendererHolder holder)
    {
        if(LiveDirtContext==null||!LiveDirtContext.HasDress)return;
        LiveDirtBindings=LiveDirtMaterialBindings.Register(holder.RendererArray,holder.MaterialArray,
            LiveDirtContext.CharacterId,LiveDirtContext.HeadSubId,LiveDirtContext.BodySub,
            LiveDirtContext.BodyType,LiveDirtContext.BodySub,LiveDirtContext.GeneralDress);
        LiveDirtBindings.Install(LiveDirtTextureArray);
    }
}
