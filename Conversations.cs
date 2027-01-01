using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

static class Conversations
{
    public static string? Identity(bool codex, string session) =>
        Guid.TryParseExact(session, "D", out var id) ? Core.Digest(codex ? "codex" : "claude", id.ToString("D")) : null;
    public static string Root(bool codex) => Path.Combine(
        Environment.GetEnvironmentVariable(codex ? "CODEX_HOME" : "CLAUDE_CONFIG_DIR")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), codex ? ".codex" : ".claude"),
        codex ? "sessions" : "projects");
    public static (string Path, string Id)? Find(string root, bool codex, string digest)
    {
        if (!Directory.Exists(root)) return null;
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MaxRecursionDepth = codex ? 3 : 1,
            IgnoreInaccessible = true,
            // 会话目录可能是指向其他盘的联接，不能跳过。深度有上限，不会循环。
            AttributesToSkip = FileAttributes.Hidden
        };
        foreach (var file in Directory.EnumerateFiles(root, codex ? "rollout-*.jsonl" : "*.jsonl", options))
        {
            var stem = Path.GetFileNameWithoutExtension(file);
            if (stem.Length < 36) continue;
            var id = (codex ? stem[^36..] : stem).ToLowerInvariant();
            if (Identity(codex, id) == digest) return (file, id);
        }
        return null;
    }
    /// 标题压成一行，最多 80 个字。
    public static string? Clean(string? title)
    {
        title = Regex.Replace(title ?? "", @"[\s\p{Cc}]+", " ").Trim();
        return title == "" ? null : string.Concat(title.EnumerateRunes().Take(80));
    }
    /// Codex 把对话标题记在 session_index.jsonl 里，改名时在末尾再加一行，以最后一行为准。
    public static string? CodexTitle(string session)
    {
        string? title = null;
        try
        {
            using var f = File.Open(Path.Combine(Path.GetDirectoryName(Root(true))!, "session_index.jsonl"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(f);
            while (reader.ReadLine() is { } line)
                if (line.Contains(session) && JsonNode.Parse(line) is JsonObject row && row["id"]?.ToString() == session)
                    title = Clean(row["thread_name"]?.ToString()) ?? title;
        }
        catch { }
        return title;
    }
    /// Claude 会话所属的文件夹，扩展只在打开了这个文件夹的窗口里找得到它。
    /// 以会话目录名为准：从别处并入的会话，记录里的文件夹对不上，返回 null。
    public static string? Folder(string path)
    {
        try
        {
            var owner = Path.GetFileName(Path.GetDirectoryName(path));
            using var f = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(f);
            for (int i = 0; i < 200 && reader.ReadLine() is { } line; i++)
                if (line.Contains("\"cwd\"") && JsonNode.Parse(line)?["cwd"]?.ToString() is { Length: > 0 } cwd)
                    return string.Equals(Regex.Replace(cwd, "[^a-zA-Z0-9]", "-"), owner, StringComparison.OrdinalIgnoreCase)
                        && !cwd.StartsWith(@"\\") && Directory.Exists(cwd) ? cwd : null;
        }
        catch { }
        return null;
    }
    /// Claude 扩展给每个 VS Code 窗口留一条记录，文件名是端口号，写着窗口打开的文件夹，关窗口就删。
    /// 异常退出会留下旧记录，所以只认端口还开着的。没打开文件夹的窗口记作 null。
    public static List<string?> Windows(string root, ICollection<int> ports)
    {
        var windows = new List<string?>();
        if (!Directory.Exists(root)) return windows;
        foreach (var file in Directory.EnumerateFiles(root, "*.lock"))
            try
            {
                if (int.TryParse(Path.GetFileNameWithoutExtension(file), out int port) && ports.Contains(port) &&
                    JsonNode.Parse(File.ReadAllText(file)) is JsonObject row && row["ideName"]?.ToString() == "Visual Studio Code" &&
                    row["workspaceFolders"] is JsonArray folders) windows.Add(folders.FirstOrDefault()?.ToString());
            }
            catch { }
        return windows;
    }
    public enum Route { Stay, Bare, Folder }
    /// 扩展只找窗口第一个文件夹里的会话，没打开文件夹的窗口找用户目录里的。
    /// 每个窗口都找得到就不用切换；否则切到找得到的窗口，一个都没有才新开。
    public static Route Choose(string folder, string home, IReadOnlyCollection<string?> windows)
    {
        bool Finds(string? window) => string.Equals(Path.TrimEndingDirectorySeparator(window ?? home),
            Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase);
        if (windows.All(Finds)) return Route.Stay;
        return windows.Contains(null) && Finds(null) && !windows.Any(w => w != null && Finds(w)) ? Route.Bare : Route.Folder;
    }
    /// VS Code 的窗口标题带文件夹名，都不带的就是没打开文件夹的窗口。
    public static bool Bare(string title, IEnumerable<string?> windows) =>
        !title.Split(" - ").Intersect(windows.OfType<string>().Select(w => Path.GetFileName(Path.TrimEndingDirectorySeparator(w))), StringComparer.OrdinalIgnoreCase).Any();
    /// 看记录的第一行，确认是用户自己的 Codex 对话，不是后台线程。
    static bool UserThread(byte[] start, string thread)
    {
        var end = Array.IndexOf(start, (byte)10);
        if (end < 0) return false;
        var head = JsonNode.Parse(start.AsSpan(0, end));
        return head?["type"]?.ToString() == "session_meta" && head["payload"] is JsonObject meta &&
            meta["id"]?.ToString() == thread && meta["source"] is not JsonObject &&
            (!meta.ContainsKey("thread_source") || meta["thread_source"]?.ToString() == "user");
    }
    public static bool UserThread(string path, string thread)
    {
        try
        {
            using var f = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[Math.Min(1 << 20, f.Length)];
            f.ReadExactly(buffer);
            return UserThread(buffer, thread);
        }
        catch { return false; }
    }
    public static bool Complete(string path, string thread, string turn)
    {
        try
        {
            using var f = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[Math.Min(1 << 20, f.Length)];
            f.ReadExactly(buffer);
            if (!UserThread(buffer, thread)) return false;
            f.Position = f.Length - buffer.Length;
            f.ReadExactly(buffer);
            string? answer = null;
            foreach (var line in Encoding.UTF8.GetString(buffer).Split('\n', StringSplitOptions.RemoveEmptyEntries).Reverse())
            {
                var row = JsonNode.Parse(line);
                if (row?["payload"] is not JsonObject p) return false;
                var kind = p["type"]?.ToString();
                if (row["type"]?.ToString() == "event_msg")
                {
                    if (kind is "task_started" or "turn_aborted" or "user_message" or "turn_failed") return false;
                    if (kind != "task_complete") continue;
                    if (answer != null || p["turn_id"]?.ToString() != turn ||
                       (p.ContainsKey("root_turn_id") && p["root_turn_id"]?.ToString() != turn)) return false;
                    answer = p["last_agent_message"]?.GetValue<string>();
                    if (string.IsNullOrWhiteSpace(answer)) return false;
                }
                if (row["type"]?.ToString() == "response_item")
                    return answer != null && kind == "message" && p["role"]?.ToString() == "assistant" && p["phase"]?.ToString() == "final_answer"
                        && p["content"] is JsonArray blocks && blocks.All(b => b?["type"]?.ToString() == "output_text")
                        && string.Concat(blocks.Select(b => b?["text"]?.GetValue<string>())) == answer;
            }
        }
        catch { return false; }
        return false;
    }
    public static bool Verify(string input, string? digest)
    {
        if (digest == null) return false;
        var data = JsonNode.Parse(input);
        // Codex 等钩子退出后才写完成记录，在钩子里等它只会等到超时。钩子触发就表示这一轮已结束。
        if (data?["hook_event_name"] != null) return Find(Root(true), true, digest) is { } own && UserThread(own.Path, own.Id);
        var turn = data?["turn-id"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(turn)) return false;
        (string Path, string Id)? record = null;
        for (int i = 0; i <= 10; i++)
        {
            if (i != 0) Thread.Sleep(250);
            record ??= Find(Root(true), true, digest);
            if (record is { } r && Complete(r.Path, r.Id, turn)) return true;
        }
        return false;
    }
}
