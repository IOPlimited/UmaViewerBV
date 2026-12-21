using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Gallop
{
    internal sealed partial class StoryCriWetMixer
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr LoadAcb(IntPtr bytes, int length, IntPtr binder, string awb, IntPtr work, int workSize);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate ulong ReadKey(IntPtr context);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void DecryptAcb(IntPtr acb, ReadKey callback, IntPtr context);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetCue(IntPtr player, IntPtr acb, string name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate byte CueInfo(IntPtr acb, string name, IntPtr destination);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int PlaybackStatus(uint playback);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint LastPlaybackId(IntPtr player);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate long PlaybackTime(uint playback);

        private sealed class CueSheet
        {
            public IntPtr Handle;
            public GCHandle Data;
        }
        private sealed class CuePlayer
        {
            public IntPtr Handle;
            public uint Playback = uint.MaxValue;
            public float Gain = 1f;
            public readonly Cute.Cri.FaderCore Fader = new Cute.Cri.FaderCore();
        }
        private readonly Dictionary<string, CueSheet> cueSheets = new Dictionary<string, CueSheet>(StringComparer.Ordinal);
        private readonly Dictionary<string, CuePlayer> cuePlayers = new Dictionary<string, CuePlayer>(StringComparer.Ordinal);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CreateDbas(IntPtr config, IntPtr work, int workSize);
        private int dbas = -1;
        private WithInt destroyDbas;
        private IntPtr cuePool;
        private LoadAcb loadAcb;
        private WithPointer releaseAcb;
        private DecryptAcb decryptAcb;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetCueId(IntPtr player, IntPtr acb, int cueId);
        private SetCueId setCueId;
        private SetCue setCue;
        private CueInfo cueInfo;
        private PlaybackStatus playbackStatus;
        private LastPlaybackId lastPlaybackId;
        private PlaybackTime playbackTime;
        private uint actionId = uint.MaxValue;
        private PlayerInt pauseCue;
        private VoidCall cueExecuteMain;
        private static readonly ReadKey readKey = ReadAcbKey;

        // JP CriAtomExAcb.Decrypt -> CRIWAREF5467700 calls this synchronously
        // and removes the same mask before passing the key to CRI's ACB loader.
        [AOT.MonoPInvokeCallback(typeof(ReadKey))]
        private static ulong ReadAcbKey(IntPtr context) => (ulong)GCHandle.FromIntPtr(context).Target ^ 0x17d207b5350050UL;

        private void InitializeCuePlayback()
        {
            loadAcb = Bind<LoadAcb>("criAtomExAcb_LoadAcbData");
            releaseAcb = Bind<WithPointer>("criAtomExAcb_Release");
            decryptAcb = Bind<DecryptAcb>("CRIWAREF5467700");
            setCueId = Bind<SetCueId>("criAtomExPlayer_SetCueId");
            setCue = Bind<SetCue>("criAtomExPlayer_SetCueName");
            cueInfo = Bind<CueInfo>("criAtomExAcb_GetCueInfoByName");
            playbackStatus = Bind<PlaybackStatus>("criAtomExPlayback_GetStatus");
            pauseCue = Bind<PlayerInt>("criAtomExPlayer_Pause");
            cueExecuteMain = Bind<VoidCall>("criAtomEx_ExecuteMain");
            // Streaming AWB voices need D-BAS even with the user PCM renderer.
            // CRI uses the default config for null. Handle zero is valid.
            destroyDbas = Bind<WithInt>("criAtomDbas_Destroy");
            dbas = Bind<CreateDbas>("criAtomDbas_Create")(IntPtr.Zero, IntPtr.Zero, 0);
            if (dbas < 0) throw new InvalidOperationException("JP CRI could not create D-BAS for streaming Cues.");
            var config = Marshal.AllocHGlobal(0x30);
            try
            {
                Bind<WithPointer>("CRIWAREA83A62EE")(config);
                Marshal.WriteInt32(config, 4, 64);
                // +0x0c limits the source rate after pitch, independently of ASR output.
                // A 44.1 kHz billiard_mob shot requests 55115 Hz (W2010091302).
                Marshal.WriteInt32(config, 0x0c, Rate * 2);
                Marshal.WriteInt32(config, 0x10, 1); // PlayerConfig.streamingFlag
                Marshal.WriteInt32(config, 0x14, 2); // ASR user PCM renderer
                cuePool = Bind<Create>("criAtomExVoicePool_AllocateStandardVoicePool")(config, IntPtr.Zero, 0);
                if (cuePool == IntPtr.Zero) throw new InvalidOperationException("JP CRI could not allocate the native Cue voice pool.");
            }
            finally { Marshal.FreeHGlobal(config); }
        }

        public void LoadCueSheet(string name, string acbPath, string awbPath, ulong key)
        {
            if (loadAcb == null) throw new InvalidOperationException("This CRI mixer was opened for wet output only.");
            if (cueSheets.ContainsKey(name)) return;
            var sheet = new CueSheet { Data = GCHandle.Alloc(File.ReadAllBytes(acbPath), GCHandleType.Pinned) };
            try
            {
                sheet.Handle = loadAcb(sheet.Data.AddrOfPinnedObject(), ((byte[])sheet.Data.Target).Length,
                    IntPtr.Zero, awbPath, IntPtr.Zero, 0);
                if (sheet.Handle == IntPtr.Zero) throw new InvalidDataException("JP CRI rejected CueSheet: " + name);
                var context = GCHandle.Alloc(key);
                try { decryptAcb(sheet.Handle, readKey, GCHandle.ToIntPtr(context)); }
                finally { context.Free(); }
                cueSheets.Add(name, sheet);
            }
            catch
            {
                if (sheet.Handle != IntPtr.Zero) releaseAcb(sheet.Handle);
                sheet.Data.Free();
                throw;
            }
        }

        public void PrepareCue(string sheet, string cue)
        {
            if (!cueSheets.TryGetValue(sheet, out var bank)) throw new InvalidOperationException("CueSheet was not loaded: " + sheet);
            var info = Marshal.AllocHGlobal(1024);
            try
            {
                if (cueInfo(bank.Handle, cue, info) == 0) throw new InvalidDataException("JP CRI Cue was not found: " + sheet + "/" + cue);
            }
            finally { Marshal.FreeHGlobal(info); }
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetControl(IntPtr player, uint id, float value);
        private SetControl setControl;

        public void PlayCue(string channel, string sheet, string cue, double offset, float gain = 1f, float? rainEffect = null)
        {
            PrepareCue(sheet, cue);
            var player = GetCuePlayer(channel);
            setCue(player.Handle, cueSheets[sheet].Handle, cue);
            if (rainEffect.HasValue)
            {
                setControl ??= Bind<SetControl>("criAtomExPlayer_SetAisacControlById");
                setControl(player.Handle, 1006, rainEffect.Value);
            }
            StartCue(player, offset, gain, cue);
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void SetSelector(IntPtr player, string selector, string label);
        private SetSelector setSelector;
        private WithPointer clearSelectors;

        public void PlaySelectorBgm(string channel, string sheet, string cue, double offset, float gain)
        {
            PrepareCue(sheet, cue);
            var player = GetCuePlayer(channel);
            // Timeline cues leave both BGM_Timeline sends at zero. Story applies
            // the timeline volume itself, so feed the BGM return exactly once.
            route(player.Handle, "BGM", 1f);
            clearSelectors ??= Bind<WithPointer>("criAtomExPlayer_ClearSelectorLabels");
            clearSelectors(player.Handle);
            setCue(player.Handle, cueSheets[sheet].Handle, cue);
            StartCue(player, offset, gain, cue);
        }

        public void SetCueControl(string channel, uint control, float value)
        {
            var player = cuePlayers[channel];
            setControl ??= Bind<SetControl>("criAtomExPlayer_SetAisacControlById");
            setControl(player.Handle, control, value);
            update(player.Handle);
        }

        public void SetBgmSelector(string channel, int label)
        {
            var player = cuePlayers[channel];
            setSelector ??= Bind<SetSelector>("criAtomExPlayer_SetSelectorLabel");
            setSelector(player.Handle, "BGM_Selector_Story", label.ToString(System.Globalization.CultureInfo.InvariantCulture));
            update(player.Handle);
        }

        public void PlayVoiceCue(string channel, string sheet, int cueId, float gain,
            (string Name, string Label) selector = default, float panAngle = 0f)
        {
            var player = GetCuePlayer(channel);
            clearSelectors ??= Bind<WithPointer>("criAtomExPlayer_ClearSelectorLabels");
            clearSelectors(player.Handle);
            if (selector.Name != null)
            {
                setSelector ??= Bind<SetSelector>("criAtomExPlayer_SetSelectorLabel");
                setSelector(player.Handle, selector.Name, selector.Label);
            }
            setPanAngle(player.Handle, panAngle);
            setCueId(player.Handle, cueSheets[sheet].Handle, cueId);
            StartCue(player, 0, gain, sheet + "/" + cueId);
        }

        // Cute.Cri.AudioManager.PlayActionCue reuses the retained player. Starting
        // via GetCuePlayer would stop its BGM and lose the authored beat sync.
        public void PlayAction(string channel, string sheet, string cue)
        {
            PrepareCue(sheet, cue);
            var player = cuePlayers[channel];
            lastPlaybackId = Bind<LastPlaybackId>("criAtomExPlayer_GetLastPlaybackId");
            playbackTime = Bind<PlaybackTime>("criAtomExPlayback_GetTime");
            setCue(player.Handle, cueSheets[sheet].Handle, cue);
            setStart(player.Handle, 0);
            actionId = start(player.Handle);
            if (actionId == uint.MaxValue) throw new InvalidOperationException("JP CRI rejected ActionCue: " + cue);
        }

        public long ActionTargetTime(string channel)
        {
            var player = cuePlayers[channel];
            uint target = lastPlaybackId(player.Handle);
            if (target == uint.MaxValue || target == player.Playback || target == actionId || playbackStatus(target) != 2)
                return -1;
            return playbackTime(target);
        }

        private CuePlayer GetCuePlayer(string channel)
        {
            StopCue(channel);
            if (!cuePlayers.TryGetValue(channel, out var player))
            {
                var handle = create(IntPtr.Zero, IntPtr.Zero, 0);
                if (handle == IntPtr.Zero) throw new InvalidOperationException("JP CRI could not create a Cue player.");
                player = new CuePlayer { Handle = handle };
                cuePlayers.Add(channel, player);
                setRenderer(handle, 2);
            }
            return player;
        }

        private void StartCue(CuePlayer player, double offset, float gain, string cue)
        {
            setStart(player.Handle, (long)(System.Math.Max(0, offset) * 1000000));
            player.Gain = gain;
            setVolume(player.Handle, gain);
            player.Playback = start(player.Handle);
            if (player.Playback == uint.MaxValue) throw new InvalidOperationException("JP CRI rejected Cue playback: " + cue);
        }

        public int CueStatus(string channel) => cuePlayers.TryGetValue(channel, out var player) && player.Playback != uint.MaxValue
            ? playbackStatus(player.Playback) : 3;

        public bool CueFading(string channel) => cuePlayers.TryGetValue(channel, out var player) &&
            (player.Fader.Status == Cute.Cri.FaderCore.FadeStatus.Starting || player.Fader.Status == Cute.Cri.FaderCore.FadeStatus.Running || player.Fader.Status == Cute.Cri.FaderCore.FadeStatus.Ending);

        public void SetCueGain(string channel, float gain)
        {
            if (!cuePlayers.TryGetValue(channel, out var player)) return;
            if (player.Gain != gain) SetCueGain(player, gain);
        }

        private void SetCueGain(CuePlayer player, float gain)
        {
            player.Gain = gain;
            setVolume(player.Handle, gain);
            update(player.Handle);
        }

        public void PauseCue(string channel, bool value)
        {
            if (!cuePlayers.TryGetValue(channel, out var player)) return;
            player.Fader.Pause = value;
            pauseCue(player.Handle, value ? 1 : 0);
        }

        public void StopCue(string channel, float fade = 0f, int curve = 0)
        {
            if (!cuePlayers.TryGetValue(channel, out var player)) return;
            player.Fader.Kill();
            if (fade <= 0f) stop(player.Handle);
            else player.Fader.Do(player.Gain, 0f, fade, () => player.Gain,
                gain => SetCueGain(player, gain), endCallback: () => stop(player.Handle), curve: curve);
        }

        private void UpdateCueFades()
        {
            foreach (var player in cuePlayers.Values)
                player.Fader.FastUpdate((float)FramesPerStep / Rate);
        }

        public bool MoveCue(string source, string target)
        {
            if (!cuePlayers.TryGetValue(source, out var player) || CueStatus(source) == 3) return false;
            if (cuePlayers.TryGetValue(target, out var previous))
            {
                previous.Fader.Dispose();
                destroy(previous.Handle);
                cuePlayers.Remove(target);
            }
            cuePlayers.Remove(source);
            cuePlayers.Add(target, player);
            return true;
        }


        private void DisposeCuePlayback()
        {
            foreach (var player in cuePlayers.Values) { player.Fader.Dispose(); destroy(player.Handle); }
            cuePlayers.Clear();
            foreach (var sheet in cueSheets.Values)
            {
                releaseAcb(sheet.Handle);
                sheet.Data.Free();
            }
            cueSheets.Clear();
            if (cuePool != IntPtr.Zero) freePool(cuePool);
            cuePool = IntPtr.Zero;
            if (dbas >= 0) destroyDbas(dbas);
            dbas = -1;
        }
    }
}
