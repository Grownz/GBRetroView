using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

// Audio of one process (and its children) via WASAPI process loopback (Windows 10 2004+ / 11). The source app keeps playing normally.
[GeneratedComInterface, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D")]
partial interface IActivateOp { void GetActivateResult(out int result, out nint iface); }

[GeneratedComInterface, Guid("41D949AB-9862-444A-80F6-C261334DA5EB")]
partial interface IActivateHandler { void ActivateCompleted(IActivateOp op); }

[GeneratedComInterface, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90")]
partial interface IAgileObject { }

[GeneratedComInterface, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2")]
partial interface IAudioClient
{
    void Initialize(int shareMode, uint flags, long duration, long period, nint format, nint session);
    void GetBufferSize(out uint v); void GetStreamLatency(out long v); void GetCurrentPadding(out uint v);
    void IsFormatSupported0(); void GetMixFormat0(); void GetDevicePeriod0();
    void Start(); void Stop(); void Reset(); void SetEventHandle0();
    void GetService(in Guid riid, out IAudioCaptureClient client); // only ever asked for the capture client
}

[GeneratedComInterface, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317")]
partial interface IAudioCaptureClient
{
    void GetBuffer(out nint data, out uint frames, out uint flags, out ulong devicePos, out ulong qpc);
    void ReleaseBuffer(uint frames);
    void GetNextPacketSize(out uint frames);
}

[GeneratedComClass]
sealed partial class ActivateHandler : IActivateHandler, IAgileObject
{
    public readonly TaskCompletionSource<nint> Done = new();
    public void ActivateCompleted(IActivateOp op) { op.GetActivateResult(out int hr, out nint p); Done.SetResult(hr >= 0 ? p : 0); }
}

static partial class Mm
{
    [LibraryImport("mmdevapi", StringMarshalling = StringMarshalling.Utf16)]
    public static unsafe partial int ActivateAudioInterfaceAsync(string path, in Guid iid, PropVariant* parms, IActivateHandler handler, out IActivateOp op);
}

sealed unsafe class Loopback : FloatSource
{
    readonly float[] ring = new float[GbAudio.Rate]; int head, count; readonly object gate = new();
    volatile bool stop; Thread? th;

    public static Loopback? Start(uint pid)
    {
        var l = new Loopback(); using var ready = new ManualResetEventSlim(); bool ok = false;
        l.th = new Thread(() => l.Run(pid, ready, ref ok)) { IsBackground = true };
        l.th.Start(); ready.Wait(5000);
        if (!ok) { l.Stop(); return null; }
        return l;
    }

    public void Stop() { stop = true; th?.Join(2000); }

    void Run(uint pid, ManualResetEventSlim ready, ref bool ok)
    {
        try { RunLoop(pid, ready, ref ok); } catch (Exception) { } finally { ready.Set(); } // e.g. device unplugged mid-capture
    }

    void RunLoop(uint pid, ManualResetEventSlim ready, ref bool ok)
    {
        N.CoInitializeEx(0, 0); // multithreaded apartment: the activated object lives there
        var blob = stackalloc int[3] { 1, (int)pid, 0 }; // PROCESS_LOOPBACK, pid, INCLUDE_TARGET_PROCESS_TREE
        var pv = new PropVariant { Vt = 65 /* VT_BLOB */, L0 = 12, L1 = (long)blob };
        var iid = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"); var h = new ActivateHandler();
        if (Mm.ActivateAudioInterfaceAsync("VAD\\Process_Loopback", iid, &pv, h, out _) < 0 || !h.Done.Task.Wait(3000) || h.Done.Task.Result == 0) { ready.Set(); return; }
        var cw = new StrategyBasedComWrappers();
        nint raw = h.Done.Task.Result;
        var client = (IAudioClient)cw.GetOrCreateObjectForComInstance(raw, CreateObjectFlags.None);
        Marshal.Release(raw); // GetActivateResult handed us a reference the wrapper does not take over
        var fmt = stackalloc ushort[9]; // WAVEFORMATEX: float, 2 ch, 44100 Hz
        fmt[0] = 3; fmt[1] = 2; *(uint*)(fmt + 2) = 44100; *(uint*)(fmt + 4) = 44100 * 8; fmt[6] = 8; fmt[7] = 32; fmt[8] = 0;
        client.Initialize(0, 0x00020000 | 0x80000000 | 0x08000000, 2_000_000, 0, (nint)fmt, 0); // LOOPBACK | AUTOCONVERTPCM | SRC_DEFAULT_QUALITY
        client.GetService(new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), out var cap);
        client.Start(); ok = true; ready.Set();
        while (!stop)
        {
            cap.GetNextPacketSize(out uint n);
            while (n > 0)
            {
                cap.GetBuffer(out nint data, out uint frames, out uint flags, out _, out _);
                var f = (float*)data;
                lock (gate)
                    for (uint i = 0; i < frames; i++)
                    {
                        if (count == ring.Length) { head = (head + 1) % ring.Length; count--; } // overflow: drop the oldest
                        ring[(head + count++) % ring.Length] = (flags & 2) != 0 ? 0 : (f[2 * i] + f[2 * i + 1]) * .5f; // 2 = silent
                    }
                cap.ReleaseBuffer(frames); cap.GetNextPacketSize(out n);
            }
            Thread.Sleep(10);
        }
        client.Stop();
    }

    // Live source: never ends, pads with silence when the capture is behind.
    public override int Read(float* dst, int n)
    {
        lock (gate)
        {
            if (count > GbAudio.Rate / 2) { head = (head + count - GbAudio.Rate / 10) % ring.Length; count = GbAudio.Rate / 10; } // keep latency ~100 ms
            for (int i = 0; i < n; i++)
            {
                if (count > 0) { dst[i] = ring[head]; head = (head + 1) % ring.Length; count--; } else dst[i] = 0;
            }
        }
        return n;
    }
}
