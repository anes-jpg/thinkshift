using System.Text.Json.Serialization;

namespace ThinkShift.Hardware;

/// <summary>
/// A single point on the fan curve mapping CPU temperature to fan speed percentage.
/// </summary>
public sealed record FanCurvePoint
{
    /// <summary>Temperature in Celsius (X-axis).</summary>
    public int TemperatureC { get; init; }

    /// <summary>Fan speed percentage 0-100 (Y-axis).</summary>
    public int FanSpeedPercent { get; init; }

    public static FanCurvePoint Create(int tempC, int speedPercent) => new()
    {
        TemperatureC = Math.Clamp(tempC, 0, 110),
        FanSpeedPercent = Math.Clamp(speedPercent, 0, 100)
    };
}

/// <summary>
/// A complete fan curve profile consisting of sorted control points.
/// Fan speed is linearly interpolated between adjacent points.
/// </summary>
public sealed class FanCurveProfile
{
    /// <summary>Display name for this fan curve.</summary>
    public string Name { get; set; } = "Custom";

    /// <summary>Control points sorted by temperature (ascending).</summary>
    public List<FanCurvePoint> Points { get; set; } = new();

    /// <summary>
    /// Default "Silent" curve: slow ramp-up, stays quiet until 70°C.
    /// </summary>
    public static FanCurveProfile Silent => new()
    {
        Name = "Silent",
        Points = new List<FanCurvePoint>
        {
            FanCurvePoint.Create(30, 0),
            FanCurvePoint.Create(50, 15),
            FanCurvePoint.Create(70, 30),
            FanCurvePoint.Create(85, 55),
            FanCurvePoint.Create(95, 80),
            FanCurvePoint.Create(105, 100)
        }
    };

    /// <summary>
    /// Default "Balanced" curve: linear ramp from 30°C to 90°C.
    /// </summary>
    public static FanCurveProfile Balanced => new()
    {
        Name = "Balanced",
        Points = new List<FanCurvePoint>
        {
            FanCurvePoint.Create(30, 0),
            FanCurvePoint.Create(50, 25),
            FanCurvePoint.Create(70, 50),
            FanCurvePoint.Create(85, 75),
            FanCurvePoint.Create(95, 90),
            FanCurvePoint.Create(105, 100)
        }
    };

    /// <summary>
    /// Default "Aggressive" curve: aggressive ramp, fans kick in early.
    /// </summary>
    public static FanCurveProfile Aggressive => new()
    {
        Name = "Aggressive",
        Points = new List<FanCurvePoint>
        {
            FanCurvePoint.Create(30, 10),
            FanCurvePoint.Create(45, 40),
            FanCurvePoint.Create(60, 65),
            FanCurvePoint.Create(75, 85),
            FanCurvePoint.Create(90, 95),
            FanCurvePoint.Create(105, 100)
        }
    };

    /// <summary>
    /// All built-in preset curves.
    /// </summary>
    public static IReadOnlyList<FanCurveProfile> Presets => new[] { Silent, Balanced, Aggressive };

    /// <summary>
    /// Interpolates the fan speed at a given temperature using linear interpolation.
    /// </summary>
    public int InterpolateFanSpeed(int temperatureC)
    {
        if (Points.Count == 0) return 50; // Default 50% if no points
        if (Points.Count == 1) return Points[0].FanSpeedPercent;

        var sorted = Points.OrderBy(p => p.TemperatureC).ToList();

        // Below minimum point
        if (temperatureC <= sorted[0].TemperatureC)
            return sorted[0].FanSpeedPercent;

        // Above maximum point
        if (temperatureC >= sorted[^1].TemperatureC)
            return sorted[^1].FanSpeedPercent;

        // Find the two surrounding points and interpolate
        for (int i = 0; i < sorted.Count - 1; i++)
        {
            if (temperatureC >= sorted[i].TemperatureC &&
                temperatureC <= sorted[i + 1].TemperatureC)
            {
                double t = (double)(temperatureC - sorted[i].TemperatureC) /
                           (sorted[i + 1].TemperatureC - sorted[i].TemperatureC);

                return (int)(sorted[i].FanSpeedPercent +
                             t * (sorted[i + 1].FanSpeedPercent - sorted[i].FanSpeedPercent));
            }
        }

        return 50;
    }
}
