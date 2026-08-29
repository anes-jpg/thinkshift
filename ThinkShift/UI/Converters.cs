using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace ThinkShift.UI;

// ══════════════════════════════════════════════════════════════════════
//  BoolToPowerSourceConverter — boolean to power source string
// ══════════════════════════════════════════════════════════════════════

/// <summary>
/// Converts a boolean IsOnAcPower to a human-readable power source string.
/// </summary>
public sealed class BoolToPowerSourceConverter : IValueConverter
{
    public static readonly BoolToPowerSourceConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true ? "⚡ AC Power" : "🔋 Battery";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

// ══════════════════════════════════════════════════════════════════════
//  IntToBoolConverter — integer to boolean for toggle switches
// ══════════════════════════════════════════════════════════════════════

/// <summary>
/// Converts an integer (0 = off, non-zero = on) to boolean for toggle switches.
/// Used for keyboard backlight timeout: 0 = off, >0 = on.
/// </summary>
public sealed class IntToBoolConverter : IValueConverter
{
    public static readonly IntToBoolConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int intValue)
            return intValue != 0;

        return false;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
            return boolValue ? 15 : 0; // Default timeout when toggled on

        return 0;
    }
}

// ══════════════════════════════════════════════════════════════════════
//  ArcGeometryConverter — percentage to circular arc PathGeometry
// ══════════════════════════════════════════════════════════════════════

/// <summary>
/// Converts a double percentage (0–100) to a StreamGeometry representing
/// a circular arc for the dashboard gauges. The arc sweeps 270° from the
/// bottom-left (225°) clockwise, matching the Legion-style dual gauge design.
///
/// ConverterParameter: radius as double (default 80).
/// The geometry is centered at (0,0) — use a Canvas with offset positioning.
/// </summary>
public sealed class ArcGeometryConverter : IValueConverter
{
    /// <summary>Start angle in degrees (WPF convention: 0°=right, 90°=down).</summary>
    private const double StartAngleDeg = 225.0;

    /// <summary>Total sweep angle for the gauge (270°).</summary>
    private const double TotalSweepDeg = 270.0;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double percentage = 0;
        if (value is double d)
            percentage = Math.Clamp(d, 0, 100);
        else if (value is int i)
            percentage = Math.Clamp(i, 0, 100);

        double radius = 80;
        if (parameter is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            radius = parsed;

        double sweepDeg = percentage * TotalSweepDeg / 100.0;
        double endAngleDeg = StartAngleDeg + sweepDeg;

        // Convert degrees to radians (WPF: y-axis down)
        double startRad = StartAngleDeg * Math.PI / 180.0;
        double endRad = endAngleDeg * Math.PI / 180.0;

        double startX = radius * Math.Cos(startRad);
        double startY = radius * Math.Sin(startRad);
        double endX = radius * Math.Cos(endRad);
        double endY = radius * Math.Sin(endRad);

        bool largeArc = sweepDeg > 180;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new System.Windows.Point(startX, startY), false, false);
            ctx.ArcTo(
                new System.Windows.Point(endX, endY),
                new System.Windows.Size(radius, radius),
                0,
                largeArc,
                System.Windows.Media.SweepDirection.Clockwise,
                true,  // isStroked
                false); // isRotation
        }
        geometry.Freeze();
        return geometry;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

// ══════════════════════════════════════════════════════════════════════
//  BoolToVisibilityConverter — bool to Visibility (Visible/Hidden)
// ══════════════════════════════════════════════════════════════════════

/// <summary>
/// Converts a boolean to Visibility. True = Visible, False = Hidden.
/// Invert via ConverterParameter="Invert" to reverse the mapping.
/// </summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public static readonly BoolToVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool flag = value is true;
        bool invert = parameter is string s && s.Equals("Invert", StringComparison.OrdinalIgnoreCase);
        if (invert) flag = !flag;
        return flag ? System.Windows.Visibility.Visible : System.Windows.Visibility.Hidden;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is System.Windows.Visibility v)
        {
            bool invert = parameter is string s && s.Equals("Invert", StringComparison.OrdinalIgnoreCase);
            return invert ? v != System.Windows.Visibility.Visible : v == System.Windows.Visibility.Visible;
        }
        return false;
    }
}

// ══════════════════════════════════════════════════════════════════════
//  GpuIdleStateConverter — returns "IDLE" text when GPU is sleeping
// ══════════════════════════════════════════════════════════════════════

/// <summary>
/// When IsGpuIdle is true, returns the idle state text ("IDLE").
/// When false, returns the formatted value from the parameter (e.g., "{0}°C").
/// </summary>
public sealed class GpuIdleStateConverter : IMultiValueConverter
{
    public static readonly GpuIdleStateConverter Instance = new();

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 2 || values[0] is not bool isIdle)
            return values.Length > 0 ? values[0] ?? "" : "";

        if (isIdle)
            return "IDLE";

        // Return the second value (the actual telemetry value) as a string
        return values[1]?.ToString() ?? "--";
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

// ══════════════════════════════════════════════════════════════════════
//  BoolToGpuLabelConverter — returns "IDLE" or a custom label
// ══════════════════════════════════════════════════════════════════════

/// <summary>
/// Returns a muted "SLEEPING" label when GPU is idle, otherwise returns empty.
/// Used for the gauge sub-label beneath the main value.
/// </summary>
public sealed class BoolToGpuSubLabelConverter : IValueConverter
{
    public static readonly BoolToGpuSubLabelConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is true)
            return "SLEEPING";

        // When not idle, parameter provides the format string
        return parameter?.ToString() ?? "";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

// ══════════════════════════════════════════════════════════════════════
//  DoubleToFormattedStringConverter — format doubles for gauge labels
// ══════════════════════════════════════════════════════════════════════

/// <summary>
/// Formats a double value using the ConverterParameter as the format string.
/// Example: ConverterParameter="N1" formats 3.85 as "3.8" (actually "3.9").
/// ConverterParameter="N2" formats as "3.85".
/// </summary>
public sealed class DoubleToFormattedStringConverter : IValueConverter
{
    public static readonly DoubleToFormattedStringConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is double d)
        {
            string format = parameter as string ?? "N0";
            return d.ToString(format, culture);
        }
        return value?.ToString() ?? "--";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

// ══════════════════════════════════════════════════════════════════════
//  PercentageToWidthConverter — percentage to bar width
// ══════════════════════════════════════════════════════════════════════

/// <summary>
/// Converts a percentage (0–100) to a width in pixels.
/// ConverterParameter: max width as string (e.g., "140").
/// Used for the RAM utilization bar in the center bridge.
/// </summary>
public sealed class PercentageToWidthConverter : IValueConverter
{
    public static readonly PercentageToWidthConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double percentage = 0;
        if (value is double d)
            percentage = Math.Clamp(d, 0, 100);
        else if (value is int i)
            percentage = Math.Clamp(i, 0, 100);

        double maxWidth = 140;
        if (parameter is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            maxWidth = parsed;

        return maxWidth * (percentage / 100.0);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

// ══════════════════════════════════════════════════════════════════════
//  PercentageToDashArrayConverter — percentage to StrokeDashArray for progress rings
// ══════════════════════════════════════════════════════════════════════

public sealed class PercentageToDashArrayConverter : IValueConverter
{
    public static readonly PercentageToDashArrayConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        double percentage = 0;
        if (value is double d)
            percentage = Math.Clamp(d, 0, 100);
        else if (value is int i)
            percentage = Math.Clamp(i, 0, 100);

        double size = 200;
        if (parameter is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            size = parsed;

        double thickness = 8;
        double radius = (size - thickness) / 2.0;
        double circumference = 2.0 * Math.PI * radius;
        
        double totalDashUnits = circumference / thickness;
        double dash = totalDashUnits * (percentage / 100.0);
        double gap = totalDashUnits - dash;

        return new DoubleCollection(new double[] { dash, Math.Max(0, gap) });
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
