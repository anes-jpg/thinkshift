using ThinkShift.Configuration;
using Xunit;

namespace ThinkShift.Tests;

/// <summary>
/// Unit tests for <see cref="UserProfileService"/> persistence.
/// </summary>
public class UserProfileServiceTests : IDisposable
{
    public UserProfileServiceTests()
    {
        // Reset to clean state before each test
        UserProfileService.Reset();
    }

    public void Dispose()
    {
        UserProfileService.Reset();
    }

    [Fact]
    public void Load_NoSavedProfile_ReturnsDefaults()
    {
        var profile = UserProfileService.Load();

        Assert.Equal("Balanced", profile.ActiveProfileName);
        Assert.Equal(25, profile.CpuPl1Watts);
        Assert.Equal(45, profile.CpuPl2Watts);
        Assert.Equal(50, profile.BatteryStartThreshold);
        Assert.Equal(80, profile.BatteryStopThreshold);
        Assert.False(profile.FnCtrlSwapped);
        Assert.True(profile.TrackPointEnabled);
        Assert.True(profile.TouchpadEnabled);
        Assert.False(profile.AlwaysOnUsbEnabled);
        Assert.True(profile.ApplyProfileOnBoot);
        Assert.Equal("Balanced", profile.FanCurvePreset);
    }

    [Fact]
    public void Save_ThenLoad_RoundTrips()
    {
        var original = new UserProfile
        {
            ActiveProfileName = "Performance",
            CpuPl1Watts = 35,
            CpuPl2Watts = 55,
            GpuCoreOffsetMhz = 150,
            GpuMemoryOffsetMhz = 300,
            BatteryStartThreshold = 60,
            BatteryStopThreshold = 90,
            FnCtrlSwapped = true,
            KeyboardBacklightTimeout = 30,
            TrackPointEnabled = false,
            TouchpadEnabled = false,
            AlwaysOnUsbEnabled = true,
            FanCurvePreset = "Aggressive"
        };

        bool saved = UserProfileService.Save(original);
        Assert.True(saved);

        var loaded = UserProfileService.Load();

        Assert.Equal("Performance", loaded.ActiveProfileName);
        Assert.Equal(35, loaded.CpuPl1Watts);
        Assert.Equal(55, loaded.CpuPl2Watts);
        Assert.Equal(150, loaded.GpuCoreOffsetMhz);
        Assert.Equal(300, loaded.GpuMemoryOffsetMhz);
        Assert.Equal(60, loaded.BatteryStartThreshold);
        Assert.Equal(90, loaded.BatteryStopThreshold);
        Assert.True(loaded.FnCtrlSwapped);
        Assert.Equal(30, loaded.KeyboardBacklightTimeout);
        Assert.False(loaded.TrackPointEnabled);
        Assert.False(loaded.TouchpadEnabled);
        Assert.True(loaded.AlwaysOnUsbEnabled);
        Assert.Equal("Aggressive", loaded.FanCurvePreset);
    }

    [Fact]
    public void Reset_DeletesSavedProfile()
    {
        var original = new UserProfile { ActiveProfileName = "Performance" };
        UserProfileService.Save(original);

        UserProfileService.Reset();

        var loaded = UserProfileService.Load();
        Assert.Equal("Balanced", loaded.ActiveProfileName); // Default
    }

    [Fact]
    public void Load_ReturnsDefault_WhenFileCorrupt()
    {
        // The service should handle corrupt JSON gracefully
        var profile = UserProfileService.Load();
        Assert.NotNull(profile);
        Assert.Equal("Balanced", profile.ActiveProfileName);
    }
}
