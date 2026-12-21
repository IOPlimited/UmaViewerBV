using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Gallop
{
    internal sealed partial class StoryCriWetMixer : IDisposable
    {
        public const int Rate = 48000;
        public const int FramesPerStep = 800;
        private const string LibraryHash = "C49478F7C67EFA52A65FBC15C0149F9FFECB55C5589A81834C020E6C51C78AC0";
        private static bool inUse;

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
        [DllImport("kernel32", ExactSpelling = true)]
        private static extern IntPtr GetProcAddress(IntPtr library, [MarshalAs(UnmanagedType.LPStr)] string name);
        [DllImport("kernel32")]
        private static extern bool FreeLibrary(IntPtr library);
        [DllImport("ucrtbase", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr malloc(UIntPtr size);
        [DllImport("ucrtbase", CallingConvention = CallingConvention.Cdecl)]
        private static extern void free(IntPtr address);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Allocate(IntPtr context, UIntPtr size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Release(IntPtr context, IntPtr address);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetAllocate(Allocate callback, IntPtr context);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetRelease(Release callback, IntPtr context);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Init(IntPtr config, IntPtr work, int size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Flag();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void VoidCall();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void WithInt(int value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void WithPointer(IntPtr value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr Create(IntPtr config, IntPtr work, int size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate byte Register(IntPtr acf, int size, IntPtr work, int workSize);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Attach(string name, IntPtr work, int workSize);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void BusSend(string source, string target, float value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void PlayerInt(IntPtr player, int value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void PlayerLong(IntPtr player, long value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void PlayerFloat(IntPtr player, float value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void PlayerRoute(IntPtr player, string bus, float value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void PlayerData(IntPtr player, IntPtr bytes, int size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint Start(IntPtr player);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ReadPcm(int channels, int length, IntPtr destinations);

        private static readonly Allocate nativeAlloc = AllocateMemory;
        private static readonly Release nativeFree = ReleaseMemory;
        [AOT.MonoPInvokeCallback(typeof(Allocate))]
        private static IntPtr AllocateMemory(IntPtr context, UIntPtr size) => malloc(size);
        [AOT.MonoPInvokeCallback(typeof(Release))]
        private static void ReleaseMemory(IntPtr context, IntPtr address) => free(address);

        private sealed class Player
        {
            public IntPtr Handle;
            public GCHandle Data;
        }

        private readonly Dictionary<string, Player> players = new Dictionary<string, Player>();
        private readonly float[] left = new float[FramesPerStep];
        private readonly float[] right = new float[FramesPerStep];
        private readonly float[] interleaved = new float[FramesPerStep * 2];
        private IntPtr library, acf, pool, destinations, leftNative, rightNative, atomVersion, fsVersion;
        private bool initialized, registered, ownsEngine;
        private VoidCall execute, finalize, unregister;
        private WithPointer freePool, destroy, stop, update;
        private ReadPcm read;
        private BusSend setSend;
        private Create create;
        private PlayerInt setFormat, setRenderer;
        private PlayerLong setStart;
        private PlayerFloat setVolume, setPitch, setPanAngle;
        private PlayerRoute route;
        private PlayerData setData;
        private Start start;

        public static StoryCriWetMixer Open(string gameData, bool nativeCues = false)
        {
            string path = Path.Combine(gameData, "Plugins", "x86_64", "cri_ware_unity.dll");
            using (var sha = SHA256.Create())
            using (var input = File.OpenRead(path))
                if (BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "") != LibraryHash)
                    throw new NotSupportedException("This JP CRI build has not been verified for manual PCM output.");
            if (inUse)
                throw new InvalidOperationException("A Storyline session already owns the JP CRI mixer.");
            var mixer = new StoryCriWetMixer();
            try
            {
                mixer.Initialize(Path.GetFullPath(path), File.ReadAllBytes(Path.Combine(gameData, "StreamingAssets", "sound_proj.acf")), nativeCues);
                return mixer;
            }
            catch
            {
                mixer.Dispose();
                throw;
            }
        }

        private T Bind<T>(string name) where T : Delegate
        {
            IntPtr address = GetProcAddress(library, name);
            if (address == IntPtr.Zero)
                throw new EntryPointNotFoundException(name);
            return Marshal.GetDelegateForFunctionPointer<T>(address);
        }

        private void Initialize(string path, byte[] acfBytes, bool nativeCues)
        {
            library = LoadLibraryEx(path, IntPtr.Zero, 0x1100);
            if (library == IntPtr.Zero)
                throw new DllNotFoundException("Could not load the JP CRI library: " + Marshal.GetLastWin32Error());
            var isInitialized = Bind<Flag>("criAtomEx_IsInitialized");
            if (isInitialized() != 0)
                throw new InvalidOperationException("The JP CRI engine is already initialized.");
            execute = Bind<VoidCall>("criAtomEx_ExecuteAudioProcess");
            finalize = Bind<VoidCall>("criAtomEx_FinalizeForUserPcmOutput");
            unregister = Bind<VoidCall>("criAtomEx_UnregisterAcf");
            freePool = Bind<WithPointer>("criAtomExVoicePool_Free");
            create = Bind<Create>("criAtomExPlayer_Create");
            destroy = Bind<WithPointer>("criAtomExPlayer_Destroy");
            stop = Bind<WithPointer>("criAtomExPlayer_StopWithoutReleaseTime");
            update = Bind<WithPointer>("criAtomExPlayer_UpdateAll");
            setFormat = Bind<PlayerInt>("criAtomExPlayer_SetFormat");
            setRenderer = Bind<PlayerInt>("criAtomExPlayer_SetSoundRendererType");
            setStart = Bind<PlayerLong>("criAtomExPlayer_SetStartTimeMicro");
            setVolume = Bind<PlayerFloat>("criAtomExPlayer_SetVolume");
            setPitch = Bind<PlayerFloat>("criAtomExPlayer_SetPitch");
            setPanAngle = Bind<PlayerFloat>("criAtomExPlayer_SetPan3dAngle");
            route = Bind<PlayerRoute>("criAtomExPlayer_SetBusSendLevelByName");
            setData = Bind<PlayerData>("criAtomExPlayer_SetData");
            start = Bind<Start>("criAtomExPlayer_Start");
            read = Bind<ReadPcm>("criAtomExAsr_GetPcmDataFloat32");
            setSend = Bind<BusSend>("criAtomExAsr_SetBusSendLevelByName");

            var config = Marshal.AllocHGlobal(0xd0);
            try
            {
                // CriAtomExConfig.max_faders (+0x3c) is required for selector-driven tracks.
                Write(config, 0x00, 2, Bits(64), 1, 0, 32, 128, 8, 64, 0x1008, 4, 32, 64, 64, 0, Bits(2400), 4);
                Write(config, 0x40, 0, 1, 0, Bits(1.5f), 0, 0, 0, 0, 0, 0, 0, 0);
                Write(config, 0x70, -1, -1);
                atomVersion = Marshal.StringToHGlobalAnsi("2.30.248");
                fsVersion = Marshal.StringToHGlobalAnsi("2.30.9");
                Marshal.WriteIntPtr(config, 0x78, atomVersion);
                Marshal.WriteIntPtr(config, 0x80, fsVersion);
                Write(config, 0x88, Bits(64), 64, 6, 2, Rate, 1, 0, 0,
                    8, 0, Bits(64), 1, 8, 2, Rate, 6, Rate, 2);
                Bind<SetAllocate>("criAtom_SetUserMallocFunction")(nativeAlloc, IntPtr.Zero);
                Bind<SetRelease>("criAtom_SetUserFreeFunction")(nativeFree, IntPtr.Zero);
                Bind<Init>("criAtomEx_InitializeForUserPcmOutput")(config, IntPtr.Zero, 0);
                initialized = isInitialized() != 0;
                if (!initialized)
                    throw new InvalidOperationException("JP CRI could not initialize its PCM renderer.");
                inUse = ownsEngine = true;
                Bind<WithPointer>("CRIWARE128BE3D1")(config);
                pool = Bind<Create>("criAtomExVoicePool_AllocateWaveVoicePool")(config, IntPtr.Zero, 0);
                if (pool == IntPtr.Zero)
                    throw new InvalidOperationException("JP CRI could not allocate the WAV voice pool.");
            }
            finally
            {
                Marshal.FreeHGlobal(config);
            }
            acf = Marshal.AllocHGlobal(acfBytes.Length);
            Marshal.Copy(acfBytes, 0, acf, acfBytes.Length);
            registered = Bind<Register>("criAtomEx_RegisterAcfData")(acf, acfBytes.Length, IntPtr.Zero, 0) != 0;
            if (!registered)
                throw new InvalidDataException("JP CRI could not register the original ACF.");
            Bind<Attach>("criAtomEx_AttachDspBusSetting")("DspBusSetting_0", IntPtr.Zero, 0);
            if (nativeCues) InitializeCuePlayback();
            else
            {
                setSend("VO_Chara", "VO", 0f);
                setSend("SE_Common", "SE_Diegetic", 0f);
            }
            Bind<WithInt>("criAtomExAsr_SetPcmBufferSize")(8192);

            leftNative = Marshal.AllocHGlobal(8192 * sizeof(float));
            rightNative = Marshal.AllocHGlobal(8192 * sizeof(float));
            destinations = Marshal.AllocHGlobal(2 * IntPtr.Size);
            Marshal.WriteIntPtr(destinations, leftNative);
            Marshal.WriteIntPtr(destinations, IntPtr.Size, rightNative);
            execute();
            if (read(2, 8192, destinations) != 1056)
                throw new InvalidOperationException("JP CRI returned an unexpected PCM warm-up size.");
        }

        public void SetSend(string source, string target, float value) => setSend(source, target, value);

        public void Play(string key, string bus, byte[] wav, double seconds, float gain, float cents = 0f, float panAngle = 0f)
        {
            Stop(key);
            if (!players.TryGetValue(key, out var player))
            {
                IntPtr handle = create(IntPtr.Zero, IntPtr.Zero, 0);
                if (handle == IntPtr.Zero)
                    throw new InvalidOperationException("JP CRI could not create a WAV player.");
                player = new Player { Handle = handle };
                players.Add(key, player);
                setFormat(handle, 5);
                setRenderer(handle, 2);
                route(handle, bus, 1f);
                route(handle, "MasterOut", 0f);
            }
            player.Data = GCHandle.Alloc(wav, GCHandleType.Pinned);
            setData(player.Handle, player.Data.AddrOfPinnedObject(), wav.Length);
            setStart(player.Handle, (long)(seconds * 1000000));
            setVolume(player.Handle, gain);
            setPitch(player.Handle, cents);
            setPanAngle(player.Handle, panAngle);
            if (start(player.Handle) == uint.MaxValue)
                throw new InvalidOperationException("JP CRI rejected the WAV voice.");
        }

        public void SetGain(string key, float gain)
        {
            if (players.TryGetValue(key, out var player) && player.Data.IsAllocated)
            {
                setVolume(player.Handle, gain);
                update(player.Handle);
            }
        }

        public void Stop(string key)
        {
            if (!players.TryGetValue(key, out var player) || !player.Data.IsAllocated)
                return;
            stop(player.Handle);
            destroy(player.Handle);
            player.Data.Free();
            players.Remove(key);
        }

        public float[] Render()
        {
            cueExecuteMain?.Invoke();
            UpdateCueFades();
            execute();
            if (read(2, FramesPerStep, destinations) != FramesPerStep)
                throw new InvalidOperationException("JP CRI returned an incomplete PCM step.");
            Marshal.Copy(leftNative, left, 0, left.Length);
            Marshal.Copy(rightNative, right, 0, right.Length);
            for (int index = 0; index < FramesPerStep; index++)
            {
                interleaved[index * 2] = left[index];
                interleaved[index * 2 + 1] = right[index];
            }
            return interleaved;
        }

        private static int Bits(float value) => BitConverter.SingleToInt32Bits(value);

        private static void Write(IntPtr address, int offset, params int[] values) =>
            Marshal.Copy(values, 0, IntPtr.Add(address, offset), values.Length);

        public void Dispose()
        {
            DisposeCuePlayback();
            foreach (var player in players.Values)
            {
                destroy(player.Handle);
                if (player.Data.IsAllocated)
                    player.Data.Free();
            }
            players.Clear();
            if (registered) unregister();
            if (pool != IntPtr.Zero) freePool(pool);
            if (initialized) finalize();
            if (library != IntPtr.Zero) FreeLibrary(library);
            foreach (var address in new[] { acf, destinations, leftNative, rightNative, atomVersion, fsVersion })
                if (address != IntPtr.Zero)
                    Marshal.FreeHGlobal(address);
            if (ownsEngine) inUse = false;
            library = acf = pool = destinations = leftNative = rightNative = atomVersion = fsVersion = IntPtr.Zero;
            initialized = registered = ownsEngine = false;
        }
    }
}
