using NAudio.Wave;
using NAudio.Wave.SampleProviders;

// Plays any audio the way a retro handheld could: mono 4-bit sampled sound (the wave-channel / DAC technique games used for voices),
// ~8 kHz sample-and-hold, the DAC's DC-blocking capacitor, and the tiny mono speaker.
class GbAudio : ISampleProvider
{
    const int Rate = 44100;
    const float PcmRate = 8000f;                  // typical sampled-audio rate on the retro
    static readonly float Cap = MathF.Pow(0.999958f, 4194304f / Rate); // Pan Docs charge factor, rescaled to 44.1 kHz (~28 Hz high-pass)

    class Biquad // RBJ cookbook, Q = 0.707
    {
        readonly float b0, b1, b2, a1, a2; float x1, x2, y1, y2;
        public Biquad(float fc, bool high)
        {
            float w = 2 * MathF.PI * fc / Rate, c = MathF.Cos(w), al = MathF.Sin(w) / (2 * .7071f), a0 = 1 + al;
            b0 = (high ? 1 + c : 1 - c) / 2 / a0; b1 = (high ? -(1 + c) : 1 - c) / a0; b2 = b0;
            a1 = -2 * c / a0; a2 = (1 - al) / a0;
        }
        public float Process(float x)
        {
            float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y; return y;
        }
    }

    readonly ISampleProvider src;
    readonly Biquad aa1 = new(3500, false), aa2 = new(3500, false), spkHp = new(350, true), spkLp = new(6000, false);
    float phase, held, cap;

    // The volume wheel is an analog pot after the APU, so it scales the final signal (audio taper).
    public static float Volume = .9f;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 1);

    public GbAudio(ISampleProvider source)
    {
        if (source.WaveFormat.Channels > 1) source = new StereoToMonoSampleProvider(source); // the speaker is mono
        if (source.WaveFormat.SampleRate != Rate) source = new WdlResamplingSampleProvider(source, Rate);
        src = source;
    }

    // One input sample -> one output sample.
    float Step(float x)
    {
        x = aa2.Process(aa1.Process(x));                         // band-limit below the 8 kHz sample rate's Nyquist
        if ((phase += PcmRate / Rate) >= 1)                      // sample & hold at 8 kHz
        {
            phase -= 1;
            float v = MathF.Tanh(x * 6);                         // recorded audio is quiet; games used the full 4-bit range
            held = MathF.Round((v * .5f + .5f) * 15) / 15 * 2 - 1; // 4-bit DAC: 16 levels, no dither
        }
        float o = held - cap; cap = held - o * Cap;              // DC-blocking capacitor
        return Math.Clamp(spkLp.Process(spkHp.Process(o)) * (Volume * Volume * 1.1f), -1f, 1f);            // small speaker: no deep bass, no air
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int n = src.Read(buffer, offset, count);
        for (int i = 0; i < n; i++) buffer[offset + i] = Step(buffer[offset + i]);
        return n;
    }
}
