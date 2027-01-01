using System.Runtime.InteropServices;
using static Style;

sealed class ResultWindow : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);
    readonly ToolTip tips = new();
    readonly Chip source = new(), translation = new(), preview = new(), pin = new(), more = new();
    public readonly Chip Formula = new(), Engine = new(), Language = new(), Translate = new(), Copy = new() { Primary = true };
    readonly PictureBox image = new() { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Paper };
    readonly Label status = new() { ForeColor = Muted, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };
    readonly RichTextBox editor, result;
    readonly ContextMenuStrip menu = MenuBox();
    readonly ToolStripMenuItem formulaItem;
    readonly Font readingFont = new("Microsoft YaHei UI", 11);
    bool showImage = true, showTranslation, ready;
    string language = "";
    public string EngineName => (string)Engine.Tag!;
    public Action? RunFormula;
    public string Target => language;
    public Action? SettingsChanged;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string Message { set { status.Text = value; tips.SetToolTip(status, value); } }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string SourceLabel { set { source.Text = value; Arrange(); } }
    public bool IsTranslation => showTranslation;
    /// 译文还在增加，暂不能复制。
    static ContextMenuStrip MenuBox() => new() { Font = Normal, Renderer = new TrayStyle(), BackColor = Paper, ForeColor = Ink, ShowImageMargin = false };
    public ResultWindow(Bitmap original, RichTextBox text, RichTextBox translated, ToolOptions options)
    {
        Text = "截图识字   ·   Mote";
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Base; ForeColor = Ink; Font = Normal; TopMost = true; ShowIcon = false;
        DoubleBuffered = true;
        editor = text; result = translated;
        foreach (var box in new[] { editor, result })
        {
            box.Dock = DockStyle.None; box.Font = readingFont; box.ScrollBars = RichTextBoxScrollBars.Vertical;
            box.WordWrap = true; Controls.Add(box);
        }
        editor.AccessibleName = "识别文字"; result.AccessibleName = "译文";
        image.Image = original; Controls.AddRange([image, status]);
        void Add(Chip button, string label, Action? action = null)
        {
            button.Text = label; button.AccessibleName = label; button.TabStop = true;
            button.BackColor = Base; button.Font = Normal;
            if (action != null) button.Click += (_, _) => action();
            Controls.Add(button);
        }
        Add(source, "原文", () => SelectText(false));
        Add(translation, "译文", () => SelectText(true));
        Add(preview, "原图", () => { showImage = !showImage; Arrange(); });
        Add(pin, "\uE718", () => { TopMost = !TopMost; Arrange(); });
        pin.Font = Symbol; pin.AccessibleName = "置顶";
        Add(more, "更多  ▾", () => menu.Show(more, new Point(0, more.Height)));
        Add(Formula, "讯飞公式", () => RunFormula?.Invoke());
        tips.SetToolTip(Formula, "将原图发送给讯飞识别公式");
        formulaItem = Item("讯飞公式", () => RunFormula?.Invoke());
        Formula.TextChanged += (_, _) => formulaItem.Text = Formula.Text;
        Engine.Tag = options.Engine;
        Add(Engine, options.Engine + "  ▾", () => Pick(Engine, ToolOptions.Engines, EngineName, s => Engine.Tag = s));
        Add(Language, "", () => Pick(Language, ["简体中文", "繁體中文", "美式英语", "英式英语"], NameFor(language), s => SetLanguage(s switch
        {
            "繁體中文" => "ZH-HANT",
            "美式英语" => "EN-US",
            "英式英语" => "EN-GB",
            _ => "ZH-HANS"
        })));
        SetLanguage(options.Language);
        Engine.Outlined = Language.Outlined = Translate.Outlined = true; Engine.AccessibleName = "翻译引擎"; Language.AccessibleName = "目标语言";
        Add(Translate, "翻译"); Add(Copy, "复制原文"); Copy.Font = Strong;
        result.TextChanged += (_, _) => translation.Enabled = result.TextLength > 0;
        ready = true;
    }
    internal static string NameFor(string code) => code switch { "ZH-HANT" => "繁體中文", "EN-US" => "美式英语", "EN-GB" => "英式英语", _ => "简体中文" };
    void SetLanguage(string code) { language = code; Language.Text = NameFor(code) + "  ▾"; }
    void Pick(Chip button, string[] values, string current, Action<string> set)
    {
        var choices = MenuBox();
        foreach (var value in values)
        {
            var item = new ToolStripMenuItem(value) { Checked = value == current, Padding = new Padding(10, 6, 10, 6) };
            item.Click += (_, _) => { if (value == current) return; set(value); SettingsChanged?.Invoke(); Arrange(); };
            choices.Items.Add(item);
        }
        choices.ShowCheckMargin = true;
        choices.Closed += (_, _) => BeginInvoke(choices.Dispose);
        choices.Show(button, new Point(0, button.Height));
    }
    public ToolStripMenuItem Item(string label, Action run)
    {
        var item = new ToolStripMenuItem(label) { Padding = new Padding(10, 6, 10, 6) };
        item.Click += (_, _) => { try { run(); } catch (Exception e) { Message = e.Message; } };
        menu.Items.Add(item); return item;
    }
    public void SelectText(bool translated)
    {
        showTranslation = translated && result.TextLength > 0;
        if (LogicalWidth < 650) showImage = false;
        Arrange();
    }
    int LogicalWidth => (int)Math.Round(ClientSize.Width * 96d / DeviceDpi);
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = Night ? 1 : 0;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
    }
    void LimitSize() => MinimumSize = SizeFromClientSize(new Size(this.Unit(360), this.Unit(250)));
    public void OpenAtCursor()
    {
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = area.Location;
        _ = Handle;
        LimitSize();
        var ideal = SizeFromClientSize(new Size(this.Unit(760), this.Unit(470)));
        Size = new Size(Math.Min(ideal.Width, area.Width - this.Unit(24)), Math.Min(ideal.Height, area.Height - this.Unit(24)));
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        showImage = LogicalWidth >= 650;
        Arrange(); Show(); editor.Focus(); editor.Select(0, 0);
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (ready && WindowState != FormWindowState.Minimized)
        {
            if (LogicalWidth < 650 && wasSplit) showImage = false;
            Arrange();
        }
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        MinimumSize = Size.Empty;
        base.OnDpiChanged(e);
        BeginInvoke(() => { LimitSize(); Arrange(); });
    }
    bool wasSplit;
    ResultLayout layout;
    void Arrange()
    {
        if (!ready || Disposing || IsDisposed || ClientSize.Width < 1 || ClientSize.Height < 1) return;
        var l = layout = new ResultLayout(LogicalWidth, (int)Math.Round(ClientSize.Height * 96d / DeviceDpi), showImage);
        wasSplit = l.Split;
        bool imageOnly = showImage && !l.Split;
        void Place(Control c, Rectangle r, bool visible = true)
        {
            c.Visible = visible;
            if (visible) c.Bounds = ScaleBox(r);
        }
        SuspendLayout();
        Place(source, l.Source); Place(translation, l.Translation); Place(preview, l.Original);
        Place(more, l.More); Place(pin, l.Pin); Place(Formula, l.Formula, !l.Compact);
        formulaItem.Available = l.Compact;
        Place(Engine, l.Engine); Place(Language, l.Language); Place(Translate, l.Translate);
        Place(Copy, l.Copy); Place(status, l.Status);
        var body = l.Body; body.Inflate(-14, -12);
        Place(editor, body, !imageOnly && !showTranslation);
        Place(result, body, !imageOnly && showTranslation);
        var area = l.Image; area.Inflate(-8, -8);
        Place(image, area, showImage);
        source.Chosen = !imageOnly && !showTranslation; translation.Chosen = !imageOnly && showTranslation;
        translation.Enabled = result.TextLength > 0;
        preview.Chosen = showImage; pin.Chosen = TopMost;
        tips.SetToolTip(pin, TopMost ? "取消置顶" : "置顶窗口");
        tips.SetToolTip(preview, showImage ? "隐藏原图" : "显示原图");
        Copy.Text = imageOnly ? "复制图片" : showTranslation ? "复制译文" : source.Text == "LaTeX" ? "复制公式" : "复制原文";
        Copy.AccessibleName = Copy.Text;
        Copy.Enabled = imageOnly || showTranslation || editor.TextLength > 0;
        Engine.Text = EngineName + "  ▾";
        tips.SetToolTip(Engine, EngineName);
        Translate.Enabled = editor.TextLength > 0;
        ResumeLayout(false); Invalidate(true);
    }
    public bool ImageOnly => showImage && !layout.Split;
    Rectangle ScaleBox(Rectangle r) => Rectangle.FromLTRB(this.Unit(r.Left), this.Unit(r.Top), this.Unit(r.Right), this.Unit(r.Bottom));
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!ready) return;
        void Surface(Rectangle r) => e.Graphics.Round(ScaleBox(r), this.Unit(12), Paper, Line);
        if (!ImageOnly) Surface(layout.Body);
        if (showImage) Surface(layout.Image);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { ready = false; menu.Dispose(); tips.Dispose(); readingFont.Dispose(); }
        base.Dispose(disposing);
    }
}
