using System.Net;
using System.Net.Sockets;
using System.Text;

namespace HanHuaWang.Services;

/// <summary>
/// 本地 HTTP 桥接：XUnity.AutoTranslator 的 CustomTranslate 端点通过 GET /translate?from=&amp;to=&amp;text= 调用，
/// 返回纯文本译文。这样 Hook 和 OCR 共用同一套翻译引擎与缓存。
/// </summary>
public class BridgeServer : IDisposable
{
    private readonly TranslatorHub _hub;
    private readonly int _port;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;

    public int Port => _port;
    public bool IsRunning { get; private set; }
    public string? LastError { get; private set; }

    public BridgeServer(TranslatorHub hub, int port)
    {
        _hub = hub;
        _port = port;
    }

    public void Start()
    {
        if (IsRunning) return;
        try
        {
            _listener = new TcpListener(IPAddress.Loopback, _port);
            _listener.Start();
            _cts = new CancellationTokenSource();
            IsRunning = true;
            LastError = null;
            _ = AcceptLoopAsync(_cts.Token);
        }
        catch (Exception ex)
        {
            IsRunning = false;
            LastError = ex.Message;
        }
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener!.AcceptTcpClientAsync(ct);
            }
            catch
            {
                break;
            }
            _ = HandleClientAsync(client, ct);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        try
        {
            using (client)
            using (var stream = client.GetStream())
            {
                var buf = new byte[8192];
                var sb = new StringBuilder();
                while (sb.Length < 65536)
                {
                    int n = await stream.ReadAsync(buf.AsMemory(0, buf.Length), ct);
                    if (n <= 0) break;
                    sb.Append(Encoding.ASCII.GetString(buf, 0, n));
                    if (sb.ToString().Contains("\r\n\r\n")) break;
                }
                var firstLine = sb.ToString().Split('\n')[0].Trim();
                var parts = firstLine.Split(' ');
                if (parts.Length < 2) return;

                var target = parts[1];
                var path = target;
                var query = "";
                int qi = target.IndexOf('?');
                if (qi >= 0)
                {
                    path = target.Substring(0, qi);
                    query = target.Substring(qi + 1);
                }

                string statusLine = "HTTP/1.1 200 OK";
                string body;
                if (path == "/ping")
                {
                    body = "pong";
                }
                else if (path == "/translate")
                {
                    var q = ParseQuery(query);
                    q.TryGetValue("from", out var from);
                    q.TryGetValue("to", out var to);
                    q.TryGetValue("text", out var text);
                    from ??= "auto";
                    to = string.IsNullOrWhiteSpace(to) ? "zh-CN" : to;
                    text ??= "";
                    try
                    {
                        body = await _hub.TranslateAsync(text, from, to, ct);
                    }
                    catch (Exception ex)
                    {
                        statusLine = "HTTP/1.1 500 Internal Server Error";
                        body = ex.Message;
                    }
                }
                else
                {
                    statusLine = "HTTP/1.1 404 Not Found";
                    body = "not found";
                }

                var bodyBytes = Encoding.UTF8.GetBytes(body);
                var header = $"{statusLine}\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n";
                var headerBytes = Encoding.ASCII.GetBytes(header);
                await stream.WriteAsync(headerBytes, ct);
                await stream.WriteAsync(bodyBytes, ct);
                await stream.FlushAsync(ct);
            }
        }
        catch
        {
            // 客户端提前断开等情况直接忽略
        }
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(query)) return d;
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            if (eq < 0)
            {
                d[Uri.UnescapeDataString(pair)] = "";
                continue;
            }
            var k = Uri.UnescapeDataString(pair.Substring(0, eq));
            var v = Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
            d[k] = v;
        }
        return d;
    }

    public void Stop()
    {
        try
        {
            _cts?.Cancel();
            _listener?.Stop();
        }
        catch { }
        IsRunning = false;
    }

    public void Dispose() => Stop();
}
