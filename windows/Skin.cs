using System.Drawing.Drawing2D;
static class Skin
{
    public static Color Bg = Color.FromArgb(13, 22, 33), Panel = Color.FromArgb(24, 37, 51), Track = Color.FromArgb(53, 73, 91), Ink = Color.FromArgb(239, 246, 251), Gray = Color.FromArgb(164, 187, 205), Mint = Color.FromArgb(84, 229, 194), Field = Color.FromArgb(34, 51, 68);
    public static Font F(float px, bool bold = false) => new Font("Microsoft YaHei UI", px, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
    public static void Box(Graphics g, Color c, int x, int y, int w, int h, int r)
    {
        using var p = new GraphicsPath(); int d = 2 * r;
        p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90); p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90); p.CloseFigure(); using var b = new SolidBrush(c); g.FillPath(b, p);
    }
}
sealed class SoftButton : Button
{
    public string Sign = "";
    public SoftButton() { FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; DoubleBuffered = true; Cursor = Cursors.Hand; Font = Skin.F(16, true); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent!.BackColor); bool hover = Enabled && ClientRectangle.Contains(PointToClient(Cursor.Position));
        var c = Enabled ? ForeColor : Skin.Gray;
        Skin.Box(g, !Enabled ? Skin.Field : hover ? ControlPaint.Light(BackColor, .14f) : BackColor, 0, 0, Width - 1, Height - 1, 10);
        int shift = Sign == "" ? 0 : 24;
        int left = (Width - TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width - shift) / 2;
        using var b = new SolidBrush(c); int y = Height / 2;
        if (Text.StartsWith("停止") && Sign != "") g.FillRectangle(b, left, y - 6, 12, 12);
        else if (Sign == "rec") g.FillEllipse(b, left, y - 7, 14, 14);
        else if (Sign == "play") g.FillPolygon(b, new Point[] { new(left, y - 8), new(left + 13, y), new(left, y + 8) });
        TextRenderer.DrawText(g, Text, Font, new Rectangle(shift, 0, Width - shift, Height), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(5, 5, Width - 10, Height - 10), c, BackColor);
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
}
sealed class Rail : Control
{
    int val;
    public int Minimum { get; set; } = 0;
    public int Maximum { get; set; } = 100;
    public int LargeChange { get; set; } = 3;
    public event EventHandler? ValueChanged;
    public int Value
    {
        get => val; set
        {
            int v = Math.Clamp(value, Minimum, Maximum); if (v == val) return;
            val = v; Invalidate(); ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    public Rail() { DoubleBuffered = true; Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.Slider; SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw, true); }
    internal void SetPoint(int x) { Value = Minimum + (int)Math.Round((Maximum - Minimum) * Math.Clamp((x - 12.0) / Math.Max(1, Width - 24), 0, 1)); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left) return; Focus(); Capture = true; SetPoint(e.X); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (Capture && e.Button == MouseButtons.Left) SetPoint(e.X); }
    protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { SetPoint(e.X); Capture = false; } base.OnMouseUp(e); }
    protected override void OnMouseWheel(MouseEventArgs e) { if (Focused) Value += Math.Sign(e.Delta); base.OnMouseWheel(e); }
    protected override bool IsInputKey(Keys key) => key is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(key);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        Value = e.KeyCode switch { Keys.Left or Keys.Down => Value - 1, Keys.Right or Keys.Up => Value + 1, Keys.Home => Minimum, Keys.End => Maximum, Keys.PageUp => Value + LargeChange, Keys.PageDown => Value - LargeChange, _ => Value }; base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor); int y = Height / 2;
        int x = 12 + (int)Math.Round((Value - Minimum) * (Width - 24.0) / (Maximum - Minimum));
        using var pen = new Pen(Skin.Track, 6) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, 12, y, Width - 12, y); pen.Color = Enabled ? Skin.Mint : Skin.Track; g.DrawLine(pen, 12, y, x, y);
        using var b = new SolidBrush(Enabled ? Skin.Mint : Skin.Track); g.FillEllipse(b, x - 9, y - 9, 18, 18); g.FillEllipse(Brushes.White, x - 4, y - 4, 8, 8);
        if (Focused && ShowFocusCues) { pen.Width = 1; g.DrawEllipse(pen, x - 12, y - 12, 24, 24); }
    }
}
sealed class LevelBar : Control
{
    int level;
    public int Value { get => level; set { if (level != value) { level = value; Invalidate(); } } }
    public LevelBar() { DoubleBuffered = true; }
    protected override void OnPaint(PaintEventArgs e)
    {
        for (int i = 0; i < 72; i++)
        {
            using var b = new SolidBrush(i * 100 >= level * 72 ? Skin.Track : i < 60 ? Skin.Mint : i < 68 ? Color.FromArgb(247, 202, 101) : Color.Salmon);
            e.Graphics.FillRectangle(b, i * Width / 72, 0, Width / 72 - 2, Height);
        }
    }
}
sealed class Sheet : Panel
{
    public Sheet() { DoubleBuffered = true; BackColor = Skin.Panel; }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Skin.Bg); Skin.Box(g, BackColor, 0, 0, Width - 1, Height - 1, 18);
        using var p = new Pen(Skin.Field); g.DrawLine(p, 24, 62, Width - 24, 62);
    }
}
sealed class Picker : ComboBox
{
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != 15 && m.Msg != 791 && m.Msg != 792) return;
        using var g = m.Msg == 15 || m.WParam == IntPtr.Zero ? CreateGraphics() : Graphics.FromHdc(m.WParam);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Skin.Panel); Skin.Box(g, Skin.Field, 0, 0, Width - 1, Height - 1, 8);
        using var p = new Pen(Skin.Mint, 2);
        int y = Height / 2;
        g.DrawLines(p, new[] { new Point(Width - 25, y - 3), new Point(Width - 19, y + 3), new Point(Width - 13, y - 3) });
        TextRenderer.DrawText(g, SelectedItem?.ToString() ?? "选择耳机或扬声器", Font, new Rectangle(10, 0, Width - 44, Height), Enabled ? Skin.Ink : Skin.Gray, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(5, 4, Width - 36, Height - 8));
    }
}


