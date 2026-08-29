using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using ThinkShift.Hardware;

namespace ThinkShift.UI;

/// <summary>
/// LiveCharts2-powered telemetry chart showing CPU temperature and GPU power draw
/// over a rolling 60-second window. Updates in real-time from the hardware engine.
/// </summary>
public partial class TelemetryChartControl : System.Windows.Controls.UserControl, INotifyPropertyChanged
{
    // Rolling data buffer (60 seconds at 1Hz)
    private const int MaxDataPoints = 60;
    private readonly ObservableCollection<ObservablePoint> _cpuTempData = new();
    private readonly ObservableCollection<ObservablePoint> _gpuPowerData = new();
    private DateTime _startTime;

    public ISeries[] CpuTempSeries { get; set; }
    public ISeries[] GpuPowerSeries { get; set; }
    public Axis[] CpuTempXAxes { get; set; }
    public Axis[] GpuPowerXAxes { get; set; }
    public Axis[] CpuTempYAxes { get; set; }
    public Axis[] GpuPowerYAxes { get; set; }

    public TelemetryChartControl()
    {
        _startTime = DateTime.Now;

        // ── CPU Temperature Series ──
        CpuTempSeries = new ISeries[]
        {
            new LineSeries<ObservablePoint>
            {
                Values = _cpuTempData,
                Name = "CPU Temp",
                Stroke = new SolidColorPaint(new SKColor(0xE2, 0x26, 0x30), 2), // TrackPoint Red
                Fill = new SolidColorPaint(new SKColor(0xE2, 0x26, 0x30, 40)),
                GeometrySize = 0,
                LineSmoothness = 0.4,
                AnimationsSpeed = TimeSpan.FromMilliseconds(150)
            }
        };

        // ── GPU Power Series ──
        GpuPowerSeries = new ISeries[]
        {
            new LineSeries<ObservablePoint>
            {
                Values = _gpuPowerData,
                Name = "GPU Power",
                Stroke = new SolidColorPaint(new SKColor(0x42, 0xA5, 0xF5), 2), // Blue accent
                Fill = new SolidColorPaint(new SKColor(0x42, 0xA5, 0xF5, 40)),
                GeometrySize = 0,
                LineSmoothness = 0.4,
                AnimationsSpeed = TimeSpan.FromMilliseconds(150)
            }
        };

        // ── Axes ──
        CpuTempXAxes = CreateXAxis("Time (s)");
        GpuPowerXAxes = CreateXAxis("Time (s)");

        CpuTempYAxes = CreateYAxis("°C", 30, 100);
        GpuPowerYAxes = CreateYAxis("W", 0, 30);

        InitializeComponent();
        DataContext = this;
    }

    /// <summary>
    /// Pushes a new telemetry snapshot into the chart buffers.
    /// Call this from the ViewModel or a polling timer.
    /// </summary>
    public void AddDataPoint(HardwareTelemetry telemetry)
    {
        var elapsed = (DateTime.Now - _startTime).TotalSeconds;

        // CPU Temperature
        _cpuTempData.Add(new ObservablePoint(elapsed, Math.Round(telemetry.CpuPackageTempC, 1)));
        if (_cpuTempData.Count > MaxDataPoints)
            _cpuTempData.RemoveAt(0);

        // GPU Power
        _gpuPowerData.Add(new ObservablePoint(elapsed, Math.Round(telemetry.GpuPowerDrawW, 1)));
        if (_gpuPowerData.Count > MaxDataPoints)
            _gpuPowerData.RemoveAt(0);
    }

    /// <summary>
    /// Clears all chart data.
    /// </summary>
    public void ClearData()
    {
        _cpuTempData.Clear();
        _gpuPowerData.Clear();
        _startTime = DateTime.Now;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Axis Helpers
    // ══════════════════════════════════════════════════════════════════════

    private static Axis[] CreateXAxis(string label)
    {
        return new Axis[]
        {
            new Axis
            {
                Name = label,
                NamePaint = new SolidColorPaint(new SKColor(0x88, 0x88, 0x88)),
                LabelsPaint = new SolidColorPaint(new SKColor(0x88, 0x88, 0x88)),
                SeparatorsPaint = new SolidColorPaint(new SKColor(0x33, 0x33, 0x33)),
                MinStep = 10,
                MaxLimit = 60,
                MinLimit = 0
            }
        };
    }

    private static Axis[] CreateYAxis(string label, double min, double max)
    {
        return new Axis[]
        {
            new Axis
            {
                Name = label,
                NamePaint = new SolidColorPaint(new SKColor(0x88, 0x88, 0x88)),
                LabelsPaint = new SolidColorPaint(new SKColor(0x88, 0x88, 0x88)),
                SeparatorsPaint = new SolidColorPaint(new SKColor(0x33, 0x33, 0x33)),
                MinLimit = min,
                MaxLimit = max
            }
        };
    }

    // ══════════════════════════════════════════════════════════════════════
    //  INotifyPropertyChanged
    // ══════════════════════════════════════════════════════════════════════

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
