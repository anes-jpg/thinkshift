using ThinkShift.Hardware;
using Xunit;

namespace ThinkShift.Tests;

/// <summary>
/// Unit tests for <see cref="FanCurveProfile"/> interpolation logic.
/// </summary>
public class FanCurveProfileTests
{
    [Fact]
    public void InterpolateBalanced_AtMinTemp_ReturnsZeroSpeed()
    {
        var profile = FanCurveProfile.Balanced;
        int speed = profile.InterpolateFanSpeed(30);
        Assert.Equal(0, speed);
    }

    [Fact]
    public void InterpolateBalanced_AtMaxTemp_Returns100()
    {
        var profile = FanCurveProfile.Balanced;
        int speed = profile.InterpolateFanSpeed(105);
        Assert.Equal(100, speed);
    }

    [Fact]
    public void InterpolateBalanced_AtMidTemp_ReturnsExpected()
    {
        var profile = FanCurveProfile.Balanced;
        // At 70°C, balanced curve should be at 50%
        int speed = profile.InterpolateFanSpeed(70);
        Assert.Equal(50, speed);
    }

    [Fact]
    public void InterpolateBalanced_BetweenPoints_LinearInterpolation()
    {
        var profile = FanCurveProfile.Balanced;
        // Between 50°C (25%) and 70°C (50%), at 60°C should be ~37-38%
        int speed = profile.InterpolateFanSpeed(60);
        Assert.InRange(speed, 35, 40);
    }

    [Fact]
    public void InterpolateSilent_BelowMinTemp_ReturnsMinSpeed()
    {
        var profile = FanCurveProfile.Silent;
        int speed = profile.InterpolateFanSpeed(0);
        Assert.Equal(0, speed);
    }

    [Fact]
    public void InterpolateSilent_AboveMaxTemp_ReturnsMaxSpeed()
    {
        var profile = FanCurveProfile.Silent;
        int speed = profile.InterpolateFanSpeed(200);
        Assert.Equal(100, speed);
    }

    [Fact]
    public void InterpolateAggressive_At60_ReturnsHighSpeed()
    {
        var profile = FanCurveProfile.Aggressive;
        // Aggressive curve ramps faster than Balanced
        int speed = profile.InterpolateFanSpeed(60);
        Assert.Equal(65, speed);
    }

    [Fact]
    public void EmptyProfile_Returns50Percent()
    {
        var profile = new FanCurveProfile { Name = "Empty", Points = new List<FanCurvePoint>() };
        int speed = profile.InterpolateFanSpeed(50);
        Assert.Equal(50, speed);
    }

    [Fact]
    public void SinglePoint_ReturnsThatSpeed()
    {
        var profile = new FanCurveProfile
        {
            Name = "Single",
            Points = new List<FanCurvePoint> { FanCurvePoint.Create(50, 75) }
        };
        int speed = profile.InterpolateFanSpeed(50);
        Assert.Equal(75, speed);
    }

    [Fact]
    public void AllPresets_HaveAtLeastTwoPoints()
    {
        foreach (var preset in FanCurveProfile.Presets)
        {
            Assert.True(preset.Points.Count >= 2,
                $"Preset '{preset.Name}' should have at least 2 points.");
        }
    }

    [Fact]
    public void AllPresets_PointsAreSortedByTemperature()
    {
        foreach (var preset in FanCurveProfile.Presets)
        {
            var temps = preset.Points.Select(p => p.TemperatureC).ToList();
            Assert.Equal(temps, temps.OrderBy(x => x));
        }
    }

    [Fact]
    public void FanCurvePoint_Create_ClampsValues()
    {
        var point = FanCurvePoint.Create(-10, 150);
        Assert.Equal(0, point.TemperatureC);  // Clamped to MinTempC
        Assert.Equal(100, point.FanSpeedPercent);  // Clamped to MaxSpeed
    }
}
