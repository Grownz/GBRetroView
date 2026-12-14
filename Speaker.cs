using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

// waveOut playback of a FloatSource through GbAudio. A feeder thread keeps four 93 ms blocks queued;
// Seconds (samples actually played) is the clock the video follows.
sealed unsafe class Speaker
{
    const int Count = 4;
    readonly int Block;
    readonly FloatSource src; readonly GbAudio gb = new();
    Thread? th; volatile bool stop, restart, eos, ended; nint hwo;

    // block = samples per queued buffer; 4 are queued, so latency ~ 4 * block / 44100 s (live capture wants it small).
    public Speaker(FloatSource source, int block = 4096) { src = source; Block = block; }
    public bool Ended => ended;
    public void Restart() { restart = true; ended = false; }

    public double Seconds
    {
        get
        {
            if (restart || hwo == 0) return 0;
            MMTIME t = new() { Type = 2 /* TIME_SAMPLES */ };
            N.waveOutGetPosition(hwo, &t, (uint)sizeof(MMTIME));
            return t.Sample / (double)GbAudio.Rate;
        }
    }

    public bool Start()
    {
        using var ready = new ManualResetEventSlim();
        bool ok = false;
        th = new Thread(() => Run(ready, ref ok)) { IsBackground = true };
        th.Start(); ready.Wait(3000);
        return ok;
    }

    public void Stop() { stop = true; th?.Join(2000); }

    void Run(ManualResetEventSlim ready, ref bool ok)
    {
        try { RunLoop(ready, ref ok); } catch (Exception) { } finally { ready.Set(); }
    }

    void RunLoop(ManualResetEventSlim ready, ref bool ok)
    {
        N.CoInitializeEx(0, 0);
        var fmt = new WAVEFORMATEX { Tag = 1, Channels = 1, Rate = GbAudio.Rate, AvgBytes = GbAudio.Rate * 2, Align = 2, Bits = 16 };
        nint h; if (N.waveOutOpen(&h, 0xFFFFFFFF /* WAVE_MAPPER */, &fmt, 0, 0, 0) != 0) { ready.Set(); return; }
        hwo = h;
        var hdr = (WAVEHDR*)NativeMemory.AllocZeroed((nuint)(sizeof(WAVEHDR) * Count));
        var pcm = (short*)NativeMemory.AllocZeroed((nuint)(Block * 2 * Count));
        var mono = (float*)NativeMemory.Alloc((nuint)(Block * 4));
        bool[] queued = new bool[Count];
        for (int i = 0; i < Count; i++) { hdr[i].Data = (byte*)(pcm + i * Block); hdr[i].Len = (uint)(Block * 2); N.waveOutPrepareHeader(hwo, hdr + i, (uint)sizeof(WAVEHDR)); }
        ok = true; ready.Set();

        while (!stop)
        {
            if (restart)
            {
                N.waveOutReset(hwo); eos = false; ended = false;
                try { src.Rewind(); } catch (Exception) { eos = true; }
                for (int i = 0; i < Count; i++) queued[i] = false;
                restart = false;
            }
            bool any = false;
            for (int i = 0; i < Count; i++)
            {
                if (queued[i] && (hdr[i].Flags & 1 /* WHDR_DONE */) == 0) { any = true; continue; }
                queued[i] = false;
                if (eos) continue;
                int n; try { n = src.Read(mono, Block); } catch (Exception) { n = 0; } // decode error = end of stream
                if (n < Block) eos = true;
                if (n == 0) continue;
                for (int k = 0; k < Block; k++) pcm[i * Block + k] = (short)(k < n ? gb.Step(mono[k]) * 32767 : 0);
                hdr[i].Len = (uint)(Block * 2); // always whole blocks: trailing silence after the last real sample
                N.waveOutWrite(hwo, hdr + i, (uint)sizeof(WAVEHDR)); queued[i] = true; any = true;
            }
            if (eos && !any) ended = true;
            Thread.Sleep(5);
        }
        N.waveOutReset(hwo);
        for (int i = 0; i < Count; i++) N.waveOutUnprepareHeader(hwo, hdr + i, (uint)sizeof(WAVEHDR));
        N.waveOutClose(hwo); hwo = 0;
        NativeMemory.Free(hdr); NativeMemory.Free(pcm); NativeMemory.Free(mono);
    }
}
