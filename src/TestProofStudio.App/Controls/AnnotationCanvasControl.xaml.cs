using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using TestProofStudio.Core.Models;
using TestProofStudio.Core.Services;

namespace TestProofStudio.App.Controls;

public partial class AnnotationCanvasControl : UserControl
{
    private readonly AnnotationRenderer _renderer = new();
    private readonly List<AnnotationElement> _annotations = [];
    private readonly Stack<string> _undoStack = new();
    private readonly Stack<string> _redoStack = new();

    private ScreenshotCapture? _currentCapture;
    private bool _stampWatermark = true;
    private AnnotationElement? _activeDraft;
    private FrameworkElement? _activeVisual;
    private Point _dragStart;
    private bool _isDrawing;
    private string? _selectedId;
    private Point _pendingTextPoint;

    public AnnotationToolType ActiveTool { get; set; } = AnnotationToolType.Arrow;
    public string ActiveColorHex { get; set; } = "#EF4444";
    public double ActiveThickness { get; set; } = 3.5;

    public void SetActiveTool(AnnotationToolType tool)
    {
        ActiveTool = tool;
        RebuildOverlayVisuals();
    }

    public event Action<string>? AnnotationsCommitted;

    public AnnotationCanvasControl()
    {
        InitializeComponent();
        SizeChanged += (_, _) =>
        {
            if (AutoFitEnabled)
            {
                FitToViewport();
            }
        };
    }

    public bool AutoFitEnabled { get; private set; } = true;
    public double CurrentZoom => ZoomTransform.ScaleX;
    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public void LoadCapture(ScreenshotCapture? capture, bool stampWatermark)
    {
        _currentCapture = capture;
        _stampWatermark = stampWatermark;
        _annotations.Clear();
        _undoStack.Clear();
        _redoStack.Clear();
        _selectedId = null;
        HideInlineTextEditor(commit: false);

        if (capture is null || !File.Exists(capture.RawImagePath))
        {
            ScreenshotImage.Source = null;
            OverlayCanvas.Width = 0;
            OverlayCanvas.Height = 0;
            OverlayCanvas.Children.Clear();
            EmptyState.Visibility = Visibility.Visible;
            return;
        }

        EmptyState.Visibility = Visibility.Collapsed;
        _annotations.AddRange(AnnotationRenderer.ParseAnnotations(capture.AnnotationsJson));
        RefreshRenderedPreview();
        RebuildOverlayVisuals();

        if (AutoFitEnabled)
        {
            Dispatcher.InvokeAsync(FitToViewport, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    public void SetZoom(double scale)
    {
        AutoFitEnabled = false;
        scale = Math.Clamp(scale, 0.15, 3.0);
        ZoomTransform.ScaleX = scale;
        ZoomTransform.ScaleY = scale;
    }

    public void FitToViewport()
    {
        AutoFitEnabled = true;
        if (_currentCapture is null || _currentCapture.Width <= 0 || _currentCapture.Height <= 0)
        {
            return;
        }

        var vw = Math.Max(200, Scroller.ActualWidth - 48);
        var vh = Math.Max(200, Scroller.ActualHeight - 48);
        var totalH = _stampWatermark ? _currentCapture.Height + 34 : _currentCapture.Height;
        var scale = Math.Min(vw / _currentCapture.Width, vh / totalH);
        scale = Math.Clamp(scale, 0.15, 1.0);
        ZoomTransform.ScaleX = scale;
        ZoomTransform.ScaleY = scale;
    }

    public void Undo()
    {
        if (_undoStack.Count == 0 || _currentCapture is null) return;
        _redoStack.Push(AnnotationRenderer.SerializeAnnotations(_annotations));
        var prev = _undoStack.Pop();
        _annotations.Clear();
        _annotations.AddRange(AnnotationRenderer.ParseAnnotations(prev));
        _selectedId = null;
        CommitAndRefresh();
    }

    public void Redo()
    {
        if (_redoStack.Count == 0 || _currentCapture is null) return;
        _undoStack.Push(AnnotationRenderer.SerializeAnnotations(_annotations));
        var next = _redoStack.Pop();
        _annotations.Clear();
        _annotations.AddRange(AnnotationRenderer.ParseAnnotations(next));
        _selectedId = null;
        CommitAndRefresh();
    }

    public void DeleteSelected()
    {
        if (string.IsNullOrEmpty(_selectedId) || _currentCapture is null) return;
        PushUndoSnapshot();
        _annotations.RemoveAll(a => a.Id == _selectedId);
        _selectedId = null;
        CommitAndRefresh();
    }

    public void ClearAll()
    {
        if (_annotations.Count == 0 || _currentCapture is null) return;
        PushUndoSnapshot();
        _annotations.Clear();
        _selectedId = null;
        CommitAndRefresh();
    }

    private void PushUndoSnapshot()
    {
        _undoStack.Push(AnnotationRenderer.SerializeAnnotations(_annotations));
        _redoStack.Clear();
    }

    private void CommitAndRefresh()
    {
        if (_currentCapture is null) return;
        var json = AnnotationRenderer.SerializeAnnotations(_annotations);
        _currentCapture.AnnotationsJson = json;
        RefreshRenderedPreview();
        RebuildOverlayVisuals();
        AnnotationsCommitted?.Invoke(json);
    }

    private void RefreshRenderedPreview()
    {
        if (_currentCapture is null || !File.Exists(_currentCapture.RawImagePath)) return;

        // Render raw + blurs + metadata footer cleanly to AnnotatedImagePath
        _renderer.RenderToFile(_currentCapture, _stampWatermark, _currentCapture.AnnotatedImagePath);

        // Load bitmap from RawImagePath + blur-only preview, OR load AnnotatedImagePath directly!
        // Because we draw vector selection handles on OverlayCanvas only when Select tool is active,
        // loading AnnotatedImagePath gives 100% WYSIWYG pixel-accurate preview (including Blur & Metadata Footer!).
        var bmp = LoadBitmapWithoutLock(_currentCapture.AnnotatedImagePath);
        ScreenshotImage.Source = bmp;
        OverlayCanvas.Width = _currentCapture.Width;
        OverlayCanvas.Height = _currentCapture.Height;
        StageGrid.Width = bmp.PixelWidth;
        StageGrid.Height = bmp.PixelHeight;
    }

    private static BitmapImage LoadBitmapWithoutLock(string path)
    {
        var bytes = File.ReadAllBytes(path);
        using var ms = new MemoryStream(bytes);
        var img = new BitmapImage();
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = ms;
        img.EndInit();
        img.Freeze();
        return img;
    }

    private void RebuildOverlayVisuals()
    {
        OverlayCanvas.Children.Clear();
        if (_currentCapture is null) return;

        // Draw subtle interactive hit-boxes / selection highlights over existing annotations
        foreach (var item in _annotations)
        {
            var isSelected = item.Id == _selectedId;
            if (!isSelected && ActiveTool != AnnotationToolType.Select)
            {
                continue;
            }

            var bounds = GetElementBounds(item);
            var box = new Rectangle
            {
                Width = Math.Max(16, bounds.Width + 8),
                Height = Math.Max(16, bounds.Height + 8),
                Stroke = isSelected ? Brushes.Cyan : new SolidColorBrush(Color.FromArgb(90, 148, 163, 184)),
                StrokeThickness = isSelected ? 2 : 1,
                StrokeDashArray = isSelected ? new DoubleCollection([4, 3]) : new DoubleCollection([2, 3]),
                Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                Tag = item.Id,
                Cursor = Cursors.Hand
            };
            Canvas.SetLeft(box, Math.Max(0, bounds.Left - 4));
            Canvas.SetTop(box, Math.Max(0, bounds.Top - 4));
            OverlayCanvas.Children.Add(box);
        }
    }

    private void OverlayCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_currentCapture is null) return;

        var pos = ClampToImage(e.GetPosition(OverlayCanvas));

        if (InlineTextBox.Visibility == Visibility.Visible)
        {
            HideInlineTextEditor(commit: true);
            return;
        }

        if (ActiveTool == AnnotationToolType.Select)
        {
            _selectedId = HitTestAnnotation(pos);
            RebuildOverlayVisuals();
            return;
        }

        if (ActiveTool == AnnotationToolType.StepBadge)
        {
            PushUndoSnapshot();
            var nextBadge = _annotations.Where(a => a.ToolType == AnnotationToolType.StepBadge).Select(a => a.BadgeNumber).DefaultIfEmpty(0).Max() + 1;
            _annotations.Add(new AnnotationElement
            {
                ToolType = AnnotationToolType.StepBadge,
                X1 = pos.X,
                Y1 = pos.Y,
                X2 = pos.X,
                Y2 = pos.Y,
                ColorHex = ActiveColorHex,
                BadgeNumber = nextBadge,
                FontSize = 18
            });
            CommitAndRefresh();
            return;
        }

        if (ActiveTool == AnnotationToolType.Text)
        {
            ShowInlineTextEditor(pos);
            return;
        }

        _isDrawing = true;
        _dragStart = pos;
        OverlayCanvas.CaptureMouse();

        _activeDraft = new AnnotationElement
        {
            ToolType = ActiveTool,
            X1 = pos.X,
            Y1 = pos.Y,
            X2 = pos.X,
            Y2 = pos.Y,
            ColorHex = ActiveColorHex,
            StrokeThickness = ActiveThickness,
            BlurRadius = 14
        };

        if (ActiveTool == AnnotationToolType.Freehand)
        {
            _activeDraft.Points.Add(new AnnotationPoint { X = pos.X, Y = pos.Y });
        }

        _activeVisual = CreatePreviewShape(_activeDraft);
        if (_activeVisual is not null)
        {
            OverlayCanvas.Children.Add(_activeVisual);
        }
    }

    private void OverlayCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDrawing || _activeDraft is null || _activeVisual is null) return;

        var pos = ClampToImage(e.GetPosition(OverlayCanvas));
        _activeDraft.X2 = pos.X;
        _activeDraft.Y2 = pos.Y;

        if (_activeDraft.ToolType == AnnotationToolType.Freehand && _activeVisual is Polyline poly)
        {
            _activeDraft.Points.Add(new AnnotationPoint { X = pos.X, Y = pos.Y });
            poly.Points.Add(pos);
            return;
        }

        UpdatePreviewShape(_activeDraft, _activeVisual);
    }

    private void OverlayCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDrawing || _activeDraft is null) return;
        _isDrawing = false;
        OverlayCanvas.ReleaseMouseCapture();

        var dx = Math.Abs(_activeDraft.X2 - _activeDraft.X1);
        var dy = Math.Abs(_activeDraft.Y2 - _activeDraft.Y1);
        var hasSize = _activeDraft.ToolType == AnnotationToolType.Freehand
            ? _activeDraft.Points.Count >= 3
            : (dx >= 6 || dy >= 6);

        if (_activeVisual is not null)
        {
            OverlayCanvas.Children.Remove(_activeVisual);
            _activeVisual = null;
        }

        if (hasSize)
        {
            PushUndoSnapshot();
            _annotations.Add(_activeDraft);
            _selectedId = _activeDraft.Id;
            CommitAndRefresh();
        }

        _activeDraft = null;
    }

    private void ShowInlineTextEditor(Point pos)
    {
        _pendingTextPoint = pos;
        InlineTextHost.IsHitTestVisible = true;
        InlineTextBox.Text = string.Empty;
        Canvas.SetLeft(InlineTextBox, Math.Max(4, Math.Min(pos.X, OverlayCanvas.Width - 160)));
        Canvas.SetTop(InlineTextBox, Math.Max(4, Math.Min(pos.Y, OverlayCanvas.Height - 40)));
        InlineTextBox.Visibility = Visibility.Visible;
        InlineTextBox.Focus();
    }

    private void HideInlineTextEditor(bool commit)
    {
        if (InlineTextBox.Visibility != Visibility.Visible) return;

        var txt = InlineTextBox.Text.Trim();
        InlineTextBox.Visibility = Visibility.Collapsed;
        InlineTextHost.IsHitTestVisible = false;

        if (commit && !string.IsNullOrWhiteSpace(txt) && _currentCapture is not null)
        {
            PushUndoSnapshot();
            _annotations.Add(new AnnotationElement
            {
                ToolType = AnnotationToolType.Text,
                X1 = _pendingTextPoint.X,
                Y1 = _pendingTextPoint.Y,
                X2 = _pendingTextPoint.X + 120,
                Y2 = _pendingTextPoint.Y + 28,
                ColorHex = ActiveColorHex,
                FontSize = 15,
                Text = txt
            });
            CommitAndRefresh();
        }
    }

    private void InlineTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            HideInlineTextEditor(commit: true);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            HideInlineTextEditor(commit: false);
        }
    }

    private void InlineTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        HideInlineTextEditor(commit: true);
    }

    private FrameworkElement? CreatePreviewShape(AnnotationElement el)
    {
        var color = (Color)ColorConverter.ConvertFromString(el.ColorHex);
        var brush = new SolidColorBrush(color);

        return el.ToolType switch
        {
            AnnotationToolType.Arrow => new Line
            {
                Stroke = brush,
                StrokeThickness = el.StrokeThickness,
                X1 = el.X1,
                Y1 = el.Y1,
                X2 = el.X2,
                Y2 = el.Y2,
                StrokeEndLineCap = PenLineCap.Triangle
            },
            AnnotationToolType.Rectangle => new Rectangle
            {
                Stroke = brush,
                StrokeThickness = el.StrokeThickness
            },
            AnnotationToolType.Ellipse => new Ellipse
            {
                Stroke = brush,
                StrokeThickness = el.StrokeThickness
            },
            AnnotationToolType.Highlight => new Rectangle
            {
                Fill = new SolidColorBrush(Color.FromArgb(95, color.R, color.G, color.B))
            },
            AnnotationToolType.Blur => new Rectangle
            {
                Fill = new SolidColorBrush(Color.FromArgb(120, 100, 116, 139)),
                Stroke = Brushes.SkyBlue,
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection([4, 3])
            },
            AnnotationToolType.Redact => new Rectangle
            {
                Fill = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                Stroke = Brushes.SlateGray,
                StrokeThickness = 1
            },
            AnnotationToolType.Freehand => new Polyline
            {
                Stroke = brush,
                StrokeThickness = el.StrokeThickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Points = [new Point(el.X1, el.Y1)]
            },
            _ => null
        };
    }

    private static void UpdatePreviewShape(AnnotationElement el, FrameworkElement visual)
    {
        if (visual is Line line)
        {
            line.X1 = el.X1;
            line.Y1 = el.Y1;
            line.X2 = el.X2;
            line.Y2 = el.Y2;
            return;
        }

        var left = Math.Min(el.X1, el.X2);
        var top = Math.Min(el.Y1, el.Y2);
        var w = Math.Max(2, Math.Abs(el.X2 - el.X1));
        var h = Math.Max(2, Math.Abs(el.Y2 - el.Y1));
        Canvas.SetLeft(visual, left);
        Canvas.SetTop(visual, top);
        visual.Width = w;
        visual.Height = h;
    }

    private string? HitTestAnnotation(Point p)
    {
        for (var i = _annotations.Count - 1; i >= 0; i--)
        {
            var bounds = GetElementBounds(_annotations[i]);
            bounds.Inflate(8, 8);
            if (bounds.Contains(p))
            {
                return _annotations[i].Id;
            }
        }
        return null;
    }

    private static Rect GetElementBounds(AnnotationElement el)
    {
        if (el.ToolType == AnnotationToolType.StepBadge)
        {
            return new Rect(el.X1 - 16, el.Y1 - 16, 32, 32);
        }

        if (el.ToolType == AnnotationToolType.Freehand && el.Points.Count > 0)
        {
            var minX = el.Points.Min(pt => pt.X);
            var minY = el.Points.Min(pt => pt.Y);
            var maxX = el.Points.Max(pt => pt.X);
            var maxY = el.Points.Max(pt => pt.Y);
            return new Rect(minX, minY, Math.Max(12, maxX - minX), Math.Max(12, maxY - minY));
        }

        var left = Math.Min(el.X1, el.X2);
        var top = Math.Min(el.Y1, el.Y2);
        var w = Math.Max(16, Math.Abs(el.X2 - el.X1));
        var h = Math.Max(16, Math.Abs(el.Y2 - el.Y1));
        return new Rect(left, top, w, h);
    }

    private Point ClampToImage(Point p)
    {
        var w = Math.Max(1, OverlayCanvas.Width);
        var h = Math.Max(1, OverlayCanvas.Height);
        return new Point(Math.Clamp(p.X, 0, w), Math.Clamp(p.Y, 0, h));
    }
}
