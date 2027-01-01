using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HanHuaWang.Services;

namespace HanHuaWang.Windows;

public partial class RegionSelectWindow : Window
{
    private Point _start;
    private bool _dragging;

    public System.Drawing.Rectangle SelectedRectPx { get; private set; }
    public bool HasSelection { get; private set; }

    public RegionSelectWindow()
    {
        InitializeComponent();
        Title = Loc.T("框选区域");
        HintText.Text = Loc.T("拖动框选要翻译的文字区域 · Esc 取消");
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateMask(new Rect(0, 0, 0, 0));
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
        }
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _start = e.GetPosition(this);
        _dragging = true;
        SelRect.Visibility = Visibility.Visible;
        SizeBadge.Visibility = Visibility.Visible;
        CaptureMouse();
        UpdateSelection(_start);
    }

    private void Window_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        UpdateSelection(e.GetPosition(this));
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();

        var end = e.GetPosition(this);
        var p1 = PointToScreen(_start);
        var p2 = PointToScreen(end);
        int x = (int)Math.Round(Math.Min(p1.X, p2.X));
        int y = (int)Math.Round(Math.Min(p1.Y, p2.Y));
        int w = (int)Math.Round(Math.Abs(p2.X - p1.X));
        int h = (int)Math.Round(Math.Abs(p2.Y - p1.Y));
        if (w < 24 || h < 16)
        {
            DialogResult = false;
            Close();
            return;
        }

        SelectedRectPx = new System.Drawing.Rectangle(x, y, w, h);
        HasSelection = true;
        DialogResult = true;
        Close();
    }

    private void UpdateSelection(Point cur)
    {
        double x = Math.Min(_start.X, cur.X);
        double y = Math.Min(_start.Y, cur.Y);
        double w = Math.Abs(cur.X - _start.X);
        double h = Math.Abs(cur.Y - _start.Y);

        SelRect.Width = w;
        SelRect.Height = h;
        Canvas.SetLeft(SelRect, x);
        Canvas.SetTop(SelRect, y);

        UpdateMask(new Rect(x, y, w, h));

        SizeLabel.Text = $"{w:0} × {h:0}";
        double bx = Math.Min(x + w + 10, Math.Max(0, ActualWidth - 96));
        double by = Math.Max(4, y + h - 30);
        Canvas.SetLeft(SizeBadge, bx);
        Canvas.SetTop(SizeBadge, by);
    }

    private void UpdateMask(Rect hole)
    {
        var group = new GeometryGroup { FillRule = FillRule.EvenOdd };
        group.Children.Add(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
        if (hole.Width > 0 && hole.Height > 0)
            group.Children.Add(new RectangleGeometry(hole));
        Hole.Data = group;
    }
}
