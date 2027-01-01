using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

partial class Desk
{
    readonly Dictionary<Notice, List<Notice>> groups = [];
    List<Notice>? group;
    int unseen;
    Chip refreshAlerts = null!, jump = null!;
    // 后台任务没完、但 Claude 在问用户的提醒，先放在这里。3 分钟内会话有动静就不弹。
    static readonly TimeSpan patience = TimeSpan.FromMinutes(3);
    readonly Dictionary<string, Notice> waiting = [];
    bool Hold(Notice n)
    {
        if ((n.Conversation ?? n.Wait) is not string id) return false;
        waiting.Remove(id);
        if (n.Wait == null) return false;
        waiting[id] = n;
        return true;
    }
    async void CheckWaiting()
    {
        foreach (var (id, n) in waiting.Where(p => DateTime.Now - p.Value.Time >= patience).ToList())
        {
            waiting.Remove(id);
            var quiet = await Task.Run(() => Core.Quiet(n.Wait!, n.Time));
            if (IsDisposed) return;
            if (waiting.ContainsKey(id)) continue;
            NotifyLog.Add("claude-stop", quiet ? "等了 3 分钟没动静，已提醒" : "等待期间会话有动静，不提醒");
            if (quiet) Guard(() => Receive(n with { Wait = null }));
        }
    }
    void RebuildInbox()
    {
        groups.Clear();
        var entries = new List<Notice>();
        if (group != null) entries.AddRange(group);
        else
        {
            var first = new Dictionary<string, Notice>();
            foreach (var n in alerts.OrderByDescending(n => n.Urgent))
            {
                if (n is { Editor: true, Urgent: false, Conversation: string id })
                {
                    if (first.TryGetValue(id, out var previous)) { groups[previous].Add(n); continue; }
                    first[id] = n;
                    groups[n] = [n];
                }
                entries.Add(n);
            }
        }
        inbox.BeginUpdate();
        inbox.Items.Clear();
        inbox.Items.AddRange(entries.ToArray());
        inbox.SelectedItem = current;
        inbox.EndUpdate();
        inbox.Counts = groups.Where(p => p.Value.Count > 1).ToDictionary(p => p.Key, p => p.Value.Count);
        inbox.Invalidate();
    }
    void Browse()
    {
        if (inbox.SelectedItem is not Notice n) return;
        current = n; confirm = false;
        if (groups.TryGetValue(n, out var members) && members.Count > 1) group = members;
        else expanded = false;
        Render();
    }
    void RefreshAlerts()
    {
        if (unseen > 0)
        {
            current = alerts.Take(unseen).FirstOrDefault(n => n.Urgent) ?? alerts[0];
            unseen = 0;
        }
        group = null; confirm = false;
        Render();
    }
    async void JumpToConversation()
    {
        if (current is not { Editor: true, Conversation: string hash } selected) return;
        try
        {
            var match = await Task.Run(() => Conversations.Find(Conversations.Root(selected.Codex), selected.Codex, hash));
            if (IsDisposed || !alerts.Contains(selected)) return;
            if (match == null) { Warn("未找到对应的本机会话，已保留提醒。"); return; }
            // 从 VS Code 里启动 Mote 时会带上这个变量，留着会让 VS Code 打不开窗口。
            Environment.SetEnvironmentVariable("ELECTRON_RUN_AS_NODE", null);
            if (!selected.Codex && Conversations.Folder(match.Value.Path) is { } folder) await FocusWindow(folder);
            var url = (selected.Codex ? "vscode://openai.chatgpt/local/" : "vscode://anthropic.claude-code/open?session=") + match.Value.Id;
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
            if (current == selected) Dismiss(false);
            if (!selected.Codex && !selected.Urgent && JumpKey.Installed(JumpKey.Path)) await ShowAnswerStart();
        }
        catch { Warn("无法打开对话，请检查 VS Code 及扩展。"); }
    }
    /// VS Code 把链接交给最近活动的窗口，那个窗口找不到会话时要先切换。
    static async Task FocusWindow(string folder)
    {
        var windows = await Task.Run(() => Conversations.Windows(Path.Combine(Path.GetDirectoryName(Conversations.Root(false))!, "ide"),
            IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(p => p.Port).ToHashSet()));
        var open = Win.Windows("Code");
        // VS Code 刚启动时扩展还没留记录，这时也不新开窗口。
        var route = windows.Count == 0 && open.Count == 0 ? Conversations.Route.Folder
            : Conversations.Choose(folder, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), windows);
        if (route == Conversations.Route.Stay) return;
        if (route == Conversations.Route.Bare && open.FirstOrDefault(w => Conversations.Bare(w.Title, windows)).Window is var bare && bare != 0)
        {
            Win.Raise(bare);
            await Task.Delay(400);
        }
        else await FocusFolder(folder);
    }
    /// 切到打开了这个文件夹的窗口，没有就新开一个。
    static async Task FocusFolder(string folder)
    {
        using var key = Microsoft.Win32.Registry.ClassesRoot.OpenSubKey(@"vscode\shell\open\command");
        var exe = Regex.Match(key?.GetValue(null) as string ?? "", "^\"([^\"]+)\"").Groups[1].Value;
        if (!File.Exists(exe)) return;
        using var p = Process.Start(new ProcessStartInfo(exe, [folder]) { UseShellExecute = false });
        if (p == null) return;
        // VS Code 开着时，新进程转交后很快退出。没开着时它就是主进程，最多等 5 秒。
        using var limit = new CancellationTokenSource(5000);
        try { await p.WaitForExitAsync(limit.Token); } catch (OperationCanceledException) { }
    }
    delegate nint MouseHook(int code, nint message, nint data);
    [DllImport("user32")] static extern nint SetWindowsHookEx(int kind, MouseHook hook, nint module, uint thread);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern nint GetModuleHandle(string? name);
    [DllImport("user32")] static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    /// 让 Claude 扩展定位到最后一条回答的开头。第一次打开的对话可能要十几秒才加载完，在那之前按键不起作用，
    /// 所以分几次按。重复按停在同一处。用户一按键、点击或滚动就停，不抢画面。
    static async Task ShowAnswerStart()
    {
        bool touched = false;
        MouseHook watch = (code, message, data) =>
        {
            if (code >= 0 && message != 0x200) touched = true; // 0x200 是单纯移动鼠标
            return CallNextHookEx(0, code, message, data);
        };
        var hook = SetWindowsHookEx(14, watch, GetModuleHandle(null), 0);
        try
        {
            var start = Environment.TickCount64;
            foreach (int at in new[] { 1200, 2200, 3600, 5500, 8000, 10500, 13000, 16000, 20000 })
            {
                while (Environment.TickCount64 - start < at)
                {
                    await Task.Delay(40);
                    touched |= Enumerable.Range(8, 247).Any(k => Win.GetAsyncKeyState(k) < 0);
                    if (touched) return;
                }
                if (Win.Source(Win.GetForegroundWindow()) != "Code") continue;
                const byte ctrl = 0x11, f19 = 0x82;
                keybd_event(ctrl, 0x1D, 0, 0); keybd_event(f19, 0x6A, 0, 0);
                keybd_event(f19, 0x6A, 2, 0); keybd_event(ctrl, 0x1D, 2, 0);
            }
        }
        finally { UnhookWindowsHookEx(hook); GC.KeepAlive(watch); }
    }
}
