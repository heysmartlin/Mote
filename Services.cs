using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

record ToolOptions
{
    public bool Selection { get; init; }
    public string Ignore { get; init; } = "";
    public static string[] Engines => ["DeepL", "Google"];
    // Normalize retired choices as older settings are loaded. No request is sent on load.
    public string Engine { get; init => field = Engines.Contains(value) ? value : "Google"; } = "Google";
    public string Language { get; init; } = "ZH-HANS";
    public string Key { get; init; } = "";
    public string AppId { get; init; } = "";
    public string ApiKey { get; init; } = "";
    public string Secret { get; init; } = "";
    public string Shortcut { get; init; } = "4";
    public bool Excluded(string app) =>
        new[] { "1Password", "Bitwarden", "KeePass", "KeePassXC", "Dashlane", "LastPass", "Enpass", "Keeper", "Couchpad", "Mote", "ProtonPass", "KeePassX" }
        .Concat(Ignore.Split([',', '，', ';', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
        .Select(x => x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? x[..^4] : x))
        .Contains(app, StringComparer.OrdinalIgnoreCase);
}

static class Services
{
    static readonly HttpClient web = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    { Timeout = TimeSpan.FromSeconds(25), MaxResponseContentBufferSize = 4_000_000 };
    public static string Merge(string text)
    {
        var result = new StringBuilder();
        foreach (var s in text.Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (result.Length > 0 && result[^1] < 128 && result[^1] != '-' && s[0] < 128 && !",.;:!?)]}".Contains(s[0])) result.Append(' ');
            result.Append(s);
        }
        return result.ToString();
    }
    public static HttpRequestMessage Translation(string text, ToolOptions o)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("没有可翻译的文字。");
        if (o.Engine == "Google")
        {
            if (text.Length > 5000) throw new InvalidOperationException("请分段翻译，每次最多 5000 字符。");
            var lang = o.Language switch { "ZH-HANT" => "zh-TW", "ZH-HANS" => "zh-CN", _ => "en" };
            return new(HttpMethod.Get, "https://translate.google.com/translate_a/single?client=gtx&sl=auto&dt=bd&dt=t&dt=rm&ie=UTF-8&oe=UTF-8&tl=" + lang + "&hl=" + lang + "&q=" + Uri.EscapeDataString(text));
        }
        if (o.Engine != "DeepL" || string.IsNullOrWhiteSpace(o.Key)) throw new InvalidOperationException("请先在工具设置中填写 DeepL 密钥。");
        string host = o.Key.EndsWith(":fx") ? "api-free.deepl.com" : "api.deepl.com";
        var body = JsonSerializer.SerializeToUtf8Bytes(new { text = new[] { text }, target_lang = o.Language });
        if (body.Length > 128 * 1024) throw new InvalidOperationException("请分段翻译。");
        var req = Post(host + "/v2/translate", body);
        req.Headers.Add("Authorization", "DeepL-Auth-Key " + o.Key);
        return req;
    }
    static HttpRequestMessage Post(string endpoint, byte[] body)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "https://" + endpoint) { Content = new ByteArrayContent(body) };
        req.Content.Headers.ContentType = new("application/json");
        return req;
    }
    public static HttpRequestMessage Formula(byte[] bytes, ToolOptions o, DateTimeOffset now)
    {
        if (bytes.Length is 0 or > 3000000) throw new InvalidOperationException("图片过大或为空，请重新框选。");
        if (new[] { o.AppId, o.ApiKey, o.Secret }.Any(x => x.Length == 0 || x.Any(char.IsWhiteSpace)))
            throw new InvalidOperationException("请在工具设置中填写讯飞三项凭据。");
        const string host = "rest-api.xfyun.cn";
        var body = JsonSerializer.SerializeToUtf8Bytes(new { common = new { app_id = o.AppId }, business = new { ent = "teach-photo-print", aue = "raw" }, data = new { image = bytes } });
        var digest = "SHA-256=" + Convert.ToBase64String(SHA256.HashData(body));
        var origin = $"host: {host}\ndate: {now.UtcDateTime:R}\nPOST /v2/itr HTTP/1.1\ndigest: {digest}";
        var sig = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(o.Secret), Encoding.UTF8.GetBytes(origin)));
        var req = Post(host + "/v2/itr", body);
        req.Headers.Date = now.ToUniversalTime();
        req.Headers.Add("Digest", digest);
        req.Headers.TryAddWithoutValidation("Accept", "application/json,version=1.0");
        req.Headers.TryAddWithoutValidation("Authorization", $"api_key=\"{o.ApiKey}\", algorithm=\"hmac-sha256\", headers=\"host date request-line digest\", signature=\"{sig}\"");
        return req;
    }
    public static string Decode(string engine, string json)
    {
        var root = JsonNode.Parse(json);
        string? output = null;
        if (engine == "Google" && root is JsonArray { Count: > 0 } a && a[0] is JsonArray rows)
        {
            var parts = new List<string>();
            var value = string.Concat(rows.OfType<JsonArray>().Where(r => r.Count > 0).Select(r => r[0]?.GetValue<string>())).Trim();
            if (value != "") parts.Add(value);
            if (a.Count > 1 && a[1] is JsonArray dict)
                foreach (var r in dict.OfType<JsonArray>())
                    if (r.Count > 1 && r[1] is JsonArray { Count: > 0 } terms) parts.Add((r[0] + "  " + string.Join("、", terms.Select(t => t?.ToString()))).Trim());
            output = string.Join("\n", parts);
        }
        if (engine == "DeepL" && root?["translations"] is JsonArray { Count: > 0 } results) output = results[0]?["text"]?.ToString();
        if (engine == "讯飞")
        {
            if (int.TryParse(root?["code"]?.ToString(), out var code) && code != 0)
                throw new InvalidDataException($"讯飞错误 {code}，请检查图片、密钥、权限及配额。");
            if (root?["data"]?["region"] is JsonArray regions)
                output = string.Join("\n", regions.Select(r => r?["recog"]?["content"]?.ToString()?.Replace("ifly-latex-begin", "").Replace("ifly-latex-end", "").Trim()).Where(s => !string.IsNullOrEmpty(s)));
        }
        return string.IsNullOrWhiteSpace(output) ? throw new InvalidDataException(engine + " 未返回有效结果。") : output;
    }
    public static string Failure(string engine, int status) => (engine, status) switch
    {
        ("DeepL", 401 or 403) => "DeepL 密钥无效或已停用，请在工具设置中更新。",
        ("DeepL", 456) => "DeepL 翻译额度已用完。",
        ("DeepL" or "Google", 413 or 414) => "文字过长，请分段翻译。",
        ("DeepL", 429) => "DeepL 请求频繁，请稍后再试。",
        ("Google", 429) => "Google 暂时限制了请求（429）。请稍后再试，或在工具设置中切换引擎。",
        _ => $"{engine} 请求失败（HTTP {status}），请检查服务、密钥或配额。"
    };
    public static async Task<string> Send(HttpRequestMessage req, string engine, CancellationToken ct)
    {
        using (req)
            try
            {
                using var res = await web.SendAsync(req, ct);
                if (!res.IsSuccessStatusCode) throw new InvalidDataException(Failure(engine, (int)res.StatusCode));
                return Decode(engine, await res.Content.ReadAsStringAsync(ct));
            }
            catch (InvalidDataException) { throw; }
            catch (Exception) when (!ct.IsCancellationRequested) { throw new IOException("无法取得 " + engine + " 结果，请检查网络或稍后重试。"); }
    }
}
