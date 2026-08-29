using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using ThinkShift.Hardware;

namespace ThinkShift.UI;

/// <summary>
/// Interactive fan curve editor with drag-to-draw control points on a Canvas.
/// X-axis = CPU Temperature (°C), Y-axis = Fan Speed (%).
/// Points can be dragged, added (left-click), and removed (right-click).
/// </summary>
public partial class FanCurveEditorControl : UserControl
{
    // ── Curve geometry ──
    private const int MinTempC = 30;
    private const int MaxTempC = 110;
    private const int MinSpeed = 0;
    private const int MaxSpeed = 100;
    private const int MinPoints = 2;

    // ── Drawing constants ──
    private const double PointRadius = 6;
    private const double HitTestRadius = 14;

    // ── State ──
    private FanCurveProfile _profile;
    private readonly List<Ellipse> _pointElements = new();
    private Polyline? _curveLine;
    private Ellipse? _hoverPoint;
    private Ellipse? _draggedPoint;
    private bool _isDragging;

    /// <summary>
    /// Raised whenever the fan curve is modified by the user.
    /// </summary>
    public event EventHandler<FanCurveProfile>? CurveChanged;

    /// <summary>
    /// Dependency property for the live CPU temperature (°C).
    /// Bind this to the ViewModel's CpuTempC to show a real-time indicator line.
    /// </summary>
    public static readonly DependencyProperty CurrentTemperatureProperty =
        DependencyProperty.Register(
            nameof(CurrentTemperature),
            typeof(double),
            typeof(FanCurveEditorControl),
            new FrameworkPropertyMetadata(50.0,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnCurrentTemperatureChanged));

    public double CurrentTemperature
    {
        get => (double)GetValue(CurrentTemperatureProperty);
        set => SetValue(CurrentTemperatureProperty, value);
    }

    private static void OnCurrentTemperatureChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FanCurveEditorControl control)
            control.RedrawCurve();
    }

    /// <summary>
    /// Gets or sets the current fan curve profile being edited.
    /// </summary>
    public FanCurveProfile CurrentProfile
    {
        get => _profile;
        set
        {
            _profile = value;
            RedrawCurve();
        }
    }

    public FanCurveEditorControl()
    {
        _profile = FanCurveProfile.Balanced;
        InitializeComponent();
        Loaded += (_, _) => RedrawCurve();
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Coordinate Conversion
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Converts a (tempC, speedPercent) pair to Canvas (X, Y) coordinates.
    /// </summary>
    private Point ToCanvas(int tempC, int speedPercent)
    {
        double w = CurveCanvas.ActualWidth;
        double h = CurveCanvas.ActualHeight;

        double x = (double)(tempC - MinTempC) / (MaxTempC - MinTempC) * w;
        double y = (1.0 - (double)(speedPercent - MinSpeed) / (MaxSpeed - MinSpeed)) * h;

        return new Point(x, y);
    }

    /// <summary>
    /// Converts Canvas (X, Y) coordinates back to (tempC, speedPercent).
    /// </summary>
    private (int tempC, int speed) FromCanvas(Point canvasPoint)
    {
        double w = CurveCanvas.ActualWidth;
        double h = CurveCanvas.ActualHeight;

        int tempC = (int)Math.Round(canvasPoint.X / w * (MaxTempC - MinTempC) + MinTempC);
        int speed = (int)Math.Round((1.0 - canvasPoint.Y / h) * (MaxSpeed - MinSpeed) + MinSpeed);

        return (Math.Clamp(tempC, MinTempC, MaxTempC), Math.Clamp(speed, MinSpeed, MaxSpeed));
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Drawing
    // ══════════════════════════════════════════════════════════════════════

    private void RedrawCurve()
    {
        CurveCanvas.Children.Clear();
        _pointElements.Clear();

        DrawGridLines();
        DrawCurveLine();
        DrawControlPoints();
        DrawLiveIndicator();
    }

    private void DrawGridLines()
    {
        double w = CurveCanvas.ActualWidth;
        double h = CurveCanvas.ActualHeight;

        // Horizontal lines at 25%, 50%, 75%
        foreach (int speed in new[] { 25, 50, 75 })
        {
            double y = ToCanvas(MinTempC, speed).Y;
            var line = new Line
            {
                X1 = 0, Y1 = y, X2 = w, Y2 = y,
                Stroke = (Brush)FindResource("DividerBrush"),
                StrokeThickness = 0.5,
                StrokeDashArray = new DoubleCollection { 4, 4 },
                IsHitTestVisible = false
            };
            CurveCanvas.Children.Add(line);
        }

        // Vertical lines at 50°C, 70°C, 90°C
        foreach (int temp in new[] { 50, 70, 90 })
        {
            double x = ToCanvas(temp, 0).X;
            var line = new Line
            {
                X1 = x, Y1 = 0, X2 = x, Y2 = h,
                Stroke = (Brush)FindResource("DividerBrush"),
                StrokeThickness = 0.5,
                StrokeDashArray = new DoubleCollection { 4, 4 },
                IsHitTestVisible = false
            };
            CurveCanvas.Children.Add(line);
        }
    }

    private void DrawCurveLine()
    {
        if (_profile.Points.Count < 2) return;

        var sorted = _profile.Points.OrderBy(p => p.TemperatureC).ToList();
        var pointCollection = new PointCollection();

        // Interpolate between points for a smooth curve
        for (int i = 0; i < sorted.Count - 1; i++)
        {
            var p0 = sorted[i];
            var p1 = sorted[i + 1];

            pointCollection.Add(ToCanvas(p0.TemperatureC, p0.FanSpeedPercent));

            // Add interpolated points for smoothness
            int steps = Math.Max(1, (p1.TemperatureC - p0.TemperatureC) / 2);
            for (int s = 1; s <= steps; s++)
            {
                double t = (double)s / steps;
                int temp = (int)(p0.TemperatureC + t * (p1.TemperatureC - p0.TemperatureC));
                int speed = (int)(p0.FanSpeedPercent + t * (p1.FanSpeedPercent - p0.FanSpeedPercent));
                pointCollection.Add(ToCanvas(temp, speed));
            }
        }

        // Add the last point
        pointCollection.Add(ToCanvas(sorted[^1].TemperatureC, sorted[^1].FanSpeedPercent));

        // Fill area under curve
        var fillPath = new Path
        {
            Stroke = Brushes.Transparent,
            Fill = new SolidColorBrush(Color.FromArgb(30, 0xE2, 0x26, 0x30)), // TrackPoint Red fill
            IsHitTestVisible = false
        };

        var fillGeometry = new PathGeometry();
        var figure = new PathFigure { StartPoint = pointCollection[0] };
        foreach (var pt in pointCollection)
            figure.Segments.Add(new LineSegment(pt, true));

        // Close to bottom
        figure.Segments.Add(new LineSegment(
            new Point(pointCollection[^1].X, CurveCanvas.ActualHeight), true));
        figure.Segments.Add(new LineSegment(
            new Point(pointCollection[0].X, CurveCanvas.ActualHeight), true));
        figure.IsClosed = true;
        fillGeometry.Figures.Add(figure);
        fillPath.Data = fillGeometry;
        CurveCanvas.Children.Add(fillPath);

        // Draw the curve line
        _curveLine = new Polyline
        {
            Points = pointCollection,
            Stroke = (Brush)FindResource("TrackPointRedBrush"),
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round,
            IsHitTestVisible = false
        };
        CurveCanvas.Children.Add(_curveLine);
    }

    private void DrawControlPoints()
    {
        foreach (var point in _profile.Points)
        {
            var pos = ToCanvas(point.TemperatureC, point.FanSpeedPercent);

            var ellipse = new Ellipse
            {
                Width = PointRadius * 2,
                Height = PointRadius * 2,
                Fill = (Brush)FindResource("TrackPointRedBrush"),
                Stroke = (Brush)FindResource("MatteBlackPrimaryBrush"),
                StrokeThickness = 2,
                Cursor = Cursors.Hand,
                Tag = point
            };

            // Tooltip showing temp/speed
            ellipse.ToolTip = $"{point.TemperatureC}°C → {point.FanSpeedPercent}%";

            // Position centered on the point
            Canvas.SetLeft(ellipse, pos.X - PointRadius);
            Canvas.SetTop(ellipse, pos.Y - PointRadius);
            Canvas.SetZIndex(ellipse, 10);

            CurveCanvas.Children.Add(ellipse);
            _pointElements.Add(ellipse);
        }
    }

    private void DrawLiveIndicator()
    {
        if (CurveCanvas.ActualWidth <= 0) return;

        int tempC = (int)Math.Round(CurrentTemperature);
        int fanSpeed = _activeFanCurve?.InterpolateFanSpeed(tempC) ?? 0;

        // Vertical line at current temperature
        double x = ToCanvas(tempC, 0).X;
        var tempLine = new Line
        {
            X1 = x, Y1 = 0, X2 = x, Y2 = CurveCanvas.ActualHeight,
            Stroke = new SolidColorBrush(Color.FromArgb(180, 0x42, 0xA5, 0xF5)),
            StrokeThickness = 1.5,
            StrokeDashArray = new DoubleCollection { 6, 3 },
            IsHitTestVisible = false
        };
        Canvas.SetZIndex(tempLine, 5);
        CurveCanvas.Children.Add(tempLine);

        // Horizontal line at interpolated fan speed
        double y = ToCanvas(0, fanSpeed).Y;
        var speedLine = new Line
        {
            X1 = 0, Y1 = y, X2 = CurveCanvas.ActualWidth, Y2 = y,
            Stroke = new SolidColorBrush(Color.FromArgb(120, 0x42, 0xA5, 0xF5)),
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 4 },
            IsHitTestVisible = false
        };
        Canvas.SetZIndex(speedLine, 4);
        CurveCanvas.Children.Add(speedLine);

        // Intersection dot
        var dot = new Ellipse
        {
            Width = 8, Height = 8,
            Fill = new SolidColorBrush(Color.FromArgb(220, 0x42, 0xA5, 0xF5)),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(dot, x - 4);
        Canvas.SetTop(dot, y - 4);
        Canvas.SetZIndex(dot, 6);
        CurveCanvas.Children.Add(dot);

        // Temperature label
        var label = new System.Windows.Controls.TextBlock
        {
            Text = $"{tempC}°C → {fanSpeed}%",
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromArgb(220, 0x42, 0xA5, 0xF5)),
            IsHitTestVisible = false
        };
        Canvas.SetLeft(label, x + 6);
        Canvas.SetTop(label, y - 16);
        Canvas.SetZIndex(label, 7);
        CurveCanvas.Children.Add(label);
    }

    private FanCurveProfile? _activeFanCurve;

    /// <summary>
    /// Sets the active fan curve for live indicator calculations.
    /// Called by the ViewModel when the curve changes.
    /// </summary>
    public void SetActiveFanCurve(FanCurveProfile profile)
    {
        _activeFanCurve = profile;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Mouse Interaction
    // ══════════════════════════════════════════════════════════════════════

    private void OnCanvasMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;

        var pos = e.GetPosition(CurveCanvas);

        // Check if clicking on an existing point (start drag)
        var hitPoint = FindPointAtPosition(pos);
        if (hitPoint != null)
        {
            _draggedPoint = hitPoint;
            _isDragging = true;
            _draggedPoint.CaptureMouse();
            return;
        }

        // Otherwise, add a new point
        var (tempC, speed) = FromCanvas(pos);

        // Don't add if too close to an existing point
        if (_profile.Points.Any(p =>
            Math.Abs(p.TemperatureC - tempC) < 3 && Math.Abs(p.FanSpeedPercent - speed) < 3))
            return;

        _profile.Points.Add(FanCurvePoint.Create(tempC, speed));
        RedrawCurve();
        CurveChanged?.Invoke(this, _profile);
    }

    private void OnCanvasMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging || _draggedPoint == null) return;

        var pos = e.GetPosition(CurveCanvas);
        var (tempC, speed) = FromCanvas(pos);

        // Find the point being dragged and update it
        if (_draggedPoint.Tag is FanCurvePoint original)
        {
            var index = _profile.Points.IndexOf(original);
            if (index >= 0)
            {
                _profile.Points[index] = FanCurvePoint.Create(tempC, speed);
                _draggedPoint.Tag = _profile.Points[index];
                _draggedPoint.ToolTip = $"{tempC}°C → {speed}%";
                RedrawCurve();
            }
        }
    }

    private void OnCanvasMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDragging && _draggedPoint != null)
        {
            _draggedPoint.ReleaseMouseCapture();
            _isDragging = false;
            _draggedPoint = null;
            CurveChanged?.Invoke(this, _profile);
        }
    }

    private void OnCanvasRightClick(object sender, MouseButtonEventArgs e)
    {
        var pos = e.GetPosition(CurveCanvas);
        var hitPoint = FindPointAtPosition(pos);

        if (hitPoint?.Tag is FanCurvePoint pointToRemove)
        {
            // Don't allow removing if below minimum points
            if (_profile.Points.Count <= MinPoints) return;

            _profile.Points.Remove(pointToRemove);
            RedrawCurve();
            CurveChanged?.Invoke(this, _profile);
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Hit Testing
    // ══════════════════════════════════════════════════════════════════════

    private Ellipse? FindPointAtPosition(Point position)
    {
        foreach (var ellipse in _pointElements)
        {
            double cx = Canvas.GetLeft(ellipse) + PointRadius;
            double cy = Canvas.GetTop(ellipse) + PointRadius;

            double dist = Math.Sqrt(Math.Pow(position.X - cx, 2) + Math.Pow(position.Y - cy, 2));

            if (dist <= HitTestRadius)
                return ellipse;
        }

        return null;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Preset Handlers
    // ══════════════════════════════════════════════════════════════════════

    private void OnPresetSilent(object sender, RoutedEventArgs e)
    {
        CurrentProfile = FanCurveProfile.Silent;
        CurveChanged?.Invoke(this, _profile);
    }

    private void OnPresetBalanced(object sender, RoutedEventArgs e)
    {
        CurrentProfile = FanCurveProfile.Balanced;
        CurveChanged?.Invoke(this, _profile);
    }

    private void OnPresetAggressive(object sender, RoutedEventArgs e)
    {
        CurrentProfile = FanCurveProfile.Aggressive;
        CurveChanged?.Invoke(this, _profile);
    }

    private void OnCanvasSizeChanged(object sender, SizeChangedEventArgs e)
    {
        RedrawCurve();
    }
}
