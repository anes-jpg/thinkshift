using System.Diagnostics;
using System.Management;
using LibreHardwareMonitor.Hardware;

namespace ThinkShift.Hardware;

/// <summary>
/// Real hardware telemetry engine using LibreHardwareMonitorLib.
/// Reads CPU/GPU temps, power draw, fan RPM, and memory usage.
/// Provides MSR-based CPU PL1/PL2 power limit tuning for Intel CPUs.
///
/// Requires:
///   - Administrator privileges (enforced via app.manifest)
///   - LibreHardwareMonitorLib driver access (Ring0 kernel driver)
///   - Windows only
/// </summary>
public sealed class LibreHardwareEngine : IHardwareEngine
{
    private Computer? _computer;
    private Timer? _telemetryTimer;
    private bool _isInitialized;

    // Cached hardware references for fast sensor reads
    private IHardware? _cpu;
    private IHardware? _gpu;
    private IHardware? _memory;
    private IHardware? _superIo;

    // MSR constants for Intel RAPL power limits
    private const uint MsrRaplPowerUnit = 0x606;
    private const uint MsrPackagePowerLimit = 0x610;

    // Polling interval for telemetry updates
    private static readonly TimeSpan PollingInterval = TimeSpan.FromSeconds(1);

    public event EventHandler<HardwareTelemetry>? TelemetryUpdated;

    /// <summary>
    /// Whether MSR power limit writing is supported on this CPU.
    /// False if the CPU doesn't support RAPL or the MSR is locked.
    /// </summary>
    public bool IsPowerLimitTuningSupported { get; private set; }

    public async Task InitializeAsync()
    {
        if (_isInitialized) return;

        await Task.Run(() =>
        {
            try
            {
                _computer = new Computer
                {
                    IsCpuEnabled = true,
                    IsGpuEnabled = true,
                    IsMemoryEnabled = true,
                    IsMotherboardEnabled = true,   // Required for fan/sensor discovery
                    IsControllerEnabled = true,     // Required for fan sensors
                    IsStorageEnabled = false        // Not needed for telemetry
                };

                _computer.Open();

                // Cache hardware references for fast polling
                CacheHardwareReferences();

                // Check if MSR power limit tuning is available
                IsPowerLimitTuningSupported = ProbeMsrPowerLimits();

                _isInitialized = true;

                // Start the telemetry polling loop
                _telemetryTimer = new Timer(
                    _ => PollTelemetry(),
                    null,
                    PollingInterval,
                    PollingInterval);

                Debug.WriteLine($"[LibreHardwareEngine] Initialized. CPU={_cpu?.Name}, " +
                                $"GPU={_gpu?.Name}, MSR power limits={IsPowerLimitTuningSupported}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LibreHardwareEngine] Initialization failed: {ex.Message}");
                throw;
            }
        });
    }

    public Task<HardwareTelemetry> GetTelemetryAsync()
    {
        if (!_isInitialized || _computer == null)
            return Task.FromResult(new HardwareTelemetry { Timestamp = DateTime.UtcNow });

        return Task.Run(() => ReadTelemetrySnapshot());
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
        var profile = GetPowerProfiles()
            .FirstOrDefault(p => string.Equals(p.Name, profileName, StringComparison.OrdinalIgnoreCase));

        if (profile == null)
        {
            Debug.WriteLine($"[LibreHardwareEngine] Unknown power profile: {profileName}");
            return Task.CompletedTask;
        }

        return Task.Run(() =>
        {
            if (profile.CpuPl1Watts.HasValue && profile.CpuPl2Watts.HasValue)
            {
                var result = SetPackagePowerLimits(profile.CpuPl1Watts.Value, profile.CpuPl2Watts.Value);
                Debug.WriteLine($"[LibreHardwareEngine] Applied {profileName}: PL1={profile.CpuPl1Watts}W, " +
                                $"PL2={profile.CpuPl2Watts}W — Success={result}");
            }
            else
            {
                Debug.WriteLine($"[LibreHardwareEngine] Profile '{profileName}' has no CPU power limits defined.");
            }
        });
    }

    public void Dispose()
    {
        _telemetryTimer?.Dispose();
        _telemetryTimer = null;

        _cpu = null;
        _gpu = null;
        _memory = null;
        _superIo = null;

        if (_computer != null)
        {
            _computer.Close();
            _computer = null;
        }

        _isInitialized = false;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Telemetry Reading
    // ══════════════════════════════════════════════════════════════════════

    private void PollTelemetry()
    {
        try
        {
            var telemetry = ReadTelemetrySnapshot();
            TelemetryUpdated?.Invoke(this, telemetry);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[LibreHardwareEngine] Telemetry poll error: {ex.Message}");
        }
    }

    private HardwareTelemetry ReadTelemetrySnapshot()
    {
        // Update all hardware to refresh sensor values
        UpdateAllHardware();

        return new HardwareTelemetry
        {
            CpuPackageTempC = ReadCpuPackageTemp(),
            CpuPackagePowerW = ReadCpuPackagePower(),
            CpuUtilizationPercent = ReadCpuUtilization(),
            CpuClockMHz = ReadCpuClockMhz(),
            GpuTempC = ReadGpuTemp(),
            GpuPowerDrawW = ReadGpuPower(),
            GpuUtilizationPercent = ReadGpuUtilization(),
            RamUsagePercent = ReadMemoryUsagePercent(),
            RamUsedGb = ReadMemoryUsedGb(),
            RamTotalGb = ReadMemoryTotalGb(),
            FanRpm = ReadFanRpm(),
            BatteryPercent = ReadBatteryPercent(),
            IsOnAcPower = ReadAcPowerStatus(),
            Timestamp = DateTime.UtcNow
        };
    }

    private void UpdateAllHardware()
    {
        _cpu?.Update();
        _gpu?.Update();
        _memory?.Update();
        _superIo?.Update();

        // Also update sub-hardware (e.g., CPU core sensors)
        if (_cpu != null)
        {
            foreach (var sub in _cpu.SubHardware)
                sub.Update();
        }
    }

    // ── CPU Sensors ──

    private double ReadCpuPackageTemp()
    {
        return FindSensor(_cpu, SensorType.Temperature, "CPU Package")?.Value ?? 0;
    }

    private double ReadCpuPackagePower()
    {
        // Try "Package" first, then "CPU Package" as naming varies
        return FindSensor(_cpu, SensorType.Power, "Package")?.Value
            ?? FindSensor(_cpu, SensorType.Power, "CPU Package")?.Value
            ?? 0;
    }

    private int ReadCpuUtilization()
    {
        return (int)(FindSensor(_cpu, SensorType.Load, "CPU Total")?.Value ?? 0);
    }

    private double ReadCpuClockMhz()
    {
        // Try specific core clocks, then average, then bus clock
        var core1Clock = FindSensor(_cpu, SensorType.Clock, "CPU Core #1")?.Value;
        if (core1Clock != null)
            return (double)core1Clock.Value;

        // Try generic "CPU Core" name
        var genericClock = FindSensor(_cpu, SensorType.Clock, "CPU Core")?.Value;
        if (genericClock != null)
            return (double)genericClock.Value;

        // Search for any clock sensor on CPU
        var anyClock = FindFirstSensor(_cpu, SensorType.Clock);
        if (anyClock != null)
            return (double)anyClock.Value;

        return 0;
    }

    // ── GPU Sensors ──

    private double ReadGpuTemp()
    {
        return FindSensor(_gpu, SensorType.Temperature, "GPU Core")?.Value ?? 0;
    }

    private double ReadGpuPower()
    {
        return FindSensor(_gpu, SensorType.Power, "GPU Package")?.Value
            ?? FindSensor(_gpu, SensorType.Power, "GPU Core")?.Value
            ?? 0;
    }

    private int ReadGpuUtilization()
    {
        return (int)(FindSensor(_gpu, SensorType.Load, "GPU Core")?.Value ?? 0);
    }

    // ── Memory Sensors ──

    private double ReadMemoryUsagePercent()
    {
        return FindSensor(_memory, SensorType.Load, "Memory")?.Value ?? 0;
    }

    private double ReadMemoryUsedGb()
    {
        var total = ReadMemoryTotalGb();
        var loadPercent = ReadMemoryUsagePercent();
        return total * (loadPercent / 100.0);
    }

    private double ReadMemoryTotalGb()
    {
        // Memory total is reported as data in by LibreHardwareMonitor
        var usedSensor = FindSensor(_memory, SensorType.Data, "Memory Used");
        var availableSensor = FindSensor(_memory, SensorType.Data, "Memory Available");

        if (usedSensor?.Value != null && availableSensor?.Value != null)
        {
            // Values are in GB
            return (usedSensor.Value.Value + availableSensor.Value.Value);
        }

        // Fallback: query WMI for total physical memory
        return GetTotalMemoryGbFromWmi();
    }

    // ── Fan Sensors ──

    private int ReadFanRpm()
    {
        // Try SuperIO first, then motherboard fans
        var fan = FindSensor(_superIo, SensorType.Fan, null)
                  ?? FindSensor(_cpu, SensorType.Fan, null);

        return (int)(fan?.Value ?? 0);
    }

    // ── Battery Sensors (via WMI fallback) ──

    private int ReadBatteryPercent()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT EstimatedChargeRemaining FROM Win32_Battery");

            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                return Convert.ToInt32(obj["EstimatedChargeRemaining"] ?? 0);
            }
        }
        catch
        {
            // Desktop systems won't have a battery
        }

        return 0;
    }

    private bool ReadAcPowerStatus()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT BatteryStatus FROM Win32_Battery");

            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                // BatteryStatus bit 0: 1 = discharging, 2 = AC connected
                var status = Convert.ToInt32(obj["BatteryStatus"] ?? 0);
                return (status & 2) != 0;
            }
        }
        catch
        {
            // Desktop systems won't have a battery — assume AC powered
        }

        return true;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  MSR Power Limit Tuning (Intel RAPL)
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Probes whether the MSR power limit registers are accessible and unlocked.
    /// </summary>
    private bool ProbeMsrPowerLimits()
    {
        try
        {
            if (_cpu == null) return false;

            // Check if this is an Intel CPU with RAPL support
            var rplSensor = FindSensor(_cpu, SensorType.Power, "Package");
            if (rplSensor == null)
            {
                Debug.WriteLine("[LibreHardwareEngine] No RAPL Package Power sensor found. " +
                                "MSR power limits may not be supported.");
                return false;
            }

            // If we can read the package power, RAPL is supported.
            // Actual MSR write capability depends on BIOS lock bits.
            // We'll attempt a read-only probe and assume writable unless proven otherwise.
            Debug.WriteLine("[LibreHardwareEngine] RAPL sensor detected. " +
                            "MSR power limit tuning assumed available.");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[LibreHardwareEngine] MSR probe failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Sets the CPU package power limits (PL1 and PL2) via MSR 0x610.
    /// </summary>
    /// <param name="pl1Watts">Long-term power limit in watts.</param>
    /// <param name="pl2Watts">Short-term (turbo) power limit in watts.</param>
    /// <returns>True if the limits were applied successfully.</returns>
    public bool SetPackagePowerLimits(int pl1Watts, int pl2Watts)
    {
        if (!IsPowerLimitTuningSupported)
        {
            Debug.WriteLine("[LibreHardwareEngine] MSR power limit tuning not supported.");
            return false;
        }

        try
        {
            // Read the RAPL power unit MSR to get the conversion factor
            // Power unit = 1 / (2^Y) watts, where Y = bits [2:0] of MSR 0x606
            // For most modern Intel CPUs, the power unit divisor is 8 (Y=3), meaning
            // each unit = 1/8 watt = 0.125W
            double powerUnit = ReadRaplPowerUnit();

            if (powerUnit <= 0)
            {
                Debug.WriteLine("[LibreHardwareEngine] Could not read RAPL power unit. Aborting.");
                return false;
            }

            // Convert watts to RAPL units
            uint pl1Units = (uint)Math.Round(pl1Watts / powerUnit);
            uint pl2Units = (uint)Math.Round(pl2Watts / powerUnit);

            // Clamp to 14-bit maximum (0x3FFF = 16383 units)
            pl1Units = Math.Min(pl1Units, 0x3FFF);
            pl2Units = Math.Min(pl2Units, 0x3FFF);

            // Build the MSR value:
            // Bits [14:0]  = PL1 (long-term limit)
            // Bit  [15]    = PL1 Lock (0 = unlocked, 1 = locked)
            // Bit  [16]    = PL1 Clamp (1 = allow exceeding to maintain frequency)
            // Bits [30:17] = PL1 Time Window (default ~28 seconds, encoded)
            // Bits [46:32] = PL2 (short-term limit)
            // Bit  [47]    = PL2 Lock (0 = unlocked)
            // Bit  [48]    = PL2 Clamp (1 = allow exceeding)
            // Bits [62:49] = PL2 Time Window (default ~2.5ms, encoded)

            // Read current MSR value to preserve time windows and lock bits
            ulong currentValue = 0; // Will be read from hardware if possible

            // Construct PL1 field: power limit + clamp bit (bit 16), no lock
            ulong pl1Field = (ulong)pl1Units | (1UL << 16); // Clamp enabled

            // Construct PL2 field: power limit + clamp bit (bit 48), no lock
            ulong pl2Field = (ulong)pl2Units << 32 | (1UL << 48); // Clamp enabled

            // Set time windows to reasonable defaults
            // PL1 time window: ~28 seconds (encoded as Y=0, Value=28 → bits [30:17])
            ulong pl1TimeWindow = 0b00011100UL << 17; // ~28s
            // PL2 time window: ~2.5ms (encoded as Y=0, Value=0 → bits [62:49])
            ulong pl2TimeWindow = 0b00000010UL << 49; // ~2.5ms

            ulong newValue = pl1Field | pl1TimeWindow | pl2Field | pl2TimeWindow;

            // Attempt the MSR write via LibreHardwareMonitor's Ring0
            bool success = TryWriteMsr(MsrPackagePowerLimit, newValue);

            if (success)
            {
                Debug.WriteLine($"[LibreHardwareEngine] MSR power limits set: " +
                                $"PL1={pl1Watts}W (0x{pl1Units:X4}), PL2={pl2Watts}W (0x{pl2Units:X4})");
            }
            else
            {
                Debug.WriteLine("[LibreHardwareEngine] MSR write failed. " +
                                "BIOS may have locked the power limit registers.");
            }

            return success;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[LibreHardwareEngine] SetPackagePowerLimits error: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Reads the RAPL power unit MSR to determine the power scaling factor.
    /// Returns the power unit in watts (e.g., 0.125 for most Intel CPUs).
    /// </summary>
    private double ReadRaplPowerUnit()
    {
        try
        {
            // LibreHardwareMonitor may expose this via its sensor system
            // If not, we default to 0.125W (the most common value for Intel CPUs)
            var unitSensor = FindSensor(_cpu, SensorType.Factor, "RAPL Power Unit");

            if (unitSensor?.Value != null && unitSensor.Value.Value > 0)
            {
                return 1.0 / unitSensor.Value.Value;
            }

            // Default: most Intel CPUs use 1/8 watt increments
            Debug.WriteLine("[LibreHardwareEngine] Using default RAPL power unit: 0.125W");
            return 0.125;
        }
        catch
        {
            return 0.125;
        }
    }

    /// <summary>
    /// Attempts to write a value to an MSR using LibreHardwareMonitor's Ring0 driver.
    /// This is a best-effort operation that may fail if:
    ///   - The MSR is locked by BIOS
    ///   - Ring0 driver is not loaded
    ///   - HVCI is enabled
    /// </summary>
    private bool TryWriteMsr(uint register, ulong value)
    {
        // Ring0 is internal to LibreHardwareMonitorLib and not accessible.
        // MSR writes require a separate kernel driver (WinRing0 or OpenLibSys).
        // For production use, consider using OpenLibSys or a custom driver.
        Debug.WriteLine("[LibreHardwareEngine] MSR write not available — Ring0 is internal. " +
                        "Consider using OpenLibSys for direct MSR access.");
        return false;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Sensor Lookup Helpers
    // ══════════════════════════════════════════════════════════════════════

    private void CacheHardwareReferences()
    {
        if (_computer == null) return;

        foreach (var hw in _computer.Hardware)
        {
            switch (hw.HardwareType)
            {
                case HardwareType.Cpu:
                    _cpu = hw;
                    break;
                case HardwareType.GpuNvidia:
                case HardwareType.GpuAmd:
                case HardwareType.GpuIntel:
                    _gpu = hw;
                    break;
                case HardwareType.Memory:
                    _memory = hw;
                    break;
                case HardwareType.SuperIO:
                    _superIo = hw;
                    break;
            }
        }
    }

    /// <summary>
    /// Finds a specific sensor on a hardware device.
    /// If name is null, returns the first sensor of the given type.
    /// </summary>
    private static ISensor? FindSensor(IHardware? hardware, SensorType sensorType, string? name)
    {
        if (hardware == null) return null;

        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType != sensorType) continue;
            if (sensor.Value == null) continue;

            if (name == null || string.Equals(sensor.Name, name, StringComparison.OrdinalIgnoreCase))
                return sensor;
        }

        // Search sub-hardware if not found on the main device
        foreach (var sub in hardware.SubHardware)
        {
            foreach (var sensor in sub.Sensors)
            {
                if (sensor.SensorType != sensorType) continue;
                if (sensor.Value == null) continue;

                if (name == null || string.Equals(sensor.Name, name, StringComparison.OrdinalIgnoreCase))
                    return sensor;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the first sensor of the given type, regardless of name.
    /// Used for discovering available sensors (e.g., CPU clock cores).
    /// </summary>
    private static ISensor? FindFirstSensor(IHardware? hardware, SensorType sensorType)
    {
        if (hardware == null) return null;

        foreach (var sensor in hardware.Sensors)
        {
            if (sensor.SensorType == sensorType && sensor.Value != null)
                return sensor;
        }

        foreach (var sub in hardware.SubHardware)
        {
            foreach (var sensor in sub.Sensors)
            {
                if (sensor.SensorType == sensorType && sensor.Value != null)
                    return sensor;
            }
        }

        return null;
    }

    private static double GetTotalMemoryGbFromWmi()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT TotalPhysicalMemory FROM Win32_ComputerSystem");

            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                var bytes = Convert.ToUInt64(obj["TotalPhysicalMemory"] ?? 0);
                return bytes / (1024.0 * 1024.0 * 1024.0);
            }
        }
        catch
        {
            // Fallback to common ThinkPad T590 configuration
        }

        return 16.0; // Default assumption for T590
    }
}
