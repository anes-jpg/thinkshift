namespace ThinkShift.Hardware.Wmi;

/// <summary>
/// Known Lenovo BIOS setting names for ThinkPad hardware control.
/// These names are passed to the Lenovo_SetBiosSetting WMI class.
/// Values and availability vary by machine model and BIOS version.
/// Always query <c>Lenovo_BiosSetting</c> first to discover supported settings.
/// </summary>
public static class ThinkPadBiosSettings
{
    // ── Fn / Ctrl Key Swap ──
    /// <summary>
    /// Swaps the physical Fn and Ctrl keys. Values: "Enable", "Disable".
    /// </summary>
    public const string FnCtrlSwap = "FnCtrlSwap";

    // ── Keyboard Backlight Timeout ──
    /// <summary>
    /// Keyboard backlight auto-off timeout in minutes.
    /// Typical values: "0" (off), "5", "15", "30", "60". Some models use "Always On".
    /// </summary>
    public const string KeyboardBacklightTimeout = "KeyboardBacklightTimeout";

    // ── TrackPoint ──
    /// <summary>
    /// Enables or disables the TrackPoint pointing stick. Values: "Enable", "Disable".
    /// </summary>
    public const string TrackPoint = "TrackPoint";

    // ── Touchpad ──
    /// <summary>
    /// Enables or disables the touchpad. Values: "Enable", "Disable".
    /// </summary>
    public const string Touchpad = "TouchPad";

    // ── Always-On USB (Sleep & Charge) ──
    /// <summary>
    /// Enables USB power delivery during sleep/hibernate.
    /// Values: "Enable", "Disable".
    /// </summary>
    public const string AlwaysOnUsb = "AlwaysOnUSB";

    // ── Battery Charge Thresholds ──
    /// <summary>
    /// Battery start-charging threshold percentage (1-99).
    /// The battery will not begin charging until it drops below this level.
    /// </summary>
    public const string ChargeStartControl = "ChargeStartControl";

    /// <summary>
    /// Battery stop-charging threshold percentage (1-100).
    /// The battery will stop charging once it reaches this level.
    /// </summary>
    public const string ChargeStopControl = "ChargeStopControl";

    // ── Charge Mode ──
    /// <summary>
    /// Battery charge mode configuration.
    /// Values: "Normal", "InternalBatteryOnly", "ACOnly".
    /// </summary>
    public const string ChargeMode = "ChargeMode";

    /// <summary>
    /// All known BIOS setting names, useful for enumeration and discovery.
    /// </summary>
    public static readonly IReadOnlyList<string> AllSettings = new[]
    {
        FnCtrlSwap,
        KeyboardBacklightTimeout,
        TrackPoint,
        Touchpad,
        AlwaysOnUsb,
        ChargeStartControl,
        ChargeStopControl,
        ChargeMode
    };
}

/// <summary>
/// Represents a single BIOS setting read from <c>Lenovo_BiosSetting</c>.
/// </summary>
public sealed record BiosSettingInfo
{
    /// <summary>The setting name (e.g., "FnCtrlSwap").</summary>
    public required string Name { get; init; }

    /// <summary>The current value of the setting (e.g., "Enable", "15").</summary>
    public string? CurrentValue { get; init; }

    /// <summary>
    /// Whether this setting is currently modifiable.
    /// Some settings are read-only or locked by BIOS password.
    /// </summary>
    public bool IsReadOnly { get; init; }
}
