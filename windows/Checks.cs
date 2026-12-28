using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
static class Checks
{
    public static void Run()
    {
        var buffer = new NAudio.Wave.BufferedWaveProvider(new NAudio.Wave.WaveFormat(48000, 16, 1)) { ReadFully = false };
        var route = new StreamStats(buffer);
        var bytes = Enumerable.Repeat((byte)42, 1920).ToArray();
        buffer.AddSamples(bytes, 0, 960);
        if (route.Read(bytes, 0, bytes.Length) != bytes.Length || bytes.Take(960).Any(x => x != 42) ||
            bytes.Skip(960).Any(x => x != 0)) throw new Exception("Underrun padding");
        route.Report("补零测试");
        double Measure(int strength, int threshold, int freq, int amplitude)
        {
            Clean.Strength = strength; Clean.Threshold = threshold;
            var filter = new Clean(); var b = new byte[1920]; var x = MemoryMarshal.Cast<byte, short>(b);
            double energy = 0;
            for (int j = 0; j < 150; j++)
            {
                for (int i = 0; i < 960; i++) x[i] = (short)(Math.Sin((i + 960 * j) * 2 * Math.PI * freq / 48000) * amplitude);
                filter.Apply(b); if (j >= 140) foreach (int v in x) energy += (double)v * v;
            }
            return Math.Sqrt(energy / 9600) * 1.414 / amplitude;
        }
        var normal = Measure(0, -80, 500, 1200); var voice = Measure(55, -55, 500, 1200); var hiss = Measure(80, -80, 12000, 1200); var gate = Measure(55, -50, 500, 50);
        if (normal < .98 || voice < .85 || hiss > .3 || gate > .04) throw new Exception($"DSP {normal} {voice} {hiss} {gate}");
        using var c = new Clip { Online = true }; c.Start();
        byte[] b = new byte[1920]; Array.Fill(b, (byte)100);
        for (int i = 0; i < 50; i++) c.Push(b);
        c.Finish(); if (c.Size != 96000) throw new Exception("length");
        c.Playing = true; c.Push(b); if (b.Any(v => v != 0)) throw new Exception("loop");
        c.Playing = false;
        c.Read(b, 0, b.Length); var v1 = BitConverter.ToInt16(b, 1800);
        c.Level = 90; c.Read(b, 0, b.Length); var v2 = BitConverter.ToInt16(b, 1800);
        if (v1 < 400 || v1 > 700 || v2 < 7000 || v2 > 11000) throw new Exception("volume");
        File.WriteAllText("report.log", $"pass {normal:F3} speech {voice:F3} hiss {hiss:F3} gate {gate:F3} clip {c.Size} playback {v1} {v2}");
    }
}
