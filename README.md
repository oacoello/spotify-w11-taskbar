# Spotify Taskbar Widget for Windows 11 taskbar

A small app that let you have your current played song into your Windows 11 taskbar (not tested on Windows 10 yet!)
<img width="525" height="140" alt="image" src="https://github.com/user-attachments/assets/b502e4db-6542-43e2-8ba9-e3f2c5657907" />


## Features
- **Media controls** — Play/Pause, Previous, Next, and **Add to Liked Songs** (sends Spotify Desktop's `Alt+Shift+B` shortcut).
- **Live progress bar** — thin `2px` progress bar underneath synced with Windows SMTC timeline properties.
- **Several options** — dark rounded popup with pill toggle switches for auto-position, Spotify-only mode, hide-when-idle, progressive blur, and start with the OS.
- <img width="481" height="308" alt="image" src="https://github.com/user-attachments/assets/7f09a164-7817-4b91-8749-6e2552a0c0a5" />
- **Draggable** — drag horizontally along the taskbar to fine-tune placement.
- <img width="677" height="90" alt="image" src="https://github.com/user-attachments/assets/367e53db-db73-4bdb-8f70-cb41bb23e39f" />
- **Vertical taskbar support** — automatically switches layout when docked vertically.
- <img width="245" height="566" alt="image" src="https://github.com/user-attachments/assets/49e6a341-674b-46e6-9c23-edfc319a4a1c" />

## How to get it
Download `SpotifyTaskbarWidget-1.1.0-x64.msi` from the [Releases](https://github.com/oacoello/spotify-w11-taskbar/releases) page and run it.

- Per-user install (`%LocalAppData%\Programs\SpotifyTaskbarWidget`) — no admin rights needed.
- Self-contained — no separate .NET runtime required.
- Launches automatically right after installation.

## Or just build it yourself 
You need .NET 8 SDK
```powershell
dotnet publish TaskbarMediaWidget.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o publish\win-x64
dotnet build installer\TaskbarMediaWidget.Installer.wixproj -c Release
```
