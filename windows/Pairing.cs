using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

sealed class Pairing : IDisposable
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WalkMic");
    readonly string? file;
    public readonly X509Certificate2 Cert;
    byte[] token;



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
    public void Revoke()
    {
        lock (sync) { token = RandomNumberGenerator.GetBytes(32); Persist(); }
    }
    public bool Authenticate(Stream stream)
    {
        var input = new byte[32];
        stream.ReadExactly(input);
        lock (sync) return CryptographicOperations.FixedTimeEquals(input, token);
    }
    // An approved enrollment ends here. Audio requires a new, pinned TLS session.
    public void Enroll(Stream stream)
    {
        lock (sync) { stream.WriteByte(7); stream.Write(token); }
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
        var note = new Label
        {
            Bounds = new Rectangle(16, 15, 470, 129),
            Text = "电脑地址    " + address + "\n\n手机点「开始传音」，回到电脑主界面点「允许」。\n最后在手机上确认信任。下次连接无需重复操作。",
            Font = Skin.F(16)
        };
        var reset = new Button { Text = "撤销全部配对", Bounds = new Rectangle(16, 157, 200, 50), BackColor = Skin.Field };
        reset.Click += (_, _) =>
        {
            if (MessageBox.Show("下次连接时，所有手机都需要重新配对。当前连接请手动停止。继续吗？", "撤销配对", MessageBoxButtons.YesNo) == DialogResult.Yes)
            {
                try { Revoke(); dialog.Close(); } catch (Exception ex) { MessageBox.Show(ex.Message); }
            }
        };
        var done = new Button { Text = "关闭", DialogResult = DialogResult.OK, Bounds = new Rectangle(335, 157, 145, 50), BackColor = Skin.Field };
        dialog.Controls.AddRange(new Control[] { note, reset, done }); dialog.ShowDialog(parent);
    }
}
