using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

[Serializable]
public sealed class LiveRenderSettings
{
    public static readonly Vector2Int[] Resolutions = {
        new Vector2Int(1280,720),new Vector2Int(1920,1080),new Vector2Int(2560,1440),new Vector2Int(3840,2160),
        new Vector2Int(1920,1200),new Vector2Int(2560,1600),new Vector2Int(3840,2400),
        new Vector2Int(1920,1440),new Vector2Int(2560,1920),new Vector2Int(3840,2880),
        new Vector2Int(2560,1080),new Vector2Int(3440,1440),new Vector2Int(5120,2160),
        new Vector2Int(3840,1080),new Vector2Int(5120,1440),new Vector2Int(7680,2160) };
    public static readonly string[] ResolutionLabels = {
        "16:9  1280 x 720 (720p)","16:9  1920 x 1080 (1K)","16:9  2560 x 1440 (2.5K)","16:9  3840 x 2160 (4K)",
        "16:10  1920 x 1200 (1K)","16:10  2560 x 1600 (2.5K)","16:10  3840 x 2400 (4K)",
        "4:3  1920 x 1440 (1K)","4:3  2560 x 1920 (2.5K)","4:3  3840 x 2880 (4K)",
        "21:9  2560 x 1080 (1K)","21:9  3440 x 1440 (2.5K)","21:9  5120 x 2160 (4K)",
        "32:9  3840 x 1080 (1K)","32:9  5120 x 1440 (2.5K)","32:9  7680 x 2160 (4K)" };
    public static readonly int[] FrameRates = { 24,30,60,120 };
    public static readonly int[] Bitrates = { 8,12,20,30,50,80 };
    public static readonly string[] EncoderLabels = { "H.264 / CPU (libx264)","H.264 / NVIDIA (NVENC)","H.265 / CPU (libx265)","H.265 / NVIDIA (NVENC)" };
    public static readonly string[] Encoders = { "libx264","h264_nvenc","libx265","hevc_nvenc" };
    public static readonly string[] AndroidEncoders = { "h264_mediacodec","h265_mediacodec" };
    public static readonly string[] AndroidEncoderLabels = { "H.264 / MediaCodec (hardware)","H.265 / MediaCodec (hardware)" };
    public int Width=1920,Height=1080,Fps=60,BitrateMbps=20;
    public string Encoder="libx264";

    public void Validate()
    {
        var encoders=Application.platform==RuntimePlatform.Android?AndroidEncoders:Encoders;
        if(!Resolutions.Contains(new Vector2Int(Width,Height))||!FrameRates.Contains(Fps)||!Bitrates.Contains(BitrateMbps)||!encoders.Contains(Encoder))
            throw new ArgumentException("Unsupported render setting");
    }

    public static string FileName(LiveEntry live,DateTime timestamp)
    {
        var invalid=Path.GetInvalidFileNameChars();
        string title=new string((live.SongName??"Live").Select(c=>invalid.Contains(c)||char.IsControl(c)?'_':c).ToArray()).Trim().TrimEnd('.');
        if(title.Length>100)title=title.Substring(0,100).TrimEnd('.');
        return live.MusicId.ToString(CultureInfo.InvariantCulture)+"_"+title+"_"+timestamp.ToString("yyyyMMdd_HHmmss_fff",CultureInfo.InvariantCulture)+".mp4";
    }

    public const string FfmpegMissingMessage="FFmpeg not deceted";
    static bool ffmpegChecked,ffmpegDetected;
    static string ffmpegExecutable;
    public static bool FfmpegDetected { get { CheckFfmpegOnce();return ffmpegDetected; } }
    public static string RequireFfmpeg()
    {
        if(!FfmpegDetected)throw new InvalidOperationException(FfmpegMissingMessage);
        return ffmpegExecutable;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void CheckFfmpegOnce()
    {
        if(Application.platform==RuntimePlatform.Android)return;
        if(ffmpegChecked)return;
        ffmpegChecked=true;

        string executable;

        try
        {
            executable=FindFfmpeg();
        }
        catch(Exception error)
        {
            UnityEngine.Debug.LogWarning("[FFmpeg] 找不到可执行文件: "+error.Message);
            return;
        }

        UnityEngine.Debug.Log("[FFmpeg] 使用 "+executable+" 做检测");

        try
        {
            LiveFfmpegProcess.Run(executable, "-version", 8000, "FFmpeg version check failed", expectVersion: true);
            ffmpegExecutable = executable;
            ffmpegDetected = true;
        }
        catch(Exception error)
        {
            UnityEngine.Debug.LogWarning("[FFmpeg] 启动失败: "+error.Message);
            ffmpegDetected=false;
        }
    }

    public static string FindFfmpeg()
    {
        // 优先使用 FfmpegPath 指定的可执行文件或安装目录。
        string configured = Config.Instance != null ? Config.Instance.FfmpegPath : null;

        if (!string.IsNullOrWhiteSpace(configured))
        {
            string trimmed = configured.Trim().Trim('"');

            if (File.Exists(trimmed))
                return trimmed;

            foreach (string name in new[] { "ffmpeg.exe", "ffmpeg.cmd", "ffmpeg.bat" })
            {
                string inside = Path.Combine(trimmed, name);

                if (File.Exists(inside))
                    return inside;
            }
        }

        var root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        var candidates=new[]{Path.Combine(root,"ffmpeg.exe"),Path.Combine(root,"bin/ffmpeg.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"ffmpeg/bin/ffmpeg.exe")};
        foreach(var path in candidates)if(File.Exists(path))return path;
        foreach(string directory in (Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator))
        {
            if(string.IsNullOrWhiteSpace(directory))continue;

            // 包管理器常在 PATH 里放 bat/cmd 垫片，只认 .exe 会漏
            string clean=directory.Trim().Trim('"');

            foreach(string name in new[]{"ffmpeg.exe","ffmpeg.cmd","ffmpeg.bat"})
            {
                string found=Path.Combine(clean,name);

                if(File.Exists(found))return found;
            }
        }
        throw new FileNotFoundException("FFmpeg was not found. Install FFmpeg or place ffmpeg.exe beside UmaViewer.exe.");
    }

    public static string Quote(string value) => "\""+value.Replace("\"","\\\"")+"\"";
    public string EncoderArguments => "-c:v "+Encoder+" -preset "+(Encoder.EndsWith("nvenc",StringComparison.Ordinal)?"p5":"fast")+
        " -b:v "+BitrateMbps+"M -maxrate "+(BitrateMbps*3/2)+"M -bufsize "+(BitrateMbps*2)+"M -pix_fmt yuv420p";

    private static int[] availableEncoders;
    public static int[] AvailableEncoders(string executable)
    {
        if(availableEncoders!=null)return availableEncoders;
        var usable=new System.Collections.Generic.List<int>();
        for(int index=0;index<Encoders.Length;index++)
        {
            try
            {
                LiveFfmpegProcess.Run(executable,"-hide_banner -loglevel error -f lavfi -i color=s=256x256:r=30"+
                    " -frames:v 1 -c:v "+Encoders[index]+" -pix_fmt yuv420p -f null -",30000,"Encoder unavailable: "+Encoders[index]);
                usable.Add(index);
            }
            catch(Exception failure) { UnityEngine.Debug.LogWarning("[FFmpeg] "+failure.Message); }
        }
        if(usable.Count==0)throw new InvalidOperationException("No supported video encoder is available");
        availableEncoders=usable.ToArray();
        return availableEncoders;
    }

    public void VerifyEncoder(string executable)
    {
        LiveFfmpegProcess.Run(executable, "-hide_banner -loglevel error -f lavfi -i color=s="+Width+"x"+Height+":r="+Fps+
            " -frames:v 1 "+EncoderArguments+" -f null -", 30000, "Encoder unavailable: "+Encoder);
    }
}
