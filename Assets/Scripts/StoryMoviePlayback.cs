using System;
using System.Collections;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

// CRI full-screen movies own no character/model state. Convert once per source
// hash, then let Unity's native video clock own presentation and audio together.
internal sealed class StoryMoviePlayback : IDisposable
{
    private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
    private Task conversion;
    private GameObject root;
    private VideoPlayer player;
    private RenderTexture texture;
    private string error, moviePath;
    private bool disposed;
    internal bool Finished { get; private set; }

    internal enum Format { FullScreen, EventLogo, Prologue, Wipe }
    private Format format;
    internal RenderTexture Texture => texture;
    internal bool HasFrame => player && player.frame >= 0;
    internal double Duration => player.length;
    internal double Position => seeking ? requestedTime : player.time;
    private bool paused, seeking;
    private double requestedTime, pendingTime;

    internal IEnumerator Warm(UmaDatabaseEntry entry, Action<int, int, string> progress, Format kind = Format.FullScreen)
    {
        if (Config.Instance.DownloadMissingResources || Config.Instance.WorkMode == WorkMode.Standalone)
            yield return UmaViewerDownload.DownloadAssets(new System.Collections.Generic.List<UmaDatabaseEntry> { entry }, progress);
        if (!UmaViewerDownload.IsAssetCached(entry)) throw new FileNotFoundException("Movie unavailable: " + entry.Name);
        string cache = Path.Combine(Application.persistentDataPath, "StoryMovies");
        Directory.CreateDirectory(cache);
        format = kind;
        bool matte = kind == Format.Prologue || kind == Format.Wipe;
        moviePath = Path.Combine(cache, entry.Url + (kind == Format.FullScreen ? ".mp4" : matte ? ".matte4.mp4" : ".story2.mp4"));
        // Pack color and matte into the same frame. Stack on the short axis so
        // neither orientation needs an ultrawide decoder. Keep both logo buses.
        // USM pairs SFV and ALP by frame. The decoded MPEG matte can skip
        // timestamp 1, so align both streams by display index before stacking.
        string video = !matte ? " -map 0:v:0 -c:v copy" :
            " -filter_complex \"[0:v:0]setpts=N/(FRAME_RATE*TB)[color];[0:v:1]setpts=N/(FRAME_RATE*TB)[alpha];" +
            "[color][alpha]" + (entry.Name.Contains("_width_") ? "vstack" : "hstack") +
            "=inputs=2[v]\" -map \"[v]\" -c:v libx264 -preset veryfast -bf 0 -crf 14 -pix_fmt yuv420p";
        string audio = kind == Format.Prologue || kind == Format.EventLogo ?
            " -map 0:a:0 -map 0:a:1" : " -map 0:a:0?";
        if (File.Exists(moviePath) && new FileInfo(moviePath).Length > 0) yield break;
        string ffmpeg = LiveRenderSettings.RequireFfmpeg();
        string decrypted = Path.Combine(cache, entry.Url + "." + Guid.NewGuid().ToString("N") + ".usm");
        string output = decrypted + ".mp4";
        string source = entry.Path;
        ulong key = Config.Instance.GetAudioKey();
        var token = cancellation.Token;
        conversion = Task.Run(() => {
            try
            {
                StoryUsmDecrypt.Decode(source, decrypted, key, token);
                token.ThrowIfCancellationRequested();
                using (var process = new LiveFfmpegProcess(ffmpeg, "-nostdin -hide_banner -v error -y -i " +
                    LiveRenderSettings.Quote(decrypted) + video + audio + " -c:a aac -movflags +faststart " + LiveRenderSettings.Quote(output)))
                {
                    while (!process.WaitForExit(50))
                        if (token.IsCancellationRequested) { process.Kill(); token.ThrowIfCancellationRequested(); }
                    if (process.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length == 0)
                        throw new InvalidDataException("Movie conversion failed: " + process.Output);
                }
                token.ThrowIfCancellationRequested();
                File.Move(output, moviePath);
            }
            finally
            {
                if (File.Exists(decrypted)) File.Delete(decrypted);
                if (File.Exists(output)) File.Delete(output);
            }
        }, token);
        while (!conversion.IsCompleted) yield return null;
        conversion.GetAwaiter().GetResult();
    }

    internal IEnumerator Prepare()
    {
        root = new GameObject("Story Movie", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        var backdrop = new GameObject("Black margins", typeof(RectTransform), typeof(Image));
        backdrop.transform.SetParent(root.transform, false);
        var backRect = (RectTransform)backdrop.transform;
        backRect.anchorMin = Vector2.zero; backRect.anchorMax = Vector2.one;
        backRect.offsetMin = backRect.offsetMax = Vector2.zero;
        backdrop.GetComponent<Image>().color = Color.black;
        var screen = new GameObject("Movie screen", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
        screen.transform.SetParent(backdrop.transform, false);
        var fitter = screen.GetComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        yield return PreparePlayer(false);
        screen.GetComponent<RawImage>().texture = texture;
        fitter.aspectRatio = (float)player.width / player.height;
        canvas.enabled = false;
    }

    internal IEnumerator PreparePlayer(bool loop)
    {
        // Decoder must stay active while the presentation hierarchy is hidden.
        if (!root) root = new GameObject("Story Wipe Movie");
        player = root.AddComponent<VideoPlayer>();
        player.playOnAwake = false;
        player.waitForFirstFrame = true;
        player.skipOnDrop = true;
        player.isLooping = loop;
        player.source = VideoSource.Url;
        player.url = moviePath;
        player.audioOutputMode = VideoAudioOutputMode.AudioSource;
        ushort tracks = (ushort)(format == Format.EventLogo || format == Format.Prologue ? 2 : 1);
        player.controlledAudioTrackCount = tracks;
        for (ushort i = 0; i < tracks; ++i)
        {
            var source = root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            player.EnableAudioTrack(i, true);
            player.SetTargetAudioSource(i, source);
        }
        player.errorReceived += (owner, message) => error = message;
        if (!loop) player.loopPointReached += owner => { if (!seeking) Finished = true; };
        player.Prepare();
        double started = Time.realtimeSinceStartupAsDouble;
        while (!player.isPrepared)
        {
            if (error != null) throw new InvalidDataException("Movie preparation failed: " + error);
            if (Time.realtimeSinceStartupAsDouble - started > 30) throw new TimeoutException("Movie preparation timed out.");
            yield return null;
        }
        texture = new RenderTexture((int)player.width, (int)player.height, 0) { name = "Story movie" };
        texture.Create();
        player.renderMode = VideoRenderMode.RenderTexture;
        player.targetTexture = texture;
    }

    internal void PlayWipe()
    {
        Finished = false;
        player.Play();
    }

    internal void PauseWipe(bool paused)
    {
        if (paused) player.Pause();
        else if (!Finished) player.Play();
    }

    internal void Play()
    {
        root.GetComponent<Canvas>().enabled = true;
        player.seekCompleted += OnSeekCompleted;
        player.Play();
    }

    internal void SetPaused(bool value)
    {
        if (paused == value) return;
        paused = value;
        if (paused) player.Pause();
        else if (!seeking && !Finished) player.Play();
    }

    // A decoder seek is asynchronous. Keep only the latest slider position
    // while one is outstanding, including a release before the first callback.
    internal void Seek(double seconds)
    {
        if (!player.canSetTime) return;
        requestedTime = Math.Max(0, Math.Min(seconds, Duration - 1d / player.frameRate));
        Finished = false;
        if (seeking) return;
        player.Pause();
        seeking = true;
        player.time = pendingTime = requestedTime;
    }

    private void OnSeekCompleted(VideoPlayer source)
    {
        if (disposed) return;
        if (requestedTime != pendingTime)
        {
            source.time = pendingTime = requestedTime;
            return;
        }
        seeking = false;
        if (!paused && !Finished) source.Play();
    }
    // Disabling VideoPlayer's GameObject discards its prepared decoder.
    // Hide only presentation so the loading screen can reveal frame zero.
    internal void SetVisible(bool visible) { if (root) root.GetComponent<Canvas>().enabled = visible; }
    internal void Advance()
    { if (error != null) throw new InvalidDataException("Movie playback failed: " + error); }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        cancellation.Cancel();
        if (player)
        {
            player.seekCompleted -= OnSeekCompleted;
            player.Stop();
        }
        if (root) { root.SetActive(false); UnityEngine.Object.Destroy(root); }
        if (texture) { texture.Release(); UnityEngine.Object.Destroy(texture); }
        // Conversion observes cancellation and owns its process and temp files.
        // Do not dispose its token source until the worker has stopped.
        if (conversion == null || conversion.IsCompleted) cancellation.Dispose();
        else conversion.ContinueWith(task => { _ = task.Exception; cancellation.Dispose(); });
    }
}

// CRI packet masking algorithm adapted from WannaCRI (MIT); see
// StoryUsmDecrypt-NOTICE.txt. Container metadata and timestamps stay untouched.
internal static class StoryUsmDecrypt
{
    internal static void Decode(string source, string target, ulong key, CancellationToken cancellation)
    {
        byte[] videoKey, audioKey;
        GenerateKeys(key, out videoKey, out audioKey);
        using var input = File.OpenRead(source);
        using var output = File.Create(target);
        var header = new byte[32];
        while (input.Position < input.Length)
        {
            cancellation.ThrowIfCancellationRequested();
            ReadExactly(input, header, 0, header.Length);
            int size = checked((int)BigEndian(header, 4));
            if (size < 24 || size > 64 * 1024 * 1024 || input.Position + size - 24 > input.Length)
                throw new InvalidDataException("Invalid USM chunk length.");
            byte[] chunk = new byte[size + 8];
            Buffer.BlockCopy(header, 0, chunk, 0, 32);
            ReadExactly(input, chunk, 32, size - 24);
            bool video = header[0] == '@' && header[1] == 'S' && header[2] == 'F' && header[3] == 'V';
            video |= header[0] == '@' && header[1] == 'A' && header[2] == 'L' && header[3] == 'P';
            bool audio = header[0] == '@' && header[1] == 'S' && header[2] == 'F' && header[3] == 'A';
            if ((header[15] & 3) == 0 && (video || audio))
            {
                int begin = 8 + header[9], end = chunk.Length - ((header[10] << 8) | header[11]);
                if (begin < 32 || begin > end) throw new InvalidDataException("Invalid USM payload range.");
                int length = end - begin;
                if (video && length >= 0x240)
                {
                    var rolling = (byte[])videoKey.Clone();
                    for (int i = 0x100; i < length - 0x40; i++)
                    {
                        int slot = 0x20 + (i & 31);
                        chunk[begin + 0x40 + i] ^= rolling[slot];
                        rolling[slot] = (byte)(chunk[begin + 0x40 + i] ^ videoKey[slot]);
                    }
                    for (int i = 0; i < 0x100; i++)
                    {
                        rolling[i & 31] ^= chunk[begin + 0x140 + i];
                        chunk[begin + 0x40 + i] ^= rolling[i & 31];
                    }
                }
                if (audio)
                    for (int i = 0x140; i < length; i++) chunk[begin + i] ^= audioKey[i & 31];
            }
            output.Write(chunk, 0, chunk.Length);
        }
    }

    private static uint BigEndian(byte[] data, int offset) => (uint)data[offset] << 24 |
        (uint)data[offset + 1] << 16 | (uint)data[offset + 2] << 8 | data[offset + 3];

    private static void ReadExactly(Stream stream, byte[] buffer, int offset, int length)
    {
        while (length > 0)
        {
            int read = stream.Read(buffer, offset, length);
            if (read == 0) throw new EndOfStreamException("Truncated USM chunk.");
            offset += read; length -= read;
        }
    }

    private static void GenerateKeys(ulong value, out byte[] video, out byte[] audio)
    {
        var source = new byte[8];
        for (int i = 0; i < 8; i++) source[i] = (byte)(value >> (i * 8));
        var k = new byte[32];
        unchecked
        {
            k[0]=source[0]; k[1]=source[1]; k[2]=source[2]; k[3]=(byte)(source[3]-0x34);
            k[4]=(byte)(source[4]+0xf9); k[5]=(byte)(source[5]^0x13); k[6]=(byte)(source[6]+0x61);
            k[7]=(byte)(k[0]^0xff); k[8]=(byte)(k[1]+k[2]); k[9]=(byte)(k[1]-k[7]);
            k[10]=(byte)(k[2]^0xff); k[11]=(byte)(k[1]^0xff); k[12]=(byte)(k[11]+k[9]);
            k[13]=(byte)(k[8]-k[3]); k[14]=(byte)(k[13]^0xff); k[15]=(byte)(k[10]-k[11]);
            k[16]=(byte)(k[8]-k[15]); k[17]=(byte)(k[16]^k[7]); k[18]=(byte)(k[15]^0xff);
            k[19]=(byte)(k[3]^0x10); k[20]=(byte)(k[4]-0x32); k[21]=(byte)(k[5]+0xed);
            k[22]=(byte)(k[6]^0xf3); k[23]=(byte)(k[19]-k[15]); k[24]=(byte)(k[21]+k[7]);
            k[25]=(byte)(0x21-k[19]); k[26]=(byte)(k[20]^k[23]); k[27]=(byte)(k[22]+k[22]);
            k[28]=(byte)(k[23]+0x44); k[29]=(byte)(k[3]+k[4]); k[30]=(byte)(k[5]-k[22]);
            k[31]=(byte)(k[29]^k[19]);
        }
        video = new byte[64]; audio = new byte[32];
        byte[] constant = { 85,82,85,67 };
        for (int i=0;i<32;i++)
        {
            video[i]=k[i]; video[32+i]=(byte)(k[i]^0xff);
            audio[i]=(i&1)!=0 ? constant[(i>>1)%4] : (byte)(k[i]^0xff);
        }
    }
}
