using NAudio.Dsp;
using System.Runtime.InteropServices;
sealed class Clean
{
    public static volatile int Strength = 55, Threshold = -55, Input = -90;
    public static volatile bool Open;
    readonly Complex[] fft = new Complex[1024];
    readonly float[] history = new float[480], tail = new float[480], win = new float[960], noise = new float[513], smooth = new float[513], mask = new float[513];
    readonly BiQuadFilter high = BiQuadFilter.HighPassFilter(48000, 90, .707f);
    float gate = 1; int hold;
    public Clean() { for (int i = 0; i < 960; i++) win[i] = MathF.Sin(MathF.PI * (i + .5f) / 960); Array.Fill(mask, 1); }
    public int ClosedMs { get; private set; }
    public void Apply(byte[] data)
    {
        ClosedMs = 0;
        var pcm = MemoryMarshal.Cast<byte, short>(data);
        for (int off = 0; off < 960; off += 480)
        {
            int th = Threshold; float strength = Strength * .01f;
            double energy = 0;
            for (int i = 0; i < 480; i++)
            {
                float v = pcm[off + i]; float hp = high.Transform(v); if (strength > 0) v = hp;
                energy += v * v;
                fft[i].X = history[i] * win[i]; fft[i].Y = 0; history[i] = v;
                fft[i + 480].X = v * win[i + 480]; fft[i + 480].Y = 0;
            }
            Array.Clear(fft, 960, 64);
            float db = (float)(10 * Math.Log10((energy / 480 + 0.001) / 1073741824.0)); Input = Math.Max(-90, (int)Math.Round(db));
            if (th <= -80 || db >= th) hold = 20; else if (hold > 0) hold--;
            bool open = hold > 0; Open = open;
            if (!open) ClosedMs += 10;
            FastFourierTransform.FFT(true, 10, fft);
            for (int k = 0; k <= 512; k++)
            {
                float p = fft[k].X * fft[k].X + fft[k].Y * fft[k].Y;
                smooth[k] += .24f * (p - smooth[k]);
                float n = noise[k];
                if (n == 0) n = Math.Min(p, 0.5f);
                float rate = smooth[k] < n ? .11f : (db < th || db < -62) ? .055f : .0012f;
                n += rate * (Math.Min(smooth[k], n * 5 + .01f) - n); noise[k] = n;
                float w = Math.Clamp(1 - 2.2f * n / (smooth[k] + .000001f), .035f, 1f);
                if (k > 115) w *= Math.Clamp(1 - (k - 115) / 100f, .04f, 1f);
                float target = 1 - strength * (1 - w);
                mask[k] += (target > mask[k] ? .65f : .18f) * (target - mask[k]);
                float mult = strength == 0 ? 1 : mask[k];
                fft[k].X *= mult; fft[k].Y *= mult;
                if (k > 0 && k < 512) { fft[1024 - k].X = fft[k].X; fft[1024 - k].Y = -fft[k].Y; }
            }
            FastFourierTransform.FFT(false, 10, fft);
            for (int i = 0; i < 480; i++)
            {
                float v = tail[i] + fft[i].X * win[i]; tail[i] = fft[i + 480].X * win[i + 480];
                gate += ((open ? 1f : .012f) - gate) * (open ? .025f : .00032f);
                pcm[off + i] = (short)Math.Clamp(MathF.Round(v * gate), -32768, 32767);
            }
        }
    }
}
