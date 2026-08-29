# ThinkShift

**Premium, open-source, ultra-lightweight hardware control center for Lenovo ThinkPads.**

ThinkShift replaces Lenovo Vantage with enthusiast-level tuning capabilities — bringing Legion-style power profiles, CPU undervolting, GPU overclocking, and battery preservation to the ThinkPad business chassis.

![Carbon & Red Theme](https://img.shields.io/badge/theme-carbon%20%26%20red-%23E22630)
![.NET 8](https://img.shields.io/badge/.NET-8.0-windows-purple)
![License](https://img.shields.io/badge/license-MIT-blue)

## Features

### 🔋 Battery Chemistry Preservation
- Set custom charge thresholds (start/stop) to maximize battery longevity
- WMI integration with `Lenovo_SetBatteryChargeThreshold`

### ⚡ Enthusiast Power & Thermal Tuning
- Quiet, Balanced, and Performance power profiles (Legion-style)
- Custom CPU PL1/PL2 power limits via Intel MSR registers
- GPU core and memory clock offset tuning via NVAPI

### 🖥️ Live Telemetry Dashboard
- Real-time CPU/GPU temperature, power draw, and utilization
- Memory usage and fan RPM monitoring
- Battery status and AC power detection

### ⌨️ ThinkPad Ergonomics
- Fn/Ctrl key swap
- Keyboard backlight timeout control
- TrackPoint and Touchpad enable/disable
- Always-On USB (Sleep & Charge)

### 🎨 Carbon & Red UI
- Pure dark mode with ThinkPad carbon fiber aesthetic
- TrackPoint Red (`#E22630`) accents on active elements
- Custom flat sliders and toggle switches
- Fast, hardware-accelerated WPF transitions

## Architecture

```
ThinkShift/
├── App.xaml(.cs)              — Tray-only boot, lazy dashboard loading
├── Configuration/             — User profile persistence (appsettings.json)
├── Hardware/
│   ├── IHardwareEngine.cs     — Core abstraction for all hardware interactions
│   ├── CompositeHardwareEngine — Unified engine combining all subsystems
│   ├── LibreHardwareEngine    — CPU/GPU telemetry + MSR power limits
│   ├── NvidiaGpuTuner         — NVIDIA GPU monitoring + overclocking
│   ├── StubHardwareEngine     — Mock telemetry for development
│   └── Wmi/
│       ├── LenovoWmiProvider  — Battery thresholds + BIOS settings
│       └── ThinkPadBiosSettings — Constants for known BIOS settings
└── UI/
    ├── DashboardWindow.xaml   — Carbon & Red two-column dashboard
    ├── DashboardViewModel     — MVVM ViewModel with CommunityToolkit.Mvvm
    └── Converters             — WPF value converters
```

## Requirements

- **OS:** Windows 10/11
- **Runtime:** .NET 8.0 Desktop Runtime
- **Hardware:** Lenovo ThinkPad (tested on T590)
- **Drivers:** Lenovo System Interface Foundation (for WMI), NVIDIA drivers (for NVAPI)
- **Privileges:** Administrator (required for WMI/MSR/NVAPI access)

## Building

```bash
dotnet restore
dotnet build
dotnet run --project ThinkShift
```

## License

MIT License — see [LICENSE](LICENSE) for details.
