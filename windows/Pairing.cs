using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
sealed class Pairing : IDisposable
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WalkMic");
    readonly string? file;
    public readonly X509Certificate2 Cert;
    byte[] token;
    string? code;
    long expires;
    int attempts;
    readonly object sync = new();
    public Pairing(bool temporary)
    {
        if (!temporary) { Directory.CreateDirectory(Folder); file = Path.Combine(Folder, "identity.bin"); }
        const X509KeyStorageFlags flags = X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable;
        if (file != null && File.Exists(file))
        {
            var data = ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser);
            token = data[..32]; Cert = new X509Certificate2(data[32..], (string?)null, flags);
            CryptographicOperations.ZeroMemory(data);
        }
        else
        {
            using var rsa = RSA.Create(3072);
            var req = new CertificateRequest("CN=WalkMic", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var generated = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
            Cert = new X509Certificate2(generated.Export(X509ContentType.Pfx), (string?)null, flags);
            token = RandomNumberGenerator.GetBytes(32); Persist();
        }
    }
    void Persist()
    {
        if (file == null) return;
        var data = token.Concat(Cert.Export(X509ContentType.Pfx)).ToArray();
        File.WriteAllBytes(file + ".new", ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser));
        CryptographicOperations.ZeroMemory(data); File.Move(file + ".new", file, true);
    }
    public string Issue()
    {
        lock (sync)
        {
            code = RandomNumberGenerator.GetInt32(100000000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
            expires = Environment.TickCount64 + 120000; attempts = 5;
            return Cert.GetCertHashString(HashAlgorithmName.SHA256)[..16] + code;
        }
    }
    public void Revoke()
    {
        lock (sync) { code = null; token = RandomNumberGenerator.GetBytes(32); Persist(); }
    }
    public bool Accept(Stream stream)
    {
        int kind = stream.ReadByte();
        if (kind != 1 && kind != 2) return false;
        var input = new byte[kind == 1 ? 8 : 32]; stream.ReadExactly(input);
        lock (sync)
        {
            if (kind == 2) return CryptographicOperations.FixedTimeEquals(input, token);
            if (code == null || Environment.TickCount64 >= expires || attempts-- <= 0 || !CryptographicOperations.FixedTimeEquals(input, Encoding.ASCII.GetBytes(code))) return false;
            code = null; stream.WriteByte(7); stream.Write(token); return true;
        }
    }
    public void Dispose() => Cert.Dispose();
    static bool PrivateIP(IPAddress address)
    {
        var b = address.GetAddressBytes(); return b.Length == 4 && (b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] <= 31 || b[0] == 192 && b[1] == 168);
    }
    public static IPAddress Choose()
    {
        var choices = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
         .SelectMany(n => n.GetIPProperties().UnicastAddresses.Where(u => PrivateIP(u.Address)).Select(u => (ip: u.Address, label: n.Name + "    " + u.Address))).ToArray();
        if (choices.Length == 0) throw new Exception("请连接使用私有 IPv4 地址的局域网。");
        if (choices.Length == 1) return choices[0].ip;
        using var f = new Form { Text = "WalkMic · 选择手机所在的局域网", ClientSize = new Size(470, 138), StartPosition = FormStartPosition.CenterScreen, MaximizeBox = false, MinimizeBox = false };
        var items = new ComboBox { Bounds = new Rectangle(15, 20, 440, 36), DropDownStyle = ComboBoxStyle.DropDownList };
        foreach (var c in choices) items.Items.Add(c.label); items.SelectedIndex = 0;
        var ok = new Button { Text = "使用此地址", Bounds = new Rectangle(300, 78, 155, 40), DialogResult = DialogResult.OK };
        f.Controls.AddRange(new Control[] { items, ok }); f.AcceptButton = ok;
        if (f.ShowDialog() != DialogResult.OK) throw new OperationCanceledException("已取消选择。");
        return choices[items.SelectedIndex].ip;
    }
    public void Show(Form parent, string address)
    {
        using var dialog = new Form { Text = "WalkMic · 手机配对", StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(500, 235), BackColor = Skin.Bg, ForeColor = Skin.Ink, MaximizeBox = false, MinimizeBox = false };
        var id = Issue();
        var note = new Label { Bounds = new Rectangle(16, 15, 470, 63), Text = "手机输入电脑地址 " + address + "，再输入配对码。\n两分钟内有效，仅限一次，请勿公开。", Font = Skin.F(16) };
        var key = new TextBox { Bounds = new Rectangle(16, 88, 464, 40), Text = string.Join(" ", Enumerable.Range(0, 6).Select(i => id.Substring(i * 4, 4))), ReadOnly = true, Font = new Font("Consolas", 22, GraphicsUnit.Pixel) };
        var reset = new Button { Text = "撤销全部配对", Bounds = new Rectangle(16, 157, 200, 50), BackColor = Skin.Field };
        reset.Click += (_, _) =>
        {
            if (MessageBox.Show("下次连接时，所有手机都需要重新配对。当前连接请手动停止。继续吗？", "撤销配对", MessageBoxButtons.YesNo) == DialogResult.Yes)
            {
                try { Revoke(); dialog.Close(); } catch (Exception ex) { MessageBox.Show(ex.Message); }
            }
        };
        var done = new Button { Text = "关闭", DialogResult = DialogResult.OK, Bounds = new Rectangle(335, 157, 145, 50), BackColor = Skin.Field };
        dialog.Controls.AddRange(new Control[] { note, key, reset, done }); dialog.ShowDialog(parent);
    }
}
