# Visionary Router

A Windows desktop control panel for routing Visionary AV-over-IP encoders to one or more decoders.

**[Download the installer for Windows (Setup.exe)](https://github.com/NukemBoyz/VisionaryRouter/releases/download/v1.2.0-beta.2/VisionaryRouter-Setup-win-x64-unsigned.exe)**

Run the downloaded file. It installs for the current user without administrator rights, adds Start Menu and optional Desktop shortcuts and an uninstaller, and keeps saved devices and settings on upgrade and uninstall. The installer has not yet been test-installed on a clean PC.

**[Or download the portable version (.zip)](https://github.com/NukemBoyz/VisionaryRouter/releases/download/v1.2.0-beta.2/VisionaryRouter-Windows-x64.zip)**

1. Download the ZIP and choose **Extract All**.
2. Open the extracted **Visionary Router** folder.
3. Double-click **VisionaryRouter.Desktop.exe**. Keep the `server` folder alongside it.

Neither needs a browser or a separate .NET installation. Windows x64 only.

> This is an unsigned preview. Windows Smart App Control may block it. Trusted signing is not yet available; this release does not solve that restriction.

## Routing and Deck mode

The window is compact (it works down to 620×420, so it can share a screen with other apps) and has four pages along the top: **Route**, **Devices**, **Groups & presets** and **Settings**.

On **Route**, click a source on the left, click one or more destinations on the right, then press **Route**. Each source has its own colour, and a destination's coloured stripe shows which source it is playing. Routes are checked against the devices rather than assumed successful; the result appears beside the Route button, naming any destination that did not confirm.

A source card also has an input switch (HDMI 1, HDMI 2, USB-C). Hover a card for its IP address and model. That switch acts on the live encoder at once; it does not wait for Route.

Click **Deck mode** for a small, separate button panel (down to 300×240) with S / M / L button sizes and a Pin to keep it above other windows. Deck mode has no HDMI/USB-C controls: it routes the encoder's current stream. Encoder input switching stays in the main window.

- **Devices**: add, edit, test, identify, reorder and remove devices, stop video on one decoder, and scan a /24 subnet for devices.
- **Groups & presets**: save a set of destinations as a group, or save the live routes as a preset and recall them later.
- **Settings**: engine status, network access for browsers and control systems, and a stop-all-video control.

Search and paging keep large device lists manageable (12 sources and 12 destinations per page); the device table uses virtualization. Selections persist across pages.

Saved devices and settings are kept outside the app folder, normally in `C:\ProgramData\VisionaryRouter`, with a per-user fallback when necessary. Closing the main window stops only a routing engine started by that window; it does not change the hardware's existing routes.

## Preview validation

Last run 2026-12-14 on a Windows 11 PC with the .NET SDK 10.0.400, after the desktop UI redesign, with no devices connected:

- The Release build succeeds with no warnings.
- All 97 engine tests pass. They use a fake transport and send nothing on the network.
- All 13 desktop checks pass: 5 for the main window and 8 for Deck mode. The main-window checks exercise 10,000 synthetic devices while rendering at most 24 routing cards. This is a UI check, not a hardware capacity claim.
- Every page and dialog was rendered offline from made-up devices and reviewed as an image (19 renders).
- A live click-through (`DesktopPreview --live`, 21 checks) passed against the running engine with four saved devices, all unreachable: selecting on the Route page and in Deck mode, search, the Devices table and dialogs, Test connection, saving and using a group, and Settings. It does not route, clear routes, switch inputs or edit devices.
- Routing against real encoders and decoders from the desktop and Deck mode remains unverified.
- On an earlier development PC, Windows Application Control blocked the Deck checks and 17 of the engine tests. That did not happen in this run.

## Build from source

Use the .NET 10 SDK on Windows:

```powershell
dotnet build VisionaryRouter.slnx -c Release
dotnet test tests/VisionaryRouter.Tests -c Release
dotnet run --project tests/VisionaryRouter.DesktopChecks -c Release
dotnet run --project tests/VisionaryRouter.DesktopPreview -c Release -- artifacts/preview
dotnet run --project tests/VisionaryRouter.DesktopPreview -c Release -- --live artifacts/preview
./scripts/publish-desktop.ps1
```

`DesktopPreview` writes a PNG of every page and dialog, drawn from made-up devices. It replaces the app's HTTP layer, so it never reaches the engine, the network or hardware. Use it to look at a UI change before running the app. With `--live` it instead drives the real window, off screen, against the engine already running on the PC (start the desktop app first). That mode saves and deletes one group named "UI test group" and sends one test-connection query to the first saved device; it changes nothing else.

The product version is set once, in `Directory.Build.props` (currently 1.2.0-beta.2).

The desktop UI is built in code: `Theme.xaml` holds the colours and control styles, `Ui.cs` the shared elements and dialogs, `RouterWindow.cs` the shell, `RouterWindow.Engine.cs` the connection to the routing engine, one `RouterWindow.<Page>.cs` per page (Route, Devices, Saved, Settings), and `DeckWindow.cs` Deck mode.

The desktop uses WPF and a bundled local routing engine. The browser surface is disabled in desktop packages. No account or cloud service is needed to operate the router.

See [Deck mode](docs/DECK-MODE.txt), [release/signing plans](docs/RELEASE-DISTRIBUTION.txt), and [legacy server/protocol documentation](docs/LEGACY-SERVER.md).

## License

[MIT](LICENSE). Bundled dependencies retain their [third-party licenses](licenses/README.txt).
