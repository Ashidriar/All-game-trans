namespace HanHuaWang.Models;

public class AppConfig
{
    /// <summary>界面语言：zh | en（自动按系统语言初始化）</summary>
    public string UiLanguage { get; set; } = "";
    /// <summary>MyMemory 真实邮箱（作为 de 参数提升每日免费额度，留空则匿名；额度按 IP 统计）</summary>
    public string MyMemoryEmail { get; set; } = "";
    public string OcrLanguageTag { get; set; } = "";
    /// <summary>OCR 译文语言：默认中文，可改成任意目标语言（中译英、英译中都用它）</summary>
    public string OcrTargetLanguageTag { get; set; } = "zh-CN";
    /// <summary>OCR 译文气泡样式（#RRGGBB）</summary>
    public string OcrBubbleBg { get; set; } = "#FFFCF6";
    public string OcrBubbleFg { get; set; } = "#2B2117";
    /// <summary>气泡不透明度 0.3–1.0</summary>
    public double OcrBubbleOpacity { get; set; } = 0.96;
    /// <summary>气泡基准字号 10–40（放不下时自动缩小）</summary>
    public double OcrBubbleFontSize { get; set; } = 20;
    /// <summary>锁定气泡（鼠标穿透、不可拖动）；取消后可直接拖动/右下角缩放</summary>
    public bool OcrBubbleLocked { get; set; } = true;
    /// <summary>是否使用用户拖动/缩放后的自定义气泡位置尺寸</summary>
    public bool OcrBubbleCustom { get; set; } = false;
    public double OcrBubbleLeft { get; set; }
    public double OcrBubbleTop { get; set; }
    public double OcrBubbleWidth { get; set; }
    public double OcrBubbleHeight { get; set; }
    public string LastGamePath { get; set; } = "";
    public List<string> RecentGames { get; set; } = new();
}

public class OcrLangItem
{
    public string Tag { get; set; } = "";
    public string Display { get; set; } = "";
    public override string ToString() => Display;
}
