using System.Runtime.InteropServices;
sealed class Blast
{
    public static volatile bool Enabled;
    readonly short[] dry = new short[480], aligned = new short[960];
    double mix, low, envelope;
    public void Cache(byte[] bytes)
    {
        var s = MemoryMarshal.Cast<byte, short>(bytes);
        dry.CopyTo(aligned, 0); s[..480].CopyTo(aligned.AsSpan(480)); s[480..].CopyTo(dry);
    }
    public int Apply(byte[] normal, int peak)
    {
        bool on = Enabled;
        if (!on && mix <= 0) { low = envelope = 0; return peak; }
        var samples = MemoryMarshal.Cast<byte, short>(normal);
        double drive = Math.Pow(10, (Gain.Db + 22) / 20.0);
        int result = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            double x = aligned[i] / 32768.0;
            low += .024 * (x - low);
            double hot = (x + .95 * low) * drive;
            double abs = Math.Abs(hot);
            envelope += (abs - envelope) * (abs > envelope ? .012 : .00015);
            double compressed = hot / Math.Pow(1 + .45 * envelope, .62);
            double wet = 26900 * Math.Tanh(compressed * 1.55);
            mix = Math.Clamp(mix + (on ? 1.0 / 12000 : -1.0 / 1440), 0, 1);
            int y = (int)Math.Round(samples[i] * (1 - mix) + wet * mix);
            samples[i] = (short)Math.Clamp(y, -29100, 29100);
            result = Math.Max(result, Math.Abs((int)samples[i]));
        }
        return result;
    }
    public static void Verify()
    {
        int db = Gain.Db; Gain.Db = 15;
        try
        {
            var fx = new Blast(); var clean = new Clean(); var gain = new Gain();
            byte[] data = new byte[1920]; var s = MemoryMarshal.Cast<byte, short>(data);
            int normal = 0, loud = 0, restored = 0;
            for (int k = 0; k < 120; k++)
            {
                Enabled = k >= 40 && k < 85;
                for (int i = 0; i < s.Length; i++) s[i] = (short)(500 * Math.Sin(2 * Math.PI * i / 240));
                fx.Cache(data); clean.Apply(data); int p = fx.Apply(data, gain.Apply(data));
                if (k == 39) normal = p; if (k == 80) loud = p; if (k == 119) restored = p;
                if (p > 29100) throw new Exception("peak limit");
            }
            if (loud < normal * 4 || loud > 26900 || Math.Abs(restored - normal) > normal * .12) throw new Exception("mode test");
            Enabled = true;
            for (int i = 0; i < 20; i++)
            {
                s.Fill(15); fx.Cache(data); s.Clear(); fx.Apply(data, 0);
            }
            if (s[959] < 500) throw new Exception("gate bypass");
            File.WriteAllText("mode.log", $"normal {normal}, blast {loud}, restored {restored}, quiet {s[959]}");
        }
        finally { Enabled = false; Gain.Db = db; }
    }
}
