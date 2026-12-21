using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Values are extracted from race/env/raceXXXXX/ast_raceXXXXX_SWT.
internal sealed class RaceCourseEnvironment : MonoBehaviour
{
    private static JObject profiles;
    internal static JObject Profiles => profiles ??= JObject.Parse(Resources.Load<TextAsset>("RaceEnvironment").text);
    private readonly Dictionary<string, Vector4> saved = new Dictionary<string, Vector4>();
    private readonly Dictionary<string, float> savedFloats = new Dictionary<string, float>();
    private Camera feed;
    private Camera viewer;
    private Transform actor;
    private RenderTexture screen;

    /// <summary>
    /// Looks up the ast_race{track}_{season}{weather}{time} profile. The dropdown's
    /// "auto" values are 0, which never appears as a key, so fall back to the first
    /// profile of that course instead of returning null (a null profile skipped the
    /// sky dome, light-map and monitor setup entirely).
    /// </summary>
    internal static JToken Profile(int track,int season,int weather,int time)
    {
        var exact=Profiles[$"ast_race{track:D5}_{season}{weather}{time}"];
        if(exact!=null && (int)exact["sky"]!=0) return exact;

        // Weather effects are authored on variants such as _132 (Rain_01) and
        // _142 (Snow_01). A plain weather pick produces _1X2, whose effect field
        // is empty, so prefer a profile of the same weather that carries one.
        if(weather>=3)
        {
            string wanted=weather==4?"snow":"rain";
            var withEffect=Profiles.Properties()
                .Where(p=>p.Name.StartsWith($"ast_race{track:D5}_",StringComparison.Ordinal))
                .Select(p=>p.Value)
                .Where(v=>(int)v["sky"]!=0 && v["effect"]!=null &&
                    ((string)v["effect"]).IndexOf(wanted,StringComparison.OrdinalIgnoreCase)>=0)
                .ToList();
            if(withEffect.Count>0) return withEffect[0];
        }

        // The requested climate may be a tag-only profile (e.g. _111 has sky=0).
        // Prefer the closest profile of the same course that actually ships a
        // skydome; falling back to an arbitrary first key left the venue with no
        // sky at all.
        var withSky=Profiles.Properties()
            .Where(p=>p.Name.StartsWith($"ast_race{track:D5}_",StringComparison.Ordinal))
            .Select(p=>p.Value).Where(v=>(int)v["sky"]!=0).ToList();
        if(withSky.Count>0)
        {
            var sameWeather=withSky.Where(v=>(int)v["sky"]/100==season && (int)v["sky"]%100/10==weather).ToList();
            if(sameWeather.Count>0) return sameWeather[0];
            return withSky[0];
        }
        return exact;
    }

    internal static string SkyPath(JToken p)
    {
        if(p==null) return null;
        int resource=(int)p["sky"];
        if(resource==0) return null;
        // ResourcePath.GetCourseSkyPath(raceTrackId, resourceId): group is fixed to 9
        // and format is race{track:00000}_9000/pfb_env_race{track:00000}_9000_{resource:000}.
        // RaceLoaderCourseSkydome passes 0 as raceTrackId when skydomeUseCourseId is
        // false (skydomeGroupId==0 here), which resolves to the shared race00000 dome,
        // not "no sky". Treating it as absent left Longchamp with a black void.
        int track=(int)p["skyTrack"];
        string id=track.ToString("D5");
        return $"3d/env/race/race{id}/race{id}_9000/pfb_env_race{id}_9000_{resource:D3}";
    }
    internal static string EffectPath(string name) => "3d/effect/env/pfb_eff_env_" + name.ToLowerInvariant();

    /// <summary>
    /// The 2D rain prefab (pfb_eff_env_rain_01) is a mesh curtain driven by an
    /// Animator, so instancing it alone shows nothing. Its particle counterpart
    /// lives under the _3d suffix, matching how snow ships a particle system.
    /// </summary>
    internal static string[] EffectPaths(string name)
    {
        string basePath = EffectPath(name);
        return new[] { basePath + "_3d", basePath };
    }

    internal void Apply(JToken p, Transform subject)
    {
        actor = subject;
        Vector4 ColorValue(string key) { var c=p[key]; return new Vector4((float)c["r"],(float)c["g"],(float)c["b"],(float)c["a"]); }
        Vector4 VectorValue(string key) { var v=p[key]; return new Vector4((float)v["x"],(float)v["y"],(float)v["z"],(float)v["w"]); }
        void Set(string key, Vector4 value) { saved[key]=Shader.GetGlobalVector(key); Shader.SetGlobalVector(key,value); }
        void SetFloat(string key, float value) { savedFloats[key]=Shader.GetGlobalFloat(key); Shader.SetGlobalFloat(key,value); }
        float density=(float)p["density"];
        Set("_Global_LightmapColor",ColorValue("light"));
        Set("_Global_LightmapShadowColor",ColorValue("shadow"));
        Set("_Global_LightmapDensityAddColor",ColorValue("densityColor") * (2*Mathf.Max((float)p["minimum"],1-density)));
        Set("_Global_LightmapModulateColor",ColorValue("densityColor") * (2*density));
        Set("_Global_FogColor",ColorValue("fog"));
        Set("_Global_FogMinDistance",VectorValue("fogMin"));
        Set("_Global_FogLength",VectorValue("fogMax")-VectorValue("fogMin"));
        Set("_Global_FogWorld_Origin",VectorValue("origin"));
        SetFloat("_Global_MaxDensity",1-(float)p["fogDensity"]*.01f);
        SetFloat("_Global_MaxHeight",(float)p["fogHeight"]);
        viewer=Camera.main;
        if (!viewer) return;
        var block=new MaterialPropertyBlock();
        foreach(var renderer in GetComponentsInChildren<MeshRenderer>(true))
        {
            var materials=renderer.sharedMaterials;
            for(int i=0;i<materials.Length;i++)
            {
                var mat=materials[i];
                if(!mat || !mat.name.StartsWith("mtl_env_race",StringComparison.Ordinal) || !mat.name.Contains("_monitor")) continue;
                if(!screen)
                {
                    screen=new RenderTexture(512,288,16){name="Race stadium monitor"};
                    screen.Create();
                    feed=new GameObject("赛场转播镜头").AddComponent<Camera>();
                    feed.transform.SetParent(transform,false);
                    feed.CopyFrom(viewer);
                    feed.targetTexture=screen;
                    feed.rect=new Rect(0,0,1,1);
                    feed.fieldOfView=32;
                    feed.depth=viewer.depth-1;
                    feed.enabled=true;
                }
                renderer.GetPropertyBlock(block,i);
                block.SetTexture("_MainTex",screen);
                renderer.SetPropertyBlock(block,i);
            }
        }
    }
    private void LateUpdate()
    {
        if(!feed || !actor) return;
        Vector3 target=actor.position+Vector3.up;
        feed.transform.position=target+actor.rotation*new Vector3(4,2,6);
        feed.transform.LookAt(target);
    }
    private void OnDestroy()
    {
        foreach(var pair in saved) Shader.SetGlobalVector(pair.Key,pair.Value);
        foreach(var pair in savedFloats) Shader.SetGlobalFloat(pair.Key,pair.Value);
        if(feed) feed.targetTexture=null;
        if(screen) {screen.Release();Destroy(screen);}
    }
}
