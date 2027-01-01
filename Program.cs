global using System.IO;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Drawing.Imaging;


static class Program
{
    // 沿用旧名：新旧版本不会同时运行，旧提醒钩子也能送达。
    const string Pipe = "Couchpad.Desktop.v1";
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--notify")
        {
            var stage = "读取消息";
            try
            {
                // 固定按 UTF-8 读，不受系统代码页影响。
                var input = args.Length > 2 ? args[2] : new StreamReader(Console.OpenStandardInput(), new System.Text.UTF8Encoding(false)).ReadToEnd();
                var n = Core.Parse(args[1], input);
                if (n == null) { NotifyLog.Add(args[1], "按规则不提醒（中间回复、后台任务未完或空闲）"); return; }
                stage = "核对会话记录";
                if (n.Codex && !Conversations.Verify(input, n.Conversation)) { NotifyLog.Add(args[1], "未能在会话记录中确认最终回复，不提醒"); return; }
                stage = "送达 Mote";
                using var client = new NamedPipeClientStream(".", Pipe, PipeDirection.Out, PipeOptions.CurrentUserOnly);
                client.Connect(1000);
                JsonSerializer.Serialize(client, n);
                NotifyLog.Add(args[1], n.Wait == null ? "已送达 Mote" : "后台任务未完，但在等你回答，3 分钟没动静再提醒");
            }
            catch (TimeoutException) { NotifyLog.Add(args[1], "Mote 没有运行，未送达"); }
            catch (UnauthorizedAccessException) { NotifyLog.Add(args[1], stage + "时没有权限，请不要以管理员身份运行 Mote"); }
            catch (Exception e) { NotifyLog.Add(args[1], stage + "失败：" + e.GetType().Name); }
            return;
        }
        using var mutex = new Mutex(true, @"Local\" + Pipe, out bool owner);
        if (!owner) return;
        ApplicationConfiguration.Initialize();
        try { using var app = new Desk(); Application.Run(app); }
        catch (Exception e) { MessageBox.Show(e.Message, "Mote"); }
    }
    public static async Task Listen(Desk app)
    {
        while (!app.IsDisposed)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(Pipe, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                using var timeout = new CancellationTokenSource(3000);
                var n = await JsonSerializer.DeserializeAsync<Notice>(pipe, cancellationToken: timeout.Token);
                if (n != null) app.Guard(() => app.Receive(n));
            }
            catch { await Task.Delay(500); }
        }
    }
}
/// 只记时间、来源和结果，不记对话内容，便于查提醒停在哪一步。
static class NotifyLog
{
    static string Path => System.IO.Path.Combine(Store.Root, "notify.log");
    public static void Add(string source, string result)
    {
        try
        {
            if (File.Exists(Path) && new FileInfo(Path).Length > 65536) File.WriteAllLines(Path, File.ReadAllLines(Path).TakeLast(100));
            File.AppendAllText(Path, $"{DateTime.Now:MM-dd HH:mm:ss}  {source}  {result}{Environment.NewLine}");
        }
        catch { }
    }
    public static string[] Last(int count) { try { return File.ReadAllLines(Path).TakeLast(count).ToArray(); } catch { return []; } }
}
static class Win
{
    [DllImport("user32")] public static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32")] public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint key);
    [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32")] public static extern uint GetClipboardSequenceNumber();
    [DllImport("user32")] public static extern IntPtr GetClipboardOwner();
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int key);
    public static string Source(IntPtr window)
    {
        try { GetWindowThreadProcessId(window, out int id); using var p = Process.GetProcessById(id); return p.ProcessName; }
        catch { return ""; }
    }
    delegate bool Each(IntPtr hwnd, IntPtr data);
    [DllImport("user32")] static extern bool EnumWindows(Each each, IntPtr data);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, char[] text, int size);
    /// 某个程序开着的窗口，最近用过的在前。
    public static List<(IntPtr Window, string Title)> Windows(string source)
    {
        var found = new List<(IntPtr, string)>();
        var text = new char[512];
        EnumWindows((hwnd, _) =>
        {
            if (IsWindowVisible(hwnd) && GetWindowText(hwnd, text, text.Length) is > 0 and var length && Source(hwnd) == source)
                found.Add((hwnd, new string(text, 0, length)));
            return true;
        }, 0);
        return found;
    }
    public static void Raise(IntPtr hwnd)
    {
        if (IsIconic(hwnd)) ShowWindow(hwnd, 9);
        SetForegroundWindow(hwnd);
    }
}
static class Store
{
    // 数据目录沿用旧名，升级后历史、设置和密钥都在。
    public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Couchpad");
    static Store() { Directory.CreateDirectory(Root); }
    public static string PathFor(string name) => Path.Combine(Root, name + ".bin");
    public static void Put<T>(string name, T obj) => Core.Atomic(PathFor(name), ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(obj), null, DataProtectionScope.CurrentUser));
    public static T Get<T>(string name) where T : new() => File.Exists(PathFor(name)) ?
        JsonSerializer.Deserialize<T>(ProtectedData.Unprotect(File.ReadAllBytes(PathFor(name)), null, DataProtectionScope.CurrentUser)) ?? throw new InvalidDataException() : new();
    public static Payload Read(Clip c) => JsonSerializer.Deserialize<Payload>(ProtectedData.Unprotect(File.ReadAllBytes(PathFor(c.Id)), null, DataProtectionScope.CurrentUser))!;
}
class Settings { public bool Pause { get; set; } public bool CopyOnly { get; set; } public bool Mute { get; set; } public bool Auto { get; set; } }
partial class Desk : Form
{
    readonly List<Clip> clips = Store.Get<List<Clip>>("index");
    readonly Settings prefs = Store.Get<Settings>("settings");
    readonly NotifyIcon tray = new() { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application, Text = "Mote" };
    uint own;
    int generation;
    IntPtr target;
    protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }
    public Desk()
    {
        ShowInTaskbar = false;
        var menu = new ContextMenuStrip { Font = Style.Normal, Renderer = new TrayStyle(), BackColor = Style.Paper, ForeColor = Style.Ink, Padding = new Padding(4, 6, 4, 6) };
        var section = menu.Items;
        ToolStripMenuItem Entry(string name)
        {
            var item = new ToolStripMenuItem(name) { Padding = new Padding(6, 6, 12, 6) };
            section.Add(item);
            return item;
        }
        void Group(string name)
        {
            section = menu.Items;
            var item = Entry(name);
            item.DropDown.Renderer = menu.Renderer;
            item.DropDown.BackColor = Style.Paper;
            item.DropDown.Font = Style.Normal;
            section = item.DropDownItems;
        }
        ToolStripMenuItem Item(string name, Action action, string shortcut = "")
        {
            var item = Entry(name); item.ShortcutKeyDisplayString = shortcut;
            item.Click += (_, _) => Guard(action);
            return item;
        }
        void Toggle(string name, bool initial, Action<bool> update)
        {
            var item = Entry(name); item.Checked = initial; item.CheckOnClick = true;
            item.Click += (_, _) => Guard(() => { update(item.Checked); Store.Put("settings", prefs); });
        }
        var capture = Item("截图识字", CaptureRegion);
        Item("剪贴板历史", () => Open(false, true), "Ctrl + Alt + V");
        Item("快捷指令", () => Open(true, true), "Ctrl + Alt + Q");
        var queue = Item("AI 提醒中心", Reveal, "Ctrl + Alt + A");
        menu.Opening += (_, _) =>
        {
            capture.ShortcutKeyDisplayString = tools.Shortcut == "关闭" ? "" : "Ctrl + Alt + " + tools.Shortcut;
            queue.Text = alerts.Count > 0 ? $"AI 提醒中心  ·  {alerts.Count}" : "AI 提醒中心";
        };
        menu.Items.Add(new ToolStripSeparator());
        Item("工具设置…", ToolSettings);
        Item("编辑快捷指令…", EditPrompts);
        Group("剪贴板选项");
        Toggle("暂停记录", prefs.Pause, b => prefs.Pause = b);
        Toggle("选择后仅复制", prefs.CopyOnly, b => prefs.CopyOnly = b);
        Item("清除未收藏记录…", () =>
        {
            if (DeskWindow.Ask("清除剪贴板历史", "删除所有未收藏记录？收藏的内容会保留，此操作无法撤销。", "确认清除", true))
            {
                clips.RemoveAll(c => !c.Pin); SaveClips(); RefreshList();
            }
        });
        Group("AI 提醒选项");
        var undo = Item("撤销关闭（30 秒内）", Undo);
        menu.Opening += (_, _) => undo.Enabled = removed.Count > 0 && DateTime.Now <= until;
        Item("检查提醒状态…", () =>
        {
            string State(bool claude)
            {
                try
                {
                    return Core.Installed(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.ProcessPath!, claude) switch
                    {
                        null => "未安装",
                        { Current: true } => "已安装，指向当前程序",
                        { Path: var p } => "需要重新安装，目前指向 " + p
                    };
                }
                catch (Exception e) { return "配置文件无法读取（" + e.GetType().Name + "）"; }
            }
            var log = NotifyLog.Last(8);
            DeskWindow.Ask("AI 提醒状态", $"Claude Code：{State(true)}\nCodex：{State(false)}\n回答定位：{(JumpKey.Installed(JumpKey.Path) ? "已安装" : "未安装")}\n接收：{(prefs.Mute ? "已暂停" : "正常")}\n\n最近的提醒记录\n" +
                (log.Length == 0 ? "还没有收到过。请新开 AI 会话再试。" : string.Join("\n", log)));
        });
        Item("测试提醒", () => { if (prefs.Mute) Warn("请先恢复接收 AI 提醒"); else Receive(new("Codex 已回复", "测试提醒", null, false, DateTime.Now, Test: true)); });
        Toggle("暂停接收 AI 提醒", prefs.Mute, b => prefs.Mute = b);
        Toggle("10 秒后自动关闭提醒", prefs.Auto, b => { prefs.Auto = b; removed.Clear(); Render(); });
        foreach (bool claude in new[] { true, false })
            Item("安装 " + (claude ? "Claude Code" : "Codex") + " 提醒…", () =>
            {
                if (DeskWindow.Ask("安装 AI 提醒", "备份并更新当前 Windows 用户的 " + (claude ? ".claude/settings.json" : ".codex/config.toml（或 hooks.json）") + "？", "继续安装"))
                    DeskWindow.Ask("AI 提醒", Core.Install(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.ProcessPath!, claude));
            });
        Item("安装回答定位…", () =>
        {
            if (DeskWindow.Ask("安装回答定位", "在 VS Code 的 keybindings.json 里加一个快捷键（Ctrl + F19）？\n\n从提醒打开 Claude 对话后，Mote 用它定位到最后一条回答的开头。", "继续安装"))
                DeskWindow.Ask("回答定位", JumpKey.Install(JumpKey.Path));
        });
        menu.Items.Add(new ToolStripSeparator());
        section = menu.Items;
        const string run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        using (var old = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(run, true))
            if (old?.GetValue("Couchpad") != null)
            {
                // 旧版开过登录启动，改指向新程序。
                old.SetValue("Mote", "\"" + Environment.ProcessPath + "\"");
                old.DeleteValue("Couchpad", false);
            }
        using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(run))
            Toggle("登录时启动", key?.GetValue("Mote") != null, b =>
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(run);
                if (b) k.SetValue("Mote", "\"" + Environment.ProcessPath + "\""); else k.DeleteValue("Mote", false);
            });
        Item("退出", Close);
        tray.ContextMenuStrip = menu;
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) Guard(() => Open(false, true)); };
        tray.Visible = true;
        _ = Handle;
        if (!Win.AddClipboardFormatListener(Handle)) Warn("无法监听剪贴板");
        foreach (var (id, key) in new[] { (1, Keys.V), (2, Keys.Q), (3, Keys.A) })
            if (!Win.RegisterHotKey(Handle, id, 0x4003, (uint)key)) Warn($"Ctrl + Alt + {key} 被占用，请从托盘打开");
        if (!RegisterCapture(tools.Shortcut)) Warn("截图快捷键被占用，可在工具设置中更换");
        selectionTimer.Tick += PollSelection;
        selectionTimer.Enabled = tools.Selection;
        BuildPanel(); BuildAlerts(); MonitorScreen();
        BeginInvoke(new Action(() =>
        {
            _ = Program.Listen(this); Render();
            var repaired = Core.Repair(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.ProcessPath!);
            if (repaired.Count > 0) Warn(string.Join("、", repaired) + " 提醒已改到当前版本，请新开 AI 会话");
        }));
    }
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        StopScreenMonitor(); Win.RemoveClipboardFormatListener(Handle);
        for (int i = 1; i <= 4; i++) Win.UnregisterHotKey(Handle, i);
        selectionTimer.Dispose(); toolbar?.Dispose(); tray.Dispose(); panel.Dispose(); card.Dispose(); timer.Dispose(); base.OnFormClosed(e);
    }
    void Warn(string text) => tray.ShowBalloonTip(3500, "Mote", text, ToolTipIcon.Warning);
    public void Guard(Action act) { try { act(); } catch (Exception e) { Warn(e.Message); } }
    protected override void WndProc(ref Message m)
    {
        ScreenChanged(m);
        if (m.Msg == 0x312)
        {
            int id = (int)m.WParam;
            Guard(() => { if (id == 4) CaptureRegion(); else if (id == 3) Reveal(); else Open(id == 2, false); });
        }
        if (m.Msg == 0x31D && !prefs.Pause) _ = RecordClipboard(Win.GetClipboardSequenceNumber());
        base.WndProc(ref m);
    }
    void SaveClips()
    {
        Store.Put("index", clips);
        var keep = clips.Select(c => c.Id).ToHashSet();
        foreach (var path in Directory.EnumerateFiles(Store.Root, "*.bin"))
        {
            var id = Path.GetFileNameWithoutExtension(path);
            if (id.Length == 64 && !keep.Contains(id)) File.Delete(path);
        }
    }
    async Task RecordClipboard(uint seq)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            await Task.Delay(45);
            if (IsDisposed || prefs.Pause || seq == own || seq != Win.GetClipboardSequenceNumber()) return;
            try
            {
                var app = Win.Source(Win.GetClipboardOwner());
                var front = Win.Source(Win.GetForegroundWindow());
                if (tools.Excluded(app) || (front is not ("Mote" or "Couchpad") && tools.Excluded(front))) return;
                var d = Clipboard.GetDataObject();
                if (d == null || d.GetFormats(false).Any(f => f is "ExcludeClipboardContentFromMonitorProcessing" or "Clipboard Viewer Ignore" or "DisableClipboardHistory")) return;
                foreach (var marker in new[] { "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" })
                {
                    if (!d.GetDataPresent(marker, false)) continue;
                    if (d.GetData(marker, false) is not MemoryStream flag || flag.Length < 4 || BitConverter.ToUInt32(flag.ToArray()) != 1) return;
                }
                string? Get(string fmt) => d.GetDataPresent(fmt, false) ? d.GetData(fmt, false) as string : null;
                string text = Clipboard.GetText();
                Payload payload;
                string kind;
                if (Clipboard.ContainsFileDropList())
                {
                    var paths = Clipboard.GetFileDropList().Cast<string>().ToArray();
                    text = string.Join(Environment.NewLine, paths);
                    payload = new(text, Files: paths); kind = "文件";
                }
                else if (Clipboard.ContainsImage() && (text.Length == 0 || !d.GetDataPresent(DataFormats.UnicodeText, false)))
                {
                    using var img = Clipboard.GetImage(); if (img == null || (long)img.Width * img.Height > 24000000) return;
                    using var ms = new MemoryStream(); img.Save(ms, ImageFormat.Png);
                    text = $"图片  {img.Width} × {img.Height}"; payload = new(text, Png: ms.ToArray()); kind = "图片";
                }
                else
                {
                    if (string.IsNullOrEmpty(text) || text.Length > 2000000) return;
                    payload = new(text, Get(DataFormats.Html), Get(DataFormats.Rtf));
                    kind = Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? "链接" : "文字";
                }
                if (seq != Win.GetClipboardSequenceNumber()) return;
                var bytes = JsonSerializer.SerializeToUtf8Bytes(payload);
                if (bytes.Length > 16000000) return;
                var id = Core.Hash(bytes);
                Store.Put(id, payload);
                Core.Add(clips, new(id, kind, text[..Math.Min(2000, text.Length)], app == "" ? front : app, DateTime.Now));
                SaveClips();
                if (panel.Visible && !quick) RefreshList();
                return;
            }
            catch (ExternalException) when (attempt < 3) { }
            catch (Exception e) { Warn(e.Message); return; }
        }
    }
    async void Paste(bool plain, bool onlyCopy = false)
    {
        try
        {
            if (list.SelectedItem is not Clip clip) return;
            if (quick && clip.Id == "capture" && !onlyCopy) { panel.Hide(); CaptureRegion(); return; }
            if (plain && clip.Kind is "文件" or "图片") return;
            var p = quick ? new Payload(clip.Text) : Store.Read(clip);
            var data = new DataObject();
            if (p.Png != null)
            {
                using var ms = new MemoryStream(p.Png);
                using var bmp = new Bitmap(ms);
                Clipboard.SetImage(bmp);
            }
            else if (p.Files != null)
            {
                var paths = new System.Collections.Specialized.StringCollection(); paths.AddRange(p.Files);
                Clipboard.SetFileDropList(paths);
            }
            else
            {
                data.SetText(p.Text);
                if (!plain && p.Html != null) data.SetData(DataFormats.Html, false, p.Html);
                if (!plain && p.Rtf != null) data.SetData(DataFormats.Rtf, false, p.Rtf);
                Clipboard.SetDataObject(data, true, 4, 50);
            }
            var seq = own = Win.GetClipboardSequenceNumber();
            var token = ++generation; var hwnd = target;
            if (hwnd != 0 && panel.ContainsFocus && !prefs.CopyOnly && !onlyCopy) Win.SetForegroundWindow(hwnd);
            panel.Hide();
            if (hwnd == 0 || prefs.CopyOnly || onlyCopy) return;
            if (Win.GetForegroundWindow() != hwnd) return;
            for (int i = 0; i < 20; i++)
            {
                await Task.Delay(30);
                if (generation != token || panel.Visible || seq != Win.GetClipboardSequenceNumber() || Win.GetForegroundWindow() != hwnd) return;
                if (new[] { 16, 17, 18, 91, 92, 13 }.All(k => Win.GetAsyncKeyState(k) >= 0)) { SendKeys.SendWait("^v"); return; }
            }
        }
        catch (Exception e) { Warn(e.Message); }
    }
}
