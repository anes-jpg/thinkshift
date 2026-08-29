using ThinkShift.UI;
using Xunit;

namespace ThinkShift.Tests;

/// <summary>
/// Unit tests for the value converters in <see cref="Converters"/>.
/// </summary>
public class ConverterTests
{
    [Fact]
    public void BoolToPowerSourceConverter_True_ReturnsAC()
    {
        var converter = BoolToPowerSourceConverter.Instance;
        var result = converter.Convert(true, typeof(string), null!, null!);
        Assert.Equal("⚡ AC Power", result);
    }

    [Fact]
    public void BoolToPowerSourceConverter_False_ReturnsBattery()
    {
        var converter = BoolToPowerSourceConverter.Instance;
        var result = converter.Convert(false, typeof(string), null!, null!);
        Assert.Equal("🔋 Battery", result);
    }

    [Fact]
    public void IntToBoolConverter_Zero_ReturnsFalse()
    {
        var converter = IntToBoolConverter.Instance;
        var result = converter.Convert(0, typeof(bool), null!, null!);
        Assert.Equal(false, result);
    }

    [Fact]
    public void IntToBoolConverter_NonZero_ReturnsTrue()
    {
        var converter = IntToBoolConverter.Instance;
        var result = converter.Convert(15, typeof(bool), null!, null!);
        Assert.Equal(true, result);
    }

    [Fact]
    public void IntToBoolConverter_ConvertBack_True_Returns15()
    {
        var converter = IntToBoolConverter.Instance;
        var result = converter.ConvertBack(true, typeof(int), null!, null!);
        Assert.Equal(15, result);
    }

    [Fact]
    public void IntToBoolConverter_ConvertBack_False_Returns0()
    {
        var converter = IntToBoolConverter.Instance;
        var result = converter.ConvertBack(false, typeof(int), null!, null!);
        Assert.Equal(0, result);
    }
}
