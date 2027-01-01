using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace HanHuaWang.Windows;

public partial class OcrOverlayWindow : Window
{
    private Color _fg = Color.FromRgb(0x2B, 0x21, 0x17);
    private double _baseFontSize = 20;
    private bool _interactive;
    private bool _resizing;
    private Point _resizeStart;
    private double _startW, _startH;
    private IntPtr _hwnd;

    /// <summary>用户拖动或缩放气泡后回调（DIP 坐标与尺寸）。</summary>
    public Action<Rect>? BoundsChanged { get; set; }

    public OcrOverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            ApplyExStyle();
        };
    }

    public void ApplyAppearance(Color bg, double opacity, Color fg, double fontSize = 20)
    {
        _fg = fg;
        _baseFontSize = Math.Clamp(fontSize, 10, 40);
        byte alpha = (byte)Math.Clamp((int)Math.Round(opacity * 255), 0, 255);
        Shell.Background = new SolidColorBrush(Color.FromArgb(alpha, bg.R, bg.G, bg.B));
        Txt.Foreground = new SolidColorBrush(fg);
        if (!string.IsNullOrEmpty(Txt.Text)) Reflow();
    }

    public void ResizeTo(double w, double h)
    {
        Width = Math.Max(120, w);
        Height = Math.Max(48, h);
        if (!string.IsNullOrEmpty(Txt.Text)) Reflow();
    }

    public void SetInteractive(bool interactive)
    {
        _interactive = interactive;
        IsHitTestVisible = interactive;
        Grip.Visibility = interactive ? Visibility.Visible : Visibility.Collapsed;
        ApplyExStyle();
    }

    private void ApplyExStyle()
    {
        if (_hwnd == IntPtr.Zero) return;
        int ex = GetWindowLong(_hwnd, -20);
        const int WS_EX_TRANSPARENT = 0x00000020;
        if (_interactive) ex &= ~WS_EX_TRANSPARENT;
        else ex |= WS_EX_TRANSPARENT;
        // WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
        ex |= 0x00080000 | 0x08000000 | 0x00000080;
        SetWindowLong(_hwnd, -20, ex);
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_interactive || e.OriginalSource is DependencyObject d && IsInsideGrip(d)) return;
        try
        {
            DragMove();
            BoundsChanged?.Invoke(new Rect(Left, Top, Width, Height));
        }
        catch { }
    }

    private bool IsInsideGrip(DependencyObject? d)
    {
        while (d != null)
        {
            if (ReferenceEquals(d, Grip)) return true;
            d = d is Visual || d is System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(d)
                : null;
        }
        return false;
    }

    private void Grip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_interactive) return;
        _resizing = true;
        _resizeStart = e.GetPosition(this);
        _startW = Width;
        _startH = Height;
        Grip.CaptureMouse();
        e.Handled = true;
    }

    private void Grip_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_resizing) return;
        var p = e.GetPosition(this);
        Width = Math.Max(140, _startW + (p.X - _resizeStart.X));
        Height = Math.Max(48, _startH + (p.Y - _resizeStart.Y));
        if (!string.IsNullOrEmpty(Txt.Text)) Reflow();
    }

    private void Grip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_resizing) return;
        _resizing = false;
        Grip.ReleaseMouseCapture();
        BoundsChanged?.Invoke(new Rect(Left, Top, Width, Height));
        e.Handled = true;
    }

    public void SetContent(string? text, bool error = false)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            if (IsVisible) Hide();
            return;
        }

        Txt.Text = text;
        Txt.Foreground = error
            ? new SolidColorBrush(Color.FromRgb(0xC0, 0x39, 0x2B))
            : new SolidColorBrush(_fg);

        if (!IsVisible) Show();
        Reflow();
    }

    private void Reflow()
    {
        double innerW = Math.Max(40, Width - 30);
        double innerH = Math.Max(24, Height - 22);
        Txt.Width = innerW;
        double fs = _baseFontSize;
        while (fs > 9)
        {
            Txt.FontSize = fs;
            Txt.Measure(new Size(innerW, double.PositiveInfinity));
            if (Txt.DesiredSize.Height <= innerH) break;
            fs -= 1;
        }
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}
