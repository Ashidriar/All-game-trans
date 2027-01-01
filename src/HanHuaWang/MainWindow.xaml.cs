using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HanHuaWang.Models;
using HanHuaWang.Services;
using HanHuaWang.Windows;
using Microsoft.Win32;

namespace HanHuaWang;

public class RecentItem
{
    public string Name { get; set; } = "";
    public string Dir { get; set; } = "";
    public string EngineLabel { get; set; } = "";
    public string ExePath { get; set; } = "";
}

public partial class MainWindow : Window
{
    private GameInfo? _game;
    private readonly OcrController _ocr;
    private bool _loading = true;
    private string _lastOcrStatusRaw = "未框选区域";

    public MainWindow()
    {
        InitializeComponent();

        _ocr = new OcrController(Dispatcher, App.Translator, () => App.Config);
        _ocr.StatusChanged += msg => Dispatcher.BeginInvoke(new Action(() =>
        {
            _lastOcrStatusRaw = msg;
            OcrStatus.Text = Loc.T(msg);
        }));
        _ocr.BubbleBoundsChanged += rect =>
        {
            if (_loading) return;
            App.Config.OcrBubbleCustom = true;
            App.Config.OcrBubbleLeft = Math.Round(rect.X);
            App.Config.OcrBubbleTop = Math.Round(rect.Y);
            App.Config.OcrBubbleWidth = Math.Round(rect.Width);
            App.Config.OcrBubbleHeight = Math.Round(rect.Height);
            App.Store.Save(App.Config);
        };

        InitOcrLanguages();
        InitOcrTargets();
        InitOcrBubbleUi();
        InitSettingsUi();
        InitLanguageUi();
        UpdateFooters();
        LoadRecent();
        ShowPage(0);
        _loading = false;
        Loc.Apply(this);
        RefreshOcrTexts();

        if (!string.IsNullOrWhiteSpace(App.Config.LastGamePath) && File.Exists(App.Config.LastGamePath))
        {
            try { SelectGame(App.Config.LastGamePath, false); } catch { }
        }

        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--page" && int.TryParse(args[i + 1], out var pg) && pg >= 0 && pg <= 2)
            {
                ShowPage(pg);
                break;
            }
        }

        Closing += (_, _) =>
        {
            try { _ocr.Stop(); } catch { }
            try { App.Store.Save(App.Config); } catch { }
        };

    }

    // ---------- 顶栏 ----------

    private void TopBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void BtnMin_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private void TabOcr_Click(object sender, RoutedEventArgs e) => ShowPage(0);

    private void TabHook_Click(object sender, RoutedEventArgs e) => ShowPage(1);

    private void BtnSettings_Click(object sender, RoutedEventArgs e) => ShowPage(2);

    private void ShowPage(int index)
    {
        PageOcr.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        PageHook.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        TabOcr.IsChecked = index == 0;
        TabHook.IsChecked = index == 1;
        BtnSettings.Foreground = (Brush)FindResource(index == 2 ? "AccentTextBrush" : "MutedBrush");
    }

    // ---------- 拖放 ----------

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            var exe = files.FirstOrDefault(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
            if (exe != null)
            {
                SelectGame(exe);
                ShowPage(1); // 拖入游戏 exe 视为要注入，停留在注入页
            }
        }
        e.Handled = true;
    }

    // ---------- 注入页 ----------

    private void BtnPickGame_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = Loc.IsEn ? "Game executable (*.exe)|*.exe" : "游戏程序 (*.exe)|*.exe",
            Title = Loc.IsEn ? "Select a Game" : "选择游戏程序",
        };
        if (dlg.ShowDialog(this) == true) SelectGame(dlg.FileName);
    }

    private void RecentItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string p } && File.Exists(p)) SelectGame(p, false);
    }

    private void BtnChangeGame_Click(object sender, RoutedEventArgs e)
    {
        HookGame.Visibility = Visibility.Collapsed;
        HookEmpty.Visibility = Visibility.Visible;
        LoadRecent();
    }

    private void SelectGame(string path, bool addRecent = true)
    {
        var info = HookInjector.Inspect(path);
        _game = info;
        App.Config.LastGamePath = path;
        if (addRecent)
        {
            App.Config.RecentGames.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            App.Config.RecentGames.Insert(0, path);
            if (App.Config.RecentGames.Count > 6)
                App.Config.RecentGames.RemoveRange(6, App.Config.RecentGames.Count - 6);
            LoadRecent();
        }
        App.Store.Save(App.Config);
        RenderGame();
    }

    private void LoadRecent()
    {
        var list = new List<RecentItem>();
        foreach (var p in App.Config.RecentGames.Where(File.Exists).Take(5))
        {
            try
            {
                var info = HookInjector.Inspect(p);
                list.Add(new RecentItem { Name = info.Name, Dir = info.Dir, EngineLabel = info.EngineLabel, ExePath = p });
            }
            catch { }
        }
        RecentList.ItemsSource = list;
        RecentPanel.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RenderGame()
    {
        var g = _game;
        if (g == null) return;
        HookEmpty.Visibility = Visibility.Collapsed;
        HookGame.Visibility = Visibility.Visible;

        GameName.Text = g.Name;
        GamePath.Text = g.Dir;
        EngineText.Text = Loc.EngineLabel(g.EngineLabel);
        GameMsg.Visibility = Visibility.Collapsed;

        var accent = (Brush)FindResource("AccentTextBrush");
        var muted = (Brush)FindResource("MutedBrush");
        var chip = (Brush)FindResource("ChipBrush");
        var accentSoft = (Brush)FindResource("AccentSoftBrush");

        StatusText.Text = g.IsInjected ? Loc.T("已注入") : Loc.T("未注入");
        StatusText.Foreground = g.IsInjected ? accent : muted;
        StatusChip.Background = g.IsInjected ? accentSoft : chip;

        bool canInject = g.Engine == GameEngine.UnityMono || (g.Engine == GameEngine.UnityIL2CPP && g.HasIl2CppSupport);
        var arch = Loc.IsEn ? (g.Is64Bit ? "64-bit" : "32-bit") : (g.Is64Bit ? "64 位" : "32 位");
        bool en = Loc.IsEn;

        if (g.Engine == GameEngine.UnityMono)
        {
            GameHint.Text = en
                ? $"Unity (Mono · {arch}) engine · BepInEx + XUnity.AutoTranslator will be installed automatically. While playing, text on screen is replaced with Chinese; new lines need one translation, then come from cache."
                : $"Unity (Mono · {arch}) 引擎 · 将自动写入对应位数的 BepInEx + XUnity.AutoTranslator。启动游戏后，画面中的文字出现即自动替换为中文；首次遇到的新句子稍等一次翻译，之后走缓存。";
            ShowInjectActions(g);
        }
        else if (g.Engine == GameEngine.UnityIL2CPP && canInject)
        {
            GameHint.Text = en
                ? $"Unity (IL2CPP · {arch}) engine · BepInEx 6 (IL2CPP) + XUnity.AutoTranslator will be installed automatically. While playing, text on screen is replaced with Chinese."
                : $"Unity (IL2CPP · {arch}) 引擎 · 将自动写入 BepInEx 6 (IL2CPP) + XUnity.AutoTranslator。启动游戏后，画面中的文字出现即自动替换为中文。";
            ShowInjectActions(g);
        }
        else if (g.Engine == GameEngine.UnityIL2CPP)
        {
            GameHint.Text = en
                ? (g.Is64Bit
                    ? "Unity (IL2CPP) engine detected: the bundled BepInEx 6 (IL2CPP) payload is missing, so injection is unavailable. Use OCR translation for now."
                    : "32-bit Unity (IL2CPP) engine detected: the bundled BepInEx 6 (IL2CPP) x86 payload is missing, so injection is unavailable. Use OCR translation for now.")
                : (g.Is64Bit
                    ? "检测到 Unity (IL2CPP) 引擎：内置 BepInEx 6 (IL2CPP) 组件缺失，无法注入，请先用 OCR 实时翻译。"
                    : "检测到 32 位 Unity (IL2CPP) 引擎：内置 BepInEx 6 (IL2CPP) x86 组件缺失，无法注入，请先用 OCR 实时翻译。");
            ShowOcrAlternatives();
        }
        else if (g.Engine == GameEngine.VisualNovel)
        {
            GameHint.Text = en
                ? $"Visual novel engine detected ({g.VnName}): Hook injection supports Unity only — use OCR translation instead (no injection, no game modification)."
                : $"检测到视觉小说引擎（{g.VnName}）：Hook 注入仅支持 Unity，直接用 OCR 实时翻译即可（不修改游戏、不注入）。";
            ShowOcrAlternatives();
        }
        else
        {
            GameHint.Text = en
                ? "Not a Unity engine; Hook injection does not apply. OCR translation works with any game: no injection, no game modification, safe for online games."
                : "未识别为 Unity 引擎，Hook 注入不适用。任何游戏都可以用 OCR 实时翻译：不修改游戏、不注入，联机也安全。";
            ShowOcrAlternatives();
        }
    }

    private void ShowInjectActions(GameInfo g)
    {
        HookActions.Visibility = Visibility.Visible;
        NonUnityActions.Visibility = Visibility.Collapsed;
        BtnInjectLaunch.Visibility = Visibility.Visible;
        BtnInjectLaunch.Content = g.IsInjected ? Loc.T("启动游戏") : Loc.T("一键注入并启动");
        BtnInjectOnly.Visibility = g.IsInjected ? Visibility.Collapsed : Visibility.Visible;
        BtnRestore.Visibility = g.IsInjected ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowOcrAlternatives()
    {
        HookActions.Visibility = Visibility.Collapsed;
        NonUnityActions.Visibility = Visibility.Visible;
        BtnGoOcr.Visibility = Visibility.Visible;
        BtnGoOcr.Style = (Style)FindResource("PrimaryBtn");
        BtnGoOcr.Margin = new Thickness(0);
    }

    private void ShowGameMsg(string msg, bool error)
    {
        GameMsg.Text = msg;
        GameMsg.Foreground = (Brush)FindResource(error ? "ErrorBrush" : "AccentTextBrush");
        GameMsg.Visibility = Visibility.Visible;
    }

    private void BtnInjectLaunch_Click(object sender, RoutedEventArgs e) => DoInjectAndLaunch(true);

    private void BtnInjectOnly_Click(object sender, RoutedEventArgs e) => DoInjectAndLaunch(false);

    private void DoInjectAndLaunch(bool launch)
    {
        if (_game == null) return;
        var err = HookInjector.Inject(_game);
        if (err != null)
        {
            ShowGameMsg(Loc.T(err), true);
            return;
        }

        _game = HookInjector.Inspect(_game.ExePath);
        var path = _game.ExePath;
        var dir = _game.Dir;
        RenderGame();

        if (launch)
        {
            try
            {
                if (!App.Bridge.IsRunning) App.Bridge.Start();
                Process.Start(new ProcessStartInfo(path) { WorkingDirectory = dir, UseShellExecute = true });
                ShowGameMsg(Loc.T("已注入并启动游戏。请保持本程序运行（Hook 翻译走本地桥接），游戏内文字会自动变成中文。"), false);
            }
            catch (Exception ex)
            {
                ShowGameMsg(Loc.T("启动失败：") + ex.Message, true);
            }
        }
        else
        {
            ShowGameMsg(Loc.T("注入完成。点「启动游戏」即可开始。"), false);
        }
    }

    private void BtnRestore_Click(object sender, RoutedEventArgs e)
    {
        if (_game == null) return;
        var msg = HookInjector.Restore(_game.Dir);
        _game = HookInjector.Inspect(_game.ExePath);
        RenderGame();
        ShowGameMsg(Loc.T(msg), false);
    }

    private void BtnOpenGameDir_Click(object sender, RoutedEventArgs e)
    {
        if (_game == null) return;
        try { Process.Start("explorer.exe", $"/select,\"{_game.ExePath}\""); } catch { }
    }

    private void BtnGoOcr_Click(object sender, RoutedEventArgs e) => ShowPage(0);

    // ---------- OCR 页 ----------

    private void InitOcrLanguages()
    {
        var langs = OcrService.GetAvailableLanguages();
        var items = langs.Select(l => new OcrLangItem
        {
            Tag = l.Tag,
            Display = $"{(Loc.IsEn && !string.IsNullOrWhiteSpace(l.Native) ? l.Native : l.Display)} ({l.Tag})",
        }).ToList();
        OcrLangCombo.ItemsSource = items;
        if (items.Count == 0)
        {
            BtnSelectRegion.IsEnabled = false;
            OcrStatus.Text = Loc.T("系统未安装 OCR 语言包，请在 Windows 设置 → 时间和语言 → 语言 中添加语言");
            return;
        }
        var saved = App.Config.OcrLanguageTag;
        var pick = items.FirstOrDefault(i => string.Equals(i.Tag, saved, StringComparison.OrdinalIgnoreCase))
                   ?? items.FirstOrDefault(i => i.Tag.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                   ?? items[0];
        OcrLangCombo.SelectedItem = pick;
        App.Config.OcrLanguageTag = pick.Tag;
    }

    private void InitOcrTargets()
    {
        var items = LangUtil.Targets.Select(t => new OcrLangItem
        {
            Tag = t.Code,
            Display = Loc.IsEn ? t.En : t.Zh,
        }).ToList();
        OcrTargetCombo.ItemsSource = items;
        var saved = App.Config.OcrTargetLanguageTag;
        var pick = items.FirstOrDefault(i => string.Equals(i.Tag, saved, StringComparison.OrdinalIgnoreCase))
                   ?? items[0];
        OcrTargetCombo.SelectedItem = pick;
        App.Config.OcrTargetLanguageTag = pick.Tag;
    }

    private string CurrentTargetTag =>
        (OcrTargetCombo.SelectedItem as OcrLangItem)?.Tag ?? "zh-CN";

    private void OcrTargetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (OcrTargetCombo.SelectedItem is OcrLangItem item)
        {
            App.Config.OcrTargetLanguageTag = item.Tag;
            App.Store.Save(App.Config);
            if (_ocr.IsRunning && _ocr.RegionPx is System.Drawing.Rectangle rect &&
                OcrLangCombo.SelectedItem is OcrLangItem src)
            {
                _ocr.Start(rect, src.Tag, item.Tag);
                SetOcrDot(true);
            }
        }
    }

    private void OcrLangCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (OcrLangCombo.SelectedItem is OcrLangItem item)
        {
            App.Config.OcrLanguageTag = item.Tag;
            App.Store.Save(App.Config);
            if (_ocr.IsRunning && _ocr.RegionPx is System.Drawing.Rectangle rect)
            {
                _ocr.Start(rect, item.Tag, CurrentTargetTag);
                BtnPauseOcr.Content = Loc.T("暂停");
                SetOcrDot(true);
            }
        }
    }

    private void BtnSelectRegion_Click(object sender, RoutedEventArgs e)
    {
        if (OcrLangCombo.SelectedItem is not OcrLangItem lang)
        {
            OcrStatus.Text = Loc.T("系统没有可用的 OCR 语言包");
            return;
        }

        Hide();
        var sel = new RegionSelectWindow();
        var ok = sel.ShowDialog();
        Show();
        Activate();

        if (ok == true && sel.HasSelection)
        {
            _ocr.Start(sel.SelectedRectPx, lang.Tag, CurrentTargetTag);
            BtnPauseOcr.IsEnabled = true;
            BtnClearOcr.IsEnabled = true;
            BtnPauseOcr.Content = Loc.T("暂停");
            BtnSelectRegion.Content = Loc.T("重新框选");
            SetOcrDot(true);
        }
        else if (!_ocr.IsRunning)
        {
            OcrStatus.Text = Loc.T("未框选区域");
        }
    }

    private void BtnPauseOcr_Click(object sender, RoutedEventArgs e)
    {
        if (!_ocr.IsRunning) return;
        _ocr.Paused = !_ocr.Paused;
        BtnPauseOcr.Content = Loc.T(_ocr.Paused ? "继续" : "暂停");
        OcrStatus.Text = Loc.T(_ocr.Paused ? "已暂停" : "翻译中");
        SetOcrDot(!_ocr.Paused);
    }

    private void BtnClearOcr_Click(object sender, RoutedEventArgs e)
    {
        _ocr.Stop();
        BtnPauseOcr.IsEnabled = false;
        BtnClearOcr.IsEnabled = false;
        BtnPauseOcr.Content = Loc.T("暂停");
        BtnSelectRegion.Content = Loc.T("框选翻译区域");
        SetOcrDot(false);
        OcrStatus.Text = Loc.T("未框选区域");
    }

    private void SetOcrDot(bool active)
    {
        OcrDot.Fill = (Brush)FindResource(active ? "AccentBrush" : "FaintBrush");
    }

    private void InitOcrBubbleUi()
    {
        var c = App.Config;
        SldBubbleOpacity.Value = Math.Clamp(c.OcrBubbleOpacity * 100, 30, 100);
        TxtOpacityVal.Text = $"{SldBubbleOpacity.Value:0}%";
        ChkLockBubble.IsChecked = c.OcrBubbleLocked;

        double fs = c.OcrBubbleFontSize > 0 ? c.OcrBubbleFontSize : 20;
        SldBubbleFont.Value = Math.Clamp(fs, 12, 40);
        TxtFontVal.Text = $"{fs:0}";
        UpdateBubbleSwatches();
        BuildColorPalette();
    }

    private void UpdateBubbleSwatches()
    {
        BtnBgSwatch.Background = new SolidColorBrush(ColorUtil.Parse(App.Config.OcrBubbleBg, Color.FromRgb(0xFF, 0xFC, 0xF6)));
        BtnFgSwatch.Background = new SolidColorBrush(ColorUtil.Parse(App.Config.OcrBubbleFg, Color.FromRgb(0x2B, 0x21, 0x17)));
    }

    private void BuildColorPalette()
    {
        if (ColorPalette.Children.Count > 0) return;
        string[] colors =
        {
            "#FFFFFF", "#F5F6F7", "#D9DDE3", "#AAB2BD", "#6B7280", "#3F4650", "#1E1E22", "#0D0D0F",
            "#FFF4E0", "#FFD9A0", "#FFB02E", "#F59A16", "#DB8409", "#B45F06", "#8A4B0F", "#5C3412",
            "#FFE4E4", "#FFB3B3", "#FF6B6B", "#E53935", "#C0392B", "#8E1B1B", "#FFD6EC", "#F48FB1",
            "#E0F2E9", "#A5D6A7", "#4CAF50", "#2E7D32", "#E3F2FD", "#90CAF9", "#42A5F5", "#1565C0",
            "#EDE7F6", "#B39DDB", "#7E57C2", "#4527A0", "#E0F7FA", "#80DEEA", "#26A69A", "#00695C",
        };
        foreach (var hex in colors)
        {
            var b = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(2),
                Padding = new Thickness(0),
                Tag = hex,
                ToolTip = hex,
                Cursor = Cursors.Hand,
                Background = new SolidColorBrush(ColorUtil.Parse(hex, Colors.Gray)),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)),
            };
            b.Click += PaletteColor_Click;
            ColorPalette.Children.Add(b);
        }
    }

    private string _paletteTarget = "bg";

    private void Swatch_Click(object sender, RoutedEventArgs e)
    {
        _paletteTarget = ReferenceEquals(sender, BtnBgSwatch) ? "bg" : "fg";
        ColorPopupTitle.Text = Loc.T(_paletteTarget == "bg" ? "选择气泡背景色" : "选择文字颜色");
        if (sender is UIElement el) ColorPopup.PlacementTarget = el;
        ColorPopup.IsOpen = true;
    }

    private void PaletteColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.Tag is not string hex) return;
        if (_paletteTarget == "bg") App.Config.OcrBubbleBg = hex;
        else App.Config.OcrBubbleFg = hex;
        App.Store.Save(App.Config);
        UpdateBubbleSwatches();
        _ocr.RefreshAppearance();
        ColorPopup.IsOpen = false;
    }

    private void SldBubbleFont_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        var v = Math.Round(e.NewValue);
        App.Config.OcrBubbleFontSize = v;
        TxtFontVal.Text = $"{v:0}";
        App.Store.Save(App.Config);
        _ocr.RefreshAppearance();
    }

    private void SldBubbleOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        App.Config.OcrBubbleOpacity = Math.Clamp(Math.Round(e.NewValue) / 100.0, 0.3, 1.0);
        TxtOpacityVal.Text = $"{Math.Round(e.NewValue):0}%";
        App.Store.Save(App.Config);
        _ocr.RefreshAppearance();
    }

    private void ChkLockBubble_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var locked = ChkLockBubble.IsChecked == true;
        App.Config.OcrBubbleLocked = locked;
        App.Store.Save(App.Config);
        _ocr.SetBubbleLocked(locked);
    }

    private void BtnResetBubble_Click(object sender, RoutedEventArgs e)
    {
        App.Config.OcrBubbleCustom = false;
        App.Store.Save(App.Config);
        if (_ocr.IsRunning && _ocr.RegionPx is System.Drawing.Rectangle rect &&
            OcrLangCombo.SelectedItem is OcrLangItem lang)
        {
            _ocr.Start(rect, lang.Tag, CurrentTargetTag);
            SetOcrDot(true);
            OcrStatus.Text = Loc.T("已恢复气泡自动位置");
        }
    }

    private void PresetBubble_Click(object sender, RoutedEventArgs e)
    {
        var tag = (sender as FrameworkElement)?.Tag as string;
        (string bg, string fg, double op) = tag switch
        {
            "dark" => ("#1E1E22", "#F5F6F7", 0.95),
            "gold" => ("#0D0D0F", "#FFB02E", 0.92),
            _ => ("#FFFCF6", "#2B2117", 0.96),
        };
        App.Config.OcrBubbleBg = bg;
        App.Config.OcrBubbleFg = fg;
        App.Config.OcrBubbleOpacity = op;
        App.Store.Save(App.Config);
        _loading = true;
        SldBubbleOpacity.Value = op * 100;
        TxtOpacityVal.Text = $"{op * 100:0}%";
        _loading = false;
        UpdateBubbleSwatches();
        _ocr.RefreshAppearance();
    }

    // ---------- 界面语言 ----------

    private void InitLanguageUi()
    {
        LangZh.IsChecked = !Loc.IsEn;
        LangEn.IsChecked = Loc.IsEn;
    }

    private void LangZh_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        SetLanguage("zh");
    }

    private void LangEn_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        SetLanguage("en");
    }

    private void SetLanguage(string lang)
    {
        App.Config.UiLanguage = lang;
        App.Store.Save(App.Config);
        Loc.Set(lang);
        InitLanguageUi();
        Loc.Apply(this);
        _loading = true;
        InitOcrLanguages();
        InitOcrTargets();
        _loading = false;
        RefreshOcrTexts();
        UpdateFooters();
        if (_game != null) RenderGame();
    }

    /// <summary>按当前界面语言刷新代码里动态设置的文本。</summary>
    private void RefreshOcrTexts()
    {
        BtnSelectRegion.Content = Loc.T(_ocr.IsRunning ? "重新框选" : "框选翻译区域");
        BtnPauseOcr.Content = Loc.T(_ocr.Paused ? "继续" : "暂停");
        OcrStatus.Text = OcrLangCombo.Items.Count == 0
            ? Loc.T("系统未安装 OCR 语言包，请在 Windows 设置 → 时间和语言 → 语言 中添加语言")
            : Loc.T(_lastOcrStatusRaw);
    }

    // ---------- 设置页 ----------

    private void InitSettingsUi()
    {
        TxtMmEmail.Text = App.Config.MyMemoryEmail;
        TxtMmSaved.Visibility = Visibility.Collapsed;
    }

    private void MmEmail_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        var email = TxtMmEmail.Text.Trim();
        App.Config.MyMemoryEmail = email;
        App.Store.Save(App.Config);
        TxtMmSaved.Text = Loc.T(email.Length == 0 ? "已自动保存（未填写，按匿名额度）"
            : email.Contains('@') ? "已自动保存，已生效" : "已自动保存（缺少 @，不会生效）");
        TxtMmSaved.Foreground = (Brush)FindResource(email.Length > 0 && !email.Contains('@') ? "ErrorBrush" : "AccentTextBrush");
        TxtMmSaved.Visibility = Visibility.Visible;
    }

    private void UpdateFooters()
    {
        bool en = Loc.IsEn;
        FooterBridge.Text = (en ? "Local bridge " : "本地桥接 ") + $"127.0.0.1:{App.Bridge.Port} · "
                            + (App.Bridge.IsRunning ? (en ? "Running" : "运行中") : (en ? "Stopped" : "未运行"));
        FooterService.Text = (en ? "Translation: " : "翻译：") + Loc.T(App.Translator.CurrentName);
    }
}
