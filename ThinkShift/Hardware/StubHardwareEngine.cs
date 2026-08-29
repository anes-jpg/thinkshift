using System.Diagnostics;

namespace ThinkShift.Hardware;

/// <summary>
/// Stub implementation of <see cref="IHardwareEngine"/> for Phase 1.
/// Returns mock telemetry data so the tray daemon can boot cleanly.
/// Will be replaced by real implementations in Phases 2-4.
/// </summary>
public sealed class StubHardwareEngine : IHardwareEngine
{
    private readonly Timer? _telemetryTimer;
    private readonly Random _rng = new();

    public event EventHandler<HardwareTelemetry>? TelemetryUpdated;

    public StubHardwareEngine()
    {
        // Simulate telemetry updates every 2 seconds
        _telemetryTimer = new Timer(_ =>
        {
            var telemetry = GenerateMockTelemetry();
            TelemetryUpdated?.Invoke(this, telemetry);
        }, null, TimeSpan.Zero, TimeSpan.FromSeconds(2));
    }

    public Task InitializeAsync()
    {
        return Task.CompletedTask;
    }

    public Task<HardwareTelemetry> GetTelemetryAsync()
    {
        return Task.FromResult(GenerateMockTelemetry());
    }

    public IReadOnlyList<PowerProfile> GetPowerProfiles()
    {
        return new List<PowerProfile>
        {
            new()
            {
                Name = "Quiet",
                Description = "Minimized power consumption and fan noise",
                CpuPl1Watts = 15,
                CpuPl2Watts = 25,
                GpuCoreClockOffsetMhz = -100,
                GpuMemoryClockOffsetMhz = 0,
                FanProfile = new FanProfile { Name = "Silent" }
            },
            new()
            {
                Name = "Balanced",
                Description = "Default ThinkPad power behavior",
                CpuPl1Watts = 25,
                CpuPl2Watts = 45,
                GpuCoreClockOffsetMhz = 0,
                GpuMemoryClockOffsetMhz = 0,
                FanProfile = new FanProfile { Name = "Balanced" }
            },
            new()
            {
                Name = "Performance",
                Description = "Maximum performance — Legion-style tuning",
                CpuPl1Watts = 35,
                CpuPl2Watts = 55,
                GpuCoreClockOffsetMhz = 150,
                GpuMemoryClockOffsetMhz = 300,
                FanProfile = new FanProfile { Name = "Aggressive" }
            }
        };
    }

    public Task ApplyPowerProfileAsync(string profileName)
    {
        Debug.WriteLine($"[StubHardwareEngine] Applied profile: {profileName}");
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _telemetryTimer?.Dispose();
    }

    private HardwareTelemetry GenerateMockTelemetry()
    {
        return new HardwareTelemetry
        {
            CpuPackageTempC = 50 + _rng.NextDouble() * 25,
            CpuPackagePowerW = 10 + _rng.NextDouble() * 30,
            CpuUtilizationPercent = 20 + _rng.Next(60),
            GpuTempC = 40 + _rng.NextDouble() * 20,
            GpuPowerDrawW = 5 + _rng.NextDouble() * 20,
            GpuUtilizationPercent = _rng.Next(80),
            RamUsagePercent = 40 + _rng.Next(35),
            RamUsedGb = 6 + _rng.NextDouble() * 6,
            RamTotalGb = 16,
            FanRpm = 1500 + _rng.Next(2500),
            BatteryPercent = 70 + _rng.Next(20),
            IsOnAcPower = true,
            Timestamp = DateTime.UtcNow
        };
    }
}
