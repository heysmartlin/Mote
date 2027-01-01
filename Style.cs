using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using static Style;

static class Style
{
    static bool Dark()
    {
        try { return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0; }
        catch { return false; }
    }
    public static readonly bool Night = Dark();
    public static Color Tone(int day, int night) => Color.FromArgb((Night ? night : day) | unchecked((int)0xff000000));
    public static readonly Color Paper = Tone(0xffffff, 0x20242b), Base = Tone(0xf6f8fa, 0x16191f),
        Ink = Tone(0x19232e, 0xf0f4fa), Muted = Tone(0x586878, 0xacb9c7), Line = Tone(0xdfe5eb, 0x353c46),
        Active = Tone(0x006858, 0x75e2c5), Wash = Tone(0xdaf4ec, 0x183f39), Hover = Tone(0xe9eef3, 0x2c333d),
        Danger = Tone(0xb63a42, 0xff989e), Amber = Tone(0x9b5100, 0xffbe68);
    public static readonly Font Small = new("Microsoft YaHei UI", 9), Normal = new("Microsoft YaHei UI", 10),
        Strong = new("Microsoft YaHei UI", 10, FontStyle.Bold), Title = new("Microsoft YaHei UI", 13, FontStyle.Bold),
        Symbol = new("Segoe MDL2 Assets", 12);
    public static int Unit(this Control c, int v) => (int)Math.Round(v * c.DeviceDpi / 96.0);
    public static Rectangle Pixels(this Control c, Rectangle r) => Rectangle.FromLTRB(c.Unit(r.Left), c.Unit(r.Top), c.Unit(r.Right), c.Unit(r.Bottom));
    public static void Box(this Control c, Rectangle r) => c.Bounds = c.Pixels(r);
    public static void Box(this Control c, int x, int y, int w, int h) => c.SetBounds(c.Unit(x), c.Unit(y), c.Unit(w), c.Unit(h));
    public static GraphicsPath PathFor(Rectangle r, int rad)
    {
        var path = new GraphicsPath();
        int d = Math.Min(Math.Min(r.Width, r.Height), rad * 2);
        path.AddArc(r.Left, r.Top, d, d, 180, 90); path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90); path.CloseFigure(); return path;
    }
    public static void Round(this Graphics g, Rectangle r, int rad, Color fill, Color? edge = null)
    {
        if (r.Width < 2 || r.Height < 2) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var p = PathFor(r, rad); using var b = new SolidBrush(fill); g.FillPath(b, p);
        if (edge.HasValue) { using var pen = new Pen(edge.Value); g.DrawPath(pen, p); }
    }
    public static void Write(this Graphics g, string s, Font f, Color color, Rectangle r, TextFormatFlags align = TextFormatFlags.Left) =>
        TextRenderer.DrawText(g, s, f, r, color, align | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
}
class Popup : Form
{
    public bool Quiet;
    public Action? Arrange;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    protected override bool ShowWithoutActivation => Quiet;
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; if (Quiet) p.ExStyle |= 0x08000000; return p; }
    }
    public Popup()
    {
        AutoScaleMode = AutoScaleMode.None;
        Font = Normal; BackColor = Base; ForeColor = Ink; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; FormBorderStyle = FormBorderStyle.None; DoubleBuffered = true;
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2, dark = Night ? 1 : 0;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        DwmSetWindowAttribute(Handle, 33, ref round, 4);
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); BeginInvoke(() => Arrange?.Invoke()); }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Round(new Rectangle(0, 0, Width - 1, Height - 1), this.Unit(9), BackColor, Line);
        base.OnPaint(e);
    }
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (!Quiet && m.Msg == 0x84 && m.Result == 1 && PointToClient(Cursor.Position).Y < this.Unit(68)) m.Result = 2;
    }
}
class Chip : Button
{
    public bool Primary, Chosen, Destructive, Outlined, Selector, Switch, OnPaper;
    bool over, down;
    public Chip()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand; TabStop = false; Font = Normal;
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Selector || Switch || OnPaper ? Paper : Parent?.BackColor ?? Base);
        int U(int x) => this.Unit(x);
        if (Selector || Switch)
        {
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            g.Round(r, U(8), over ? Hover : Base, Focused ? Active : Line);
            g.Write(Text, Normal, Ink, new(U(12), 0, Width - U(70), Height));
            if (Selector)
            {
                g.Write("\uE70D", Symbol, Muted, new(Width - U(34), 0, U(28), Height), TextFormatFlags.HorizontalCenter);
                return;
            }
            var track = new Rectangle(Width - U(50), (Height - U(21)) / 2, U(38), U(21));
            g.Round(track, U(11), Chosen ? Tone(0x007b67, 0x168870) : Tone(0x8b98a3, 0x64717e));
            using var dot = new SolidBrush(Color.White);
            g.FillEllipse(dot, track.X + U(Chosen ? 20 : 3), track.Y + U(3), U(15), U(15));
            return;
        }
        bool hot = Enabled && over;
        var bg = Primary && Enabled ? (down ? Color.FromArgb(0, 81, 68) : hot ? Color.FromArgb(0, 104, 88) : Color.FromArgb(0, 123, 103)) :
            Chosen ? Wash : hot || Focused ? Hover : Outlined ? Paper : Parent?.BackColor ?? Base;
        var fg = !Enabled ? Tone(0x939da7, 0x77818e) : Primary ? Color.White : Destructive ? Danger : Chosen ? Active : Ink;
        g.Round(new(0, 0, Width - 1, Height - 1), this.Unit(9), bg, Focused && !Primary ? Active : Outlined ? Line : null);
        g.Write(Text, Font, fg, ClientRectangle, TextFormatFlags.HorizontalCenter);
    }
}
class Feed : ListBox
{
    public Dictionary<Notice, int> Counts = [];
    int hover = -1;
    public int Row = 66;
    public Feed()
    {
        DrawMode = DrawMode.OwnerDrawFixed; IntegralHeight = false; BorderStyle = BorderStyle.None;
        BackColor = Base; ForeColor = Ink; Font = Normal;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); int i = IndexFromPoint(e.Location);
        if (i != hover) { hover = i; Invalidate(); }
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var g = e.Graphics; var b = e.Bounds;
        int U(int n) => this.Unit(n);
        Rectangle R(int x, int y, int w, int h) => new(b.Left + U(x), b.Top + U(y), U(w), U(h));
        using var brush = new SolidBrush(BackColor); g.FillRectangle(brush, b);
        bool selected = e.Index == SelectedIndex;
        var r = Rectangle.Inflate(b, -U(2), -U(2));
        if (selected || hover == e.Index) g.Round(r, U(10), selected ? Wash : Hover);
        if (Items[e.Index] is Clip c)
        {
            var (icon, color) = c.Kind switch
            {
                "图片" => ("\uEB9F", Tone(0x8751bb, 0xccabf8)),
                "链接" => ("\uE71B", Tone(0x3264af, 0x96baff)),
                "文件" => ("\uE8B7", Amber),
                "指令" => ("\uE945", Active),
                _ => ("\uE8A5", Active)
            };
            g.Round(R(14, 15, 36, 36), U(10), Paper);
            g.Write(icon, Symbol, color, R(14, 15, 36, 36), TextFormatFlags.HorizontalCenter);
            int w = b.Width - U(78);
            g.Write(c.Text.Replace('\r', ' ').Replace('\n', ' ').Trim(), selected ? Strong : Normal, Ink,
                new(b.X + U(62), b.Y + U(9), w - (c.Pin ? U(24) : 0), U(25)));
            if (c.Pin) g.Write("\uE735", Symbol, Amber, new(b.Right - U(38), b.Y + U(9), U(22), U(25)));
            string meta = c.Kind == "指令" ? (c.Id == "capture" ? "截图工具" : "快捷指令") : string.IsNullOrEmpty(c.App) ? c.Kind : c.App + "   ·   " + c.Kind;
            g.Write(meta, Small, Muted, new(b.X + U(62), b.Y + U(34), w - U(85), U(22)));
            string time = c.Kind == "指令" ? (e.Index < 9 ? $"Ctrl + {e.Index + 1}" : "") : c.Time.ToString(c.Time.Date == DateTime.Today ? "HH:mm" : "MM/dd");
            g.Write(time, Small, Muted, new(b.Right - U(96), b.Y + U(34), U(80), U(22)), TextFormatFlags.Right);
        }
        else if (Items[e.Index] is Notice n)
        {
            g.Round(R(12, 24, 8, 8), U(4), n.Urgent ? Amber : Active);
            g.Write(Counts.TryGetValue(n, out int count) ? $"{n.Title}  ×{count}" : n.Title, selected ? Strong : Normal, Ink, new(b.Left + U(32), b.Top + U(4), b.Width - U(112), U(24)));
            g.Write(n.Detail, Small, Muted, new(b.Left + U(32), b.Top + U(28), b.Width - U(48), U(22)));
            g.Write(n.Time.ToString("HH:mm"), Small, Muted, new(b.Right - U(72), b.Top + U(4), U(56), U(24)), TextFormatFlags.Right);
        }
    }
}
class TrayStyle : ToolStripProfessionalRenderer
{
    public TrayStyle() { RoundedEdges = false; }
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Paper);
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Muted; base.OnRenderArrow(e); }
    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(Line); e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }
    protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.Item.Selected) e.Graphics.Round(new(4, 1, e.Item.Width - 8, e.Item.Height - 2), 7, Wash);
    }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = !e.Item.Enabled ? Muted : e.Item.Selected ? Active : Ink; base.OnRenderItemText(e); }
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) => e.Graphics.Write("\uE73E", Symbol, Active, e.ImageRectangle, TextFormatFlags.HorizontalCenter);
    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var pen = new Pen(Line); e.Graphics.DrawLine(pen, 12, e.Item.Height / 2, e.Item.Width - 12, e.Item.Height / 2);
    }
}
