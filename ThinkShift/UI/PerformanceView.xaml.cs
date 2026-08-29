using System;
using System.Windows;
using System.Windows.Controls;

namespace ThinkShift.UI;

/// <summary>
/// Interaction logic for PerformanceView.xaml
/// </summary>
public partial class PerformanceView : UserControl
{
    public PerformanceView()
    {
        InitializeComponent();

        // Wire fan curve editor to ViewModel
        FanCurveEditor.CurveChanged += OnFanCurveChanged;
    }

    private void OnProfileQuietClick(object sender, RoutedEventArgs e)
        => ApplyProfile("Quiet");

    private void OnProfileBalancedClick(object sender, RoutedEventArgs e)
        => ApplyProfile("Balanced");

    private void OnProfilePerformanceClick(object sender, RoutedEventArgs e)
        => ApplyProfile("Performance");

    private void OnProfileCustomClick(object sender, RoutedEventArgs e)
        => ApplyProfile("Custom");

    private void ApplyProfile(string name)
    {
        if (DataContext is DashboardViewModel vm)
        {
            vm.ApplyPowerProfileCommand.Execute(name);
        }
    }

    private void OnFanCurveChanged(object? sender, ThinkShift.Hardware.FanCurveProfile profile)
    {
        if (DataContext is DashboardViewModel vm)
        {
            vm.OnFanCurveChanged(profile);
            FanCurveEditor.SetActiveFanCurve(profile);
        }
    }
}
