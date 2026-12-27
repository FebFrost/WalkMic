using NAudio.CoreAudioApi;
using NAudio.Wave;
sealed class MicRoute : IWaveProvider
{
    readonly MonoToStereoProvider16 stereo;
    public MicRoute(BufferedWaveProvider input) { stereo = new MonoToStereoProvider16(input); }
    public WaveFormat WaveFormat { get; } = new WaveFormatExtensible(48000, 16, 2);
    public int Read(byte[] b, int offset, int count) => stereo.Read(b, offset, count);
    public static WasapiOut Start(MMDevice cable, BufferedWaveProvider input, out string route)
    {
        var s = cable.AudioSessionManager.Sessions;
        bool busy = false;
        for (int i = 0; i < s.Count; i++)
        {
            using var a = s[i];
            if (a.GetProcessID != 0 && a.GetProcessID != Environment.ProcessId && a.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateActive) busy = true;
        }
        if (!busy)
        {
            WasapiOut? direct = null;
            try
            {
                direct = new WasapiOut(cable, AudioClientShareMode.Exclusive, true, 40);
                direct.Init(new MicRoute(input)); route = "虚拟声卡直通"; return direct;
            }
            catch { try { direct?.Dispose(); } catch { } }
        }
        var shared = new WasapiOut(cable, AudioClientShareMode.Shared, true, 60);
        try { shared.Init(new MonoToStereoProvider16(input)); route = "共享模式"; return shared; }
        catch { shared.Dispose(); throw; }
    }
}

