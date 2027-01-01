using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

static class Program
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    [STAThread]
    private static void Main()
    {
        var root = AppDomain.CurrentDomain.BaseDirectory;
        var pkgDir = Path.Combine(root, "HanHuaWang");
        var target = Path.Combine(pkgDir, "HanHuaWang.exe");
        if (!File.Exists(target))
        {
            MessageBox(IntPtr.Zero, "未找到 HanHuaWang\\HanHuaWang.exe，请保持 HanHuaWang 文件夹完整。", "万能汉化王", 0x30);
            return;
        }
        Process.Start(new ProcessStartInfo(target) { WorkingDirectory = pkgDir });
    }
}
