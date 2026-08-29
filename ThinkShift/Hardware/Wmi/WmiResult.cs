namespace ThinkShift.Hardware.Wmi;

/// <summary>
/// Represents the result of a Lenovo WMI operation (BIOS setting write, battery threshold, etc.).
/// WMI returns integer status codes; this wraps them into a strongly-typed result.
/// </summary>
public sealed record WmiResult
{
    /// <summary>
    /// Whether the WMI operation completed successfully.
    /// </summary>
    public required bool IsSuccess { get; init; }

    /// <summary>
    /// Raw integer return value from the WMI method.
    /// 0 typically means success; non-zero indicates a specific failure.
    /// </summary>
    public int ReturnValue { get; init; }

    /// <summary>
    /// Human-readable description of the result or error.
    /// </summary>
    public string? Message { get; init; }

    /// <summary>
    /// Creates a successful result.
    /// </summary>
    public static WmiResult Success(string? message = null) => new()
    {
        IsSuccess = true,
        ReturnValue = 0,
        Message = message ?? "Operation completed successfully."
    };

    /// <summary>
    /// Creates a failure result with a specific return code and message.
    /// </summary>
    public static WmiResult Failure(int returnValue, string? message = null) => new()
    {
        IsSuccess = returnValue == 0,
        ReturnValue = returnValue,
        Message = message ?? $"WMI method returned error code {returnValue}."
    };
}
