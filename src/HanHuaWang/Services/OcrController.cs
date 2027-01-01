using System.Diagnostics;
using System.Drawing;
using System.Windows;
using System.Windows.Threading;
using WColor = System.Windows.Media.Color;
using HanHuaWang.Models;
using HanHuaWang.Windows;

namespace HanHuaWang.Services;

public class OcrController
{
    private readonly Dispatcher _dispatcher;
    private readonly TranslatorHub _hub;
    private readonly Func<AppConfig> _cfg;
    private OcrOverlayWindow? _overlay;
    private CancellationTokenSource? _cts;
    private string _languageTag = "en-US";
    private string _targetTag = "zh-CN";

    public Rectangle? RegionPx { get; private set; }
    public bool Paused { get; set; }
    public bool IsRunning => _cts != null && !_cts.IsCancellationRequested;

    public event Action<string>? StatusChanged;
    public event Action<Rect>? BubbleBoundsChanged;

    public OcrController(Dispatcher dispatcher, TranslatorHub hub, Func<AppConfig> cfg)
    {
        _dispatcher = dispatcher;
        _hub = hub;
        _cfg = cfg;
    }

    public void Start(Rectangle regionPx, string languageTag, string targetTag = "zh-CN")
    {
        Stop();
        RegionPx = regionPx;
        _languageTag = languageTag;
        _targetTag = targetTag;
        Paused = false;

        var cfg = _cfg();
        var scale = GetDpiScale();
        double rLeft = regionPx.X / scale;
        double rTop = regionPx.Y / scale;
        double rW = regionPx.Width / scale;
        double rH = regionPx.Height / scale;
        double sw = SystemParameters.PrimaryScreenWidth;
        double sh = SystemParameters.PrimaryScreenHeight;

        double w = Math.Max(rW, 240);
        if (rLeft + w > sw - 8) w = Math.Max(180, sw - 8 - rLeft);
        double left = Math.Min(rLeft, Math.Max(8, sw - w - 8));
        double h = Math.Clamp(rH, 56, 220);
        double belowTop = rTop + rH + 8;
        double top = belowTop + h <= sh - 8 ? belowTop : Math.Max(8, rTop - h - 8);

        // 用户手动设定的宽高（滑块/拖拽）优先
        if (cfg.OcrBubbleWidth >= 120) w = cfg.OcrBubbleWidth;
        if (cfg.OcrBubbleHeight >= 48) h = cfg.OcrBubbleHeight;

        // 自定义气泡位置（用户拖动保存过）
        if (cfg.OcrBubbleCustom &&
            cfg.OcrBubbleLeft >= -w && cfg.OcrBubbleLeft < sw - 40 &&
            cfg.OcrBubbleTop >= -h && cfg.OcrBubbleTop < sh - 30)
        {
            left = cfg.OcrBubbleLeft;
            top = cfg.OcrBubbleTop;
        }

        // 译文气泡放在框选区域外侧：避免覆盖原文后 OCR 把译文又识别一遍
        var overlay = new OcrOverlayWindow
        {
            Left = left,
            Top = top,
            Width = w,
            Height = h,
        };
        _overlay = overlay;
        overlay.ApplyAppearance(
            ColorUtil.Parse(cfg.OcrBubbleBg, WColor.FromRgb(0xFF, 0xFC, 0xF6)),
            Math.Clamp(cfg.OcrBubbleOpacity, 0.3, 1.0),
            ColorUtil.Parse(cfg.OcrBubbleFg, WColor.FromRgb(0x2B, 0x21, 0x17)),
            cfg.OcrBubbleFontSize);
        overlay.BoundsChanged = rect =>
        {
            _dispatcher.BeginInvoke(new Action(() => BubbleBoundsChanged?.Invoke(rect)));
        };

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(() => LoopAsync(ct));
        overlay.SetInteractive(!cfg.OcrBubbleLocked);
        StatusChanged?.Invoke("翻译中 · 等待画面文字");
    }

    public void RefreshAppearance()
    {
        var cfg = _cfg();
        try
        {
            _dispatcher.Invoke(() => _overlay?.ApplyAppearance(
                ColorUtil.Parse(cfg.OcrBubbleBg, WColor.FromRgb(0xFF, 0xFC, 0xF6)),
                Math.Clamp(cfg.OcrBubbleOpacity, 0.3, 1.0),
                ColorUtil.Parse(cfg.OcrBubbleFg, WColor.FromRgb(0x2B, 0x21, 0x17)),
                cfg.OcrBubbleFontSize));
        }
        catch { }
    }

    public void SetBubbleLocked(bool locked)
    {
        try
        {
            _dispatcher.Invoke(() => _overlay?.SetInteractive(!locked));
        }
        catch { }
    }

    public void Stop()
    {
        try
        {
            _cts?.Cancel();
        }
        catch { }
        _cts = null;
        RegionPx = null;
        var overlay = _overlay;
        _overlay = null;
        if (overlay != null)
        {
            try
            {
                _dispatcher.Invoke(() =>
                {
                    try { overlay.Close(); } catch { }
                });
            }
            catch { }
        }
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        string? lastText = null;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (Paused)
                {
                    await Task.Delay(200, ct);
                    continue;
                }
                var rect = RegionPx;
                if (rect == null) break;

                string? text = await OcrService.RecognizeAsync(rect.Value, _languageTag);
                ct.ThrowIfCancellationRequested();

                if (string.IsNullOrWhiteSpace(text))
                {
                    if (lastText != null)
                    {
                        lastText = null;
                        UpdateOverlay(null);
                        StatusChanged?.Invoke("翻译中 · 画面中未识别到文字");
                    }
                }
                else if (text != lastText)
                {
                    lastText = text;
                    var from = LangUtil.MapFrom(_languageTag);
                    var to = LangUtil.MapTo(_targetTag);
                    if (from == to)
                    {
                        // 原文语言和译文语言一样时不再“翻译”，否则气泡里只会原样回显
                        UpdateOverlay(Loc.T("原文与译文语言相同，已跳过翻译"));
                        StatusChanged?.Invoke("原文与译文语言相同，请在上方切换译文语言");
                        await Task.Delay(650, ct);
                        continue;
                    }
                    try
                    {
                        var translated = await _hub.TranslateAsync(text, from, to, ct);
                        ct.ThrowIfCancellationRequested();
                        UpdateOverlay(translated);
                        StatusChanged?.Invoke("翻译中 · 已更新译文");
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        UpdateOverlay(Loc.T("翻译失败：") + ex.Message, true);
                        StatusChanged?.Invoke("翻译失败：" + ex.Message);
                    }
                }

                await Task.Delay(650, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke("OCR 异常：" + ex.Message);
                try
                {
                    await Task.Delay(1200, ct);
                }
                catch
                {
                    break;
                }
            }
        }
    }

    private void UpdateOverlay(string? text, bool error = false)
    {
        try
        {
            _dispatcher.Invoke(() => _overlay?.SetContent(text, error));
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke("覆盖层异常：" + ex.Message);
        }
    }

    private static double GetDpiScale()
    {
        try
        {
            uint dpi = GetDpiForSystem();
            if (dpi >= 96) return dpi / 96.0;
        }
        catch { }
        using var g = Graphics.FromHwnd(IntPtr.Zero);
        return g.DpiX / 96.0;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();
}
