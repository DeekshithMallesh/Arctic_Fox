# Arctic Fox Hub

Arctic Fox Hub is a Windows desktop companion for the Arctic Fox Pureview transparent mouse. It shows the connection status, lets you choose a pointer speed preset, and remaps the mouse’s Boss key.

## Install on Windows

[Download the Windows x64 installer (v1.0.1)](https://github.com/DeekshithMallesh/Arctic_Fox/releases/download/v1.0.1/ArcticFoxHub-Setup-v1.0.1.exe) or select **ArcticFoxHub-Setup-v1.0.1.exe** above and click **Download raw file**.

1. Run the installer on Windows 10 build 19041 or newer, including Windows 11. The .NET runtime is included. Desktop and sign-in shortcuts are optional.
2. If your mouse is not already connected, plug in its USB receiver or pair **Arcticfox-BTM** in Windows Bluetooth settings.
3. Search for **Arctic Fox Hub** in Start or press **Ctrl + Alt + F**. No account or further setup is needed.

The installer is unsigned, so Windows may display an unknown publisher warning. The SHA-256 checksum is

    5441c6a7d7fab0590a41c2971df0d97aee31d1560998a6b074fd4092bbfd3043

Choose **Exit** from the tray menu before upgrading or uninstalling. You can uninstall the app from Windows Settings under Apps.

![Arctic Fox Hub with the Boss key and DPI controls marked on the mouse](docs/overview.png)

## Run the app from source

Use Windows 10 version 2004 (build 19041) or later on x64, with the .NET 8 SDK installed. From PowerShell in the repository root, run

```powershell
dotnet run --project ArcticFoxHub/ArcticFoxHub.csproj
```

## Controls

- **DPI** opens a slider with stops at 800, 1200, 1600, and 2400. Drag the fox or select a number, then hold the confirmation button for one second. Release early to cancel.
- **Sync with Windows pointer speed** changes the Windows pointer speed when you confirm. Use the physical DPI switch to change the mouse sensor’s resolution. The displayed preset does not measure the sensor’s current DPI.
- **Boss key** opens Device settings. Choose Show Desktop, Toggle Mute, Play / Pause Media, or Lock Workstation. The mouse sends Win+D, so remapping it also affects the same shortcut on your keyboard.
- **Theme** changes the interface colors. The dropdown beneath the mouse changes the product photo independently.
- **Close or minimize** keeps the hub running in the system tray. Double-click the tray icon to reopen it. Choose **Exit** from the tray menu to stop remapping and restore normal Win+D behavior.

The app saves the theme, mouse variant, and Boss key action in `%LOCALAPPDATA%\ArcticFoxHub`.

![Sensitivity controls with the fox slider and Windows pointer speed switch](docs/sensitivity.png)

## Connection and battery

The indicator above the mouse follows Windows device events. In 2.4 GHz mode it detects the USB receiver, which can remain connected while the mouse is switched off. The receiver does not supply a battery percentage to the hub.

For battery readings, connect the mouse as **Arcticfox-BTM** over Bluetooth. Open **Device settings** to see the percentage when available. The hub checks for a new reading every 30 seconds. Use **Refresh** to rescan manually.

## Build a standalone Windows executable

```powershell
dotnet publish ArcticFoxHub/ArcticFoxHub.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o ArcticFoxHub/publish/win-x64
```

The executable is written to `ArcticFoxHub/publish/win-x64/ArcticFoxHub.exe`. Generated binaries and build folders are excluded from Git.

## Build the installer

Install Inno Setup 6 and the .NET 8 SDK on Windows. Run `./installer/build.ps1` from PowerShell. It publishes the self-contained application and builds a per-user installer under `installer/publish/`. The filename uses the project version. Keep the Inno Setup AppId unchanged across upgrades. Exit the running hub from the tray before updating or uninstalling.

## Repository layout

| Path | Contents |
| --- | --- |
| `ArcticFoxHub/` | WPF app, window controls, connections, and settings |
| `ArcticFoxHub/Assets/` | Application icon, logo, and packaged mouse images |
| `ArcticFoxDiag/` | Optional console utility for device discovery, battery checks, and raw input diagnostics |
| `mouse_color_variants/` | Original product photos |

Run the optional diagnostics with `dotnet run --project ArcticFoxDiag/ArcticFoxDiag.csproj`. The utility displays device identifiers and raw input events. Avoid typing sensitive information while it runs. Press Ctrl+C to stop.
