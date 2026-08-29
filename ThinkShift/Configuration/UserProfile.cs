using System.Text.Json;
using System.Text.Json.Serialization;
using ThinkShift.Hardware;

namespace ThinkShift.Configuration;

/// <summary>
/// Persisted user profile containing all ThinkShift hardware settings.
/// Saved to <c>appsettings.json</c> in the application directory.
/// Loaded on boot and applied silently to restore the user's last configuration.
/// </summary>
public sealed class UserProfile
{
    // ── Power Profile ──

    /// <summary>
    /// The name of the last active power profile (Quiet, Balanced, Performance, Custom).
    /// </summary>
    public string ActiveProfileName { get; set; } = "Balanced";

    // ── CPU Power Limits ──

    /// <summary>Long-term power limit in watts.</summary>
    public int CpuPl1Watts { get; set; } = 25;

    /// <summary>Short-term (turbo) power limit in watts.</summary>
    public int CpuPl2Watts { get; set; } = 45;

    // ── GPU Overclocking ──

    /// <summary>GPU core clock offset in MHz.</summary>
    public int GpuCoreOffsetMhz { get; set; }

    /// <summary>GPU memory clock offset in MHz.</summary>
    public int GpuMemoryOffsetMhz { get; set; }

    // ── Battery Charge Thresholds ──

    /// <summary>Battery start-charging threshold percentage (1-99).</summary>
    public int BatteryStartThreshold { get; set; } = 50;

    /// <summary>Battery stop-charging threshold percentage (1-100).</summary>
    public int BatteryStopThreshold { get; set; } = 80;

    // ── ThinkPad Ergonomics ──

    /// <summary>Whether the Fn and Ctrl keys are swapped.</summary>
    public bool FnCtrlSwapped { get; set; }

    /// <summary>Keyboard backlight timeout in seconds (0 = off).</summary>
    public int KeyboardBacklightTimeout { get; set; } = 15;

    /// <summary>Whether the TrackPoint is enabled.</summary>
    public bool TrackPointEnabled { get; set; } = true;

    /// <summary>Whether the touchpad is enabled.</summary>
    public bool TouchpadEnabled { get; set; } = true;

    /// <summary>Whether Always-On USB (sleep & charge) is enabled.</summary>
    public bool AlwaysOnUsbEnabled { get; set; }

    // ── Boot Behavior ──

    /// <summary>
    /// Whether to automatically apply the saved profile on Windows startup.
    /// </summary>
    public bool ApplyProfileOnBoot { get; set; } = true;

    /// <summary>
    /// Whether to start ThinkShift minimized to the system tray on boot.
    /// </summary>
    public bool StartMinimizedToTray { get; set; } = true;

    // ── Fan Curve ──

    /// <summary>
    /// Custom fan curve profile points (temperature → fan speed).
    /// Null means using the default Balanced curve.
    /// </summary>
    public List<FanCurvePoint>? FanCurvePoints { get; set; }

    /// <summary>
    /// Name of the active fan curve preset ("Silent", "Balanced", "Aggressive", "Custom").
    /// </summary>
    public string FanCurvePreset { get; set; } = "Balanced";

    /// <summary>
    /// JSON serialization options used for reading/writing the profile.
    /// </summary>
    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };
}
