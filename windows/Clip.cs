using NAudio.Wave;
using NAudio.CoreAudioApi;
using System.Runtime.InteropServices;
sealed class Clip : IWaveProvider, IDisposable
{
    public WaveFormat WaveFormat { get; } = new WaveFormat(48000, 16, 1);
    readonly byte[] audio = new byte[96000 * 60];
    readonly object sync = new();
    public volatile bool Recording, Playing, Online;
    public volatile int Size, Position, Level = 15;
    WasapiOut? output; MMDevice? device; float amp;
    public void Start() { lock (sync) { if (!Online || Playing) return; Array.Clear(audio); Size = Position = 0; Recording = true; } }
    public void Finish() { lock (sync) { Recording = false; } }
    public void Push(byte[] frame)
    {
        lock (sync)
        {
            if (Recording) { Buffer.BlockCopy(frame, 0, audio, Size, frame.Length); Size += frame.Length; if (Size >= audio.Length) Recording = false; }
            if (Playing) Array.Clear(frame);
        }
    }
    public int Read(byte[] b, int offset, int count)
    {
        int n = Math.Min(Size - Position, count) & ~1;
        var src = MemoryMarshal.Cast<byte, short>(audio.AsSpan(Position, n));
        var dest = MemoryMarshal.Cast<byte, short>(b.AsSpan(offset, n));
        for (int j = 0; j < src.Length; j++)
        {
            float v = Level * .01f;
            float target = .4f * v * MathF.Sqrt(v);
            amp += (target - amp) * .005f;
            float fade = Math.Min(1, (Size - Position - 2 * j) / 960f);
            dest[j] = (short)(src[j] * amp * fade);
        }
        Position += n; return n;
    }
    public static bool Allowed(MMDevice d)
    {
        var s = d.FriendlyName.ToLowerInvariant();
        return !new[] { "virtual", "cable", "vb-audio", "voicemeeter", "audiorelay", "虚拟", "loopback" }.Any(s.Contains);
    }
    public void Play(string id)
    {
        if (Recording || Playing || Size == 0) return;
        using var e = new MMDeviceEnumerator();
        try
        {
            device = e.GetDevice(id);
            if (device.State != DeviceState.Active || !Allowed(device) || device.DataFlow != DataFlow.Render) throw new Exception("请重新选择耳机或扬声器");
            Position = 0; amp = 0; Playing = true;
            output = new WasapiOut(device, AudioClientShareMode.Shared, true, 70);
            output.Init(this); output.Play();
        }
        catch { Stop(); throw; }
    }
    public bool Ended => Playing && output?.PlaybackState == PlaybackState.Stopped;
    public void Stop()
    {
        try { output?.Stop(); } catch { }
        try { output?.Dispose(); } catch { }
        output = null; device?.Dispose(); device = null; Playing = false;
    }
    public void Dispose() { Finish(); Stop(); Array.Clear(audio); }
}

