using System.Media;
using static Style;
partial class Desk
{
    readonly Popup panel = new() { Text = "Mote" };
    readonly TextBox search = new() { BorderStyle = BorderStyle.None, BackColor = Paper, ForeColor = Ink, Font = Normal };
    readonly Feed list = new();
    readonly RichTextBox preview = new() { ReadOnly = true, BackColor = Paper, ForeColor = Ink, Font = new Font("Microsoft YaHei UI", 11), DetectUrls = false, BorderStyle = BorderStyle.None };
    readonly PictureBox picture = new() { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Paper };
    readonly Label detail = new() { AutoEllipsis = true, UseMnemonic = false, BackColor = Paper, ForeColor = Muted, TextAlign = ContentAlignment.MiddleLeft, Font = Small };
    readonly Chip pin = new(), delete = new(), paste = new() { Primary = true, Font = Strong };
    readonly string[] kinds = ["全部", "收藏", "文字", "图片", "链接", "文件"];
    readonly List<Chip> tabs = [];
    Chip plain = null!, copy = null!, edit = null!;
    int category;
    bool quick, readingPreview;
    BrowserLayout browser;
    Chip Add(Popup window, string name, Action run, Chip? chip = null)
    {
        chip ??= new Chip(); chip.Text = name; chip.AccessibleName = name;
        chip.Click += (_, _) => Guard(run); window.Controls.Add(chip); return chip;
    }
    void Filter(int i)
    {
        category = i;
        for (int k = 0; k < tabs.Count; k++) { tabs[k].Chosen = k == i; tabs[k].Invalidate(); }
        RefreshList(); search.Focus();
    }
    void BuildPanel()
    {
        panel.Controls.AddRange([search, list, detail, preview, picture]);
        list.AccessibleName = "搜索结果"; search.AccessibleName = "搜索"; preview.AccessibleName = "内容预览";
        list.FormattingEnabled = true;
        list.Format += (_, e) => { if (e.ListItem is Clip c) e.Value = c.Text; };
        search.TextChanged += (_, _) => RefreshList();
        search.GotFocus += (_, _) => panel.Invalidate(); search.LostFocus += (_, _) => panel.Invalidate();
        list.SelectedIndexChanged += (_, _) => Guard(Preview);
        list.DoubleClick += (_, _) => { if (list.IndexFromPoint(list.PointToClient(Cursor.Position)) >= 0) Paste(false); };
        for (int i = 0; i < kinds.Length; i++) { int n = i; tabs.Add(Add(panel, kinds[i], () => Filter(n))); }
        Add(panel, "收藏", () => Change(true), pin); Add(panel, "删除", () => Change(false), delete); delete.Destructive = true;
        copy = Add(panel, "复制", () => Paste(false, true)); plain = Add(panel, "纯文字", () => Paste(true));
        Add(panel, "粘贴", () => Paste(false), paste);
        edit = Add(panel, "编辑指令", EditPrompts);
        var close = Add(panel, "\uE711", panel.Hide); close.Font = Symbol; close.AccessibleName = "关闭";
        var toggle = Add(panel, "预览", () => { readingPreview = !readingPreview; panel.Arrange?.Invoke(); });
        toggle.Chosen = true;
        panel.Arrange = () =>
        {
            int U(int n) => panel.Unit(n);
            var a = Screen.FromControl(panel).WorkingArea;
            var l = browser = new BrowserLayout(a.Width * 96 / panel.DeviceDpi, a.Height * 96 / panel.DeviceDpi);
            panel.SuspendLayout();
            panel.ClientSize = new(U(l.W), U(l.H));
            var box = l.Search;
            search.Box(box.Left + 34, box.Top + 8, box.Width - 46, 24);
            close.Box(l.Close);
            for (int i = 0; i < tabs.Count; i++) tabs[i].Box(l.Tab(i));
            toggle.Visible = l.Narrow; toggle.Text = readingPreview ? "列表" : "预览"; toggle.Box(l.Toggle);
            list.ItemHeight = U(66); list.Box(l.List); list.Height = l.Rows * list.ItemHeight;
            list.Visible = !l.Narrow || !readingPreview;
            var r = l.Preview;
            bool show = !l.Narrow || readingPreview;
            detail.Visible = show && r.Height > 95;
            detail.Box(r.X + 16, r.Y + 8, r.Width - 32, 24);
            int top = r.Height > 95 ? 46 : 10;
            preview.Box(r.X + 16, r.Y + top, r.Width - 32, r.Height - top - 10);
            picture.Bounds = preview.Bounds;
            preview.Visible = show && list.SelectedItem != null && picture.Image == null;
            picture.Visible = show && picture.Image != null;
            pin.Box(10, l.H - 50, 80, 36); delete.Box(90, l.H - 50, 48, 36);
            edit.Box(12, l.H - 50, 102, 36); copy.Box(l.Copy); plain.Box(l.Plain); paste.Box(l.Paste);
            panel.ResumeLayout(false);
            panel.Invalidate();
        };
        panel.Paint += (_, e) =>
        {
            var g = e.Graphics; int U(int n) => panel.Unit(n);
            var l = browser;
            Rectangle R(int x, int y, int w, int h) => panel.Pixels(new Rectangle(x, y, w, h));
            if (l.W >= 500)
            {
                g.Round(R(16, 15, 36, 36), U(10), Wash);
                g.Write(quick ? "\uE945" : "\uE77F", Symbol, Active, R(16, 15, 36, 36), TextFormatFlags.HorizontalCenter);
                g.Write(quick ? "快捷指令" : "剪贴板", Title, Ink, R(62, 14, 90, 38));
                g.Write($"{list.Items.Count} 条", Small, Muted, R(152, 14, 54, 38));
            }
            var box = l.Search;
            g.Round(panel.Pixels(box), U(10), Paper, search.Focused ? Active : Line);
            g.Write("\uE721", Symbol, Muted, R(box.Left + 8, box.Top, 22, 38), TextFormatFlags.HorizontalCenter);
            if (quick) g.Write("仅填入草稿，不自动发送", Small, Muted, R(20, 64, l.Column - 64, 32));
            if (!l.Narrow || readingPreview)
            {
                var right = panel.Pixels(l.Preview);
                g.Round(right, U(12), Paper, Line);
                if (l.Preview.Height > 95)
                {
                    using var line = new Pen(Line);
                    g.DrawLine(line, right.Left + U(16), right.Top + U(38), right.Right - U(16), right.Top + U(38));
                }
            }
            if (list.Items.Count == 0)
            {
                var rect = panel.Pixels(l.Narrow && readingPreview ? l.Preview : l.List);
                g.Write(search.TextLength > 0 ? "换个关键词试试" : quick ? "点击编辑指令添加内容" : prefs.Pause ? "剪贴板记录已暂停" : "复制内容后，记录会出现在这里", Normal, Muted, rect, TextFormatFlags.HorizontalCenter);
            }
            if (l.W >= 580) g.Write(prefs.Pause && !quick ? "已暂停记录" : "↑ ↓ 选择     Esc 关闭", Small, Muted, R(154, l.H - 50, l.Copy.Left - 160, 36));
        };
        panel.Arrange();
        panel.KeyPreview = true;
        panel.PreviewKeyDown += (_, e) => { if (e.KeyCode == Keys.Tab) e.IsInputKey = true; };
        foreach (Control child in panel.Controls) child.PreviewKeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Tab or Keys.Up or Keys.Down or Keys.Enter or Keys.Escape) e.IsInputKey = true;
        };
        panel.KeyDown += (_, e) =>
        {
            switch (e.KeyCode)
            {
                case Keys.Escape: if (search.Text != "") search.Clear(); else panel.Hide(); break;
                case Keys.PageUp:
                case Keys.PageDown:
                    int page = Math.Max(1, list.ClientSize.Height / list.ItemHeight);
                    if (list.Items.Count > 0) list.SelectedIndex = Math.Clamp(list.SelectedIndex + (e.KeyCode == Keys.PageUp ? -page : page), 0, list.Items.Count - 1);
                    break;
                case Keys.Up:
                case Keys.Down:
                    if (list.Items.Count > 0) list.SelectedIndex = Math.Clamp(list.SelectedIndex + (e.KeyCode == Keys.Up ? -1 : 1), 0, list.Items.Count - 1); break;
                case Keys.Enter: Paste(e.Shift); break;
                case Keys.F when e.Control: search.Focus(); search.SelectAll(); break;
                case Keys.D when e.Control: Guard(() => Change(true)); break;
                case Keys.Delete when e.Control: if (!deleting) { deleting = true; Guard(() => Change(false)); } break;
                case Keys.Tab when !quick: Filter((category + (e.Shift ? 5 : 1)) % 6); break;
                default:
                    int index = (int)e.KeyCode - (int)Keys.D1;
                    if (e.Control && index >= 0 && index < 9 && index < list.Items.Count) { list.SelectedIndex = index; Paste(false); } else return;
                    break;
            }
            e.SuppressKeyPress = true;
        };
        panel.KeyUp += (_, e) => { if (e.KeyCode == Keys.Delete) deleting = false; };
        panel.Deactivate += (_, _) => panel.Hide();
        panel.FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; panel.Hide(); } };
    }
    bool deleting;
    void Change(bool toggle)
    {
        if (quick || list.SelectedItem is not Clip c) return;
        if (toggle) clips[clips.IndexOf(c)] = c with { Pin = !c.Pin }; else clips.Remove(c);
        SaveClips(); RefreshList();
    }
    Clip[] prompts = [];
    static readonly string[] defaults = ["继续", "运行测试并修复失败项", "解释刚才改了什么", "检查这次改动，列出潜在问题", "/compact", "/review"];
    static string PromptPath => Path.Combine(Store.Root, "prompts.txt");
    DeskWindow? promptEditor;
    void EditPrompts()
    {
        if (promptEditor is { IsDisposed: false }) { promptEditor.WindowState = FormWindowState.Normal; promptEditor.Activate(); return; }
        var original = File.Exists(PromptPath) ? File.ReadAllText(PromptPath) : null;
        var f = promptEditor = new DeskWindow("编辑快捷指令");
        var body = Editor(); body.Dock = DockStyle.None; body.DetectUrls = false;
        body.Text = original ?? string.Join("\n", defaults);
        var baseline = body.Text;
        var note = f.Caption("每行一条指令，填入后由你发送。");
        note.BackColor = Base;
        var count = f.Caption("", true); count.BackColor = Base;
        void Update() => count.Text = body.Lines.Count(s => !string.IsNullOrWhiteSpace(s)) + " 条指令";
        body.TextChanged += (_, _) => Update(); Update();
        f.Controls.Add(body);
        var cancel = f.ActionButton("取消", f.Close);
        var save = f.ActionButton("保存", () => Guard(() =>
        {
            if ((File.Exists(PromptPath) ? File.ReadAllText(PromptPath) : null) != original)
            {
                DeskWindow.Ask("文件已更新", "指令文件已在其他程序中修改。请复制要保留的内容，重新打开编辑器再保存。");
                return;
            }
            Core.Atomic(PromptPath, System.Text.Encoding.UTF8.GetBytes(body.Text.ReplaceLineEndings("\r\n")));
            baseline = body.Text; f.Close();
        }), true);
        f.CancelButton = cancel;
        f.FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing && body.Text != baseline &&
               !DeskWindow.Ask("未保存的指令", "关闭后将丢失本次修改。", "放弃修改", true)) e.Cancel = true;
        };
        f.Arrange = (w, h) =>
        {
            note.Box(18, 8, w - 36, 32); f.Surface = new(14, 46, w - 28, h - 110);
            body.Box(30, 62, w - 60, h - 142); count.Box(18, h - 50, w - 228, 36);
            cancel.Box(w - 194, h - 50, 78, 36); save.Box(w - 108, h - 50, 94, 36);
        };
        f.FormClosed += (_, _) => promptEditor = null;
        f.Fit(540, 410); f.Show(); body.Focus();
    }
    void Open(bool commands, bool fromTray)
    {
        ++generation;
        if (panel.Visible && quick == commands) { panel.Hide(); return; }
        if (!panel.Visible) target = fromTray ? 0 : Win.GetForegroundWindow();
        quick = commands; deleting = readingPreview = false;
        if (quick) prompts = (File.Exists(PromptPath) ? File.ReadAllLines(PromptPath) : defaults)
            .Where(s => !string.IsNullOrWhiteSpace(s)).Select((s, i) => new Clip(i.ToString(), "指令", s, "快捷指令", DateTime.Now))
            .Append(new Clip("capture", "指令", "截图识字", "OCR 工具", DateTime.Now)).ToArray();
        bool only = target == 0 || prefs.CopyOnly;
        foreach (var tab in tabs) tab.Visible = !quick;
        pin.Visible = delete.Visible = !quick; edit.Visible = quick;
        copy.Visible = !only; plain.Visible = !quick;
        paste.Text = only ? "复制  ↵" : quick ? "仅填入  ↵" : "粘贴  ↵";
        search.PlaceholderText = quick ? "搜索快捷指令" : "搜索内容或来源应用";
        search.Clear(); Filter(0);
        var screen = Screen.FromPoint(Cursor.Position);
        var area = screen.WorkingArea;
        if (!panel.Visible) panel.Location = new Point(area.Left + 20, area.Top + 20);
        _ = panel.Handle;
        panel.Arrange?.Invoke();
        panel.Location = new Point(area.Left + (area.Width - panel.Width) / 2, area.Top + (area.Height - panel.Height) / 2);
        panel.Show(); panel.Activate(); search.Focus();
    }
    void RefreshList()
    {
        var id = (list.SelectedItem as Clip)?.Id;
        var rows = Core.Search(quick ? prompts : clips, quick ? "全部" : kinds[category], search.Text).ToList();
        list.BeginUpdate(); list.Items.Clear(); list.Items.AddRange(rows.ToArray());
        if (rows.Count > 0) list.SelectedIndex = Math.Max(0, rows.FindIndex(c => c.Id == id));
        list.EndUpdate();
        panel.Text = $"Mote    /    {(quick ? "快捷指令 · 不自动发送" : "剪贴板历史")}    ·    {rows.Count}";
        if (rows.Count == 0) Preview();
        panel.Invalidate();
    }
    void Preview()
    {
        picture.Image?.Dispose(); picture.Image = null; picture.Visible = false; preview.Clear();
        bool valid = list.SelectedItem is Clip;
        pin.Enabled = delete.Enabled = copy.Enabled = paste.Enabled = valid;
        preview.Visible = valid && (!browser.Narrow || readingPreview);
        plain.Enabled = list.SelectedItem is Clip { Kind: "文字" or "链接" };
        if (list.SelectedItem is not Clip c) { detail.Text = browser.Narrow ? "" : search.TextLength > 0 ? "没有匹配的记录" : "暂无内容"; return; }
        if (quick)
        {
            bool capture = c.Id == "capture";
            paste.Text = capture ? "框选  ↵" : target == 0 || prefs.CopyOnly ? "复制  ↵" : "仅填入  ↵";
            copy.Enabled = !capture;
            if (capture) { detail.Text = "截图识字"; preview.Text = "框选屏幕区域，本地识别并复制文字。\r\n可在结果窗口翻译或识别公式。"; return; }
        }
        pin.Text = c.Pin ? "取消收藏" : "☆  收藏";
        detail.Text = quick ? "仅填入草稿" : $"{c.Kind}   ·   {c.App}   ·   {c.Time:yyyy-MM-dd HH:mm}";
        var p = quick ? new Payload(c.Text) : Store.Read(c);
        if (p.Png != null)
        {
            using var ms = new MemoryStream(p.Png); using var img = Image.FromStream(ms);
            preview.Visible = false; picture.Image = new Bitmap(img); picture.Visible = !browser.Narrow || readingPreview;
        }
        else
        {
            preview.Text = p.Text;
            int first = int.MaxValue;
            foreach (var w in search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                int start = preview.Text.IndexOf(w, StringComparison.OrdinalIgnoreCase);
                if (start < 0) continue;
                first = Math.Min(first, start); preview.Select(start, w.Length); preview.SelectionBackColor = Tone(0xffeb95, 0x68541d);
            }
            preview.Select(first == int.MaxValue ? 0 : first, 0); preview.ScrollToCaret();
        }
    }

    readonly List<Notice> alerts = Store.Get<List<Notice>>("alerts");
    readonly Queue<string> recent = new();
    readonly List<Notice> removed = new();
    readonly Popup card = new() { Quiet = true, FormBorderStyle = FormBorderStyle.None };
    readonly Label heading = new() { Font = new Font("Microsoft YaHei UI", 13, FontStyle.Bold) }, subtitle = new() { AutoEllipsis = true };
    readonly Feed inbox = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };
    Notice? current;
    DateTime until, expiry;
    bool expanded, confirm;
    Chip clear = null!, expand = null!;
    void BuildAlerts()
    {
        card.BackColor = Paper; inbox.BackColor = Paper;
        heading.UseMnemonic = subtitle.UseMnemonic = false;
        heading.TextAlign = subtitle.TextAlign = ContentAlignment.MiddleLeft;
        subtitle.ForeColor = Muted; subtitle.Font = Small;
        card.Controls.AddRange([heading, subtitle, inbox]);
        var fold = Add(card, "\uE70E", Stow); fold.AccessibleName = "收起";
        var dismiss = Add(card, "\uE711", () => Dismiss(false)); dismiss.AccessibleName = "关闭";
        var left = Add(card, "\uE76B", () => Step(-1)); left.AccessibleName = "上一条";
        var right = Add(card, "\uE76C", () => Step(1)); right.AccessibleName = "下一条";
        foreach (var b in new[] { fold, dismiss, left, right }) b.Font = Symbol;
        expand = Add(card, "列表", () =>
        {
            expanded = !expanded;
            if (expanded) { var i = alerts.IndexOf(current!); alerts.ReplaceHidden(false); current = alerts[i]; }
            group = null; unseen = 0; Render();
        });
        refreshAlerts = Add(card, "全部提醒", RefreshAlerts);
        jump = Add(card, "打开对话", JumpToConversation);
        clear = Add(card, "全部关闭", () => { if (confirm) Dismiss(true); else { confirm = true; Render(); } });
        card.Arrange = () =>
        {
            int U(int v) => card.Unit(v);
            var screen = Screen.FromControl(card).WorkingArea;
            bool multi = alerts.Count > 1;
            var l = new NoticeLayout(screen.Width * 96 / card.DeviceDpi, screen.Height * 96 / card.DeviceDpi, multi, expanded);
            card.ClientSize = new(U(l.W), U(l.H));
            bool link = current is { Editor: true, Conversation: not null };
            jump.Visible = link; jump.Chosen = true;
            jump.Box(l.Jump); jump.Text = l.W < 430 ? "打开" : "打开对话";
            heading.AutoEllipsis = true;
            heading.Font = l.W < 430 ? Strong : Title;
            heading.Box(70, 12, link ? l.Jump.Left - 72 : l.W - 164, 30);
            subtitle.Box(70, 43, l.W - 88, 24);
            fold.Box(l.W - 84, 12, 34, 34); dismiss.Box(l.W - 46, 12, 34, 34);
            left.Visible = right.Visible = expand.Visible = clear.Visible = multi;
            left.Box(10, 80, 32, 32); expand.Box(44, 80, 86, 32); right.Box(132, 80, 32, 32);
            bool refresh = expanded && (group != null || unseen > 0) && !confirm;
            refreshAlerts.Visible = refresh;
            refreshAlerts.Text = unseen > 0 ? $"新提醒 {unseen}" : "全部提醒";
            refreshAlerts.Box(l.Refresh);
            clear.Box(confirm ? 166 : l.W - 98, 80, confirm ? l.W - 178 : 86, 32);
            inbox.ItemHeight = U(56); inbox.Box(l.Inbox); inbox.Height = l.Rows * inbox.ItemHeight;
            card.Invalidate();
        };
        card.Paint += (_, e) =>
        {
            var g = e.Graphics; int U(int x) => card.Unit(x);
            using var divider = new Pen(Line);
            if (alerts.Count > 1) g.DrawLine(divider, U(16), U(74), card.Width - U(16), U(74));
            var box = new Rectangle(U(16), U(19), U(40), U(40));
            bool urgent = current?.Urgent == true;
            g.Round(box, U(13), urgent ? Tone(0xffefd5, 0x493521) : Wash);
            g.Write(urgent ? "\uE7BA" : "\uE73E", Symbol, urgent ? Amber : Active, box, TextFormatFlags.HorizontalCenter);
        };
        inbox.FormattingEnabled = true; inbox.Format += (_, e) => { if (e.ListItem is Notice n) e.Value = n.Title + " " + n.Detail; };
        inbox.Click += (_, _) => Guard(Browse);
        timer.Tick += (_, _) =>
        {
            if (DateTime.Now > until) removed.Clear();
            CheckWaiting();
            if (!prefs.Auto || !card.Visible) return;
            if (PauseTimer() || expanded || confirm || card.Bounds.Contains(Cursor.Position)) expiry = DateTime.Now.AddSeconds(10);
            else if (DateTime.Now >= expiry) Guard(() => Dismiss(false));
        };
        timer.Start();
    }
    public void Receive(Notice n)
    {
        if (prefs.Mute) return;
        if (Hold(n)) return;
        if (n.Key != null)
        {
            if (!alerts.Remember(n.Key, recent)) return;
        }
        alerts.Insert(0, n); confirm = false;
        if (!expanded) current = n; else unseen++;
        Render(); SystemSounds.Asterisk.Play();
    }
    void Reveal()
    {
        if (alerts.Count == 0) { Warn("暂无 AI 提醒"); return; }
        group = null; unseen = 0; alerts.ReplaceHidden(false); current = alerts[0]; expanded = alerts.Count > 1; confirm = false; Render();
    }
    void Stow() { alerts.ReplaceHidden(true); current = null; confirm = expanded = false; Render(); }
    void Step(int delta)
    {
        group = null; unseen = 0;
        var i = alerts.IndexOf(current!);
        alerts.ReplaceHidden(false);
        current = alerts[(i + delta + alerts.Count) % alerts.Count]; confirm = false; Render();
    }
    void Dismiss(bool all)
    {
        if (current == null) return;
        var batch = all ? alerts.ToList() : new List<Notice> { current };
        if (!prefs.Auto && batch.Any(n => !n.Test))
        {
            removed.Clear(); removed.AddRange(batch.Where(n => !n.Test)); until = DateTime.Now.AddSeconds(30);
        }
        if (all) alerts.Clear(); else alerts.Remove(current);
        current = null; confirm = expanded = false; Render();
    }
    void Undo()
    {
        if (removed.Count == 0 || DateTime.Now > until) { Warn("没有可撤销的提醒"); return; }
        alerts.Restore(removed); removed.Clear(); Reveal();
    }
    void Render()
    {
        int urgent = alerts.Count(n => n.Urgent);
        tray.Text = $"Mote  ·  {alerts.Count} 条提醒  ·  {urgent} 条待处理";
        if (prefs.Auto || !alerts.Any(n => !n.Test)) File.Delete(Store.PathFor("alerts"));
        else Store.Put("alerts", alerts.Where(n => !n.Test).ToList());
        if (current == null || !alerts.Contains(current)) current = alerts.FirstOrDefault(n => !n.Hidden);
        if (current == null) { card.Hide(); expanded = confirm = false; return; }
        heading.Text = current.Title; heading.ForeColor = current.Urgent ? Amber : Ink;
        subtitle.Text = $"{current.Time:MM/dd HH:mm:ss}     {current.Detail}";
        expand.Text = $"{alerts.IndexOf(current) + 1} / {alerts.Count}  {(expanded ? "▴" : "▾")}";
        clear.Text = confirm ? $"确认关闭 · {urgent} 条待处理" : "全部关闭";
        inbox.Visible = expanded;
        if (!expanded) { group = null; unseen = 0; }
        else if (unseen == 0) RebuildInbox();
        clear.Destructive = confirm; clear.Invalidate(); var r = Screen.FromPoint(Cursor.Position).WorkingArea;
        if (!card.Visible) card.Location = new Point(r.Left + 20, r.Top + 20);
        _ = card.Handle; card.Arrange?.Invoke();
        card.Location = new Point(r.Left + (r.Width - card.Width) / 2, r.Top + 16);
        card.Invalidate(true); card.Show(); expiry = DateTime.Now.AddSeconds(10);
    }
}
