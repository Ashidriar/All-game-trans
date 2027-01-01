using System.Windows;
using System.Windows.Threading;
using HanHuaWang.Models;
using HanHuaWang.Services;

namespace HanHuaWang;

public partial class App : Application
{
    public static AppConfig Config { get; private set; } = new();
    public static ConfigStore Store { get; private set; } = null!;
    public static TranslatorHub Translator { get; private set; } = null!;
    public static BridgeServer Bridge { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) =>
        {
            MessageBox.Show(ex.Exception.Message, "万能汉化王", MessageBoxButton.OK, MessageBoxImage.Warning);
            ex.Handled = true;
        };

        Store = new ConfigStore();
        Config = Store.Load();
        if (string.IsNullOrEmpty(Config.UiLanguage))
            Config.UiLanguage = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ? "zh" : "en";
        Loc.Set(Config.UiLanguage);
        Translator = new TranslatorHub(() => Config);
        Bridge = new BridgeServer(Translator, 17365);
        Bridge.Start();

        // 预热到翻译接口的连接，减少游戏里第一句的等待
        _ = Task.Run(async () =>
        {
            try { await Translator.TranslateAsync("OK", "en", "zh-CN"); } catch { }
        });

        var win = new MainWindow();
        MainWindow = win;
        win.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { Bridge?.Stop(); } catch { }
        try { Store?.Save(Config); } catch { }
        base.OnExit(e);
    }
}
