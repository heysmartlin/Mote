using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

record Clip(string Id, string Kind, string Text, string App, DateTime Time, bool Pin = false);
record Payload(string Text, string? Html = null, string? Rtf = null, byte[]? Png = null, string[]? Files = null);
record Notice(string Title, string Detail, string? Key, bool Urgent, DateTime Time, bool Hidden = false, bool Test = false, string? Conversation = null, bool Codex = false, bool Editor = false, string? Wait = null);
static class Core
{
    public static string Hash(byte[] b) => Convert.ToHexString(SHA256.HashData(b));
    public static string Digest(params string[] parts) => Hash(JsonSerializer.SerializeToUtf8Bytes(parts));
    public static void Add(List<Clip> items, Clip value)
    {
        var pin = items.Any(x => x.Id == value.Id && x.Pin);
        items.RemoveAll(x => x.Id == value.Id);
        items.Insert(0, value with { Pin = pin || value.Pin });
        int count = 0;
        items.RemoveAll(x => !x.Pin && ++count > 500);
    }
    public static IEnumerable<Clip> Search(IEnumerable<Clip> items, string kind, string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return items.Where(x => (kind == "全部" || kind == x.Kind || kind == "收藏" && x.Pin)
            && words.All(w => (x.Text + " " + x.App).Contains(w, StringComparison.OrdinalIgnoreCase)));
    }
    static bool Pending(IEnumerable<JsonObject> rows)
    {
        var done = new HashSet<string>();
        foreach (var r in rows)
        {
            if (r["type"]?.ToString() != "user") continue;
            if (r["toolUseResult"] is JsonObject t)
            {
                var id = t["backgroundTaskId"] ?? (t["status"]?.ToString() == "async_launched" ? t["agentId"] : null);
                if (id != null && !done.Contains(id.ToString())) return true;
                continue;
            }
            var content = r["message"]?["content"];
            if (content is JsonArray blocks)
            {
                if (blocks.Any(b=>b?["type"]?.ToString()=="tool_result")) continue;
                content=blocks.FirstOrDefault(b=>b?["type"]?.ToString()=="text")?["text"];
            }
            if (content is not JsonValue v || !v.TryGetValue<string>(out var s)) continue;
            if (!s.TrimStart().StartsWith("<task-notification>"))
            {
                if (r["isMeta"]?.ToString() != "true") break;
                continue;
            }
            var ids = Regex.Matches(s, "<task-id>([^<]+)</task-id>").Select(m => m.Groups[1].Value).ToList();
            if (Regex.IsMatch(s, "<status>(completed|failed|stopped|killed|cancelled|canceled)</status>") || s.Contains("[Monitor expired after")) done.UnionWith(ids);
            else if (ids.Count == 0 || ids.Any(id => !done.Contains(id))) return true;
        }
        return false;
    }
    static List<JsonObject>? Tail(string? path)
    {
        if (path == null || !path.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) || path.StartsWith(@"\\")) return null;
        try
        {
            using var f = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var b = new byte[Math.Min(1048576, f.Length)];
            f.Position = f.Length - b.Length;
            f.ReadExactly(b);
            var rows = new List<JsonObject>();
            foreach (var line in Encoding.UTF8.GetString(b).Split('\n').Reverse())
            {
                try { if (JsonNode.Parse(line) is JsonObject r && r["isSidechain"]?.ToString() != "true") rows.Add(r); }
                catch (JsonException) { }
            }
            return rows.Count > 0 ? rows : null;
        }
        catch { return null; }
    }
    /// Claude 对话的标题，取法和 VS Code 里一样：自己改过的名字优先，其次是自动起的。rows 从新到旧。
    static string? Name(List<JsonObject>? rows)
    {
        string? Latest(string type, string field) => rows?.Where(r => r["type"]?.ToString() == type)
            .Select(r => Conversations.Clean(r[field]?.ToString())).FirstOrDefault(t => t != null);
        return Latest("custom-title", "customTitle") ?? Latest("ai-title", "aiTitle");
    }
    /// 最后一行带问号，就当作在问用户。网址和代码里的问号不算。
    static bool Asks(string reply)
    {
        var last = reply.Split('\n').LastOrDefault(l => l.Trim() != "") ?? "";
        return Regex.Replace(last, @"`[^`]*`|https?://\S+", "").IndexOfAny(['?', '？']) >= 0;
    }
    /// 从 since 起，会话里没有新的用户或 Claude 消息。读不到会话记录时按有动静算。
    public static bool Quiet(string path, DateTime since)
    {
        var row = Tail(path)?.FirstOrDefault(r => r["type"]?.ToString() is "user" or "assistant");
        return DateTimeOffset.TryParse(row?["timestamp"]?.ToString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var time)
            && time <= new DateTimeOffset(since).AddSeconds(1);
    }
    public static Notice? Parse(string src, string input)
    {
        if (JsonNode.Parse(input) is not JsonObject j) return null;
        string S(string key) => j[key]?.ToString().Trim() ?? "";
        // codex 来自 notify，codex-stop 来自钩子。两者内容相同，字段名不同。
        bool codex = src is "codex" or "codex-stop";
        var session = S(src == "codex" ? "thread-id" : "session_id");
        var dir = S("cwd").TrimEnd('/', '\\').Split('/', '\\').Last();
        var label = dir[..Math.Min(60, dir.Length)] + (session == "" ? "" : "  #" + Digest(session)[..6]);
        string title;
        string turn = "";
        string? wait = null, name = null;
        switch (src)
        {
            case "codex":
                if (S("type") != "agent-turn-complete" || S("last-assistant-message") == "" ||
                    (j["phase"] != null && S("phase") != "final_answer") || (j["status"] != null && S("status") != "completed")) return null;
                turn = S("turn-id");
                if (session == "" || turn == "") return null;
                title = "Codex 已回复";
                break;
            case "codex-stop":
                turn = S("turn_id");
                if (S("hook_event_name") != "Stop" || S("last_assistant_message") == "" || session == "" || turn == "") return null;
                title = "Codex 已回复";
                break;
            case "claude-stop":
                if (S("hook_event_name") != "Stop" || S("stop_hook_active") == "true" || S("agent_id") != "" || S("last_assistant_message") == "") return null;
                var rows = Tail(S("transcript_path"));
                bool busy = new[] { "background_tasks", "session_crons" }.Any(k => j.ContainsKey(k) && j[k] is not JsonArray { Count: 0 });
                if (!busy && !j.ContainsKey("background_tasks"))
                {
                    if (rows == null) return null;
                    busy = Pending(rows);
                }
                if (busy)
                {
                    // 后台任务没完时，Claude 多半只是报进度，稍后会自己接着做。只有在问用户时才值得提醒，而且先等一会儿。
                    if (session == "" || S("transcript_path") == "" || !Asks(S("last_assistant_message"))) return null;
                    wait = S("transcript_path");
                }
                var row = rows?.FirstOrDefault(r => r["type"]?.ToString() is "user" or "assistant");
                if (row?["type"]?.ToString() == "assistant" && row["message"] is JsonObject msg &&
                    msg["content"] is JsonArray { Count: > 0 } blocks && blocks[^1]?["text"]?.ToString().Trim() == S("last_assistant_message"))
                    turn = msg["id"]?.ToString() ?? "";
                title = wait == null ? "Claude 已回复" : "Claude 在等你回答";
                name = Name(rows);
                break;
            case "claude-notification":
                title = S("notification_type") switch
                {
                    "permission_prompt" or "elicitation_dialog" or "elicitation_url_dialog" => "Claude 需要你授权",
                    "agent_needs_input" => "Claude 在等你回复",
                    _ => ""
                };
                if (title == "") return null;
                name = Name(Tail(S("transcript_path")));
                break;
            default: return null;
        }
        if (codex) name = Conversations.CodexTitle(session);
        return new(title, name ?? label, session != "" && turn != "" ? Digest(codex ? "codex" : src, session, turn) : null, src == "claude-notification", DateTime.Now,
            Conversation: Conversations.Identity(codex, session), Codex: codex,
            Editor: Environment.GetEnvironmentVariable("TERM_PROGRAM")=="vscode" || Environment.GetEnvironmentVariable("VSCODE_PID")!=null, Wait: wait);
    }
    public static void Atomic(string path, byte[] data)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try { File.WriteAllBytes(temp, data); File.Move(temp, path, true); }
        finally { File.Delete(temp); }
    }
    const string OwnNotify = """(?m)^[ \t]*notify[ \t]*=[ \t]*\[[ \t]*("[^"\r\n]*/(?:Mote|Couchpad)\.exe")[ \t]*,[ \t]*"--notify"[ \t]*,[ \t]*"codex"[ \t]*\]""";
    static readonly (string Event, string Source)[] claudeHooks = [("Stop", "claude-stop"), ("Notification", "claude-notification")];
    static bool OwnName(string path) => path.Split('/', '\\')[^1].ToLowerInvariant() is "mote.exe" or "couchpad.exe";
    /// 是本程序写入的 Claude 钩子时，返回它指向的程序。Direct 表示不经过命令行直接启动。
    static (string Path, bool Direct)? OwnHook(JsonNode? hook, string source)
    {
        var command = hook?["command"]?.ToString() ?? "";
        if (hook?["args"] is JsonArray args)
            return args.Count == 2 && args[0]?.ToString() == "--notify" && args[1]?.ToString() == source && OwnName(command) ? (command, true) : null;
        var old = Regex.Match(command, $"^\"([^\"]+)\" --notify {source}$");
        return old.Success && OwnName(old.Groups[1].Value) ? (old.Groups[1].Value, false) : null;
    }
    // notify 只能填一个程序，Codex 桌面版会自己占用。被占用时改装 Stop 钩子，Codex 在 Windows 上用 PowerShell 执行这一行。
    static string CodexCommand(string exe) => $"& '{exe.Replace("'", "''")}' --notify codex-stop";
    static string? CodexTarget(JsonNode? hook)
    {
        var m = Regex.Match(hook?["command"]?.ToString() ?? "", "^& '((?:[^']|'')+)' --notify codex-stop$");
        var path = m.Groups[1].Value.Replace("''", "'");
        return m.Success && OwnName(path) ? path : null;
    }
    static string? CodexHooked(string home)
    {
        var path = Path.Combine(home, ".codex", "hooks.json");
        if (!File.Exists(path) || File.ReadAllText(path) is var text && string.IsNullOrWhiteSpace(text)) return null;
        return Hooks((JsonNode.Parse(text) as JsonObject)?["hooks"]?["Stop"]).Select(CodexTarget).FirstOrDefault(x => x != null);
    }
    static string InstallCodexHook(string folder, string exe)
    {
        var path = Path.Combine(folder, "hooks.json");
        var old = File.Exists(path) ? File.ReadAllText(path) : "";
        var root = string.IsNullOrWhiteSpace(old) ? new JsonObject() : JsonNode.Parse(old)!.AsObject();
        var groups = ((root["hooks"] ??= new JsonObject()).AsObject()["Stop"] ??= new JsonArray()).AsArray();
        var command = CodexCommand(exe);
        if (Hooks(groups).FirstOrDefault(h => CodexTarget(h) != null) is JsonObject prior)
        {
            if (prior["command"]?.ToString() == command) return "Codex 已配置";
            prior["command"] = command;
        }
        else groups.Add(new JsonObject { ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = command, ["timeout"] = 10 }) });
        if (old != "") File.Copy(path, path + "." + DateTime.UtcNow.Ticks + ".bak");
        Atomic(path, Encoding.UTF8.GetBytes(root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })));
        return "Codex 的 notify 已被其他程序占用，未改动。已改用钩子，写入 " + path + "\n\n还差一步：重新打开 Codex，在输入框旁点「审查钩子」并允许这一条。允许之前 Codex 不会运行它。";
    }
    static IEnumerable<JsonNode?> Hooks(JsonNode? groups) => (groups as JsonArray ?? []).SelectMany(g => (g as JsonObject)?["hooks"] as JsonArray ?? []);
    static bool SamePath(string a, string b) => string.Equals(a.Replace('\\', '/'), b.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);
    /// 提醒目前的安装情况：null 是没装，否则是指向的程序，以及是否就是当前程序的最新写法。
    public static (string Path, bool Current)? Installed(string home, string exe, bool claude)
    {
        var path = Path.Combine(home, claude ? ".claude" : ".codex", claude ? "settings.json" : "config.toml");
        var text = File.Exists(path) ? File.ReadAllText(path) : "";
        if (!claude)
        {
            var m = Regex.Match(text, OwnNotify);
            var target = m.Success ? JsonSerializer.Deserialize<string>(m.Groups[1].Value) : CodexHooked(home);
            return target == null ? null : (target, SamePath(target, exe));
        }
        if (string.IsNullOrWhiteSpace(text)) return null;
        var hooks = (JsonNode.Parse(text) as JsonObject)?["hooks"] as JsonObject;
        var found = claudeHooks.Select(h => Hooks(hooks?[h.Event]).Select(x => OwnHook(x, h.Source)).FirstOrDefault(x => x != null)).ToArray();
        if (found.FirstOrDefault(f => f != null) is not { } first) return null;
        return (found.FirstOrDefault(f => f is { } x && !SamePath(x.Path, exe))?.Path ?? first.Path, found.All(f => f is { Direct: true } x && SamePath(x.Path, exe)));
    }
    /// 换了程序位置或从旧版升级后，把自己装过的提醒改到当前程序。没装过的不会新增。
    public static List<string> Repair(string home, string exe)
    {
        var done = new List<string>();
        foreach (bool claude in new[] { true, false })
            try
            {
                if (Installed(home, exe, claude) is not { Current: false }) continue;
                Install(home, exe, claude);
                if (Installed(home, exe, claude) is { Current: true }) done.Add(claude ? "Claude Code" : "Codex");
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException) { }
        return done;
    }
    public static string Install(string home, string exe, bool claude)
    {
        var folder = Path.Combine(home, claude ? ".claude" : ".codex");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, claude ? "settings.json" : "config.toml");
        var old = File.Exists(path) ? File.ReadAllText(path) : "";
        string next;
        if (claude)
        {
            var root = string.IsNullOrWhiteSpace(old) ? new JsonObject() : JsonNode.Parse(old)!.AsObject();
            var hooks = (root["hooks"] ??= new JsonObject()).AsObject();
            foreach (var (name, src) in claudeHooks)
            {
                var groups = (hooks[name] ??= new JsonArray()).AsArray();
                // 用 args 直接启动程序。写成一行命令时，没装 Git Bash 的电脑会交给 PowerShell，带引号的路径在那里运行不了。
                JsonArray Args() => new("--notify", src);
                if (Hooks(groups).FirstOrDefault(h => OwnHook(h, src) != null) is JsonObject prior)
                {
                    prior["command"] = exe; prior["args"] = Args(); prior.Remove("shell");
                }
                else groups.Add(new JsonObject { ["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = exe, ["args"] = Args(), ["timeout"] = 10 }) });
            }
            next = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
        else
        {
            var line = "notify = [" + JsonSerializer.Serialize(exe.Replace('\\', '/')) + ", \"--notify\", \"codex\"]";
            if (old.Split('\n').Any(s => s.Trim() == line)) return "Codex 已配置";
            // 旧版写入的通知命令直接换成新路径，其他工具的 notify 不动。
            var own = Regex.Match(old, OwnNotify);
            if (own.Success) next = old[..own.Index] + line + old[(own.Index + own.Length)..];
            else if (CodexHooked(home) != null || Regex.IsMatch(old, "(?m)^\\s*['\"]?notify['\"]?\\s*=")) return InstallCodexHook(folder, exe);
            else next = line + "\n" + old;
        }
        if (old == next) return "已配置";
        if (File.Exists(path)) File.Copy(path, path + "." + DateTime.UtcNow.Ticks + ".bak");
        Atomic(path, Encoding.UTF8.GetBytes(next));
        return "已写入 " + path + "\n请重新打开 AI 会话。";
    }
}
static class QueueExtensions
{
    public static bool Remember(this List<Notice> items, string key, Queue<string> recent)
    {
        if (recent.Contains(key) || items.Any(n => n.Key == key)) return false;
        recent.Enqueue(key);
        if (recent.Count > 128) recent.Dequeue();
        return true;
    }
    public static void Restore(this List<Notice> items, List<Notice> removed)
    {
        foreach (var n in removed)
            if (n.Key == null || !items.Any(a => a.Key == n.Key)) items.Add(n);
        items.Sort((a, b) => b.Time.CompareTo(a.Time));
    }
    public static void ReplaceHidden(this List<Notice> items, bool hidden)
    {
        for (int i = 0; i < items.Count; i++) items[i] = items[i] with { Hidden = hidden };
    }
}
