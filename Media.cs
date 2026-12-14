using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

// Media Foundation decoding through source-generated COM (Native AOT has no built-in COM interop).
// Unused vtable slots are declared as placeholders so the used methods keep their real slot numbers.
[GeneratedComInterface, Guid("2CD2D921-C447-44A7-A13C-4ADABFC247E3")]
partial interface IMFAttributes
{
    void P0(); void P1(); void P2(); void P3();
    void GetUINT32(in Guid key, out uint v);
    void GetUINT64(in Guid key, out ulong v);
    void P6(); void P7(); void P8(); void P9(); void P10(); void P11(); void P12(); void P13(); void P14(); void P15(); void P16(); void P17();
    void SetUINT32(in Guid key, uint v);
    void SetUINT64(in Guid key, ulong v);
    void P20();
    void SetGUID(in Guid key, in Guid v);
    void P22(); void P23(); void P24(); void P25(); void P26(); void P27(); void P28(); void P29();
}

[GeneratedComInterface, Guid("44AE0FA8-EA31-4109-8D2E-4CAE4997C555")]
partial interface IMFMediaType : IMFAttributes { }

[GeneratedComInterface, Guid("045FA593-8799-42b8-BC8D-8968C6453507")]
partial interface IMFMediaBuffer
{
    void Lock(out nint data, out int max, out int cur);
    void Unlock();
}

[GeneratedComInterface, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4")]
partial interface IMFSample : IMFAttributes
{
    void Q0(); void Q1(); void Q2(); void Q3(); void Q4(); void Q5(); void Q6(); void Q7();
    void ConvertToContiguousBuffer([MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMFMediaBuffer>))] out IMFMediaBuffer buffer);
}

[GeneratedComInterface, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993")]
partial interface IMFSourceReader
{
    void GetStreamSelection(uint stream, out int selected);
    void SetStreamSelection(uint stream, int selected);
    void GetNativeMediaType(uint stream, uint index, out IMFMediaType type);
    void GetCurrentMediaType(uint stream, out IMFMediaType type);
    void SetCurrentMediaType(uint stream, nint reserved, IMFMediaType type);
    void SetCurrentPosition(in Guid format, in PropVariant position);
    [PreserveSig] int ReadSample(uint stream, uint flags, out uint actualStream, out uint streamFlags, out long timestamp, [MarshalUsing(typeof(UniqueComInterfaceMarshaller<IMFSample>))] out IMFSample? sample);
    void Flush(uint stream);
}

static partial class MF
{
    // Samples are ~8 MB at 1080p: release the native object now instead of waiting for a GC that may be thousands of frames away.
    public static void Free(object? o) { if (o is ComObject c) c.FinalRelease(); }

    [LibraryImport("mfplat")] public static partial int MFStartup(uint version, uint flags);
    [LibraryImport("mfplat")] public static partial int MFCreateMediaType(out IMFMediaType type);
    [LibraryImport("mfplat")] public static partial int MFCreateAttributes(out IMFAttributes attrs, uint size);
    [LibraryImport("mfreadwrite", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int MFCreateSourceReaderFromURL(string url, IMFAttributes? attrs, out IMFSourceReader reader);

    public const uint VIDEO = 0xFFFFFFFC, AUDIO = 0xFFFFFFFD, ALL = 0xFFFFFFFE, EOS = 2;
    public static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), SubType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
        Video = new("73646976-0000-0010-8000-00AA00389B71"), Audio = new("73647561-0000-0010-8000-00AA00389B71"),
        Rgb32 = new("00000016-0000-0010-8000-00AA00389B71"), Float = new("00000003-0000-0010-8000-00AA00389B71"),
        FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d"), DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"),
        EnableVideoProcessing = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"),
        Channels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a"), SampleRate = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba"),
        Bits = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), BlockAlign = new("322de230-9eeb-43bd-ab7a-ff412251541d"),
        AvgBytes = new("1aab75c8-cfef-451c-ab95-ac034b8e1731"), Independent = new("c9173739-5e56-461c-b713-46fb995cb95f");

    static bool started;
    public static void Start() { if (!started) { MFStartup(0x00020070, 0); started = true; } }

    public static void SeekStart(IMFSourceReader r) => r.SetCurrentPosition(Guid.Empty, new PropVariant { Vt = 20 /* VT_I8 */ });
}

// Decoded video, RGB32 via the reader's own colour converter.
sealed unsafe class VideoSource
{
    IMFSourceReader r = null!;
    public int W, H, Stride; public bool BottomUp;

    public static VideoSource? Open(string path)
    {
        try
        {
            MF.Start();
            MF.MFCreateAttributes(out var a, 1); a.SetUINT32(MF.EnableVideoProcessing, 1);
            if (MF.MFCreateSourceReaderFromURL(path, a, out var r) < 0) return null;
            r.SetStreamSelection(MF.ALL, 0); r.SetStreamSelection(MF.VIDEO, 1);
            MF.MFCreateMediaType(out var t);
            t.SetGUID(MF.MajorType, MF.Video); t.SetGUID(MF.SubType, MF.Rgb32);
            r.SetCurrentMediaType(MF.VIDEO, 0, t);
            var v = new VideoSource { r = r }; v.ReadFormat();
            return v.W > 0 && v.H > 0 ? v : null;
        }
        catch (Exception) { return null; }
    }

    void ReadFormat()
    {
        r.GetCurrentMediaType(MF.VIDEO, out var t);
        t.GetUINT64(MF.FrameSize, out var fs); W = (int)(fs >> 32); H = (int)(fs & 0xFFFFFFFF);
        int stride = W * 4; try { t.GetUINT32(MF.DefaultStride, out var s); stride = (int)s; } catch (Exception) { }
        BottomUp = stride < 0; Stride = Math.Abs(stride);
    }

    // false = end of stream (or error). sample may stay null for stream ticks, which are skipped.
    public bool Next(out IMFSample? sample, out double seconds)
    {
        sample = null; seconds = 0;
        for (int i = 0; i < 16; i++)
        {
            int hr = r.ReadSample(MF.VIDEO, 0, out _, out uint flags, out long ts, out var s);
            if (hr < 0 || (flags & MF.EOS) != 0) return false;
            if ((flags & 0x20) != 0) ReadFormat(); // media type changed
            if (s != null) { sample = s; seconds = ts / 1e7; return true; }
        }
        return false;
    }

    public void Rewind() => MF.SeekStart(r);

    // Converts one decoded frame into the 160 x outH retro handheld frame.
    public void ToRetro(IMFSample s, uint* dst, int outH)
    {
        s.ConvertToContiguousBuffer(out var buf); buf.Lock(out var p, out _, out int cur);
        try { if (cur >= Stride * H) GbFilter.Convert((byte*)p, W, H, Stride, BottomUp, dst, outH); }
        finally { buf.Unlock(); MF.Free(buf); }
    }
}

// Audio source of mono 44.1 kHz floats.
abstract unsafe class FloatSource
{
    public abstract int Read(float* dst, int n); // fewer than n = end of stream
    public virtual void Rewind() { }
}

sealed unsafe class FileAudio : FloatSource
{
    IMFSourceReader r = null!; float[] left = new float[8192]; int pos, len;

    public static FileAudio? Open(string path)
    {
        try
        {
            MF.Start();
            if (MF.MFCreateSourceReaderFromURL(path, null, out var r) < 0) return null;
            r.SetStreamSelection(MF.ALL, 0); r.SetStreamSelection(MF.AUDIO, 1);
            MF.MFCreateMediaType(out var t);
            t.SetGUID(MF.MajorType, MF.Audio); t.SetGUID(MF.SubType, MF.Float);
            t.SetUINT32(MF.Channels, 2); t.SetUINT32(MF.SampleRate, 44100); t.SetUINT32(MF.Bits, 32);
            t.SetUINT32(MF.BlockAlign, 8); t.SetUINT32(MF.AvgBytes, 44100 * 8); t.SetUINT32(MF.Independent, 1);
            r.SetCurrentMediaType(MF.AUDIO, 0, t); // throws when there is no audio stream
            return new FileAudio { r = r };
        }
        catch (Exception) { return null; }
    }

    public override int Read(float* dst, int n)
    {
        int done = 0;
        while (done < n)
        {
            if (pos == len && !Fill()) break;
            int c = Math.Min(n - done, len - pos);
            for (int i = 0; i < c; i++) dst[done + i] = left[pos + i];
            pos += c; done += c;
        }
        return done;
    }

    bool Fill()
    {
        pos = len = 0;
        for (int i = 0; i < 16; i++)
        {
            int hr = r.ReadSample(MF.AUDIO, 0, out _, out uint flags, out _, out var s);
            if (hr < 0 || (flags & MF.EOS) != 0) return false;
            if (s == null) continue;
            s.ConvertToContiguousBuffer(out var buf); buf.Lock(out var p, out _, out int cur);
            try
            {
                int frames = cur / 8; if (frames > left.Length) left = new float[frames];
                float* f = (float*)p;
                for (int k = 0; k < frames; k++) left[k] = (f[2 * k] + f[2 * k + 1]) * .5f; // stereo -> mono: the speaker is mono
                len = frames;
            }
            finally { buf.Unlock(); MF.Free(buf); MF.Free(s); }
            return len > 0 || Fill();
        }
        return false;
    }

    public override void Rewind() { MF.SeekStart(r); pos = len = 0; }
}
