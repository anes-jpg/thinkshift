using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace ThinkShift.Hardware;

/// <summary>
/// Manages Windows Power Plans via P/Invoke to PowrProf.dll.
/// Provides methods to enumerate, switch, and customize power plans
/// (High Performance, Balanced, Power Saver, and custom ThinkShift profiles).
/// </summary>
public static class PowerPlanManager
{
    // ══════════════════════════════════════════════════════════════════════
    //  P/Invoke Declarations
    // ══════════════════════════════════════════════════════════════════════

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerGetActiveScheme(
        IntPtr userRootPowerPreferences,
        out IntPtr activePolicyGuid,
        out IntPtr activePolicyIndex);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerSetActiveScheme(
        IntPtr userRootPowerPreferences,
        ref Guid policyGuid);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerEnumerate(
        IntPtr rootPowerPreferences,
        IntPtr schemePersonalityGuid,
        IntPtr subTitleGuid,
        uint accessFlags,
        uint index,
        IntPtr buffer,
        ref uint bufferSize);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerReadFriendlyName(
        IntPtr rootPowerPreferences,
        ref Guid schemeGuid,
        IntPtr subTitleGuid,
        IntPtr settingGuid,
        StringBuilder buffer,
        ref uint bufferSize);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerReadDescription(
        IntPtr rootPowerPreferences,
        ref Guid schemeGuid,
        IntPtr subTitleGuid,
        IntPtr settingGuid,
        StringBuilder buffer,
        ref uint bufferSize);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    // ══════════════════════════════════════════════════════════════════════
    //  Constants
    // ══════════════════════════════════════════════════════════════════════

    private const uint ERROR_SUCCESS = 0;
    private const uint ACCESS_ACTIVE_SCHEME = 3;
    private const uint ACCESS_PERSONALITY_SUBGROUP = 16;



    // Well-known Windows power plan GUIDs
    private static readonly Guid PowerSaverGuid = new("a1841308-3541-4fab-bc81-f71556f20b4a");
    private static readonly Guid BalancedGuid = new("381b4222-f694-41df-882f-796405fed76e");
    private static readonly Guid HighPerformanceGuid = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    private static readonly Guid UltimatePerformanceGuid = new("e9a42b02-d5df-448d-aa00-03f14749eb61");

    /// <summary>
    /// Represents a Windows power plan with its GUID and display name.
    /// </summary>
    public sealed record PowerPlanInfo
    {
        public required Guid Guid { get; init; }
        public required string Name { get; init; }
        public string? Description { get; init; }
        public bool IsActive { get; init; }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Public API
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Gets the currently active power plan.
    /// </summary>
    public static PowerPlanInfo? GetActivePlan()
    {
        try
        {
            uint result = PowerGetActiveScheme(IntPtr.Zero, out IntPtr activeGuidPtr, out _);
            if (result != ERROR_SUCCESS || activeGuidPtr == IntPtr.Zero)
                return null;

            var guid = Marshal.PtrToStructure<Guid>(activeGuidPtr);
            var name = ReadPlanFriendlyName(guid);
            LocalFree(activeGuidPtr);

            return new PowerPlanInfo
            {
                Guid = guid,
                Name = name ?? "Unknown",
                IsActive = true
            };
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[PowerPlan] Failed to get active plan: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Enumerates all available power plans on the system.
    /// </summary>
    public static List<PowerPlanInfo> EnumeratePlans()
    {
        var plans = new List<PowerPlanInfo>();

        try
        {
            Guid activeGuid = GetActivePlanGuid();

            uint index = 0;
            uint bufferSize = 0;

            while (true)
            {
                bufferSize = (uint)Marshal.SizeOf<Guid>();
                IntPtr bufferPtr = Marshal.AllocHGlobal((int)bufferSize);

                try
                {
                    uint result = PowerEnumerate(
                        IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                        ACCESS_PERSONALITY_SUBGROUP,
                        index, bufferPtr, ref bufferSize);

                    if (result != ERROR_SUCCESS)
                        break;

                    var guid = Marshal.PtrToStructure<Guid>(bufferPtr);
                    var name = ReadPlanFriendlyName(guid);
                    var description = ReadPlanDescription(guid);

                    plans.Add(new PowerPlanInfo
                    {
                        Guid = guid,
                        Name = name ?? $"Plan {index + 1}",
                        Description = description,
                        IsActive = guid == activeGuid
                    });
                }
                finally
                {
                    Marshal.FreeHGlobal(bufferPtr);
                }

                index++;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[PowerPlan] Failed to enumerate plans: {ex.Message}");
        }

        return plans;
    }

    /// <summary>
    /// Switches to a power plan by its GUID.
    /// </summary>
    public static bool SetActivePlan(Guid planGuid)
    {
        try
        {
            uint result = PowerSetActiveScheme(IntPtr.Zero, ref planGuid);

            if (result == ERROR_SUCCESS)
            {
                Debug.WriteLine($"[PowerPlan] Switched to plan: {ReadPlanFriendlyName(planGuid)}");
                return true;
            }

            Debug.WriteLine($"[PowerPlan] Failed to set plan. Error: {result}");
            return false;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[PowerPlan] Exception setting plan: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Switches to a power plan by name (case-insensitive partial match).
    /// </summary>
    public static bool SetActivePlan(string planName)
    {
        var plans = EnumeratePlans();
        var target = plans.FirstOrDefault(p =>
            p.Name.Contains(planName, StringComparison.OrdinalIgnoreCase));

        if (target == null)
        {
            Debug.WriteLine($"[PowerPlan] Plan '{planName}' not found.");
            return false;
        }

        return SetActivePlan(target.Guid);
    }

    /// <summary>
    /// Convenience method: switches to High Performance mode.
    /// </summary>
    public static bool SetHighPerformance() => SetActivePlan(HighPerformanceGuid);

    /// <summary>
    /// Convenience method: switches to Balanced mode.
    /// </summary>
    public static bool SetBalanced() => SetActivePlan(BalancedGuid);

    /// <summary>
    /// Convenience method: switches to Power Saver mode.
    /// </summary>
    public static bool SetPowerSaver() => SetActivePlan(PowerSaverGuid);

    /// <summary>
    /// Convenience method: switches to Ultimate Performance mode.
    /// </summary>
    public static bool SetUltimatePerformance() => SetActivePlan(UltimatePerformanceGuid);

    /// <summary>
    /// Maps a ThinkShift profile name to the appropriate Windows power plan.
    /// </summary>
    public static bool ApplyProfileMapping(string thinkShiftProfile)
    {
        return thinkShiftProfile switch
        {
            "Quiet" => SetPowerSaver(),
            "Balanced" => SetBalanced(),
            "Performance" or "Ultimate" => SetHighPerformance(),
            _ => SetBalanced()
        };
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Private Helpers
    // ══════════════════════════════════════════════════════════════════════

    private static Guid GetActivePlanGuid()
    {
        uint result = PowerGetActiveScheme(IntPtr.Zero, out IntPtr activeGuidPtr, out _);
        if (result != ERROR_SUCCESS || activeGuidPtr == IntPtr.Zero)
            return BalancedGuid; // Fallback

        var guid = Marshal.PtrToStructure<Guid>(activeGuidPtr);
        LocalFree(activeGuidPtr);
        return guid;
    }

    private static string? ReadPlanFriendlyName(Guid planGuid)
    {
        try
        {
            uint bufferSize = 256;
            var buffer = new StringBuilder((int)bufferSize);

            uint result = PowerReadFriendlyName(
                IntPtr.Zero, ref planGuid, IntPtr.Zero, IntPtr.Zero,
                buffer, ref bufferSize);

            return result == ERROR_SUCCESS ? buffer.ToString() : null;
        }
        catch
        {
            return null;
        }
    }

    private static string? ReadPlanDescription(Guid planGuid)
    {
        try
        {
            uint bufferSize = 1024;
            var buffer = new StringBuilder((int)bufferSize);

            uint result = PowerReadDescription(
                IntPtr.Zero, ref planGuid, IntPtr.Zero, IntPtr.Zero,
                buffer, ref bufferSize);

            return result == ERROR_SUCCESS ? buffer.ToString() : null;
        }
        catch
        {
            return null;
        }
    }
}
