# Glance Browser

A sleek, minimalist, privacy-first web browser engineered for focused browsing and seamless multitasking. Designed with an Apple-grade monochrome aesthetic, hardware-accelerated rendering, dual-view split screen, and local-first data architecture.

---

## Key Features

### 1. Pure Monochrome Aesthetics
- High-contrast pure black and zinc interface optimized for OLED displays.
- Minimalist typography powered by Inter font family.
- Subtle micro-animations, glassmorphism overlays, and borderless design language.

### 2. Tab-Centric Split Screen
- Instant dual-pane browsing: right-click any tab and choose to join with the adjacent left or right tab.
- Integrated draggable separator with smooth resize mechanics.
- Zero data loss: closing or separating a split view cleanly restores both tabs independently to full screen.

### 3. Local-First Privacy Architecture
- 100% on-device data persistence.
- Complete isolation of browsing history, cache, cookies, active sessions, and bookmarks.
- Multi-profile management with custom profile avatars and names.

### 4. True Fullscreen Mode
- Press `F11` to toggle true borderless fullscreen that expands across the entire display over the Windows taskbar.
- Keeps essential navigation controls and tabs readily accessible.
- Quick exit via `F11` or `Escape`.

### 5. Multi-Language Support
- Built-in dynamic localization with instantaneous switching:
  - English (Default)
  - Russian
  - Uzbek

### 6. DPI & Network Optimization Subsystem
- Integrated network bypassing and packet fragmentation utilities (GoodbyeDPI / CIADPI) to ensure unrestricted access to streaming platforms and web resources.

---

## Installation

### Standalone Installer (Recommended)
1. Download `GlanceSetup.exe` from the latest [Releases](../../releases) section.
2. Run the installer and accept the End-User License Agreement.
3. Choose your installation directory (default: `%LocalAppData%\Programs\Glance Browser`).
4. Click **Install**. The installer automatically creates shortcuts on your Desktop and Start Menu.

> **Note:** The installer is fully self-contained. It runs out of the box on clean Windows installations without requiring any external .NET runtimes or dependencies.

### System Requirements
- **Operating System:** Windows 10 (version 1607 or newer, 64-bit) / Windows 11 (64-bit).
- **Architecture:** x64.
- **Engine:** Microsoft WebView2 Evergreen Runtime (pre-installed on Windows 10/11).

---

## Building from Source

### Prerequisites
- .NET 10.0 SDK or newer
- Windows 10 / 11 SDK
- PowerShell 7 or Windows PowerShell 5.1

### Build Instructions

1. Clone the repository:
```bash
git clone https://github.com/itisislom/glance.git
cd glance
```

2. Build the browser in Release mode:
```bash
dotnet build src/Glance/Glance.csproj -c Release
```

3. Run the application:
```bash
dotnet run --project src/Glance/Glance.csproj
```

4. Build the standalone self-contained installer:
```powershell
powershell -ExecutionPolicy Bypass -File ./build_self_contained.ps1
```

The compiled installer will be generated at:
`build/installer/GlanceSetup.exe`

---

## License & Commercial Inquiries

**Author & Exclusive Proprietary Owner:**  
Islom Sadriddinov Farhod O'g'li

Copyright (c) 2026 Islom Sadriddinov Farhod O'g'li. All rights reserved.

All source code, designs, and binaries are proprietary. Unauthorized corporate use, rebranding, resale, or commercial distribution is strictly prohibited.

For commercial licensing, enterprise integration, or acquisition inquiries, contact via Telegram:  
**Telegram:** [@itsislomm](https://t.me/itsislomm)

---

## Continuous Updates

The application will receive continuous updates, performance enhancements, and new features.
