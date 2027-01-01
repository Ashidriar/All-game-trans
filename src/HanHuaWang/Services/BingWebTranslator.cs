using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HanHuaWang.Services;

/// <summary>
/// 必应网页翻译免费通道（cn.bing.com/translator 的 ttranslatev3 接口）：
/// 无需 Key，先从翻译页取 IG / IID / token，再提交翻译；会话参数缓存约 20 分钟。
/// 国内网络可直连，作为 MyMemory 额度用尽后的主力备用。
/// </summary>
public class BingWebTranslator : ITranslator
{
    private const string HomeUrl = "https://cn.bing.com/translator";

    private static readonly Regex RxIg = new("IG:\"([0-9A-Fa-f]+)\"", RegexOptions.Compiled);
    private static readonly Regex RxIid = new("data-iid=\"(translator\\.\\d+)\"", RegexOptions.Compiled);
    private static readonly Regex RxHelper = new("params_AbusePreventionHelper\\s*=\\s*\\[(\\d+),\"([^\"]+)\"", RegexOptions.Compiled);

    private readonly HttpClient _http;
    private readonly object _lock = new();
    private string _ig = "";
    private string _iid = "";
    private string _key = "";
    private string _token = "";
    private DateTime _expiry = DateTime.MinValue;
    private int _counter;

    public BingWebTranslator()
    {
        var handler = new HttpClientHandler
        {
            CookieContainer = new CookieContainer(),
            AutomaticDecompression = DecompressionMethods.All,
            UseCookies = true,
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        _http.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
        _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("zh-CN,zh;q=0.9,en;q=0.8");
    }

    private void ResetSession()
    {
        lock (_lock)
        {
            _ig = "";
            _iid = "";
            _key = "";
            _token = "";
            _expiry = DateTime.MinValue;
        }
    }

    private async Task EnsureSessionAsync(CancellationToken ct)
    {
        lock (_lock)
        {
            if (_token.Length > 0 && DateTime.UtcNow < _expiry) return;
        }
        string html;
        try
        {
            using var resp = await _http.GetAsync(HomeUrl, ct);
            if (!resp.IsSuccessStatusCode)
                throw new TranslationException($"必应翻译页面请求失败 ({(int)resp.StatusCode})");
            html = await resp.Content.ReadAsStringAsync(ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TranslationException("必应翻译请求超时");
        }
        catch (HttpRequestException ex)
        {
            throw new TranslationException("必应翻译连接失败：" + ex.Message);
        }

        var mIg = RxIg.Match(html);
        var mIid = RxIid.Match(html);
        var mHelper = RxHelper.Match(html);
        if (!mIg.Success || !mIid.Success || !mHelper.Success)
            throw new TranslationException("必应翻译页面解析失败");

        lock (_lock)
        {
            _ig = mIg.Groups[1].Value;
            _iid = mIid.Groups[1].Value;
            _key = mHelper.Groups[1].Value;
            _token = mHelper.Groups[2].Value;
            _counter = 0;
            _expiry = DateTime.UtcNow.AddMinutes(20);
        }
    }

    private async Task<string> TranslateChunkAsync(string chunk, string src, string dst, CancellationToken ct)
    {
        await EnsureSessionAsync(ct);

        string ig, iid, key, token;
        int n;
        lock (_lock)
        {
            ig = _ig;
            iid = _iid;
            key = _key;
            token = _token;
            n = ++_counter;
        }

        var url = $"https://cn.bing.com/ttranslatev3?isVertical=1&&IG={ig}&IID={iid}.{n}";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Referrer = new Uri(HomeUrl);
        req.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["fromLang"] = MapLang(src),
            ["to"] = MapLang(dst),
            ["text"] = chunk,
            ["token"] = token,
            ["key"] = key,
        });

        string body;
        int code;
        try
        {
            using var resp = await _http.SendAsync(req, ct);
            code = (int)resp.StatusCode;
            body = await resp.Content.ReadAsStringAsync(ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TranslationException("必应翻译请求超时");
        }
        catch (HttpRequestException ex)
        {
            throw new TranslationException("必应翻译连接失败：" + ex.Message);
        }

        if (code == 429)
            throw new QuotaExhaustedException("必应翻译请求过多");
        if (code < 200 || code >= 300)
        {
            ResetSession();
            throw new TranslationException($"必应翻译请求失败 ({code})");
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
            {
                ResetSession();
                throw new TranslationException("必应翻译返回异常");
            }
            var tr = root[0].GetProperty("translations")[0].GetProperty("text").GetString() ?? "";
            if (string.IsNullOrWhiteSpace(tr)) throw new TranslationException("必应翻译返回空结果");
            return tr;
        }
        catch (JsonException)
        {
            ResetSession();
            throw new TranslationException("必应翻译返回异常");
        }
    }

    private static string MapLang(string code) => code switch
    {
        "zh-CN" => "zh-Hans",
        "zh-TW" => "zh-Hant",
        _ => code,
    };

    public async Task<string> TranslateAsync(string text, string from, string to, CancellationToken ct = default)
    {
        var src = LangUtil.MapFrom(from);
        if (src == "auto") src = LangUtil.Detect(text);
        var dst = LangUtil.MapTo(to);
        if (src == dst) return text;

        var results = new List<string>();
        foreach (var chunk in TextChunks.Split(text, 900))
        {
            if (string.IsNullOrWhiteSpace(chunk))
            {
                results.Add(chunk);
                continue;
            }
            results.Add(await TranslateChunkAsync(chunk, src, dst, ct));
        }
        return string.Join("", results);
    }
}
