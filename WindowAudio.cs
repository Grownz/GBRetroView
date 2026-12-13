using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

// Captures the audio of one process (and its children) via WASAPI process loopback (Windows 10 2004+ / 11).
// The source app keeps playing normally; mute it if you only want the retro handheld version.
sealed class WindowAudio : IDisposable
{
    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOp { void GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object iface); }
    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IHandler { void ActivateCompleted(IOp op); }
    [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAgileObject { }
    [DllImport("Mmdevapi.dll", ExactSpelling = true)]
    static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid riid, IntPtr parms, IHandler h, out IOp op);

    sealed class Handler : IHandler, IAgileObject
    {
        public readonly TaskCompletionSource<object?> Done = new();
        public void ActivateCompleted(IOp op)
        {
            op.GetActivateResult(out int hr, out var iface);
            Done.SetResult(hr >= 0 ? iface : null);
        }
    }

    public readonly BufferedWaveProvider Buffer = new(WaveFormat.CreateIeeeFloatWaveFormat(44100, 2)) { DiscardOnBufferOverflow = true };
    readonly AudioClient client;
    readonly CancellationTokenSource stop = new();

    WindowAudio(AudioClient c) { client = c; }

    // The activated COM object only lives in the multithreaded apartment; the UI thread is STA, so do all of it on a pool thread.
    public static WindowAudio? Start(int pid) => Task.Run(() => StartMta(pid)).GetAwaiter().GetResult();

    static WindowAudio? StartMta(int pid)
    {
        // PROPVARIANT(VT_BLOB) -> AUDIOCLIENT_ACTIVATION_PARAMS { type = PROCESS_LOOPBACK(1), pid, mode = INCLUDE_TARGET_PROCESS_TREE(0) }
        var blob = Marshal.AllocHGlobal(12); var pv = Marshal.AllocHGlobal(24);
        try
        {
            Marshal.WriteInt32(blob, 0, 1); Marshal.WriteInt32(blob, 4, pid); Marshal.WriteInt32(blob, 8, 0);
            for (int i = 0; i < 24; i += 8) Marshal.WriteInt64(pv, i, 0);
            Marshal.WriteInt16(pv, 0, 65); Marshal.WriteInt32(pv, 8, 12); Marshal.WriteIntPtr(pv, 16, blob);
            var iid = typeof(IAudioClient).GUID; var h = new Handler();
            int hr0 = ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, pv, h, out _);
            bool waited = h.Done.Task.Wait(3000);
            if (hr0 < 0 || !waited || h.Done.Task.Result is not IAudioClient ac) return null;
            var client = new AudioClient(ac);
            client.Initialize(AudioClientShareMode.Shared,
                AudioClientStreamFlags.Loopback | AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality,
                2_000_000, 0, WaveFormat.CreateIeeeFloatWaveFormat(44100, 2), Guid.Empty);
            var w = new WindowAudio(client);
            client.Start();
            Task.Run(w.Pump);
            return w;
        }
        catch (Exception) { return null; }
        finally { Marshal.FreeHGlobal(blob); Marshal.FreeHGlobal(pv); }
    }

    void Pump()
    {
        try { PumpLoop(); } catch (Exception) { } // stopped while reading
    }

    void PumpLoop()
    {
        var cc = client.AudioCaptureClient; var tmp = new byte[1 << 16];
        while (!stop.IsCancellationRequested)
        {
            while (cc.GetNextPacketSize() > 0)
            {
                var data = cc.GetBuffer(out int frames, out AudioClientBufferFlags flags, out _, out _);
                int n = frames * 8;
                if (n > tmp.Length) tmp = new byte[n];
                if (flags.HasFlag(AudioClientBufferFlags.Silent)) Array.Clear(tmp, 0, n); else Marshal.Copy(data, tmp, 0, n);
                Buffer.AddSamples(tmp, 0, n);
                cc.ReleaseBuffer(frames);
            }
            Thread.Sleep(10);
        }
    }

    // Same apartment rule as Start; Pump may still be mid-call, so errors from it are expected and ignored.
    public void Dispose() => Task.Run(() => { stop.Cancel(); try { client.Stop(); client.Dispose(); } catch (Exception) { } }).Wait();
}
