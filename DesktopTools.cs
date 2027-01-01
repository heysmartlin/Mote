using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using static Style;

partial class Desk
{
    ToolOptions tools = Store.Get<ToolOptions>("tools");
    readonly System.Windows.Forms.Timer selectionTimer = new() { Interval = 40 };
    bool down, reading;
    Point start, previous, lastPointer;
    long lastClick;
    Form? toolbar, settings;
    uint lastInput;
    nint selectionOwner;
    [StructLayout(LayoutKind.Sequential)]
    struct InputStamp { public uint Size, Time; }
    [DllImport("user32")] static extern bool GetLastInputInfo(ref InputStamp value);
    static uint InputTime()
    {
        var stamp = new InputStamp { Size = 8 };
        return GetLastInputInfo(ref stamp) ? stamp.Time : 0;
    }
    bool RegisterCapture(string key) => key == "关闭" || Win.RegisterHotKey(Handle, 4, 0x4003, key[0]);
    void ToolSettings()
    {
        if (settings is { IsDisposed: false }) { settings.WindowState = FormWindowState.Normal; settings.Activate(); return; }
        var f = new DeskWindow("工具设置", 360, 400);
        settings = f;
        int page = 0;
        bool selection = tools.Selection;
        string hot = tools.Shortcut, engine = tools.Engine, lang = tools.Language;
        string[] names = ["划词与截图", "翻译", "公式识别"];
        var tabs = names.Select((label, i) => f.ActionButton(label, () => { page = i; f.Reflow(); })).ToArray();
        var labels = Enumerable.Range(0, SettingsLayout.Rows).Select(_ => f.Caption("")).ToArray();
        var note = f.Caption("", true);
        var toggle = f.ActionButton("", () => { selection = !selection; f.Reflow(); });
        toggle.Switch = true; toggle.AccessibleName = "选中文字后显示工具栏";
        Chip Select(string title, string[] options, Func<string> value, Action<string> set, Func<string, string> display)
        {
            var b = f.ActionButton("", () => { });
            b.AccessibleName = title; b.Selector = true;
            void Update() => b.Text = display(value());
            Update();
            b.Click += (_, _) =>
            {
                var menu = new ContextMenuStrip { Renderer = new TrayStyle(), Font = Normal, ShowCheckMargin = true, ShowImageMargin = false, BackColor = Paper };
                foreach (string option in options)
                {
                    var item = new ToolStripMenuItem(display(option)) { Checked = option == value(), Padding = new Padding(8, 5, 12, 5) };
                    item.Click += (_, _) => { set(option); Update(); f.Reflow(); };
                    menu.Items.Add(item);
                }
                menu.Closed += (_, _) => { if (!f.IsDisposed) f.BeginInvoke(menu.Dispose); };
                menu.Show(b, new Point(0, b.Height));
            };
            return b;
        }
        var shortcut = Select("截图快捷键", new[] { "关闭" }.Concat("4567890ABCDEFGHIJKLMNOPQRSTUVWXYZ".Select(c => c.ToString())).Except(["V", "A", "Q"]).ToArray(), () => hot, x => hot = x, x => x == "关闭" ? x : "Ctrl + Alt + " + x);
        var provider = Select("默认引擎", ToolOptions.Engines, () => engine, x => engine = x, x => x);
        var language = Select("目标语言", ["ZH-HANS", "ZH-HANT", "EN-US", "EN-GB"], () => lang, x => lang = x, ResultWindow.NameFor);
        InputShell Field(string title, string val, bool secret = true)
        {
            var field = new InputShell(val, title, secret); f.Controls.Add(field); return field;
        }
        var ignore = Field("排除应用", tools.Ignore, false);
        ignore.Field.PlaceholderText = "进程名，用逗号分隔";
        var key = Field("DeepL API Key", tools.Key);
        var id = Field("讯飞 APPID", tools.AppId);
        var api = Field("讯飞 API Key", tools.ApiKey);
        var secret = Field("讯飞 API Secret", tools.Secret);
        var cancel = f.ActionButton("取消", f.Close);
        var save = f.ActionButton("保存", () => Guard(() =>
        {
            var next = new ToolOptions
            {
                Selection = selection,
                Ignore = ignore.Field.Text,
                Shortcut = hot,
                Engine = engine,
                Language = lang,
                Key = key.Field.Text.Trim(),
                AppId = id.Field.Text.Trim(),
                ApiKey = api.Field.Text.Trim(),
                Secret = secret.Field.Text.Trim()
            };
            if (new[] { next.Key, next.AppId, next.ApiKey, next.Secret }.Any(k => k.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))))
                throw new InvalidDataException("密钥中不能有空格或控制字符。");
            Win.UnregisterHotKey(Handle, 4);
            try
            {
                if (!RegisterCapture(next.Shortcut)) throw new InvalidOperationException("快捷键被占用，请换一个。");
                Store.Put("tools", next);
            }
            catch { Win.UnregisterHotKey(Handle, 4); RegisterCapture(tools.Shortcut); throw; }
            tools = next; selectionTimer.Enabled = tools.Selection; toolbar?.Close(); f.Close();
        }), true);
        f.AcceptButton = save; f.CancelButton = cancel;
        Control[] fields = [toggle, ignore, shortcut, provider, language, key, id, api, secret];
        f.Arrange = (w, h) =>
        {
            var l = new SettingsLayout(w, h); f.Surface = l.Sheet;
            for (int i = 0; i < 3; i++) { tabs[i].Box(l.Tab(i)); tabs[i].Chosen = i == page; }
            toggle.Text = selection ? "已开启" : "已关闭"; toggle.Chosen = selection; toggle.Outlined = !selection;
            (string, Control)[] rows = page switch
            {
                0 => [("划词工具栏", toggle), ("排除应用", ignore), ("截图快捷键", shortcut)],
                1 =>
                [
                    ("默认引擎", provider), ("目标语言", language),
                    .. engine.StartsWith("DeepL") ? new (string, Control)[] { ("DeepL 密钥", key) } : []
                ],
                _ => [("讯飞 APPID", id), ("API Key", api), ("API Secret", secret)]
            };
            foreach (var c in fields) c.Visible = rows.Any(r => r.Item2 == c);
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i].Visible = i < rows.Length;
                if (i >= rows.Length) continue;
                labels[i].Text = rows[i].Item1; labels[i].Box(l.Label(i)); rows[i].Item2.Box(l.Field(i));
            }
            note.Text = page switch
            {
                0 => "拖选或双击文字即可显示工具栏。排除应用同时适用于划词和剪贴板历史。",
                1 when engine == "Google" => "点击翻译时，原文将通过网址参数发送给 Google。每次最多 5000 个字符。",
                1 => "点击翻译才会发送原文。密钥由当前 Windows 用户加密保存。",
                _ => "点击讯飞公式才会上传截图。凭据由当前 Windows 用户加密保存。"
            };
            var hint = l.Note; hint.Y -= (SettingsLayout.Rows - rows.Length) * l.Step; hint.Height = Math.Min(58, hint.Height);
            note.Box(hint); cancel.Box(l.Cancel); save.Box(l.Save);
        };
        f.FormClosed += (_, _) => settings = null;
        f.Fit(530, 456); f.Show();
    }

    static string? Selected(nint owner, Point point)
    {
        try
        {
            Win.GetWindowThreadProcessId(owner, out var pid);
            var focus = AutomationElement.FocusedElement;
            var hit = AutomationElement.FromPoint(new System.Windows.Point(point.X, point.Y));
            if (focus?.Current.IsPassword == true || hit?.Current.IsPassword == true) return null;
            var walker = TreeWalker.ControlViewWalker;
            for (int depth = 0; depth < 9; depth++)
            {
                var el = depth == 8 ? focus : hit;
                if (el == null || el.Current.ProcessId != pid) { if (depth == 8) break; depth = 7; continue; }
                if (el.Current.IsPassword) return null;
                if (el.TryGetCurrentPattern(TextPattern.Pattern, out var p))
                {
                    var ranges = ((TextPattern)p).GetSelection();
                    if (ranges.Length == 1)
                    {
                        var text = ranges[0].GetText(20001).Trim();
                        if (text.Length > 20000) return null;
                        if (text.Length > 0) return text;
                    }
                }
                hit = walker.GetParent(el);
            }
            return null;
        }
        catch { return null; }
    }
    async void PollSelection(object? sender, EventArgs args)
    {
        bool pressed = Win.GetAsyncKeyState(1) < 0;
        var point = Cursor.Position;
        var owner = Win.GetForegroundWindow();
        var wasDown = down;
        down = pressed;
        if (toolbar is { IsDisposed: false } bar)
        {
            var changed = lastInput != InputTime();
            lastInput = InputTime();
            bool stationary = point == lastPointer;
            lastPointer = point;
            if (bar.Bounds.Contains(point) && owner == selectionOwner && (pressed || wasDown)) { down = false; return; }
            if (pressed || owner != selectionOwner || changed && stationary)
                bar.Close();
        }
        if (pressed && !wasDown) start = point;
        if (!wasDown || pressed || reading || owner == 0 || capturing) return;
        var now = Environment.TickCount64;
        bool twice = now - lastClick < SystemInformation.DoubleClickTime && Math.Abs(point.X - previous.X) < 6 && Math.Abs(point.Y - previous.Y) < 6;
        previous = point; lastClick = now;
        if (!twice && Math.Abs(point.X - start.X) + Math.Abs(point.Y - start.Y) < 5) return;
        var source = Win.Source(owner);
        if (source == "" || tools.Excluded(source)) return;
        reading = true;
        try
        {
            await Task.Delay(110);
            if (owner != Win.GetForegroundWindow() || !tools.Selection || tools.Excluded(source)) return;
            var stamp = InputTime();
            var anchor = start;
            var value = await Task.Run(() => Selected(owner, anchor));
            if (value == null || IsDisposed || !tools.Selection || tools.Excluded(source) || owner != Win.GetForegroundWindow() || stamp != InputTime() || down) return;
            ShowToolbar(owner, point, value);
        }
        catch (Exception e) { if (!IsDisposed) Warn(e.Message); }
        finally { reading = false; }
    }
    void ShowToolbar(nint owner, Point point, string value)
    {
        toolbar?.Close(); selectionOwner = owner; lastPointer = point; lastInput = InputTime();
        var bar = new Popup { Quiet = true, BackColor = Paper, Location = point };
        toolbar = bar;
        void Act(string name, int left, int width, Action run, bool primary = false)
        {
            var b = Add(bar, name, () => { bar.Close(); if (owner == Win.GetForegroundWindow()) run(); });
            b.Primary = primary; b.Box(left, 5, width, 32);
        }
        var area = Screen.FromPoint(point).WorkingArea;
        _ = bar.Handle;
        var options = tools;
        var label = options.Engine + " 翻译";
        int main = Math.Max(108, TextRenderer.MeasureText(label, Normal).Width * 96 / bar.DeviceDpi + 18), x = main - 108;
        bar.ClientSize = new(bar.Unit(284 + x), bar.Unit(42));
        Act(label, 5, main, () => TranslateSelection(value, options), true);
        void Search(string url) => Process.Start(new ProcessStartInfo(url + Uri.EscapeDataString(value)) { UseShellExecute = true });
        Act("学术", 117 + x, 60, () => Search("https://scholar.google.com/scholar?q="));
        Act("Bing", 179 + x, 60, () => Search("https://www.bing.com/search?q="));
        Act("×", 245 + x, 34, () => { });
        bar.Location = new Point(Math.Clamp(point.X - bar.Width / 2, area.Left, Math.Max(area.Left, area.Right - bar.Width)),
            point.Y > area.Top + bar.Height + bar.Unit(14) ? point.Y - bar.Height - bar.Unit(12) : point.Y + bar.Unit(18));
        bar.Show();
    }
    async void TranslateSelection(string text, ToolOptions options)
    {
        var f = new DeskWindow("划词翻译");
        var body = Editor(); body.Dock = DockStyle.None; body.ReadOnly = true; body.Text = "翻译中…";
        var title = f.Caption(options.Engine + "  ·  " + ResultWindow.NameFor(options.Language));
        title.Font = Strong; title.BackColor = Base;
        var copy = f.ActionButton("复制译文", () => Guard(() => Clipboard.SetText(body.Text)), true);
        copy.Enabled = false; f.Controls.Add(body);
        var close = f.ActionButton("关闭", f.Close); f.CancelButton = close;
        f.Arrange = (w, h) =>
        {
            title.Box(18, 8, w - 36, 34); f.Surface = new(14, 48, w - 28, h - 112);
            body.Box(30, 64, w - 60, h - 144); copy.Box(w - 124, h - 50, 110, 36); close.Box(w - 210, h - 50, 78, 36);
        };
        var ct = new CancellationTokenSource();
        f.FormClosed += (_, _) => { ct.Cancel(); ct.Dispose(); };
        f.Fit(480, 320); f.Show();
        try
        {
            var result = await Services.Send(Services.Translation(text, options), options.Engine, ct.Token);
            if (f.IsDisposed) return;
            body.Text = result; copy.Enabled = true;
        }
        catch (Exception e) { if (!f.IsDisposed) { body.Text = e.Message; title.ForeColor = Danger; } }
    }
    static RichTextBox Editor() => new()
    {
        Dock = DockStyle.Fill,
        DetectUrls = false,
        BackColor = Paper,
        ForeColor = Ink,
        BorderStyle = BorderStyle.None,
        Font = Normal,
        ScrollBars = RichTextBoxScrollBars.Both
    };
}
