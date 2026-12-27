using System.Runtime.InteropServices;
sealed class ReceiverWindow : Form
{
    protected override bool ShowWithoutActivation => true;
}
sealed class Gain
{
    public static readonly string FileName = Path.Combine(Pairing.Folder, "gain.txt");
    public static int Load()
    {
        try { if (int.TryParse(File.ReadAllText(FileName), out int n)) return Math.Clamp(n, -12, 36); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return 18;
    }
    public static volatile int Db = 18;
    double applied = 1;
    public int Apply(byte[] data)
    {
        var samples = MemoryMarshal.Cast<byte, short>(data);
        int peak = 0;
        foreach (short v in samples) peak = Math.Max(peak, Math.Abs((int)v));
        double target = Math.Min(Math.Pow(10, Db / 20.0), 29100.0 / Math.Max(1, peak));
        if (applied > target) applied = target;
        double next = applied + (target - applied) * 0.12;
        double delta = (next - applied) / samples.Length;
        int output = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            applied += delta;
            int v = (int)Math.Round(samples[i] * applied);
            samples[i] = (short)Math.Clamp(v, -29100, 29100);
            output = Math.Max(output, Math.Abs(v));
        }
        return output;
    }
    public static void Verify()
    {
        foreach (int db in new[] { -12, 0, 18, 36 })
        {
            Db = db; var g = new Gain();
            byte[] data = new byte[1920];
            for (int f = 0; f < 100; f++) { BitConverter.TryWriteBytes(data.AsSpan(), (short)100); g.Apply(data); }
            if (Math.Abs(BitConverter.ToInt16(data, 0) - 100 * Math.Pow(10, db / 20.0)) > 1) throw new Exception("Gain test");
            BitConverter.TryWriteBytes(data.AsSpan(), short.MinValue);
            if (g.Apply(data) > 29100 || BitConverter.ToInt16(data, 0) >= 0) throw new Exception("Limiter test");
        }
        Db = 0;
    }
}
