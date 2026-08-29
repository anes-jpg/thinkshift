namespace ThinkShift.Hardware;

/// <summary>
/// Abstraction layer for all hardware interactions.
/// Each phase implements a concrete provider for its hardware subsystem
/// (WMI, LibreHardwareMonitor, NVAPI, etc.).
/// </summary>
public interface IHardwareEngine : IDisposable
{
    /// <summary>
    /// Initializes all hardware subsystems (WMI providers, sensor libraries, GPU APIs).
    /// Call once at application startup.
    /// </summary>
    Task InitializeAsync();

    /// <summary>
    /// Returns a snapshot of current system telemetry (temps, wattage, fan RPM, etc.).
    /// </summary>
    Task<HardwareTelemetry> GetTelemetryAsync();

    /// <summary>
    /// Enumerates the available power profiles / control modes.
    /// </summary>
    IReadOnlyList<PowerProfile> GetPowerProfiles();

    /// <summary>
    /// Applies a named power profile (Quiet, Balanced, Performance).
    /// </summary>
    Task ApplyPowerProfileAsync(string profileName);

    /// <summary>
    /// Event raised when telemetry data is updated (on a polling interval).
    /// </summary>
    event EventHandler<HardwareTelemetry>? TelemetryUpdated;
}

/// <summary>
/// Represents a point-in-time snapshot of system hardware telemetry.
/// </summary>
public sealed record HardwareTelemetry
{
    // CPU
    public double CpuPackageTempC { get; init; }
    public double CpuPackagePowerW { get; init; }
    public int CpuUtilizationPercent { get; init; }
    public double CpuClockMHz { get; init; }

    // GPU
    public double GpuTempC { get; init; }
    public double GpuPowerDrawW { get; init; }
    public int GpuUtilizationPercent { get; init; }
    public double GpuCoreClockMHz { get; init; }
    public double GpuMemoryClockMHz { get; init; }
    public bool IsGpuIdle { get; init; }

    // Memory
    public double RamUsagePercent { get; init; }
    public double RamUsedGb { get; init; }
    public double RamTotalGb { get; init; }

    // Fan
    public int FanRpm { get; init; }

    // Battery
    public int BatteryPercent { get; init; }
    public bool IsOnAcPower { get; init; }

    // Timestamp
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
}

/// <summary>
/// Defines a named power profile with associated CPU/GPU limits.
/// </summary>
public sealed record PowerProfile
{
    public required string Name { get; init; }
    public string? Description { get; init; }

    // CPU power limits in watts
    public int? CpuPl1Watts { get; init; }
    public int? CpuPl2Watts { get; init; }

    // GPU clock offsets in MHz
    public int? GpuCoreClockOffsetMhz { get; init; }
    public int? GpuMemoryClockOffsetMhz { get; init; }

    // Fan curve hint
    public FanProfile? FanProfile { get; init; }
}

/// <summary>
/// Fan speed behavior for a power profile.
/// </summary>
public sealed record FanProfile
{
    public required string Name { get; init; }
    public string? Description { get; init; }
}
