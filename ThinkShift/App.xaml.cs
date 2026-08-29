using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using ThinkShift.Configuration;
using ThinkShift.Hardware;
using ThinkShift.UI;

namespace ThinkShift;

/// <summary>
/// ThinkShift application entry point.
/// Boots directly into the system tray without a visible window.
/// The Dashboard UI is lazy-loaded on demand and fully unloaded when closed.
/// </summary>
public partial class App : Application
{
    private TaskbarIcon? _trayIcon;
    private IHardwareEngine? _hardwareEngine;
    private DashboardWindow? _dashboardWindow;
    private GlobalHotkeyManager? _hotkeyManager;
    private Timer? _telemetryTimer;
    private Mutex? _singleInstanceMutex;
    private bool _isInitialized;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (_isInitialized) return;
        _isInitialized = true;

        // Ensure only one instance is running
        _singleInstanceMutex = new Mutex(true, "ThinkShift_SingleInstance_Mutex", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show("ThinkShift is already running.", "ThinkShift",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        try
        {
            // Load saved user profile
            var profile = UserProfileService.Load();

            // Try to initialize the real composite engine; fall back to stub if hardware unavailable
            try
            {
                var compositeEngine = new CompositeHardwareEngine();
                await compositeEngine.InitializeAsync();
                _hardwareEngine = compositeEngine;
                Debug.WriteLine("[ThinkShift] CompositeHardwareEngine initialized.");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ThinkShift] Composite engine init failed ({ex.Message}). Falling back to stub.");
                _hardwareEngine = new StubHardwareEngine();
                await _hardwareEngine.InitializeAsync();
            }

            // Apply saved profile on boot if enabled
            if (profile.ApplyProfileOnBoot)
            {
                await _hardwareEngine.ApplyPowerProfileAsync(profile.ActiveProfileName);
                Debug.WriteLine($"[ThinkShift] Applied saved profile '{profile.ActiveProfileName}' on boot.");
            }

            // Start hotkey manager
            _hotkeyManager = new GlobalHotkeyManager();
            _hotkeyManager.HotkeyPressed += OnHotkeyPressed;
            _hotkeyManager.RegisterDefaultHotkeys();

            // Start telemetry polling for tray tooltip
            _telemetryTimer = new Timer(_ => UpdateTrayTooltip(), null,
                TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3));

            // Set up the system tray icon
            InitializeTrayIcon();

            // Show the dashboard immediately on startup
            ShowDashboard();

            Debug.WriteLine("[ThinkShift] Application started. Dashboard open.");
        }
        catch (Exception ex)
        {
            var fullMsg = $"Failed to start ThinkShift:\n{ex.Message}";
            if (ex.InnerException != null)
                fullMsg += $"\n\nInner: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}";
            if (ex.InnerException?.InnerException != null)
                fullMsg += $"\n\nInner2: {ex.InnerException.InnerException.GetType().Name}: {ex.InnerException.InnerException.Message}";
            fullMsg += $"\n\nStack Trace:\n{ex.StackTrace}";
            System.Diagnostics.Debug.WriteLine(fullMsg);
            MessageBox.Show(fullMsg, "ThinkShift",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _telemetryTimer?.Dispose();
        _hotkeyManager?.Dispose();
        _trayIcon?.Dispose();
        _hardwareEngine?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private void InitializeTrayIcon()
    {
        _trayIcon = new TaskbarIcon
        {
            ToolTipText = "ThinkShift — Hardware Control Center",
            LeftClickCommand = new RelayCommand(OnTrayIconClick),
            ContextMenu = BuildTrayContextMenu()
        };

        // Use a built-in icon for now; will be replaced with a custom ThinkPad icon later
        _trayIcon.Icon = SystemIcons.Application;
    }

    private void ShowDashboard()
    {
        if (_hardwareEngine == null) return;

        // Show or restore the Dashboard window
        if (_dashboardWindow == null)
        {
            _dashboardWindow = new DashboardWindow
            {
                DataContext = new DashboardViewModel(_hardwareEngine)
            };
        }

        if (_dashboardWindow.IsVisible)
        {
            _dashboardWindow.Activate();
            _dashboardWindow.Focus();
        }
        else
        {
            _dashboardWindow.WindowState = WindowState.Normal;
            _dashboardWindow.Show();
        }
    }

    private void OnTrayIconClick()
    {
        ShowDashboard();
    }

    private ContextMenu BuildTrayContextMenu()
    {
        var menu = new ContextMenu();

        var openItem = new MenuItem { Header = "_Open Dashboard" };
        openItem.Click += (_, _) => OnTrayIconClick();
        menu.Items.Add(openItem);

        menu.Items.Add(new Separator());

        // Quick profile switching
        var quietItem = new MenuItem { Header = "_Quiet Mode (Ctrl+Shift+1)" };
        quietItem.Click += async (_, _) => await SwitchProfileAsync("Quiet");
        menu.Items.Add(quietItem);

        var balancedItem = new MenuItem { Header = "_Balanced Mode (Ctrl+Shift+2)" };
        balancedItem.Click += async (_, _) => await SwitchProfileAsync("Balanced");
        menu.Items.Add(balancedItem);

        var perfItem = new MenuItem { Header = "_Performance Mode (Ctrl+Shift+3)" };
        perfItem.Click += async (_, _) => await SwitchProfileAsync("Performance");
        menu.Items.Add(perfItem);

        menu.Items.Add(new Separator());

        var exitItem = new MenuItem { Header = "_Exit ThinkShift" };
        exitItem.Click += (_, _) =>
        {
            _trayIcon?.Dispose();
            Shutdown();
        };
        menu.Items.Add(exitItem);

        return menu;
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Hotkey Handler
    // ══════════════════════════════════════════════════════════════════════

    private void OnHotkeyPressed(object? sender, int hotkeyId)
    {
        switch (hotkeyId)
        {
            case GlobalHotkeyManager.HotkeyQuiet:
                _ = SwitchProfileAsync("Quiet");
                break;
            case GlobalHotkeyManager.HotkeyBalanced:
                _ = SwitchProfileAsync("Balanced");
                break;
            case GlobalHotkeyManager.HotkeyPerformance:
                _ = SwitchProfileAsync("Performance");
                break;
            case GlobalHotkeyManager.HotkeyOpenDashboard:
                OnTrayIconClick();
                break;
        }
    }

    private async Task SwitchProfileAsync(string profileName)
    {
        if (_hardwareEngine != null)
        {
            await _hardwareEngine.ApplyPowerProfileAsync(profileName);
            Debug.WriteLine($"[ThinkShift] Hotkey: Switched to {profileName}");
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Dynamic Tray Tooltip
    // ══════════════════════════════════════════════════════════════════════

    private async void UpdateTrayTooltip()
    {
        try
        {
            if (_hardwareEngine == null || _trayIcon == null) return;

            var telemetry = await _hardwareEngine.GetTelemetryAsync();
            _trayIcon.ToolTipText = $"ThinkShift — CPU {telemetry.CpuPackageTempC:F0}°C / {telemetry.CpuPackagePowerW:F0}W | " +
                                    $"GPU {telemetry.GpuTempC:F0}°C | RAM {telemetry.RamUsagePercent:F0}%";
        }
        catch
        {
            // Silently ignore tooltip update failures
        }
    }
}
