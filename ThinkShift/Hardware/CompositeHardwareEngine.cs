using System.Diagnostics;
using ThinkShift.Hardware.Wmi;

namespace ThinkShift.Hardware;

/// <summary>
/// Unified hardware engine that combines all subsystems:
/// - LibreHardwareMonitorLib for CPU/GPU telemetry and MSR power limits
/// - NvAPIWrapper for NVIDIA GPU overclocking
/// - Lenovo WMI for battery thresholds and BIOS settings
///
/// This is the real engine used in production. Replace <see cref="StubHardwareEngine"/>
/// in App.xaml.cs once all subsystems are verified working on target hardware.
/// </summary>
public sealed class CompositeHardwareEngine : IHardwareEngine
{
    private readonly LibreHardwareEngine _telemetryEngine;
    private readonly NvidiaGpuTuner _gpuTuner;
    private readonly LenovoWmiProvider _wmiProvider;
    private Timer? _telemetryTimer;

    public event EventHandler<HardwareTelemetry>? TelemetryUpdated;

    public bool IsTelemetryAvailable { get; private set; }
    public bool IsGpuAvailable { get; private set; }
    public bool IsWmiAvailable { get; private set; }

    public LibreHardwareEngine TelemetryEngine => _telemetryEngine;
    public NvidiaGpuTuner GpuTuner => _gpuTuner;
    public LenovoWmiProvider WmiProvider => _wmiProvider;

    public CompositeHardwareEngine()
    {
        _telemetryEngine = new LibreHardwareEngine();
        _gpuTuner = new NvidiaGpuTuner();
        _wmiProvider = new LenovoWmiProvider();
    }

    public async Task InitializeAsync()
    {
        // Initialize subsystems in parallel
        var telemetryTask = InitializeTelemetryAsync();
        var gpuTask = InitializeGpuAsync();
        var wmiTask = InitializeWmiAsync();

        await Task.WhenAll(telemetryTask, gpuTask, wmiTask);

        // Subscribe to telemetry updates from the engine
        _telemetryEngine.TelemetryUpdated += OnEngineTelemetryUpdated;

        // Start our own polling loop as backup
        _telemetryTimer = new Timer(
            _ => PollTelemetry(),
            null,
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(1));

        Debug.WriteLine($"[CompositeEngine] Initialized: Telemetry={IsTelemetryAvailable}, " +
                        $"GPU={IsGpuAvailable}, WMI={IsWmiAvailable}");
    }

    public async Task<HardwareTelemetry> GetTelemetryAsync()
    {
        var baseTelemetry = await _telemetryEngine.GetTelemetryAsync();

        // Enrich with GPU data if available
        if (IsGpuAvailable)
        {
            var gpuTelemetry = _gpuTuner.GetTelemetry();
            return baseTelemetry with
            {
                GpuTempC = gpuTelemetry.TemperatureC,
                GpuPowerDrawW = gpuTelemetry.PowerDrawW,
                GpuUtilizationPercent = gpuTelemetry.UtilizationPercent,
                GpuCoreClockMHz = gpuTelemetry.CoreClockMhz,
                GpuMemoryClockMHz = gpuTelemetry.MemoryClockMhz,
                IsGpuIdle = gpuTelemetry.IsInD3ColdState
            };
        }

        return baseTelemetry;
    }

    public IReadOnlyList<PowerProfile> GetPowerProfiles()
    {
        return _telemetryEngine.GetPowerProfiles();
    }

    public async Task ApplyPowerProfileAsync(string profileName)
    {
        var profiles = GetPowerProfiles();
        var profile = profiles.FirstOrDefault(p =>
            string.Equals(p.Name, profileName, StringComparison.OrdinalIgnoreCase));

        if (profile == null)
        {
            Debug.WriteLine($"[CompositeEngine] Unknown profile: {profileName}");
            return;
        }

        // Apply CPU power limits via MSR
        if (profile.CpuPl1Watts.HasValue && profile.CpuPl2Watts.HasValue)
        {
            await _telemetryEngine.ApplyPowerProfileAsync(profileName);
        }

        // Apply GPU clock offsets via NVAPI
        if (IsGpuAvailable)
        {
            if (profile.GpuCoreClockOffsetMhz.HasValue)
                _gpuTuner.SetCoreClockOffset(profile.GpuCoreClockOffsetMhz.Value);

            if (profile.GpuMemoryClockOffsetMhz.HasValue)
                _gpuTuner.SetMemoryClockOffset(profile.GpuMemoryClockOffsetMhz.Value);
        }

        Debug.WriteLine($"[CompositeEngine] Applied profile: {profileName}");
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Public convenience methods for subsystem access
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>Sets battery charge thresholds via WMI.</summary>
    public async Task<(WmiResult start, WmiResult stop)> SetBatteryThresholdsAsync(
        int startPercent, int stopPercent)
    {
        if (!IsWmiAvailable)
        {
            Debug.WriteLine("[CompositeEngine] WMI not available for battery thresholds.");
            return (WmiResult.Failure(-1, "WMI not available."),
                    WmiResult.Failure(-1, "WMI not available."));
        }

        return await _wmiProvider.SetBatteryThresholdsAsync(startPercent, stopPercent);
    }

    /// <summary>Sets a BIOS setting via WMI.</summary>
    public async Task<WmiResult> SetBiosSettingAsync(string settingName, string value)
    {
        if (!IsWmiAvailable)
            return WmiResult.Failure(-1, "WMI not available.");

        return await _wmiProvider.SetBiosSettingAsync(settingName, value);
    }

    /// <summary>Applies GPU clock and voltage offsets via NVAPI.</summary>
    public GpuTuningResult ApplyGpuTuning(int coreOffsetMhz, int memoryOffsetMhz,
                                           int voltageOffsetMv = 0)
    {
        if (!IsGpuAvailable)
        {
            return new GpuTuningResult
            {
                CoreClockOffsetMhz = coreOffsetMhz,
                MemoryClockOffsetMhz = memoryOffsetMhz,
                VoltageOffsetMv = voltageOffsetMv
            };
        }

        return _gpuTuner.ApplyProfile(coreOffsetMhz, memoryOffsetMhz, voltageOffsetMv);
    }

    /// <summary>Reads current GPU telemetry.</summary>
    public GpuTelemetry? GetGpuTelemetry()
    {
        return IsGpuAvailable ? _gpuTuner.GetTelemetry() : null;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Fan Curve Control
    // ══════════════════════════════════════════════════════════════════════

    private FanCurveProfile? _activeFanCurve;
    private Timer? _fanControlTimer;

    /// <summary>
    /// Applies a fan curve profile. Starts a polling loop that reads CPU temp
    /// and sets fan speed via WMI EC (Embedded Controller) commands.
    /// </summary>
    public async Task ApplyFanCurveAsync(FanCurveProfile curve)
    {
        _activeFanCurve = curve;
        Debug.WriteLine($"[CompositeEngine] Fan curve '{curve.Name}' applied with {curve.Points.Count} points.");

        // Stop any existing fan control timer
        _fanControlTimer?.Dispose();

        // Start polling at 2-second intervals
        _fanControlTimer = new Timer(
            async _ => await ApplyFanSpeedFromCurve(),
            null,
            TimeSpan.FromSeconds(1),
            TimeSpan.FromSeconds(2));

        await Task.CompletedTask;
    }

    /// <summary>
    /// Reads current CPU temp and interpolates the target fan speed from the curve.
    /// Sends the speed to the EC via WMI if available.
    /// </summary>
    private async Task ApplyFanSpeedFromCurve()
    {
        if (_activeFanCurve == null || !IsWmiAvailable) return;

        try
        {
            var telemetry = await GetTelemetryAsync();
            int tempC = (int)Math.Round(telemetry.CpuPackageTempC);
            int targetSpeed = _activeFanCurve.InterpolateFanSpeed(tempC);

            // Write fan speed via Lenovo WMI EC method
            // The WMI method takes a speed value 0-255 (EC scale)
            int ecSpeed = (int)Math.Round(targetSpeed * 255.0 / 100.0);

            await _wmiProvider.SetBiosSettingAsync("FanSpeedControl", ecSpeed.ToString());

            Debug.WriteLine($"[CompositeEngine] Fan curve: CPU {tempC}°C → {targetSpeed}% (EC: {ecSpeed})");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[CompositeEngine] Fan curve error: {ex.Message}");
        }
    }

    public void Dispose()
    {
        _fanControlTimer?.Dispose();
        _telemetryTimer?.Dispose();
        _telemetryEngine.TelemetryUpdated -= OnEngineTelemetryUpdated;
        _telemetryEngine.Dispose();
        _gpuTuner.Dispose();
        _wmiProvider.Dispose();
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Private helpers
    // ══════════════════════════════════════════════════════════════════════

    private async Task InitializeTelemetryAsync()
    {
        try
        {
            await _telemetryEngine.InitializeAsync();
            IsTelemetryAvailable = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[CompositeEngine] Telemetry init failed: {ex.Message}");
            IsTelemetryAvailable = false;
        }
    }

    private async Task InitializeGpuAsync()
    {
        try
        {
            IsGpuAvailable = await _gpuTuner.InitializeAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[CompositeEngine] GPU init failed: {ex.Message}");
            IsGpuAvailable = false;
        }
    }

    private async Task InitializeWmiAsync()
    {
        try
        {
            IsWmiAvailable = await _wmiProvider.ProbeAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[CompositeEngine] WMI probe failed: {ex.Message}");
            IsWmiAvailable = false;
        }
    }

    private void OnEngineTelemetryUpdated(object? sender, HardwareTelemetry telemetry)
    {
        // Enrich with GPU data if available
        if (IsGpuAvailable)
        {
            var gpu = _gpuTuner.GetTelemetry();
            telemetry = telemetry with
            {
                GpuTempC = gpu.TemperatureC,
                GpuPowerDrawW = gpu.PowerDrawW,
                GpuUtilizationPercent = gpu.UtilizationPercent,
                GpuCoreClockMHz = gpu.CoreClockMhz,
                GpuMemoryClockMHz = gpu.MemoryClockMhz,
                IsGpuIdle = gpu.IsInD3ColdState
            };
        }

        TelemetryUpdated?.Invoke(this, telemetry);
    }

    private async void PollTelemetry()
    {
        try
        {
            var telemetry = await GetTelemetryAsync();
            TelemetryUpdated?.Invoke(this, telemetry);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[CompositeEngine] Poll error: {ex.Message}");
        }
    }
}
