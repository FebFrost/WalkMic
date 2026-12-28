using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Reflection;
using System.Text;
using NAudio.CoreAudioApi;
using NAudio.Wave;

static class Program
{
    sealed class Request(string ip)
    {
        public readonly string Ip = ip;
        public readonly TaskCompletionSource<bool> Decision = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    static volatile Request? pending;
    static int testRequests;
    static bool Ask(TcpClient phone)
    {
        if (test) return ++testRequests == 2;
        var request = new Request(((IPEndPoint)phone.Client.RemoteEndPoint!).Address.ToString());
        pending = request;
        try
        {
            long deadline = Environment.TickCount64 + 45000;
            while (!end.IsCancellationRequested && Environment.TickCount64 < deadline)
            {
                if (phone.Client.Poll(0, SelectMode.SelectRead) && phone.Client.Available == 0) return false;
                if (request.Decision.Task.Wait(120)) return request.Decision.Task.Result;
            }
            return false;
        }
        finally { pending = null; }
    }

    static readonly CancellationTokenSource end = new();
    static readonly Clip clip = new(); static bool test; static bool idle;
    static string status = "正在检查虚拟声卡…";
    static int volume;
    static string address = ""; static Pairing? pairing; static IPAddress? chosen;
    enum CableIssue { Missing, Remote, Disabled, Unavailable }

    static bool StandardInput(string name, string description, string device) =>
        device.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase) &&
        (description.Equals("CABLE Input", StringComparison.OrdinalIgnoreCase) ||
         name.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase));

    static bool IsCable(MMDevice d)
    {
        string name = d.FriendlyName;
        string device = d.DeviceFriendlyName;
        if (StandardInput(name, "", device)) return true;
        if (!device.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase)) return false;
        var key = PropertyKeys.PKEY_Device_DeviceDesc;
        return d.Properties.Contains(key) && StandardInput(name, d.Properties[key].Value as string ?? "", device);
    }

    static MMDevice? Cable(MMDeviceEnumerator devices) =>
        devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).FirstOrDefault(IsCable);

    static bool DriverPresent()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Services\VBAudioVACMME\Enum");
            return key?.GetValue("Count") is int count && count > 0;
        }
        catch (UnauthorizedAccessException) { return false; }
        catch (System.Security.SecurityException) { return false; }
        catch (IOException) { return false; }
    }

    static CableIssue Classify(bool installed, bool remote, bool disabled) =>
        disabled ? CableIssue.Disabled : !installed ? CableIssue.Missing :
        remote ? CableIssue.Remote : CableIssue.Unavailable;

    static CableIssue Diagnose(MMDeviceEnumerator devices)
    {
        bool installed = DriverPresent(), disabled = false;
        foreach (var endpoint in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.All))
        {
            using var d = endpoint;
            if (!IsCable(d)) continue;
            installed = true;
            disabled |= d.State == DeviceState.Disabled;
        }
        return Classify(installed, SystemInformation.TerminalServerSession, disabled);
    }
    [STAThread]
    static int Main(string[] args)
    {
        idle = args.Contains("--idle"); test = args.Contains("--test") || idle;
        if (test)
        {
            Journal.Start(true);
            try { Blast.Verify(); Gain.Verify(); Checks.Run(); Run(); return 0; }
            catch (Exception e) { File.WriteAllText("failed.log", e.ToString()); return 1; }
            finally { Journal.Stop(); }
        }
        using var singleton = new Mutex(true, @"Local\WalkMicPublic38577", out bool first);
        bool uiTest = args.Contains("--check-controls"); if (!first && !uiTest) return 0;
        if (!uiTest) Journal.Start(false);
        ApplicationConfiguration.Initialize();
        using var form = new ReceiverWindow { Text = "WalkMic  ·  随行麦克风", ClientSize = new Size(880, 594), BackColor = Skin.Bg, ForeColor = Skin.Ink, StartPosition = FormStartPosition.CenterScreen, FormBorderStyle = FormBorderStyle.FixedSingle, MaximizeBox = false, AutoScroll = true, Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!) };
        var mint = Skin.Mint; var pale = Skin.Gray;
        Label Line(Control parent, int x, int y, int w, int h, float size, Color c, string text = "", bool bold = false, bool right = false)
        {
            var l = new Label { Bounds = new Rectangle(x, y, w, h), Font = Skin.F(size, bold), ForeColor = c, Text = text, TextAlign = right ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false }; parent.Controls.Add(l); return l;
        }
        Button Btn(Control parent, int x, int y, int w, string text, string sign = "", bool primary = false)
        {
            var b = new SoftButton { Text = text, Sign = sign, BackColor = primary ? mint : Skin.Field, ForeColor = primary ? Skin.Bg : Skin.Ink, Bounds = new Rectangle(x, y, w, 44) }; parent.Controls.Add(b); return b;
        }
        var logo = new PictureBox { Bounds = new Rectangle(26, 22, 54, 54), SizeMode = PictureBoxSizeMode.Zoom, Image = new Icon(Assembly.GetExecutingAssembly().GetManifestResourceStream("WalkMic.walk.ico")!, 64, 64).ToBitmap() }; form.Controls.Add(logo);
        var title = Line(form, 95, 17, 205, 34, 25, Skin.Ink, "WalkMic", true);
        var host = Line(form, 96, 52, 205, 26, 15, pale, "随行麦克风");
        var button = Btn(form, 712, 27, 142, "停止并退出");
        var online = Line(form, 543, 29, 149, 38, 16, mint, "等待设备", true, true);
        var logs = Btn(form, 312, 27, 94, "日志");
        logs.Click += (_, _) => Journal.Show(form, logs);
        var pairButton = Btn(form, 416, 27, 116, "手机配对");
        pairButton.Enabled = false;
        pairButton.Click += (_, _) => pairing?.Show(form, address);
        var info = Line(form, 26, 88, 828, 39, 16, Skin.Ink);
        var meter = new LevelBar { Bounds = new Rectangle(28, 136, 824, 13) }; form.Controls.Add(meter);
        Sheet Card(int x, string name) { var p = new Sheet { Bounds = new Rectangle(x, 175, 405, 396) }; form.Controls.Add(p); Line(p, 23, 13, 145, 38, 21, Skin.Ink, name, true); return p; }
        var left = Card(26, "语音处理"); var right = Card(449, "录音回放");
        var raw = Line(left, 174, 16, 206, 33, 14, mint, "", false, true);
        var clock = Line(right, 196, 16, 184, 33, 15, mint, "00:00 / 01:00", false, true);
        var dir = uiTest ? Environment.CurrentDirectory : Pairing.Folder; string settings = Path.Combine(dir, "filter.txt");
        try { var parts = File.ReadAllLines(settings); Clean.Strength = Math.Clamp(int.Parse(parts[0]), 0, 100); Clean.Threshold = Math.Clamp(int.Parse(parts[1]), -80, -20); } catch { }
        Gain.Db = Gain.Load();
        void Save() { if (uiTest) return; try { File.WriteAllLines(settings, new[] { Clean.Strength.ToString(), Clean.Threshold.ToString() }); File.WriteAllText(Gain.FileName, Gain.Db.ToString()); } catch { title.Text = "设置未保存"; } }
        void Slide(Control parent, int y, string name, int min, int max, int initial, Func<int, string> label, Action<int> change)
        {
            Line(parent, 23, y, 180, 26, 16, Skin.Ink, name);
            var caption = Line(parent, 211, y, 169, 26, 16, mint, label(initial), true, true);
            var slider = new Rail { Bounds = new Rectangle(16, y + 29, 373, 34), Minimum = min, Maximum = max, LargeChange = 3, Value = initial, BackColor = Skin.Panel, AccessibleName = name };
            slider.Tag = caption; parent.Controls.Add(slider); slider.ValueChanged += (_, _) => { change(slider.Value); caption.Text = label(slider.Value); };
        }
        Slide(left, 82, "麦克风增益", -12, 36, Gain.Db, v => $"{v:+0;-0;0} dB", v => { Gain.Db = v; Save(); });
        Slide(left, 165, "降噪强度", 0, 100, Clean.Strength, v => $"{v}%", v => { Clean.Strength = v; Save(); });
        Slide(left, 248, "开门阈值", -80, -20, Clean.Threshold, v => v == -80 ? "关闭" : $"{v} dBFS", v => { Clean.Threshold = v; Save(); });
        var blast = new CheckBox { Bounds = new Rectangle(24, 316, 357, 34), Text = "  我的麦很炸吗？   ·   喷麦模式", Font = Skin.F(16, true), ForeColor = Skin.Ink, BackColor = Skin.Panel, Cursor = Cursors.Hand, AutoSize = false, UseVisualStyleBackColor = false };
        left.Controls.Add(blast);
        var hint = Line(left, 23, 351, 364, 31, 14, pale, "开启后大幅增响，跳过降噪和噪声门。");
        blast.CheckedChanged += (_, _) =>
        {
            Blast.Enabled = blast.Checked;
            blast.ForeColor = hint.ForeColor = blast.Checked ? Color.Salmon : pale;
            hint.Text = blast.Checked ? "喷麦中   ·   增益可调，取消勾选恢复正常" : "开启后大幅增响，跳过降噪和噪声门。";
            foreach (var rail in left.Controls.OfType<Rail>()) if (rail.AccessibleName != "麦克风增益") { rail.Enabled = !blast.Checked; rail.Invalidate(); }
        }; var record = Btn(right, 24, 85, 171, "录音", "rec", true); var play = Btn(right, 209, 85, 171, "回放", "play");
        var notice = Line(right, 23, 133, 360, 33, 14, pale);
        Line(right, 23, 171, 360, 26, 16, Skin.Ink, "回放设备");
        var outputs = new Picker { Location = new Point(24, 201), Size = new Size(356, 35), DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Skin.Field, ForeColor = Skin.Ink, Font = Skin.F(16), DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 28, AccessibleName = "回放设备" };
        outputs.DrawItem += (_, e) => { using var brush = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Skin.Track : Skin.Field); e.Graphics.FillRectangle(brush, e.Bounds); TextRenderer.DrawText(e.Graphics, e.Index < 0 ? "选择耳机或扬声器" : outputs.Items[e.Index]!.ToString(), outputs.Font, e.Bounds, Skin.Ink, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine); };
        right.Controls.Add(outputs);

        var ids = new List<string>();
        void RefreshDevices()
        {
            string last = outputs.SelectedIndex >= 0 ? ids[outputs.SelectedIndex] : "";
            ids.Clear(); outputs.Items.Clear();
            try
            {
                using var e = new MMDeviceEnumerator();
                foreach (var d in e.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                {
                    using (d) { if (Clip.Allowed(d)) { ids.Add(d.ID); outputs.Items.Add(d.FriendlyName); } }
                }
                if (ids.Contains(last)) outputs.SelectedIndex = ids.IndexOf(last);
                else if (last == "") { using var d = e.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); outputs.SelectedIndex = ids.IndexOf(d.ID); }
            }
            catch { }
        }
        RefreshDevices(); outputs.DropDown += (_, _) => RefreshDevices();
        Slide(right, 248, "回放音量", 0, 100, clip.Level, v => $"{v}%", v => clip.Level = v);
        Line(right, 23, 325, 360, 50, 14, pale, "回放期间麦克风静音。请从低音量开始试听。\n录音仅保留最近一段，退出即清除。"); string error = "";
        record.Click += (_, _) => { error = ""; if (clip.Recording) clip.Finish(); else clip.Start(); };
        play.Click += (_, _) => { error = ""; if (clip.Playing) clip.Stop(); else if (outputs.SelectedIndex >= 0) try { clip.Play(ids[outputs.SelectedIndex]); } catch { error = "播放失败，请检查耳机并重新选择设备。"; } };
        void Tick()
        {
            if (clip.Ended) clip.Stop();
            record.Enabled = clip.Online && !clip.Playing; play.Enabled = !clip.Recording && clip.Size > 0 && outputs.SelectedIndex >= 0;
            outputs.Enabled = !clip.Playing;
            record.Text = clip.Recording ? "停止录音" : clip.Size > 0 ? "重新录音" : "录音";
            play.Text = clip.Playing ? "停止回放" : "回放";
            notice.Text = error != "" ? error : clip.Playing ? $"正在播放    {clip.Position / 96000.0:0.0} / {clip.Size / 96000.0:0.0} 秒" : clip.Recording ? $"正在录音    {clip.Size / 96000.0:0.0} / 60 秒" : outputs.SelectedIndex < 0 ? "请在下方选择回放设备" : clip.Size > 0 ? $"录音已就绪    {clip.Size / 96000.0:0.0} 秒" : "录制处理后的声音，最长 60 秒";
            clock.Text = TimeSpan.FromSeconds((clip.Playing ? clip.Position : clip.Size) / 96000).ToString(@"mm\:ss") + " / " + TimeSpan.FromSeconds(clip.Playing ? clip.Size / 96000 : 60).ToString(@"mm\:ss");
            online.Text = clip.Playing ? "●   正在回放" : clip.Recording ? "●   正在录音" : clip.Online ? "●   已连接" : "○   等待连接";
            online.ForeColor = clip.Recording ? Color.Salmon : clip.Online ? mint : pale;
            raw.ForeColor = Blast.Enabled ? Color.Salmon : mint; raw.Text = Blast.Enabled ? "喷麦模式  ·  降噪已关" : clip.Online ? $"输入 {Clean.Input} dBFS    ·    {(Clean.Threshold == -80 ? "噪声门已停用" : Clean.Open ? "放行" : "衰减中")}" : "等待音频";
        }
        var setup = new Sheet { Bounds = new Rectangle(26, 99, 828, 472), Visible = false };
        form.Controls.Add(setup);
        var heading = Line(setup, 26, 12, 760, 40, 21, Skin.Ink, "未检测到 VB-CABLE 虚拟声卡", true);
        Line(setup, 26, 80, 775, 29, 17, mint, "1    下载 Windows 驱动", true);
        var download = Btn(setup, 26, 122, 202, "下载驱动 ZIP", "", true);
        var website = Btn(setup, 242, 122, 166, "打开官网");
        Line(setup, 426, 122, 380, 44, 15, pale, "直链失效时，请到官网选择 Windows 版。");
        Line(setup, 26, 193, 775, 29, 17, mint, "2    解压并安装", true);
        Line(setup, 26, 230, 775, 32, 16, Skin.Ink, "完整解压后，右键 VBCABLE_Setup_x64.exe，以管理员身份运行，点击 Install Driver。");
        Line(setup, 26, 288, 775, 29, 17, mint, "3    安装完成后重启电脑", true);
        Line(setup, 26, 324, 775, 36, 16, Skin.Ink, "请先保存工作，重启后再打开 WalkMic。如果已重启，请检查设备是否启用，再重新检测。");
        var restart = Btn(setup, 26, 386, 202, "重启电脑…");
        var installSteps = setup.Controls.Cast<Control>().Where(c => c != heading).ToArray();
        var guide = Line(setup, 26, 80, 774, 270, 17, Skin.Ink);
        guide.Visible = false;
        var retry = Btn(setup, 242, 386, 166, "重新检测");
        var result = Line(setup, 426, 384, 375, 48, 15, pale);
        const string home = "https://vb-audio.com/Cable/";
        const string zip = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip";
        void Browse(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { result.Text = "请在浏览器中访问 " + home; }
        }
        download.Click += (_, _) => Browse(zip);
        website.Click += (_, _) => Browse(home);
        restart.Click += async (_, _) =>
        {
            if (MessageBox.Show(form, "将立即重启整台电脑。请先完成安装并保存所有工作。\n\n确定现在重启 Windows 吗？",
                "重启电脑", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            restart.Enabled = retry.Enabled = false;
            try
            {
                using var proc = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0")
                { UseShellExecute = false, CreateNoWindow = true });
                if (proc == null) throw new InvalidOperationException();
                await proc.WaitForExitAsync();
                result.Text = proc.ExitCode == 0 ? "已请求 Windows 重启。" : "重启请求失败，请从开始菜单重启。";
            }
            catch { result.Text = "无法请求重启，请从开始菜单重启。"; }
            finally { if (!form.IsDisposed) restart.Enabled = retry.Enabled = true; }
        };
        bool missing = false;
        void ShowSetup(bool show, CableIssue issue = CableIssue.Missing)
        {
            missing = show;
            left.Visible = right.Visible = info.Visible = meter.Visible = pairButton.Visible = !show;
            setup.Visible = show;
            if (!show) { Tick(); return; }
            if (!uiTest) Journal.Write($"声卡状态 {issue}");
            bool install = issue == CableIssue.Missing;
            foreach (var step in installSteps) step.Visible = install;
            guide.Visible = !install;
            retry.Left = install ? 242 : 26;
            online.ForeColor = Color.Salmon;
            (online.Text, heading.Text, guide.Text) = issue switch
            {
                CableIssue.Remote => ("●   远程桌面", "已检测到 VB-CABLE，远程会话无法使用 CABLE Input",
                    "远程音频重定向可能隐藏了主机声卡。可以直接在主机上登录，或按以下步骤调整。\n\n" +
                    "1    在发起连接的电脑上打开「远程桌面连接」→「显示选项」→「本地资源」。\n\n" +
                    "2    在「远程音频」设置中，选「在远程计算机上播放」，录音选「不录制」。\n\n" +
                    "3    断开后用新设置重新连接，再点「重新检测」。声音将从主机播放。"),
                CableIssue.Disabled => ("●   设备已禁用", "已检测到 VB-CABLE，CABLE Input 已禁用",
                    "按 Win + R，输入 mmsys.cpl 并回车。在「播放」中右键空白处，勾选「显示禁用的设备」。\n\n" +
                    "右键 CABLE Input，选择「启用」，再回到这里点「重新检测」。"),
                CableIssue.Unavailable => ("●   设备不可用", "已检测到 VB-CABLE，CABLE Input 暂不可用",
                    "在 Windows 声音设置中检查播放设备 CABLE Input 是否可用。\n\n" +
                    "如果刚装好驱动，请先保存工作并重启电脑。若已重启，请检查设备管理器里的驱动状态。"),
                _ => ("●   需要驱动", "未检测到 VB-CABLE 虚拟声卡", "")
            };
        }
        var allow = Btn(form, 598, 84, 118, "允许", "", true);
        var reject = Btn(form, 728, 84, 126, "拒绝");
        allow.Visible = reject.Visible = false;
        Request? displayed = null;
        void Respond(bool yes)
        {
            if (displayed != null && ReferenceEquals(displayed, pending))
                displayed.Decision.TrySetResult(yes);
        }
        allow.Click += (_, _) => Respond(true);
        reject.Click += (_, _) => Respond(false);
        Tick();
        button.Click += (_, _) => form.Close();
        using var timer = new System.Windows.Forms.Timer { Interval = 120 };
        timer.Tick += (_, _) =>
        {
            if (missing || end.IsCancellationRequested) return;
            Tick();
            displayed = pending;
            bool asking = displayed != null;
            allow.Visible = reject.Visible = asking;
            info.Width = asking ? 560 : 828;
            info.Text = asking ? $"手机 {displayed!.Ip} 请求连接。只允许你刚发起的请求。"
                : clip.Playing ? "正在回放，已暂停向虚拟麦克风送音" : status.Replace("\n", "       ");
            meter.Value = clip.Playing ? 0 : volume;
            pairButton.Enabled = address != "" && !asking;
            if (address != "") host.Text = "IP    " + address;
        };
        timer.Start();
        Task? job = null; bool closing = false;
        form.FormClosing += async (_, e) =>
        {
            if (job == null || job.IsCompleted) return;
            e.Cancel = true; if (closing) return; closing = true;
            timer.Stop(); record.Enabled = play.Enabled = false; clip.Finish(); clip.Stop(); button.Enabled = false; info.Text = "正在停止传音并释放设备…"; end.Cancel();
            try { await job; } catch { }
            form.BeginInvoke(new Action(form.Close));
        };
        async Task InitializeAsync()
        {
            if (job != null) return;
            try
            {
                using (var devices = new MMDeviceEnumerator())
                {
                    using var current = Cable(devices);
                    if (current == null)
                    {
                        result.Text = missing ? "仍未检测到已启用的 CABLE Input。" : "";
                        ShowSetup(true, Diagnose(devices));
                        return;
                    }
                }
                ShowSetup(false);
                chosen = Pairing.Choose();
                pairing = new Pairing(false);
                job = Task.Run(Run); await job;
            }
            catch (Exception e) { Journal.Write("启动失败 " + Journal.Error(e)); status = "启动未完成。" + e.Message; if (missing) result.Text = status; }
        }
        form.Shown += async (_, _) => await InitializeAsync();
        retry.Click += async (_, _) => await InitializeAsync();
        if (uiTest)
        {
            void CheckBounds(params Control[] group)
            {
                for (int i = 0; i < group.Length; i++)
                    for (int j = i + 1; j < group.Length; j++)
                        if (group[i].Bounds.IntersectsWith(group[j].Bounds))
                        { File.WriteAllText("failed.log", $"Layout collision: {group[i].Text} {group[i].Bounds} / {group[j].Text} {group[j].Bounds}"); Environment.Exit(9); }
            }
            CheckBounds(title, host, logo, logs, online, pairButton, button, info, meter, left, right);
            info.Width = 560;
            CheckBounds(title, host, logo, logs, online, pairButton, button, info, allow, reject, meter, left, right);
            info.Width = 828;
            CheckBounds(title, host, logo, logs, online, button, setup);
            if (!StandardInput("自定义", "CABLE Input", "VB-Audio Virtual Cable") ||
                StandardInput("CABLE In 16ch", "CABLE In 16ch", "VB-Audio Virtual Cable") ||
                StandardInput("CABLE Input", "", "Realtek")) return 10;
            if (Classify(true, true, false) != CableIssue.Remote ||
                Classify(true, false, true) != CableIssue.Disabled ||
                Classify(true, false, false) != CableIssue.Unavailable ||
                Classify(false, false, false) != CableIssue.Missing) return 11;
            using (var probe = new MMDeviceEnumerator())
            using (var current = Cable(probe))
                File.WriteAllText("device.log", current == null ? Diagnose(probe).ToString() : "Active");
            foreach (var reason in new[] { CableIssue.Remote, CableIssue.Disabled, CableIssue.Unavailable })
            {
                ShowSetup(true, reason);
                CheckBounds(heading, guide, retry, result);
                if (guide.Text.Length == 0 || online.Text.Contains("需要驱动")) return 12;
            }
            ShowSetup(true);
            foreach (Control container in new Control[] { left, right, setup })
                CheckBounds(container.Controls.Cast<Control>().Where(c => c != guide).ToArray());
            if (!missing || online.Text != "●   需要驱动") return 7;
            ShowSetup(false);
            if (missing || online.Text != "○   等待连接") return 8;
            var controls = left.Controls.OfType<Rail>().Concat(right.Controls.OfType<Rail>()).ToArray();
            var notes = new List<string>(); blast.Checked = true; if (!Blast.Enabled || controls.Count(r => !r.Enabled) != 2) return 5; blast.Checked = false; if (Blast.Enabled || controls.Any(r => !r.Enabled)) return 6;
            foreach (var r in controls)
            {
                foreach (int x in new[] { 12, 186, 361, 75 })
                {
                    r.SetPoint(x);
                    var actual = r.AccessibleName switch { "麦克风增益" => Gain.Db, "降噪强度" => Clean.Strength, "开门阈值" => Clean.Threshold, _ => clip.Level };
                    string label = ((Label)r.Tag!).Text;
                    notes.Add($"{r.AccessibleName} {x} {actual} {label}");
                    if (actual != r.Value || (!label.Contains(actual.ToString()) && label != "关闭")) return 2;
                }
            }
            File.WriteAllLines("controls.log", notes); return controls.Length == 4 ? 0 : 3;
        }
        try { Application.Run(form); }
        finally { pairing?.Dispose(); clip.Dispose(); Journal.Stop(); }
        return 0;
    }
    static void Run()
    {
        using var sandbox = test ? new Pairing(true) : null;
        var auth = sandbox ?? pairing!;
        var cert = auth.Cert;
        var ip = test ? IPAddress.Loopback : chosen!;
        if (test) end.CancelAfter(idle ? 700 : 30000);
        using var devices = new MMDeviceEnumerator();
        using var cable = Cable(devices);
        if (cable == null && !test) throw new Exception("CABLE Input 已不可用，请检查播放设备后重新打开 WalkMic。");
        using var listener = new TcpListener(ip, 38577); listener.Start(5); address = ip.ToString();
        using var registration = end.Token.Register(listener.Stop);
        Journal.Write("电脑开始监听");
        while (!end.IsCancellationRequested)
        {
            status = "等待手机连接   ·   TCP 38577\n在手机输入电脑地址，点「开始传音」。";
            string phase = "等待连接", id = "-";
            try
            {
                using var client = listener.AcceptTcpClient();
                phase = "TLS 握手";
                client.ReceiveTimeout = 2000; client.SendTimeout = 2000; client.NoDelay = true;
                using var tls = new SslStream(client.GetStream());
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(end.Token))
                {
                    timeout.CancelAfter(4000);
                    tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = cert }, timeout.Token).GetAwaiter().GetResult();
                }
                phase = "配对认证";
                int kind = tls.ReadByte();
                if (kind == 3)
                {
                    if (Ask(client)) auth.Enroll(tls);
                    else tls.WriteByte(0);
                    continue;
                }
                bool enhanced = kind == 4;
                if (enhanced) tls.WriteByte(4);
                if ((!enhanced && kind != 2) || !auth.Authenticate(tls))
                {
                    Journal.Write("电脑拒绝未经授权的连接");
                    tls.WriteByte(0);
                    continue;
                }
                phase = "打开音频设备";
                var buffer = new BufferedWaveProvider(new WaveFormat(48000, 16, 1)) { ReadFully = false, BufferDuration = TimeSpan.FromMilliseconds(400) };
                var stats = new StreamStats(buffer);
                string mode = ""; using var player = test ? null : MicRoute.Start(cable!, stats, out mode);

                tls.WriteByte(1);
                phase = "同步手机日志";
                if (enhanced) stats.Begin(tls);
                id = stats.Id;
                Journal.Write($"[{id}] 电脑已连接 {mode} 降噪={Clean.Strength} 门限={Clean.Threshold}dBFS 增益={Gain.Db}dB 喷麦={Blast.Enabled}");
                var blastFx = new Blast(); var clean = new Clean(); var gain = new Gain(); var data = new byte[1920]; int frames = 0, peak = 0;
                try
                {
                    while (true)
                    {
                        phase = "接收音频";
                        tls.ReadExactly(data);
                        stats.Frame(tls, enhanced);
                        phase = "处理或播放音频";
                        blastFx.Cache(data); if (!test) clean.Apply(data); peak = Math.Max(peak, blastFx.Apply(data, gain.Apply(data))); clip.Online = true; clip.Push(data); buffer.AddSamples(data, 0, data.Length);
                        stats.Processed(Blast.Enabled ? 0 : clean.ClosedMs, clip.Playing);
                        if (++frames == 5) player?.Play();

                        phase = "回复手机";
                        if (frames % 10 == 0)
                        {
                            double db = 20 * Math.Log10(Math.Max(1, peak) / 32768.0); volume = Math.Clamp((int)((db + 60) * 100 / 60), 0, 100); peak = 0; status = $"正在传音    {TimeSpan.FromSeconds(frames / 50)}\n输出峰值 {db:0.0} dBFS   ·   48 kHz   ·   {mode}";
                            if (test && frames == 50) end.Cancel();
                            if (end.IsCancellationRequested)
                            {
                                tls.WriteByte(3); int ack = tls.ReadByte();
                                if (test && (ack != 0 || BitConverter.ToInt16(data, 0) != 42)) throw new Exception("Invalid ACK");
                                break;
                            }
                            tls.WriteByte(2);
                        }
                        phase = "检查播放设备";
                        if (frames > 5 && player != null && player.PlaybackState == PlaybackState.Stopped) throw new Exception("音频设备已停止");
                    }
                }
                finally { clip.Online = false; clip.Finish(); player?.Stop(); stats.Report("结束"); buffer.ClearBuffer(); volume = 0; }
            }
            catch (Exception e)
            {
                if (!end.IsCancellationRequested) Journal.Write($"[{id}] 电脑断开 阶段={phase} {Journal.Error(e)}");
                if (test && e is EndOfStreamException && !end.IsCancellationRequested) continue; if (test && (!end.IsCancellationRequested || e is not (SocketException or ObjectDisposedException))) throw;
                if (!end.IsCancellationRequested) { status = "已断开。" + e.Message; end.Token.WaitHandle.WaitOne(750); }
            }
        }
    }
}
