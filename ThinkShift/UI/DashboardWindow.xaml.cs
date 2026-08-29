using System;
using System.Windows;

namespace ThinkShift.UI;

/// <summary>
/// Code-behind for the ThinkShift Carbon &amp; Red dashboard shell.
/// Manages sidebar navigation and switches views.
/// </summary>
public partial class DashboardWindow : Window
{
    private DashboardView? _dashboardView;
    private PerformanceView? _performanceView;
    private BatteryView? _batteryView;
    private SettingsView? _settingsView;

    public DashboardWindow()
    {
        InitializeComponent();
        Closing += OnWindowClosing;
        Loaded += OnWindowLoaded;
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        // Programmatically select Dashboard to initialize navigation safely after layout is complete
        DashboardMenuButton.IsChecked = true;
    }

    private void SetActiveView(FrameworkElement view)
    {
        if (MainContentPresenter == null) return;
        view.DataContext = this.DataContext; // Share the Window's ViewModel
        MainContentPresenter.Content = view;
    }

    private void OnDashboardMenuClick(object sender, RoutedEventArgs e)
    {
        _dashboardView ??= new DashboardView();
        SetActiveView(_dashboardView);
    }

    private void OnPerformanceMenuClick(object sender, RoutedEventArgs e)
    {
        _performanceView ??= new PerformanceView();
        SetActiveView(_performanceView);
    }

    private void OnBatteryMenuClick(object sender, RoutedEventArgs e)
    {
        _batteryView ??= new BatteryView();
        SetActiveView(_batteryView);
    }

    private void OnSettingsMenuClick(object sender, RoutedEventArgs e)
    {
        _settingsView ??= new SettingsView();
        SetActiveView(_settingsView);
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Custom Chrome — Title Bar Handlers
    // ══════════════════════════════════════════════════════════════════════

    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            Hide();
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    //  Window Lifecycle
    // ══════════════════════════════════════════════════════════════════════

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }
}
