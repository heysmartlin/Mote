using System.Runtime.InteropServices;
using static Style;

sealed class DeskWindow : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    readonly Size min;
    public Action<int, int>? Arrange;
    public Rectangle Surface;
    public DeskWindow(string name, int minWidth = 360, int minHeight = 230)
    {
        Text = name + "   ·   Mote"; TopMost = true; ShowIcon = false;
        AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.Manual;
        BackColor = Base; ForeColor = Ink; Font = Normal; DoubleBuffered = true;
        min = new(minWidth, minHeight);
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = Night ? 1 : 0;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
    }
    public void Fit(int w, int h)
    {
        var a = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = a.Location;
        _ = Handle;
        SetMinimum();
        var ideal = SizeFromClientSize(new Size(this.Unit(w), this.Unit(h)));
        Size = new Size(Math.Min(ideal.Width, a.Width - this.Unit(18)), Math.Min(ideal.Height, a.Height - this.Unit(18)));
        Location = new Point(a.Left + (a.Width - Width) / 2, a.Top + (a.Height - Height) / 2);
        Reflow();
    }
    void SetMinimum() => MinimumSize = SizeFromClientSize(new Size(this.Unit(min.Width), this.Unit(min.Height)));
    public void Reflow()
    {
        if (IsDisposed || Disposing || WindowState == FormWindowState.Minimized || Arrange == null) return;
        SuspendLayout();
        try { Arrange(Math.Max(min.Width, ClientSize.Width * 96 / DeviceDpi), Math.Max(min.Height, ClientSize.Height * 96 / DeviceDpi)); }
        finally { ResumeLayout(false); }
        Invalidate(true);
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Reflow(); }
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        MinimumSize = Size.Empty; base.OnDpiChanged(e);
        BeginInvoke(() => { SetMinimum(); Reflow(); });
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!Surface.IsEmpty) e.Graphics.Round(this.Pixels(Surface), this.Unit(13), Paper, Line);
    }
    public Chip ActionButton(string label, Action run, bool primary = false)
    {
        var button = new Chip { Text = label, TabStop = true, Primary = primary, Font = primary ? Strong : Normal };
        button.Click += (_, _) => run(); Controls.Add(button); return button;
    }
    public Label Caption(string text, bool muted = false)
    {
        var label = new Label { Text = text, AutoEllipsis = true, UseMnemonic = false, BackColor = Paper, ForeColor = muted ? Muted : Ink, Font = muted ? Small : Normal, TextAlign = ContentAlignment.MiddleLeft };
        Controls.Add(label); return label;
    }
    public static bool Ask(string title, string message, string? accept = null, bool destructive = false)
    {
        using var f = new DeskWindow(title, 360, 178);
        var body = new RichTextBox { ReadOnly = true, Text = message, DetectUrls = false, BackColor = Paper, ForeColor = Ink, Font = Normal, BorderStyle = BorderStyle.None, ScrollBars = RichTextBoxScrollBars.Vertical };
        f.Controls.Add(body);
        var ok = f.ActionButton(accept ?? "知道了", () => f.DialogResult = DialogResult.OK, !destructive);
        ok.Destructive = destructive;
        var cancel = f.ActionButton("取消", () => f.DialogResult = DialogResult.Cancel);
        cancel.Visible = accept != null;
        f.CancelButton = cancel; f.AcceptButton = destructive ? cancel : ok;
        f.Arrange = (w, h) => { f.Surface = new(14, 14, w - 28, h - 78); body.Box(30, 30, w - 60, h - 110); ok.Box(w - 118, h - 50, 104, 36); cancel.Box(w - 204, h - 50, 78, 36); };
        f.Fit(440, message.Length > 80 ? 290 : 184);
        return f.ShowDialog() == DialogResult.OK;
    }
}

sealed class InputShell : Panel
{
    public readonly TextBox Field;
    public InputShell(string text, string label, bool secret)
    {
        DoubleBuffered = true; BackColor = Paper;
        Field = new TextBox { Text = text, AccessibleName = label, UseSystemPasswordChar = secret, BackColor = Base, ForeColor = Ink, Font = Normal, BorderStyle = BorderStyle.None };
        Controls.Add(Field);
        Field.GotFocus += (_, _) => Invalidate();
        Field.LostFocus += (_, _) => Invalidate();
        Click += (_, _) => Field.Focus();
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Field != null) Field.SetBounds(this.Unit(11), (Height - Field.PreferredHeight) / 2, Width - this.Unit(22), Field.PreferredHeight);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Round(new(0, 0, Width - 1, Height - 1), this.Unit(8), Base, ContainsFocus ? Active : Line);
    }
}
