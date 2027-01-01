using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace HanHuaWang.Services;

/// <summary>界面多语言：默认中文，可在设置中切换 English。</summary>
public static class Loc
{
    public static string Lang { get; private set; } = "zh";
    public static bool IsEn => Lang == "en";

    public static void Set(string? lang) => Lang = lang == "en" ? "en" : "zh";

    public static string T(string? zh)
    {
        if (zh == null) return "";
        if (!IsEn) return zh;
        if (En.TryGetValue(zh, out var en)) return en;
        foreach (var (prefix, eng) in Prefixes)
            if (zh.StartsWith(prefix, StringComparison.Ordinal))
                return eng + zh.Substring(prefix.Length);
        var m = Regex.Match(zh, @"^已还原注入，删除 (\d+) 个文件。$");
        if (m.Success) return $"Injection restored, {m.Groups[1].Value} file(s) removed.";
        return zh;
    }

    public static string EngineLabel(string label)
    {
        if (!IsEn) return label;
        if (label.StartsWith("视觉小说 · ")) return "Visual Novel · " + label.Substring("视觉小说 · ".Length);
        if (label.StartsWith("Unity · ")) return label.Replace(" 位", "-bit");
        if (label == "未知引擎") return "Unknown engine";
        if (label == "路径无效") return "Invalid path";
        return T(label);
    }

    // ---------- 静态界面文本自动本地化 ----------

    private sealed class Originals
    {
        public string? Text;
        public string? Content;
        public string? Tip;
        public string? Title;
    }

    private static readonly Dictionary<DependencyObject, Originals> Stored = new();

    public static void Apply(Window window)
    {
        if (window == null) return;
        Walk(window);
    }

    private static void Walk(object? node)
    {
        if (node is not DependencyObject d) return;

        if (d is Window win)
        {
            var o = Get(d);
            o.Title ??= win.Title;
            win.Title = IsEn ? T(o.Title) : o.Title;
        }
        if (d is TextBlock tb)
        {
            var o = Get(d);
            o.Text ??= tb.Text;
            tb.Text = IsEn ? T(o.Text) : o.Text;
        }
        else if (d is ContentControl cc && cc.Content is string cs)
        {
            var o = Get(d);
            o.Content ??= cs;
            cc.Content = IsEn ? T(o.Content) : o.Content;
        }
        if (d is FrameworkElement fe && fe.ToolTip is string tip)
        {
            var o = Get(d);
            o.Tip ??= tip;
            fe.ToolTip = IsEn ? T(o.Tip) : o.Tip;
        }

        if (d is Popup popup)
        {
            if (popup.Child != null) Walk(popup.Child);
            return;
        }
        foreach (var child in LogicalTreeHelper.GetChildren(d))
            if (child is DependencyObject) Walk(child);
    }

    private static Originals Get(DependencyObject d)
    {
        if (!Stored.TryGetValue(d, out var o))
        {
            o = new Originals();
            Stored[d] = o;
        }
        return o;
    }

    private static readonly Dictionary<string, string> En = new()
    {
        ["万能汉化王"] = "HanHuaWang",
        ["OCR 实时翻译"] = "OCR Translation",
        ["注入翻译（仅 Unity）"] = "Unity Injection",
        ["设置"] = "Settings",
        ["最小化"] = "Minimize",
        ["关闭"] = "Close",
        ["选择一个游戏程序"] = "Select a Game",
        ["仅适配 Unity 引擎游戏：自动识别并注入 Hook，游戏内文字实时替换为中文"] = "Unity engine games only: detects the engine, injects Hook and replaces in-game text with Chinese",
        ["选择游戏 .exe"] = "Choose Game .exe",
        ["也可以把游戏 exe 直接拖进窗口"] = "You can also drag a game .exe into the window",
        ["最近游戏"] = "Recent games",
        ["更换"] = "Change",
        ["未注入"] = "Not injected",
        ["已注入"] = "Injected",
        ["一键注入并启动"] = "Inject & Launch",
        ["启动游戏"] = "Launch Game",
        ["仅注入"] = "Inject Only",
        ["还原注入"] = "Restore Injection",
        ["打开目录"] = "Open Folder",
        ["用 OCR 实时翻译"] = "Use OCR Translation",
        ["框选文字区域，实时显示译文"] = "Select a text region to see translations in real time",
        ["原文语言（OCR 识别）"] = "Source language (OCR)",
        ["译文语言"] = "Target language",
        ["原文与译文语言相同，已跳过翻译"] = "Source and target languages match — translation skipped",
        ["原文与译文语言相同，请在上方切换译文语言"] = "Source and target languages match; switch the target language above",
        ["框选翻译区域"] = "Select Text Region",
        ["重新框选"] = "Select Again",
        ["暂停"] = "Pause",
        ["继续"] = "Resume",
        ["清除覆盖"] = "Clear Overlay",
        ["未框选区域"] = "No region selected",
        ["背景"] = "BG",
        ["文字"] = "Text",
        ["字号"] = "Font",
        ["透明度"] = "Opacity",
        ["锁定气泡（鼠标穿透）"] = "Lock bubble (click-through)",
        ["恢复自动位置"] = "Reset Position",
        ["配色"] = "Presets",
        ["暖白"] = "Warm",
        ["深色"] = "Dark",
        ["黑金"] = "Gold",
        ["打开调色盘"] = "Open color palette",
        ["游戏请用「无边框窗口」· 取消锁定后可拖动气泡/拖右下角缩放"] = "Use Borderless Window mode · Unlock the bubble to drag it or resize from the bottom-right corner",
        ["选择颜色"] = "Choose a color",
        ["选择气泡背景色"] = "Choose bubble background",
        ["选择文字颜色"] = "Choose text color",
        ["翻译服务"] = "Translation Service",
        ["免费在线 · MyMemory"] = "Free Online · MyMemory",
        ["免费在线 · 必应"] = "Free Online · Bing",
        ["免费在线 · Google"] = "Free Online · Google",
        ["免费在线（MyMemory 为主，额度用尽时自动切换必应 / Google 备用通道），无需填写任何 Key。"] = "Free online (MyMemory primary; automatically falls back to Bing / Google when its quota runs out) — no API key needed.",
        ["MyMemory 邮箱"] = "MyMemory email",
        ["可选：填真实邮箱可把 MyMemory 每日免费额度从约 5 千字符提到约 5 万字符（仅保存在本机）。注意：额度按网络出口 IP 统计，当日用完后换邮箱也不会重置；用完后会自动改用备用翻译通道。"] = "Optional: a real email raises MyMemory's daily quota from ~5,000 to ~50,000 characters (stored locally only). Note: the quota is tracked per outbound IP, so changing the email does not reset it; once used up, the app switches to backup translation channels automatically.",
        ["已自动保存"] = "Auto-saved",
        ["已自动保存（未填写，按匿名额度）"] = "Auto-saved (empty — anonymous quota)",
        ["已自动保存，已生效"] = "Auto-saved and active",
        ["已自动保存（缺少 @，不会生效）"] = "Auto-saved (missing @, not active)",
        ["已注入并启动游戏。请保持本程序运行（Hook 翻译走本地桥接），游戏内文字会自动变成中文。"] = "Injected and launched. Keep this app running (Hook translation uses the local bridge); in-game text will turn into Chinese automatically.",
        ["启动失败："] = "Launch failed: ",
        ["注入完成。点「启动游戏」即可开始。"] = "Injection complete. Click “Launch Game” to start.",
        ["系统未安装 OCR 语言包，请在 Windows 设置 → 时间和语言 → 语言 中添加语言"] = "No Windows OCR language pack installed. Add a language in Windows Settings → Time & Language → Language.",
        ["系统没有可用的 OCR 语言包"] = "No OCR language pack available",
        ["翻译中"] = "Translating",
        ["已暂停"] = "Paused",
        ["已恢复气泡自动位置"] = "Bubble position reset",
        ["翻译中 · 等待画面文字"] = "Translating · waiting for on-screen text",
        ["翻译中 · 画面中未识别到文字"] = "Translating · no text recognized",
        ["翻译中 · 已更新译文"] = "Translating · translation updated",
        ["该游戏不是 Unity 引擎，无法使用 Hook 注入，请使用 OCR 实时翻译。"] = "This game is not a Unity engine game; Hook injection is unavailable. Use OCR translation instead.",
        ["内置 64 位 BepInEx 组件缺失，无法注入。"] = "Built-in 64-bit BepInEx payload is missing.",
        ["内置 32 位 BepInEx 组件缺失，无法注入。"] = "Built-in 32-bit BepInEx payload is missing.",
        ["该游戏是 IL2CPP 构建，需要 BepInEx 6 (IL2CPP) 组件，当前程序未内置。"] = "This is an IL2CPP build and requires the BepInEx 6 (IL2CPP) payload, which is not bundled.",
        ["该游戏是 32 位 IL2CPP 构建，需要 BepInEx 6 (IL2CPP) x86 组件，当前程序未内置。"] = "This is a 32-bit IL2CPP build and requires the BepInEx 6 (IL2CPP) x86 payload, which is not bundled.",
        ["内置 Hook 组件缺失，无法注入。"] = "Built-in Hook payload is missing.",
        ["没有写入权限：请把游戏放在可写目录，或以管理员身份运行本程序。"] = "No write permission: move the game to a writable folder or run this app as administrator.",
        ["未找到注入记录（可能不是本程序注入的），未做任何改动。"] = "No injection record found (not injected by this app); nothing was changed.",
        ["免费翻译服务请求超时，请检查网络"] = "Free translation request timed out; check your network",
        ["免费翻译今日额度已用完，请明天再试，或更换网络出口 IP"] = "Today's free translation quota is used up; try again tomorrow or change your outbound IP",
        ["免费翻译服务暂时不可用"] = "Free translation service temporarily unavailable",
        ["免费翻译服务返回异常"] = "Free translation service returned an error",
        ["拖动框选要翻译的文字区域 · Esc 取消"] = "Drag to select the text area to translate · Esc to cancel",
        ["框选区域"] = "Select Region",
        ["免费在线 (MyMemory)"] = "Free online (MyMemory)",
    };

    private static readonly (string, string)[] Prefixes =
    {
        ("翻译失败：", "Translation failed: "),
        ("启动失败：", "Launch failed: "),
        ("注入失败：", "Injection failed: "),
        ("读取注入记录失败：", "Failed to read injection record: "),
        ("OCR 异常：", "OCR error: "),
        ("覆盖层异常：", "Overlay error: "),
        ("免费翻译服务连接失败：", "Free translation connection failed: "),
        ("免费翻译服务暂时不可用", "Free translation service temporarily unavailable"),
    };
}
