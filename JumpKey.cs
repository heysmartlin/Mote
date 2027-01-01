using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

/// Claude 扩展有「定位到最后一条消息」的命令，但没有默认按键。在 VS Code 里给它配一个平时按不到的键，由 Mote 来按。
static class JumpKey
{
    const string Key = "ctrl+f19", Command = "claude-vscode.focusLastMessage";
    const string Entry = "    { \"key\": \"" + Key + "\", \"command\": \"" + Command + "\", \"when\": \"activeWebviewPanelId == 'claudeVSCodePanel' || claude-vscode.sideBarActive\" }";
    public static string Path => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Code", "User", "keybindings.json");
    static JsonArray? Read(string text) => JsonNode.Parse(text, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonArray;
    static bool Has(JsonArray? keys) => keys?.Any(k => k is JsonObject o && o["key"]?.ToString() == Key && o["command"]?.ToString() == Command) == true;
    public static bool Installed(string path)
    {
        try { return File.Exists(path) && Has(Read(File.ReadAllText(path))); }
        catch { return false; }
    }
    public static string Install(string path)
    {
        if (!Directory.Exists(System.IO.Path.GetDirectoryName(path))) return "没有找到 VS Code 的用户设置目录，未改动。";
        if (Installed(path)) return "回答定位已配置";
        var old = File.Exists(path) ? File.ReadAllText(path) : "";
        var next = "[\n" + Entry + "\n]\n";
        if (!string.IsNullOrWhiteSpace(old))
        {
            JsonArray? keys;
            try { keys = Read(old); } catch (JsonException) { keys = null; }
            // 只在数组开头插入一行，原有内容和注释都不动。
            var open = Regex.Match(old, @"\A(?:\s|//[^\n]*(?:\n|\z)|/\*.*?\*/)*\[", RegexOptions.Singleline);
            if (keys == null || !open.Success) return "VS Code 的 keybindings.json 格式有误，未改动。请检查 " + path;
            next = old[..open.Length] + "\n" + Entry + (keys.Count > 0 ? "," : "") + old[open.Length..];
            if (!Has(Read(next))) return "未能写入快捷键，未改动。请检查 " + path;
        }
        if (old != "") File.Copy(path, path + "." + DateTime.UtcNow.Ticks + ".bak");
        Core.Atomic(path, Encoding.UTF8.GetBytes(next));
        return "已写入 " + path + "\n\n从提醒打开 Claude 对话后，会定位到最后一条回答的开头。";
    }
}
