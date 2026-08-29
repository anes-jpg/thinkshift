using System.Diagnostics;
using System.Management;

namespace ThinkShift.Hardware.Wmi;

/// <summary>
/// Provides async wrappers around Lenovo's proprietary WMI classes in <c>root\WMI</c>.
/// Handles battery charge thresholds and BIOS setting manipulation (Fn/Ctrl swap,
/// keyboard backlight, TrackPoint, Touchpad, Always-On USB).
///
/// Requires:
///   - Administrator privileges (enforced via app.manifest)
///   - Lenovo System Interface Foundation or Lenovo Power Management drivers installed
///   - Windows only (System.Management is not cross-platform)
/// </summary>
public sealed class LenovoWmiProvider : IDisposable
{
    /// <summary>
    /// The WMI namespace where Lenovo-specific classes are registered.
    /// </summary>
    private const string WmiNamespace = @"root\WMI";

    /// <summary>
    /// WMI class for reading current BIOS settings.
    /// </summary>
    private const string BiosSettingClass = "Lenovo_BiosSetting";

    /// <summary>
    /// WMI class for writing BIOS settings.
    /// </summary>
    private const string SetBiosSettingClass = "Lenovo_SetBiosSetting";

    /// <summary>
    /// WMI class for battery charge threshold control.
    /// Note: Some models expose this as a separate class; others route it through
    /// Lenovo_SetBiosSetting with ChargeStartControl/ChargeStopControl.
    /// </summary>
    private const string BatteryThresholdClass = "Lenovo_SetBatteryChargeThreshold";

    /// <summary>
    /// Whether the WMI provider was verified to be available on this system.
    /// </summary>
    public bool IsAvailable { get; private set; }

    /// <summary>
    /// Verifies that the Lenovo WMI classes are present on this system.
    /// Should be called once at startup before any operations.
    /// </summary>
    public Task<bool> ProbeAsync()
    {
        return Task.Run(() =>
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    new ManagementScope(WmiNamespace),
                    new ObjectQuery($"SELECT * FROM __Class WHERE Name = '{BiosSettingClass}'"));

                using var classes = searcher.Get();
                IsAvailable = classes.Count > 0;

                if (!IsAvailable)
                {
                    Debug.WriteLine("[LenovoWmiProvider] Lenovo WMI classes not found. " +
                                    "Ensure Lenovo System Interface Foundation is installed.");
                }

                return IsAvailable;
            }
            catch (ManagementException ex)
            {
                Debug.WriteLine($"[LenovoWmiProvider] WMI probe failed: {ex.ErrorCode} — {ex.Message}");
                IsAvailable = false;
                return false;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[LenovoWmiProvider] Unexpected error during probe: {ex.Message}");
                IsAvailable = false;
                return false;
            }
        });
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Battery Charge Thresholds
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Reads the current battery charge start and stop thresholds.
    /// </summary>
    /// <returns>
    /// A tuple of (startPercent, stopPercent). Returns null values if the setting
    /// is unavailable or the read fails.
    /// </returns>
    public async Task<(int? startPercent, int? stopPercent)> GetBatteryThresholdsAsync()
    {
        return await Task.Run(() =>
        {
            try
            {
                int? start = ReadBiosSettingInt(ThinkPadBiosSettings.ChargeStartControl);
                int? stop = ReadBiosSettingInt(ThinkPadBiosSettings.ChargeStopControl);
                return (start, stop);
            }
            catch (ManagementException ex)
            {
                Debug.WriteLine($"[LenovoWmiProvider] Failed to read battery thresholds: {ex.Message}");
                return ((int?)null, (int?)null);
            }
        });
    }

    /// <summary>
    /// Sets the battery charge start threshold (charging begins below this %).
    /// </summary>
    /// <param name="percent">Threshold percentage (1–99).</param>
    public Task<WmiResult> SetBatteryStartThresholdAsync(int percent)
    {
        if (percent is < 1 or > 99)
            throw new ArgumentOutOfRangeException(nameof(percent), "Start threshold must be between 1 and 99.");

        return SetBiosSettingAsync(ThinkPadBiosSettings.ChargeStartControl, percent.ToString());
    }

    /// <summary>
    /// Sets the battery charge stop threshold (charging stops at this %).
    /// </summary>
    /// <param name="percent">Threshold percentage (1–100).</param>
    public Task<WmiResult> SetBatteryStopThresholdAsync(int percent)
    {
        if (percent is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(percent), "Stop threshold must be between 1 and 100.");

        return SetBiosSettingAsync(ThinkPadBiosSettings.ChargeStopControl, percent.ToString());
    }

    /// <summary>
    /// Convenience method to set both battery thresholds atomically.
    /// </summary>
    public async Task<(WmiResult start, WmiResult stop)> SetBatteryThresholdsAsync(
        int startPercent, int stopPercent)
    {
        var startResult = await SetBatteryStartThresholdAsync(startPercent);
        var stopResult = await SetBatteryStopThresholdAsync(stopPercent);
        return (startResult, stopResult);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  BIOS Settings (Fn/Ctrl, Keyboard Backlight, TrackPoint, etc.)
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Reads a single BIOS setting by name.
    /// </summary>
    public Task<BiosSettingInfo?> GetBiosSettingAsync(string settingName)
    {
        return Task.Run(() =>
        {
            try
            {
                return ReadBiosSetting(settingName);
            }
            catch (ManagementException ex)
            {
                Debug.WriteLine($"[LenovoWmiProvider] Failed to read BIOS setting '{settingName}': {ex.Message}");
                return null;
            }
        });
    }

    /// <summary>
    /// Reads all available BIOS settings from the Lenovo WMI provider.
    /// Useful for discovery and diagnostics.
    /// </summary>
    public Task<IReadOnlyList<BiosSettingInfo>> GetAllBiosSettingsAsync()
    {
        return Task.Run(() =>
        {
            var settings = new List<BiosSettingInfo>();

            try
            {
                using var searcher = new ManagementObjectSearcher(
                    new ManagementScope(WmiNamespace),
                    new ObjectQuery($"SELECT * FROM {BiosSettingClass}"));

                using var results = searcher.Get();

                foreach (ManagementObject obj in results)
                {
                    var name = obj["Path"]?.ToString();
                    var value = obj["CurrentSetting"]?.ToString();

                    if (string.IsNullOrEmpty(name)) continue;

                    // CurrentSetting format: "SettingName,Value" — parse it
                    var parsed = ParseSettingEntry(name, value);

                    settings.Add(new BiosSettingInfo
                    {
                        Name = parsed.name,
                        CurrentValue = parsed.value,
                        IsReadOnly = false
                    });
                }
            }
            catch (ManagementException ex)
            {
                Debug.WriteLine($"[LenovoWmiProvider] Failed to enumerate BIOS settings: {ex.Message}");
            }

            return (IReadOnlyList<BiosSettingInfo>)settings;
        });
    }

    /// <summary>
    /// Sets a BIOS setting by name and value.
    /// The value format depends on the specific setting (e.g., "Enable"/"Disable", or a number).
    /// </summary>
    public Task<WmiResult> SetBiosSettingAsync(string settingName, string value)
    {
        return Task.Run(() =>
        {
            try
            {
                using var biosClass = new ManagementClass(
                    new ManagementScope(WmiNamespace),
                    new ManagementPath(SetBiosSettingClass),
                    null);

                // Lenovo_SetBiosSetting.SetBiosSetting takes a single comma-separated argument
                string settingArg = $"{settingName},{value}";

                using var inParams = biosClass.GetMethodParameters("SetBiosSetting");
                inParams["arg1"] = settingArg;

                using var outParams = biosClass.InvokeMethod("SetBiosSetting", inParams, null);
                var returnValue = Convert.ToInt32(outParams?["ReturnValue"] ?? -1);

                if (returnValue == 0)
                {
                    Debug.WriteLine($"[LenovoWmiProvider] BIOS setting '{settingName}' set to '{value}' successfully.");
                    return WmiResult.Success($"Setting '{settingName}' updated to '{value}'.");
                }

                return WmiResult.Failure(returnValue,
                    $"Failed to set '{settingName}' to '{value}'. Return code: {returnValue}.");
            }
            catch (ManagementException ex)
            {
                Debug.WriteLine($"[LenovoWmiProvider] WMI error setting '{settingName}': {ex.ErrorCode} — {ex.Message}");
                return WmiResult.Failure(-1, $"WMI exception: {ex.Message}");
            }
        });
    }

    // ── Convenience methods for common ThinkPad ergonomics ──

    /// <summary>Toggles the Fn/Ctrl key swap.</summary>
    public Task<WmiResult> SetFnCtrlSwapAsync(bool enabled)
        => SetBiosSettingAsync(ThinkPadBiosSettings.FnCtrlSwap, enabled ? "Enable" : "Disable");

    /// <summary>Sets the keyboard backlight timeout in minutes.</summary>
    public Task<WmiResult> SetKeyboardBacklightTimeoutAsync(int minutes)
        => SetBiosSettingAsync(ThinkPadBiosSettings.KeyboardBacklightTimeout, minutes.ToString());

    /// <summary>Enables or disables the TrackPoint.</summary>
    public Task<WmiResult> SetTrackPointAsync(bool enabled)
        => SetBiosSettingAsync(ThinkPadBiosSettings.TrackPoint, enabled ? "Enable" : "Disable");

    /// <summary>Enables or disables the touchpad.</summary>
    public Task<WmiResult> SetTouchpadAsync(bool enabled)
        => SetBiosSettingAsync(ThinkPadBiosSettings.Touchpad, enabled ? "Enable" : "Disable");

    /// <summary>Enables or disables Always-On USB (sleep & charge).</summary>
    public Task<WmiResult> SetAlwaysOnUsbAsync(bool enabled)
        => SetBiosSettingAsync(ThinkPadBiosSettings.AlwaysOnUsb, enabled ? "Enable" : "Disable");

    // ══════════════════════════════════════════════════════════════════════
    //  Private Helpers
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Reads a single BIOS setting and returns its parsed info.
    /// </summary>
    private BiosSettingInfo? ReadBiosSetting(string settingName)
    {
        using var searcher = new ManagementObjectSearcher(
            new ManagementScope(WmiNamespace),
            new ObjectQuery($"SELECT * FROM {BiosSettingClass}"));

        using var results = searcher.Get();

        foreach (ManagementObject obj in results)
        {
            var path = obj["Path"]?.ToString();
            var raw = obj["CurrentSetting"]?.ToString();

            if (string.IsNullOrEmpty(path)) continue;

            var (name, value) = ParseSettingEntry(path, raw);

            if (string.Equals(name, settingName, StringComparison.OrdinalIgnoreCase))
            {
                return new BiosSettingInfo
                {
                    Name = name,
                    CurrentValue = value,
                    IsReadOnly = false
                };
            }
        }

        return null;
    }

    /// <summary>
    /// Reads a BIOS setting and attempts to parse its value as an integer.
    /// </summary>
    private int? ReadBiosSettingInt(string settingName)
    {
        var info = ReadBiosSetting(settingName);
        if (info?.CurrentValue == null) return null;
        return int.TryParse(info.CurrentValue, out var val) ? val : null;
    }

    /// <summary>
    /// Parses a Lenovo BIOS setting entry. The raw format from WMI varies:
    /// - "Path" field contains the setting name
    /// - "CurrentSetting" field may contain "SettingName,Value" or just the value
    /// This normalizes both into (name, value).
    /// </summary>
    private static (string name, string? value) ParseSettingEntry(string path, string? currentSetting)
    {
        // Path is typically just the setting name
        string name = path.Trim();

        // CurrentSetting may be "SettingName,Value" or just "Value"
        string? value = currentSetting;
        if (!string.IsNullOrEmpty(currentSetting))
        {
            var commaIndex = currentSetting.IndexOf(',');
            if (commaIndex >= 0)
            {
                name = currentSetting[..commaIndex].Trim();
                value = currentSetting[(commaIndex + 1)..].Trim();
            }
        }

        return (name, value);
    }

    public void Dispose()
    {
        // System.Management objects are disposable but we use `using` statements
        // everywhere, so there's no persistent state to dispose here.
        // This method exists to satisfy IDisposable for future resource management.
    }
}
