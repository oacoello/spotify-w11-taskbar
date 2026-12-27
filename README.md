# Spotify Taskbar Widget for Windows 11

A lightweight, frameless media widget that sits directly on the left side of the Windows 11 taskbar with a progressive ambient gradient glow tinted from the current album artwork.

## Features
- **Frameless taskbar integration** — no boxy container; blends into the taskbar with a full-height progressive gradient and blurred radial glow extracted from the album artwork.
- **Anti-flicker z-order & art caching** — owned by `Shell_TrayWnd` so the taskbar never flickers over the widget.
- **Media controls** — Play/Pause, Previous, Next, and **Add to Liked Songs** (sends Spotify Desktop's `Alt+Shift+B` shortcut).
- **Live progress bar** — thin `2px` progress bar underneath synced with Windows SMTC timeline properties.
- **Modern Windows 11 Fluent tray menu** — dark rounded popup with pill toggle switches for auto-position, Spotify-only mode, hide-when-idle, and start with Windows.
- **Draggable** — drag horizontally along the taskbar to fine-tune placement.
- **Vertical taskbar support** — automatically switches layout when docked vertically.

## Install
Download `SpotifyTaskbarWidget-1.0.0-x64.msi` from the [Releases](https://github.com/oacoello/spotify-w11-taskbar/releases) page and run it.

- Per-user install (`%LocalAppData%\Programs\SpotifyTaskbarWidget`) — no admin rights needed.
- Self-contained — no separate .NET runtime required.
- Launches automatically right after installation.

## Build from Source
Requirements: .NET 8 SDK (Windows).

```powershell
# Publish self-contained win-x64
dotnet publish TaskbarMediaWidget.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o publish\win-x64

# Build MSI installer (WiX v5 SDK restores automatically)
dotnet build installer\TaskbarMediaWidget.Installer.wixproj -c Release
```
