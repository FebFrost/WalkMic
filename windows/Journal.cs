using System.Buffers.Binary;
using System.Net.Sockets;
using System.Threading.Channels;
using NAudio.Wave;

static class Journal
{
    static readonly Channel<string> lines = Channel.CreateBounded<string>(
        new BoundedChannelOptions(512) { FullMode = BoundedChannelFullMode.DropOldest });
    static string path = "";
    static Task? writer;
    static volatile bool failed;

    public static void Start(bool test)
    {
        path = Path.Combine(test ? Environment.CurrentDirectory : Pairing.Folder, "diagnostics.log");
        writer = Task.Run(async () =>
        {
            await foreach (string line in lines.Reader.ReadAllAsync())
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    if (File.Exists(path) && new FileInfo(path).Length >= 4 * 1024 * 1024)
                        File.Move(path, path + ".old", true);
                    File.AppendAllText(path, line + Environment.NewLine);
                    failed = false;
                }
                catch (Exception) { failed = true; }
            }
        });
        Write("启动 WalkMic 1.8.0 · UTC · 48kHz / 20ms 每帧");
    }

    public static void Write(string message) =>
        lines.Writer.TryWrite($"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}Z  {message}");

    public static void Stop()
    {
        Write("电脑退出");
        lines.Writer.TryComplete();
        writer?.Wait(2000);
    }

    public static string Error(Exception e) => e.GetBaseException() switch
    {
        SocketException s => $"网络 {s.SocketErrorCode}",
        EndOfStreamException => "连接结束 EOF",
        _ => $"{e.GetType().Name} 0x{e.HResult:X8}"
    };

    static string Read(string file)
    {
        if (!File.Exists(file)) return "";
        using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(input);
        return reader.ReadToEnd();
    }

    public static void Show(Form parent, Button opener)
    {
        var window = new Form { Text = "WalkMic · 诊断日志", ClientSize = new Size(840, 490),
            MinimumSize = new Size(650, 400), StartPosition = FormStartPosition.CenterParent,
            BackColor = Skin.Bg, ForeColor = Skin.Ink, Icon = parent.Icon };
        var view = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            BackColor = Skin.Panel, ForeColor = Skin.Ink, BorderStyle = BorderStyle.None, Font = Skin.F(15),
            Bounds = new Rectangle(18, 68, 804, 402), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
        var label = new Label { Font = Skin.F(14), Bounds = new Rectangle(18, 25, 360, 28) };
        var refresh = new SoftButton { Text = "刷新", BackColor = Skin.Field, Bounds = new Rectangle(570, 12, 98, 42), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        var export = new SoftButton { Text = "导出日志", BackColor = Skin.Mint, ForeColor = Skin.Bg, Bounds = new Rectangle(680, 12, 142, 42), Anchor = refresh.Anchor };
        window.Controls.AddRange([view, label, refresh, export]);
        void LoadLatest()
        {
            try
            {
                label.Text = failed ? "日志写入失败，请检查磁盘空间和权限" : "最近 300 行  ·  UTC 时间  ·  导出包含全部保留记录";
                var lines = Read(path).Split(Environment.NewLine);
                if (lines.Length < 301) lines = Read(path + ".old").Split(Environment.NewLine).Concat(lines).ToArray();
                view.Lines = lines.TakeLast(300).ToArray();
                view.SelectionStart = view.TextLength;
                view.ScrollToCaret();
            }
            catch (IOException) { label.Text = "读取失败，请刷新重试"; }
            catch (UnauthorizedAccessException) { label.Text = "没有日志读取权限"; }
        }
        refresh.Click += (_, _) => LoadLatest();
        export.Click += (_, _) =>
        {
            using var dialog = new SaveFileDialog { Filter = "文本文件|*.txt", FileName = $"WalkMic-{DateTime.Now:yyyyMMdd-HHmmss}.txt" };
            if (dialog.ShowDialog(window) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(dialog.FileName, Read(path + ".old") + Read(path), System.Text.Encoding.UTF8);
                label.Text = "已导出手机和电脑诊断记录";
            }
            catch (Exception) { label.Text = "导出失败，请选择可写入的位置"; }
        };
        window.Shown += (_, _) => LoadLatest();
        opener.Enabled = false;
        window.FormClosed += (_, _) => opener.Enabled = true;
        window.Show(parent);
    }
}

// Count the exact samples WASAPI needed beyond available PCM, in both output modes.
sealed class StreamStats(BufferedWaveProvider buffer) : IWaveProvider
{
    static readonly string[] phases = ["未正常结束（仅有开始时间）", "启动麦克风", "读取麦克风", "发送音频", "等待电脑回应",
        "手机停止", "切换电脑", "电脑停止", "手动重连", "手机处理"];
    static readonly string[] errors = ["无", "超时", "连接结束", "套接字异常", "权限异常", "录音状态异常", "读写异常", "其他异常"];
    static string Lookup(string[] values, int code) => (uint)code < values.Length ? values[code] : "未知";
    readonly byte[] packet = new byte[44];
    int Number(int i) => BinaryPrimitives.ReadInt32BigEndian(packet.AsSpan(i * 4));
    public string Id { get; private set; } = "旧版";
    public WaveFormat WaveFormat => buffer.WaveFormat;
    int silence, dropped, gap, frames, queued;
    long prev;
    string mobile = "";

    public int Read(byte[] b, int offset, int count)
    {
        int n = buffer.Read(b, offset, count);
        if (n < count)
        {
            Array.Clear(b, offset + n, count - n);
            Interlocked.Add(ref silence, count - n);
        }
        return count;
    }

    public void Begin(Stream tls)
    {
        tls.ReadExactly(packet);
        Id = Number(0).ToString("X8");
        if (Number(1) != 0)
        {
            var when = DateTimeOffset.FromUnixTimeSeconds(Number(2)).UtcDateTime;
            Journal.Write($"[{Number(1):X8}] 手机补传 {when:yyyy-MM-dd HH:mm:ss}Z 帧={Number(3)} " +
                $"阶段={Lookup(phases, Number(4))} 异常={Lookup(errors, Number(5))} 录音返回码={Number(9)} " +
                $"末段最大耗时(ms) 采集={Number(6)} 发送={Number(7)} 等回应={Number(8)}");
        }
        Journal.Write($"[{Id}] 手机连接 之前连接失败次数={Number(10)}");
        tls.WriteByte(5);
    }

    int GateMs, PlaybackMs;

    public void Frame(Stream tls, bool enhanced)
    {
        if (++frames % 50 == 0 && enhanced)
        {
            tls.ReadExactly(packet.AsSpan(0, 12));
            mobile = $" | 手机最大耗时(ms) 采集={Number(0)} 发送={Number(1)} 等回应={Number(2)}";
        }
        long now = Environment.TickCount64;
        if (prev != 0) gap = Math.Max(gap, (int)(now - prev));
        prev = now;
        queued = Math.Max(queued, (int)buffer.BufferedDuration.TotalMilliseconds);
        if (buffer.BufferedDuration.TotalMilliseconds > 180)
        {
            dropped += buffer.BufferedBytes;
            buffer.ClearBuffer();
        }
    }

    public void Processed(int closedMs, bool playing)
    {
        GateMs += closedMs;
        if (playing) PlaybackMs += 20;
        if (frames % 50 == 0) Report("传音");
    }

    public void Report(string action)
    {
        int empty = Interlocked.Exchange(ref silence, 0);
        Journal.Write($"[{Id}] 电脑{action} 帧={frames} 最大到帧间隔={gap}ms 缓冲峰值={queued}ms " +
            $"补静音={empty / 96.0:0.#}ms 清缓冲={dropped / 96.0:0.#}ms " +
            $"门限关闭={GateMs}ms 回放静音={PlaybackMs}ms{mobile}");
        GateMs = PlaybackMs = 0;
        dropped = gap = queued = 0;
        mobile = "";
    }
}
