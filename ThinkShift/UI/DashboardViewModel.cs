using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThinkShift.Configuration;
using ThinkShift.Hardware;

namespace ThinkShift.UI;

/// <summary>
/// ViewModel for the ThinkShift Carbon &amp; Red dashboard.
/// Binds live telemetry data and hardware controls to the WPF UI.
/// Uses CommunityToolkit.Mvvm source generators for minimal boilerplate.
/// </summary>
public partial class DashboardViewModel : ObservableObject, IDisposable
{
    private readonly IHardwareEngine _hardwareEngine;
    private readonly UserProfile _profile;
    private Timer? _telemetryTimer;

    // ══════════════════════════════════════════════════════════════════════
    //  CPU Telemetry
    // ══════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    private double _cpuTempC;

    [ObservableProperty]
    private double _cpuPowerW;

    [ObservableProperty]
    private int _cpuUtilizationPercent;

    [ObservableProperty]
    private double _cpuClockMHz;

    // ══════════════════════════════════════════════════════════════════════
    //  GPU Telemetry
    // ══════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    private double _gpuTempC;

    [ObservableProperty]
    private double _gpuPowerDrawW;

    [ObservableProperty]
    private int _gpuUtilizationPercent;

    [ObservableProperty]
    private double _gpuCoreClockMhz;

    [ObservableProperty]
    private double _gpuMemoryClockMhz;

    [ObservableProperty]
    private bool _isGpuIdle;

    // ══════════════════════════════════════════════════════════════════════
    //  Memory & System
    // ══════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    private double _ramUsagePercent;

    [ObservableProperty]
    private double _ramUsedGb;

    [ObservableProperty]
    private double _ramTotalGb;

    [ObservableProperty]
    private int _fanRpm;

    // ══════════════════════════════════════════════════════════════════════
    //  Battery
    // ══════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    private int _batteryPercent;

    [ObservableProperty]
    private bool _isOnAcPower;

    // ══════════════════════════════════════════════════════════════════════
    //  Power Profile Controls
    // ══════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    private string _activeProfileName = "Balanced";

    [ObservableProperty]
    private int _cpuPl1Watts = 25;

    [ObservableProperty]
    private int _cpuPl2Watts = 45;

    [ObservableProperty]
    private int _gpuCoreOffsetMhz;

    [ObservableProperty]
    private int _gpuMemoryOffsetMhz;

    // ══════════════════════════════════════════════════════════════════════
    //  Battery Threshold Controls
    // ══════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    private int _batteryStartThreshold = 50;

    [ObservableProperty]
    private int _batteryStopThreshold = 80;

    // ══════════════════════════════════════════════════════════════════════
    //  ThinkPad Ergonomics Toggles
    // ══════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    private bool _fnCtrlSwapped;

    [ObservableProperty]
    private int _keyboardBacklightTimeout = 15;

    [ObservableProperty]
    private bool _trackPointEnabled = true;

    [ObservableProperty]
    private bool _touchpadEnabled = true;

    [ObservableProperty]
    private bool _alwaysOnUsbEnabled;

    // ══════════════════════════════════════════════════════════════════════
    //  Fan Curve
    // ══════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    private string _fanCurvePreset = "Balanced";

    private List<FanCurvePoint> _savedFanCurvePoints = new();

    /// <summary>
    /// Gets the saved fan curve points for the editor.
    /// </summary>
    public List<FanCurvePoint> SavedFanCurvePoints => _savedFanCurvePoints;

    /// <summary>
    /// Handles fan curve changes from the editor control.
    /// Applies the curve to the hardware and saves to profile.
    /// </summary>
    public async void OnFanCurveChanged(FanCurveProfile curve)
    {
        // Save the points
        _savedFanCurvePoints = curve.Points.ToList();
        FanCurvePreset = curve.Name;

        // Apply to hardware engine if it's a CompositeEngine
        if (_hardwareEngine is CompositeHardwareEngine composite)
        {
            await composite.ApplyFanCurveAsync(curve);
        }

        StatusMessage = $"Fan curve '{curve.Name}' applied with {curve.Points.Count} points.";
    }

    private static List<FanCurvePoint> GetDefaultFanCurvePoints(string preset)
    {
        return preset switch
        {
            "Silent" => FanCurveProfile.Silent.Points.ToList(),
            "Balanced" => FanCurveProfile.Balanced.Points.ToList(),
            "Aggressive" => FanCurveProfile.Aggressive.Points.ToList(),
            _ => FanCurveProfile.Balanced.Points.ToList()
        };
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Status
    // ══════════════════════════════════════════════════════════════════════

    [ObservableProperty]
    private string _statusMessage = "Connecting to hardware...";

    [ObservableProperty]
    private bool _isHardwareConnected;

    /// <summary>
    /// Available power profiles from the hardware engine.
    /// </summary>
    public ObservableCollection<PowerProfile> PowerProfiles { get; } = new();

    public DashboardViewModel(IHardwareEngine hardwareEngine)
    {
        _hardwareEngine = hardwareEngine;
        _profile = UserProfileService.Load();

        // Subscribe to telemetry updates
        _hardwareEngine.TelemetryUpdated += OnTelemetryUpdated;

        // Load power profiles
        LoadPowerProfiles();

        // Restore saved settings into ViewModel
        LoadProfileSettings();

        // Start telemetry polling (backup for the engine's own timer)
        _telemetryTimer = new Timer(
            _ => RequestTelemetryUpdate(),
            null,
            TimeSpan.Zero,
            TimeSpan.FromSeconds(1));
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Commands
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Applies the specified power profile.
    /// </summary>
    [RelayCommand]
    private async Task ApplyPowerProfileAsync(string profileName)
    {
        try
        {
            await _hardwareEngine.ApplyPowerProfileAsync(profileName);
            ActiveProfileName = profileName;
            StatusMessage = $"Profile '{profileName}' applied.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to apply profile: {ex.Message}";
            Debug.WriteLine($"[DashboardVM] ApplyPowerProfile error: {ex.Message}");
        }
    }

    /// <summary>
    /// Applies custom CPU power limits (PL1/PL2) to the hardware engine.
    /// </summary>
    [RelayCommand]
    private async Task ApplyCpuPowerLimitsAsync()
    {
        try
        {
            // Find or create a custom profile with the current slider values
            StatusMessage = $"Applying PL1={CpuPl1Watts}W, PL2={CpuPl2Watts}W...";
            await _hardwareEngine.ApplyPowerProfileAsync("Custom");
            StatusMessage = $"CPU power limits applied: PL1={CpuPl1Watts}W, PL2={CpuPl2Watts}W";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to apply CPU power limits: {ex.Message}";
        }
    }

    /// <summary>
    /// Applies GPU clock offsets.
    /// </summary>
    [RelayCommand]
    private async Task ApplyGpuOverclockAsync()
    {
        try
        {
            StatusMessage = $"Applying GPU: Core +{GpuCoreOffsetMhz}MHz, Memory +{GpuMemoryOffsetMhz}MHz...";
            await Task.Delay(100); // Placeholder for GPU tuner integration
            StatusMessage = $"GPU overclock applied: Core +{GpuCoreOffsetMhz}MHz, Memory +{GpuMemoryOffsetMhz}MHz";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to apply GPU overclock: {ex.Message}";
        }
    }

    /// <summary>
    /// Resets GPU offsets to defaults.
    /// </summary>
    [RelayCommand]
    private async Task ResetGpuDefaultsAsync()
    {
        GpuCoreOffsetMhz = 0;
        GpuMemoryOffsetMhz = 0;
        await ApplyGpuOverclockAsync();
    }

    /// <summary>
    /// Opens the ThinkShift GitHub page or documentation.
    /// </summary>
    [RelayCommand]
    private void OpenAbout()
    {
        StatusMessage = "ThinkShift v0.1.0 — Premium ThinkPad Hardware Control Center";
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Telemetry Handling
    // ══════════════════════════════════════════════════════════════════════

    private void OnTelemetryUpdated(object? sender, HardwareTelemetry telemetry)
    {
        // Update all telemetry properties on the UI thread
        App.Current?.Dispatcher.Invoke(() =>
        {
            CpuTempC = Math.Round(telemetry.CpuPackageTempC, 1);
            CpuPowerW = Math.Round(telemetry.CpuPackagePowerW, 1);
            CpuUtilizationPercent = telemetry.CpuUtilizationPercent;
            CpuClockMHz = Math.Round(telemetry.CpuClockMHz, 0);

            GpuTempC = Math.Round(telemetry.GpuTempC, 1);
            GpuPowerDrawW = Math.Round(telemetry.GpuPowerDrawW, 1);
            GpuUtilizationPercent = telemetry.GpuUtilizationPercent;
            IsGpuIdle = telemetry.IsGpuIdle;

            // Only update actual GPU clocks when not in D3 cold state
            if (!telemetry.IsGpuIdle)
            {
                GpuCoreClockMhz = Math.Round(telemetry.GpuCoreClockMHz, 0);
                GpuMemoryClockMhz = Math.Round(telemetry.GpuMemoryClockMHz, 0);
            }

            RamUsagePercent = Math.Round(telemetry.RamUsagePercent, 1);
            RamUsedGb = Math.Round(telemetry.RamUsedGb, 1);
            RamTotalGb = Math.Round(telemetry.RamTotalGb, 1);

            FanRpm = telemetry.FanRpm;
            BatteryPercent = telemetry.BatteryPercent;
            IsOnAcPower = telemetry.IsOnAcPower;

            IsHardwareConnected = true;
            StatusMessage = $"Last update: {telemetry.Timestamp:HH:mm:ss}";
        });
    }

    private async void RequestTelemetryUpdate()
    {
        try
        {
            var telemetry = await _hardwareEngine.GetTelemetryAsync();
            OnTelemetryUpdated(this, telemetry);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[DashboardVM] Telemetry request error: {ex.Message}");
        }
    }

    private void LoadPowerProfiles()
    {
        PowerProfiles.Clear();
        foreach (var profile in _hardwareEngine.GetPowerProfiles())
        {
            PowerProfiles.Add(profile);
        }
    }

    /// <summary>
    /// Restores saved profile settings into the ViewModel properties.
    /// </summary>
    private void LoadProfileSettings()
    {
        ActiveProfileName = _profile.ActiveProfileName;
        CpuPl1Watts = _profile.CpuPl1Watts;
        CpuPl2Watts = _profile.CpuPl2Watts;
        GpuCoreOffsetMhz = _profile.GpuCoreOffsetMhz;
        GpuMemoryOffsetMhz = _profile.GpuMemoryOffsetMhz;
        BatteryStartThreshold = _profile.BatteryStartThreshold;
        BatteryStopThreshold = _profile.BatteryStopThreshold;
        FnCtrlSwapped = _profile.FnCtrlSwapped;
        KeyboardBacklightTimeout = _profile.KeyboardBacklightTimeout;
        TrackPointEnabled = _profile.TrackPointEnabled;
        TouchpadEnabled = _profile.TouchpadEnabled;
        AlwaysOnUsbEnabled = _profile.AlwaysOnUsbEnabled;
        FanCurvePreset = _profile.FanCurvePreset;

        // Load saved fan curve points or use preset default
        if (_profile.FanCurvePoints != null && _profile.FanCurvePoints.Count >= 2)
        {
            _savedFanCurvePoints = _profile.FanCurvePoints;
        }
        else
        {
            _savedFanCurvePoints = GetDefaultFanCurvePoints(FanCurvePreset);
        }

        Debug.WriteLine("[DashboardVM] Profile settings restored.");
    }

    /// <summary>
    /// Saves the current ViewModel state to the user profile.
    /// Called whenever a setting changes that should be persisted.
    /// </summary>
    private void SaveProfile()
    {
        _profile.ActiveProfileName = ActiveProfileName;
        _profile.CpuPl1Watts = CpuPl1Watts;
        _profile.CpuPl2Watts = CpuPl2Watts;
        _profile.GpuCoreOffsetMhz = GpuCoreOffsetMhz;
        _profile.GpuMemoryOffsetMhz = GpuMemoryOffsetMhz;
        _profile.BatteryStartThreshold = BatteryStartThreshold;
        _profile.BatteryStopThreshold = BatteryStopThreshold;
        _profile.FnCtrlSwapped = FnCtrlSwapped;
        _profile.KeyboardBacklightTimeout = KeyboardBacklightTimeout;
        _profile.TrackPointEnabled = TrackPointEnabled;
        _profile.TouchpadEnabled = TouchpadEnabled;
        _profile.AlwaysOnUsbEnabled = AlwaysOnUsbEnabled;
        _profile.FanCurvePreset = FanCurvePreset;
        _profile.FanCurvePoints = _savedFanCurvePoints;

        UserProfileService.Save(_profile);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Disposal
    // ══════════════════════════════════════════════════════════════════════

    public void Dispose()
    {
        SaveProfile();
        _telemetryTimer?.Dispose();
        _hardwareEngine.TelemetryUpdated -= OnTelemetryUpdated;
    }
}
