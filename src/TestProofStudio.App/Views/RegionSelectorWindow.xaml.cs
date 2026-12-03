using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TestProofStudio.App.Services;
using Point = System.Windows.Point;

namespace TestProofStudio.App.Views;

public partial class RegionSelectorWindow : Window
{
    private Point _startPoint;
    private bool _isDragging;

    public Rectangle? SelectedRegion { get; private set; }

    public RegionSelectorWindow()
    {
        InitializeComponent();

        // Span across all monitors in DPI-independent coordinates
        var vx = Win32Interop.GetSystemMetrics(Win32Interop.SM_XVIRTUALSCREEN);
        var vy = Win32Interop.GetSystemMetrics(Win32Interop.SM_YVIRTUALSCREEN);
        var vw = Win32Interop.GetSystemMetrics(Win32Interop.SM_CXVIRTUALSCREEN);
        var vh = Win32Interop.GetSystemMetrics(Win32Interop.SM_CYVIRTUALSCREEN);

        Left = vx;
        Top = vy;
        Width = Math.Max(800, vw);
        Height = Math.Max(600, vh);
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            SelectedRegion = null;
            DialogResult = false;
            Close();
        }
    }

    private void Overlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _startPoint = e.GetPosition(Overlay);
        _isDragging = true;
        Overlay.CaptureMouse();

        SelectionRect.Visibility = Visibility.Visible;
        SizeBadge.Visibility = Visibility.Visible;
        UpdateSelection(_startPoint, _startPoint);
    }

    private void Overlay_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging) return;
        UpdateSelection(_startPoint, e.GetPosition(Overlay));
    }

    private void Overlay_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        Overlay.ReleaseMouseCapture();

        var endPoint = e.GetPosition(Overlay);
        var topLeftScreen = Overlay.PointToScreen(new Point(Math.Min(_startPoint.X, endPoint.X), Math.Min(_startPoint.Y, endPoint.Y)));
        var bottomRightScreen = Overlay.PointToScreen(new Point(Math.Max(_startPoint.X, endPoint.X), Math.Max(_startPoint.Y, endPoint.Y)));

        var w = (int)Math.Round(bottomRightScreen.X - topLeftScreen.X);
        var h = (int)Math.Round(bottomRightScreen.Y - topLeftScreen.Y);

        if (w >= 12 && h >= 12)
        {
            SelectedRegion = new Rectangle((int)Math.Round(topLeftScreen.X), (int)Math.Round(topLeftScreen.Y), w, h);
            DialogResult = true;
        }
        else
        {
            SelectedRegion = null;
            DialogResult = false;
        }

        Close();
    }

    private void UpdateSelection(Point a, Point b)
    {
        var left = Math.Min(a.X, b.X);
        var top = Math.Min(a.Y, b.Y);
        var w = Math.Max(1, Math.Abs(b.X - a.X));
        var h = Math.Max(1, Math.Abs(b.Y - a.Y));

        Canvas.SetLeft(SelectionRect, left);
        Canvas.SetTop(SelectionRect, top);
        SelectionRect.Width = w;
        SelectionRect.Height = h;

        SizeLabel.Text = $"{(int)w} × {(int)h}";
        Canvas.SetLeft(SizeBadge, left);
        Canvas.SetTop(SizeBadge, Math.Max(4, top - 28));
    }
}
