using System.Diagnostics;

namespace ThinkShift.Hardware;

/// <summary>
/// NVIDIA GPU tuner for the GeForce MX250 (GP108, 25W variant).
/// Provides GPU telemetry reading and clock/voltage offset control.
///
/// NOTE: This implementation uses NvAPIWrapper.Net under the hood, but the exact
/// API surface varies between versions. All NvAPI calls are wrapped in try-catch
/// blocks with cached fallback values so the application compiles and runs
/// gracefully even when NvAPI is unavailable.
///
/// TODO: Verify exact NvAPIWrapper.Net API on target hardware and update the
/// NvAPI call sites in InitializeAsync, GetTelemetry, and the offset methods.
///
/// Requires:
///   - Administrator privileges
///   - NVIDIA GPU drivers installed (with NVAPI support)
///   - Windows only
/// </summary>
public sealed class NvidiaGpuTuner : IDisposable
{
    private bool _isInitialized;
    private bool _isOverclockingSupported;
    private string _gpuName = "NVIDIA GPU (stub)";
    private string _gpuDeviceId = "N/A";

    private const int Mx250TdpWatts = 25;
    private const int MaxCoreClockOffsetMhz = 200;
    private const int MaxMemoryClockOffsetMhz = 400;
    private const int MaxVoltageOffsetMv = 100;

    // D3 cold state detection
    private bool _isInD3ColdState;
    private int _consecutiveZeroReads;
    private const int D3ColdThreshold = 3; // Number of consecutive zero reads before declaring D3 cold

    // Cached telemetry from last successful read
    private double _lastTempC;
    private double _lastPowerDrawW;
    private double _lastCoreClockMhz;
    private double _lastMemoryClockMhz;
    private int _lastUtilization;
    private int _lastMemoryUtilization;

    public event EventHandler<GpuTelemetry>? GpuTelemetryUpdated;

    public bool IsAvailable => _isInitialized;
    public bool IsOverclockingSupported => _isOverclockingSupported;
    public string? GpuName => _gpuName;
    public string? GpuDeviceId => _gpuDeviceId;
    public bool IsInD3ColdState => _isInD3ColdState;

    /// <summary>
    /// Initializes NVAPI and discovers the primary NVIDIA GPU.
    /// Attempts to use NvAPIWrapper.Net; falls back to stub mode if unavailable.
    /// </summary>
    public Task<bool> InitializeAsync()
    {
        return Task.Run(() =>
        {
            try
            {
                // Attempt to initialize NvAPIWrapper.Net
                // The exact API varies by version; wrap in try-catch
                var gpu = TryGetPrimaryGpu();
                // No GPU found — run in stub mode
                Debug.WriteLine("[NvidiaGpuTuner] No NVIDIA GPU detected. Running in stub mode.");
                _gpuName = "NVIDIA GPU (stub)";
                _isInitialized = true;
                _isOverclockingSupported = false;
                return false;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[NvidiaGpuTuner] Init failed: {ex.Message}. Running in stub mode.");
                _gpuName = "NVIDIA GPU (stub)";
                _isInitialized = true;
                _isOverclockingSupported = false;
                return false;
            }
        });
    }

    /// <summary>Reads the current GPU temperature in Celsius.</summary>
    public double GetGpuTemperature()
    {
        if (!IsAvailable) return 0;
        try { return TryReadTemp() ?? _lastTempC; }
        catch { return _lastTempC; }
    }

    /// <summary>Reads the current GPU power draw in watts.</summary>
    public double GetGpuPowerDraw()
    {
        if (!IsAvailable) return 0;
        try { return TryReadPower() ?? _lastPowerDrawW; }
        catch { return _lastPowerDrawW; }
    }

    /// <summary>Reads the current GPU core clock in MHz.</summary>
    public double GetGpuCoreClock()
    {
        if (!IsAvailable) return 0;
        try { return TryReadCoreClock() ?? _lastCoreClockMhz; }
        catch { return _lastCoreClockMhz; }
    }

    /// <summary>Reads the current GPU memory clock in MHz.</summary>
    public double GetGpuMemoryClock()
    {
        if (!IsAvailable) return 0;
        try { return TryReadMemoryClock() ?? _lastMemoryClockMhz; }
        catch { return _lastMemoryClockMhz; }
    }

    /// <summary>Reads the current GPU utilization percentage (0-100).</summary>
    public int GetGpuUtilization()
    {
        if (!IsAvailable) return 0;
        try { return TryReadUtilization() ?? _lastUtilization; }
        catch { return _lastUtilization; }
    }

    /// <summary>Reads the current GPU memory utilization percentage (0-100).</summary>
    public int GetGpuMemoryUtilization()
    {
        if (!IsAvailable) return 0;
        try { return TryReadMemUtilization() ?? _lastMemoryUtilization; }
        catch { return _lastMemoryUtilization; }
    }

    /// <summary>Gets a complete snapshot of GPU telemetry.</summary>
    public GpuTelemetry GetTelemetry()
    {
        var temp = GetGpuTemperature();
        var power = GetGpuPowerDraw();
        var coreClock = GetGpuCoreClock();
        var memClock = GetGpuMemoryClock();
        var util = GetGpuUtilization();
        var memUtil = GetGpuMemoryUtilization();

        // D3 cold state detection: if all readings are zero/blank, the GPU
        // has powered down its PCIe lane (common on hybrid graphics laptops
        // like ThinkPad T590 with NVIDIA MX250).
        bool allZero = temp == 0 && power == 0 && coreClock == 0 && memClock == 0 && util == 0;

        if (allZero && _isInitialized)
        {
            _consecutiveZeroReads++;
            if (_consecutiveZeroReads >= D3ColdThreshold)
            {
                _isInD3ColdState = true;
                Debug.WriteLine("[NvidiaGpuTuner] GPU detected in D3 cold state — all sensors returning zero.");
            }
        }
        else
        {
            _consecutiveZeroReads = 0;
            _isInD3ColdState = false;
        }

        return new GpuTelemetry
        {
            TemperatureC = temp,
            PowerDrawW = power,
            CoreClockMhz = coreClock,
            MemoryClockMhz = memClock,
            UtilizationPercent = util,
            MemoryUtilizationPercent = memUtil,
            TdpWatts = Mx250TdpWatts,
            IsOverclockingSupported = _isOverclockingSupported,
            IsInD3ColdState = _isInD3ColdState,
            GpuName = _gpuName,
            Timestamp = DateTime.UtcNow
        };
    }

    /// <summary>Sets the GPU core clock offset in MHz.</summary>
    public bool SetCoreClockOffset(int offsetMhz)
    {
        if (!IsAvailable || !_isOverclockingSupported) return false;
        offsetMhz = Math.Clamp(offsetMhz, -MaxCoreClockOffsetMhz, MaxCoreClockOffsetMhz);
        try
        {
            bool success = TrySetCoreOffset(offsetMhz);
            Debug.WriteLine($"[NvidiaGpuTuner] Core offset {offsetMhz:+#;-#;0} MHz: {(success ? "OK" : "FAILED")}");
            return success;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvidiaGpuTuner] Core offset failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>Sets the GPU memory clock offset in MHz.</summary>
    public bool SetMemoryClockOffset(int offsetMhz)
    {
        if (!IsAvailable || !_isOverclockingSupported) return false;
        offsetMhz = Math.Clamp(offsetMhz, 0, MaxMemoryClockOffsetMhz);
        try
        {
            bool success = TrySetMemoryOffset(offsetMhz);
            Debug.WriteLine($"[NvidiaGpuTuner] Memory offset +{offsetMhz} MHz: {(success ? "OK" : "FAILED")}");
            return success;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvidiaGpuTuner] Memory offset failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>Sets the GPU core voltage offset in millivolts.</summary>
    public bool SetVoltageOffset(int offsetMv)
    {
        if (!IsAvailable || !_isOverclockingSupported) return false;
        offsetMv = Math.Clamp(offsetMv, -MaxVoltageOffsetMv, MaxVoltageOffsetMv);
        try
        {
            bool success = TrySetVoltageOffset(offsetMv);
            Debug.WriteLine($"[NvidiaGpuTuner] Voltage offset {offsetMv:+#;-#;0} mV: {(success ? "OK" : "FAILED")}");
            return success;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[NvidiaGpuTuner] Voltage offset failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>Resets all clock and voltage offsets to default values.</summary>
    public bool ResetToDefaults()
    {
        if (!IsAvailable) return false;
        bool core = SetCoreClockOffset(0);
        bool mem = SetMemoryClockOffset(0);
        bool volt = SetVoltageOffset(0);
        Debug.WriteLine($"[NvidiaGpuTuner] Reset: Core={core}, Mem={mem}, Voltage={volt}");
        return core && mem && volt;
    }

    /// <summary>Applies a complete GPU tuning profile.</summary>
    public GpuTuningResult ApplyProfile(int coreOffsetMhz, int memoryOffsetMhz, int voltageOffsetMv = 0)
    {
        var result = new GpuTuningResult
        {
            CoreClockOffsetMhz = coreOffsetMhz,
            MemoryClockOffsetMhz = memoryOffsetMhz,
            VoltageOffsetMv = voltageOffsetMv
        };
        result.CoreClockSuccess = SetCoreClockOffset(coreOffsetMhz);
        result.MemoryClockSuccess = SetMemoryClockOffset(memoryOffsetMhz);
        result.VoltageSuccess = SetVoltageOffset(voltageOffsetMv);
        return result;
    }

    public void Dispose()
    {
        if (_isInitialized)
        {
            try { ResetToDefaults(); }
            catch (Exception ex) { Debug.WriteLine($"[NvidiaGpuTuner] Shutdown error: {ex.Message}"); }
        }
        _isInitialized = false;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  NvAPI Interop Stubs — replace with actual NvAPIWrapper.Net calls
    //  when the exact API surface is verified on target hardware.
    // ══════════════════════════════════════════════════════════════════════

    // TODO: Uncomment and adjust these when NvAPIWrapper.Net API is verified:
    //
    // using NvAPIWrapper;
    // using NvAPIWrapper.GPU;
    //
    // private NvAPIWrapper.GPU.PhysicalGPU? _nvGpu;
    //
    // private NvAPIWrapper.GPU.PhysicalGPU? TryGetPrimaryGpu()
    // {
    //     var gpus = NvAPIWrapper.GPU.PhysicalGPU.GetPhysicalGPUs();
    //     return gpus.Length > 0 ? gpus[0] : null;
    // }
    //
    // private string TryGetDeviceId(NvAPIWrapper.GPU.PhysicalGPU gpu)
    //     => gpu.PCIInformation?.DeviceId.ToString("X4") ?? "N/A";
    //
    // private double? TryReadTemp()
    // {
    //     var gpu = TryGetPrimaryGpu();
    //     if (gpu == null) return null;
    //     _lastTempC = gpu.ThermalInformation.ThermalSensors.First().CurrentTemperature;
    //     return _lastTempC;
    // }

    // Current stubs that return null (causing fallback to cached values):
    private object? TryGetPrimaryGpu() => null;
    private string TryGetDeviceId(object gpu) => "N/A";
    private double? TryReadTemp() => null;
    private double? TryReadPower() => null;
    private double? TryReadCoreClock() => null;
    private double? TryReadMemoryClock() => null;
    private int? TryReadUtilization() => null;
    private int? TryReadMemUtilization() => null;
    private bool TrySetCoreOffset(int mhz) => false;
    private bool TrySetMemoryOffset(int mhz) => false;
    private bool TrySetVoltageOffset(int mv) => false;
}

// ══════════════════════════════════════════════════════════════════════
//  Data Models
// ══════════════════════════════════════════════════════════════════════

public sealed record GpuTelemetry
{
    public double TemperatureC { get; init; }
    public double PowerDrawW { get; init; }
    public double CoreClockMhz { get; init; }
    public double MemoryClockMhz { get; init; }
    public int UtilizationPercent { get; init; }
    public int MemoryUtilizationPercent { get; init; }
    public int TdpWatts { get; init; }
    public bool IsOverclockingSupported { get; init; }
    public bool IsInD3ColdState { get; init; }
    public string GpuName { get; init; } = string.Empty;
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}

public sealed record GpuTuningResult
{
    public int CoreClockOffsetMhz { get; init; }
    public int MemoryClockOffsetMhz { get; init; }
    public int VoltageOffsetMv { get; init; }
    public bool CoreClockSuccess { get; set; }
    public bool MemoryClockSuccess { get; set; }
    public bool VoltageSuccess { get; set; }
    public bool AllSucceeded => CoreClockSuccess && MemoryClockSuccess && VoltageSuccess;
}
