using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace ThinkShift.Hardware;

/// <summary>
/// Manages global (system-wide) keyboard hotkeys for ThinkShift.
/// Uses Win32 RegisterHotKey/UnregisterHotKey via P/Invoke.
/// Hotkeys work even when the dashboard window is not focused.
/// </summary>
public sealed class GlobalHotkeyManager : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_ALT = 0x0001;

    private HwndSource? _hwndSource;
    private Window? _hiddenWindow;
    private readonly Dictionary<int, Action> _registeredHotkeys = new();
    private bool _isRegistered;

    /// <summary>
    /// Event raised when a hotkey is pressed. Provides the hotkey ID.
    /// </summary>
    public event EventHandler<int>? HotkeyPressed;

    // ══════════════════════════════════════════════════════════════════════
    //  P/Invoke
    // ══════════════════════════════════════════════════════════════════════

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    // ══════════════════════════════════════════════════════════════════════
    //  Default Hotkey Definitions
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>Hotkey ID for Quiet profile.</summary>
    public const int HotkeyQuiet = 1;

    /// <summary>Hotkey ID for Balanced profile.</summary>
    public const int HotkeyBalanced = 2;

    /// <summary>Hotkey ID for Performance profile.</summary>
    public const int HotkeyPerformance = 3;

    /// <summary>Hotkey ID for opening the dashboard.</summary>
    public const int HotkeyOpenDashboard = 4;

    // ══════════════════════════════════════════════════════════════════════
    //  Registration
    // ══════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Registers the default hotkeys:
    ///   Ctrl+Shift+1 → Quiet profile
    ///   Ctrl+Shift+2 → Balanced profile
    ///   Ctrl+Shift+3 → Performance profile
    ///   Ctrl+Shift+T → Open Dashboard
    /// </summary>
    public void RegisterDefaultHotkeys()
    {
        RegisterHotkey(HotkeyQuiet, MOD_CONTROL | MOD_SHIFT, (uint)Key.D1);
        RegisterHotkey(HotkeyBalanced, MOD_CONTROL | MOD_SHIFT, (uint)Key.D2);
        RegisterHotkey(HotkeyPerformance, MOD_CONTROL | MOD_SHIFT, (uint)Key.D3);
        RegisterHotkey(HotkeyOpenDashboard, MOD_CONTROL | MOD_SHIFT, (uint)Key.T);

        Debug.WriteLine("[Hotkeys] Registered: Ctrl+Shift+1/2/3 (profiles), Ctrl+Shift+T (dashboard)");
    }

    /// <summary>
    /// Registers a custom hotkey with a callback.
    /// </summary>
    public void RegisterHotkey(int hotkeyId, uint modifiers, uint virtualKey, Action? callback = null)
    {
        if (_hwndSource == null)
        {
            // Create a hidden window to receive hotkey messages
            _hiddenWindow = new Window
            {
                Width = 0,
                Height = 0,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                Opacity = 0
            };
            _hiddenWindow.Show(); // Must show to create HWND

            var helper = new WindowInteropHelper(_hiddenWindow);
            _hwndSource = HwndSource.FromHwnd(helper.Handle);
            _hwndSource?.AddHook(HwndHook);
        }

        // Get the HWND from the helper
        var hwnd = _hwndSource?.RootVisual != null
            ? new WindowInteropHelper((Window)_hwndSource.RootVisual).Handle
            : IntPtr.Zero;

        if (hwnd == IntPtr.Zero)
        {
            Debug.WriteLine($"[Hotkeys] Failed to get HWND for hotkey {hotkeyId}");
            return;
        }

        bool success = RegisterHotKey(hwnd, hotkeyId, modifiers, virtualKey);

        if (success)
        {
            if (callback != null)
                _registeredHotkeys[hotkeyId] = callback;

            Debug.WriteLine($"[Hotkeys] Registered hotkey ID={hotkeyId}");
        }
        else
        {
            var error = Marshal.GetLastWin32Error();
            Debug.WriteLine($"[Hotkeys] Failed to register hotkey ID={hotkeyId}. Win32 error: {error}");
        }
    }

    /// <summary>
    /// Unregisters all hotkeys and cleans up.
    /// </summary>
    public void UnregisterAll()
    {
        if (_hwndSource?.RootVisual is Window window)
        {
            var hwnd = new WindowInteropHelper(window).Handle;

            foreach (var id in _registeredHotkeys.Keys)
            {
                UnregisterHotKey(hwnd, id);
                Debug.WriteLine($"[Hotkeys] Unregistered hotkey ID={id}");
            }
        }

        _registeredHotkeys.Clear();

        if (_hwndSource != null)
        {
            _hwndSource.RemoveHook(HwndHook);
            _hwndSource.Dispose();
            _hwndSource = null;
        }

        _isRegistered = false;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  WndProc Hook
    // ══════════════════════════════════════════════════════════════════════

    private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int hotkeyId = wParam.ToInt32();

            if (_registeredHotkeys.TryGetValue(hotkeyId, out var callback))
            {
                callback();
                handled = true;
            }

            HotkeyPressed?.Invoke(this, hotkeyId);
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
    }
}
