using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using HanHuaWang.Models;

namespace HanHuaWang.Services;

public class TranslationException : Exception
{
    public TranslationException(string message) : base(message) { }
}

/// <summary>服务端当日免费额度已耗尽（需要等到重置时间）。</summary>
public class QuotaExhaustedException : TranslationException
{
    public QuotaExhaustedException(string message) : base(message) { }
}

public interface ITranslator
{
    Task<string> TranslateAsync(string text, string from, string to, CancellationToken ct = default);
}

public static class LangUtil
{
    /// <summary>语言启发式识别（用于免费接口不支持 auto 的场景）。</summary>
    public static string Detect(string text)
    {
        foreach (var ch in text)
        {
            if (ch >= 0x3040 && ch <= 0x30FF) return "ja";
            if (ch >= 0xAC00 && ch <= 0xD7AF) return "ko";
            if (ch >= 0x0400 && ch <= 0x04FF) return "ru";
            if (ch >= 0x4E00 && ch <= 0x9FFF) return "zh-CN";
        }
        return "en";
    }

    public static string MapFrom(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag) || tag.Equals("auto", StringComparison.OrdinalIgnoreCase)) return "auto";
        var t = tag.Replace('_', '-');
        var lower = t.ToLowerInvariant();
        if (lower.StartsWith("zh"))
        {
            if (lower.Contains("hant") || lower.Contains("-tw") || lower.Contains("-hk") || lower.Contains("-mo")) return "zh-TW";
            return "zh-CN";
        }
        if (lower.StartsWith("en")) return "en";
        if (lower.StartsWith("ja")) return "ja";
        if (lower.StartsWith("ko")) return "ko";
        if (lower.StartsWith("ru")) return "ru";
        return lower.Split('-')[0];
    }

    public static string MapTo(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return "zh-CN";
        return MapFrom(tag);
    }

    /// <summary>可选的译文语言。想加别的语种，在这里补一行即可（代码沿用 MyMemory 的语言代码）。</summary>
    public static readonly (string Code, string Zh, string En)[] Targets =
    {
        ("zh-CN", "简体中文", "Simplified Chinese"),
        ("zh-TW", "繁体中文", "Traditional Chinese"),
        ("en", "英语", "English"),
        ("ja", "日语", "Japanese"),
        ("ko", "韩语", "Korean"),
        ("ru", "俄语", "Russian"),
        ("fr", "法语", "French"),
        ("de", "德语", "German"),
        ("es", "西班牙语", "Spanish"),
        ("pt", "葡萄牙语", "Portuguese"),
        ("it", "意大利语", "Italian"),
        ("th", "泰语", "Thai"),
        ("vi", "越南语", "Vietnamese"),
        ("tr", "土耳其语", "Turkish"),
        ("ar", "阿拉伯语", "Arabic"),
        ("pl", "波兰语", "Polish"),
    };

    /// <summary>语言代码转成提示词里可读的中文名。</summary>
    public static string NameOf(string? code)
    {
        var c = MapTo(code);
        foreach (var t in Targets)
            if (string.Equals(t.Code, c, StringComparison.OrdinalIgnoreCase)) return t.Zh;
        return c;
    }
}

internal static class TextChunks
{
    public static List<string> Split(string text, int max)
    {
        var list = new List<string>();
        if (text.Length <= max)
        {
            list.Add(text);
            return list;
        }
        int i = 0;
        char[] cuts = { '\n', '。', '.', '!', '?', '！', '？', ';', '；' };
        while (i < text.Length)
        {
            int len = Math.Min(max, text.Length - i);
            if (i + len < text.Length)
            {
                int cut = text.LastIndexOfAny(cuts, i + len - 1, len);
                if (cut > i + 20) len = cut - i + 1;
            }
            list.Add(text.Substring(i, len));
            i += len;
        }
        return list;
    }
}

public class MyMemoryTranslator : ITranslator
{
    private static readonly HttpClient Http = CreateClient();
    private readonly Func<string> _email;

    public MyMemoryTranslator(Func<string>? email = null)
    {
        _email = email ?? (() => "");
    }

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) HanHuaWang/1.0");
        return c;
    }

    public async Task<string> TranslateAsync(string text, string from, string to, CancellationToken ct = default)
    {
        var src = LangUtil.MapFrom(from);
        if (src == "auto") src = LangUtil.Detect(text);
        var dst = LangUtil.MapTo(to);
        if (src == dst) return text;

        var results = new List<string>();
        foreach (var chunk in TextChunks.Split(text, 450))
        {
            if (string.IsNullOrWhiteSpace(chunk))
            {
                results.Add(chunk);
                continue;
            }
            var url = "https://api.mymemory.translated.net/get?q=" + Uri.EscapeDataString(chunk)
                      + "&langpair=" + Uri.EscapeDataString(src + "|" + dst);
            var email = (_email() ?? "").Trim();
            if (email.Contains('@'))
                url += "&de=" + Uri.EscapeDataString(email);
            string json;
            try
            {
                using var resp = await Http.GetAsync(url, ct);
                json = await resp.Content.ReadAsStringAsync(ct);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TranslationException("免费翻译服务请求超时，请检查网络");
            }
            catch (HttpRequestException ex)
            {
                throw new TranslationException("免费翻译服务连接失败：" + ex.Message);
            }

            string translated = "";
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                // quotaFinished 表示当前出口 IP 的当日额度已耗尽（换邮箱不会重置）
                if (root.TryGetProperty("quotaFinished", out var qf) && qf.ValueKind == JsonValueKind.True)
                    throw new QuotaExhaustedException("MyMemory 今日额度已用完");

                int status = 0;
                if (root.TryGetProperty("responseStatus", out var rs))
                {
                    if (rs.ValueKind == JsonValueKind.Number) status = rs.GetInt32();
                    else int.TryParse(rs.ToString(), out status);
                }
                if (root.TryGetProperty("responseData", out var rd) && rd.TryGetProperty("translatedText", out var tt))
                    translated = tt.GetString() ?? "";

                if (status != 200 || string.IsNullOrWhiteSpace(translated) ||
                    translated.StartsWith("MYMEMORY WARNING", StringComparison.OrdinalIgnoreCase))
                {
                    if (status == 429 || status == 403)
                        throw new QuotaExhaustedException("MyMemory 今日额度已用完");
                    var detail = string.IsNullOrWhiteSpace(translated) ? "" : "：" + Shorten(WebUtility.HtmlDecode(translated), 60);
                    throw new TranslationException("免费翻译服务暂时不可用" + detail);
                }
            }
            catch (JsonException)
            {
                throw new TranslationException("免费翻译服务返回异常");
            }

            results.Add(WebUtility.HtmlDecode(translated));
        }
        return string.Join("", results);
    }

    private static string Shorten(string s, int max) => s.Length <= max ? s : s.Substring(0, max) + "…";
}

/// <summary>Google 翻译免费接口（gtx）：无需 Key，部分地区网络不可直连，作为最后备用。</summary>
public class GoogleFreeTranslator : ITranslator
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        return c;
    }

    public async Task<string> TranslateAsync(string text, string from, string to, CancellationToken ct = default)
    {
        var src = LangUtil.MapFrom(from);
        if (src == "auto") src = LangUtil.Detect(text);
        var dst = LangUtil.MapTo(to);
        if (src == dst) return text;

        var results = new List<string>();
        foreach (var chunk in TextChunks.Split(text, 1500))
        {
            if (string.IsNullOrWhiteSpace(chunk))
            {
                results.Add(chunk);
                continue;
            }
            var url = "https://translate.googleapis.com/translate_a/single?client=gtx"
                      + "&sl=" + Uri.EscapeDataString(src)
                      + "&tl=" + Uri.EscapeDataString(dst)
                      + "&dt=t&q=" + Uri.EscapeDataString(chunk);
            string json;
            try
            {
                using var resp = await Http.GetAsync(url, ct);
                if ((int)resp.StatusCode == 429) throw new QuotaExhaustedException("Google 翻译请求过多");
                if (!resp.IsSuccessStatusCode) throw new TranslationException($"Google 翻译请求失败 ({(int)resp.StatusCode})");
                json = await resp.Content.ReadAsStringAsync(ct);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TranslationException("Google 翻译请求超时");
            }
            catch (HttpRequestException ex)
            {
                throw new TranslationException("Google 翻译连接失败：" + ex.Message);
            }
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
                    throw new TranslationException("Google 翻译返回异常");
                var sb = new StringBuilder();
                foreach (var seg in root[0].EnumerateArray())
                {
                    if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
                        sb.Append(seg[0].GetString());
                }
                if (sb.Length == 0) throw new TranslationException("Google 翻译返回空结果");
                results.Add(sb.ToString());
            }
            catch (JsonException)
            {
                throw new TranslationException("Google 翻译返回异常");
            }
        }
        return string.Join("", results);
    }
}

/// <summary>
/// 免费翻译链：MyMemory → 必应（网页接口）→ Google。
/// MyMemory 的额度按出口 IP 统计（换邮箱不会重置），某家额度用尽或故障时自动切换下一家并冷却一段时间。
/// </summary>
public class FreeTranslatorChain : ITranslator
{
    public const string MyMemoryName = "MyMemory";
    public const string BingName = "必应";
    public const string GoogleName = "Google";

    private readonly (string Name, ITranslator Engine)[] _engines;
    private readonly Dictionary<string, DateTime> _cooldown = new();
    private readonly object _lock = new();
    private int _preferred;

    public FreeTranslatorChain(Func<string> email)
    {
        _engines = new[]
        {
            (MyMemoryName, (ITranslator)new MyMemoryTranslator(email)),
            (BingName, new BingWebTranslator()),
            (GoogleName, new GoogleFreeTranslator()),
        };
    }

    public string ActiveName
    {
        get
        {
            lock (_lock) return _engines[_preferred].Name;
        }
    }

    private static DateTime NextUtcDay(DateTime utcNow) => utcNow.Date.AddDays(1);

    public async Task<string> TranslateAsync(string text, string from, string to, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        var now = DateTime.UtcNow;
        int start;
        lock (_lock) start = _preferred;
        bool anyQuota = false;
        string? lastError = null;

        for (int i = 0; i < _engines.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            int idx = (start + i) % _engines.Length;
            var (name, engine) = _engines[idx];

            lock (_lock)
            {
                if (_cooldown.TryGetValue(name, out var until) && until > now) continue;
            }

            try
            {
                var result = await engine.TranslateAsync(text, from, to, ct);
                lock (_lock)
                {
                    _preferred = idx;
                    _cooldown.Remove(name);
                }
                return result;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (QuotaExhaustedException)
            {
                anyQuota = true;
                lock (_lock) _cooldown[name] = NextUtcDay(now);
            }
            catch (TranslationException ex)
            {
                lastError = ex.Message;
                lock (_lock) _cooldown[name] = now.AddMinutes(3);
            }
            catch (Exception)
            {
                lock (_lock) _cooldown[name] = now.AddMinutes(3);
            }
        }

        if (anyQuota)
            throw new TranslationException("免费翻译今日额度已用完，请明天再试，或更换网络出口 IP");
        if (lastError != null)
            throw new TranslationException(lastError);
        throw new TranslationException("免费翻译服务暂时不可用");
    }
}

public class TranslatorHub
{
    private readonly FreeTranslatorChain _chain;
    private readonly Dictionary<string, string> _cache = new();
    private readonly object _lock = new();

    public TranslatorHub(Func<AppConfig> cfg)
    {
        _chain = new FreeTranslatorChain(() => cfg().MyMemoryEmail);
    }

    public string CurrentName => "免费在线 · " + _chain.ActiveName;

    public async Task<string> TranslateAsync(string text, string from, string to, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        var key = from + "|" + to + "|" + text;
        lock (_lock)
        {
            if (_cache.TryGetValue(key, out var cached)) return cached;
        }

        var result = await _chain.TranslateAsync(text, from, to, ct);

        lock (_lock)
        {
            if (_cache.Count > 3000) _cache.Clear();
            _cache[key] = result;
        }
        return result;
    }
}
