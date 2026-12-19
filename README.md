<h1><img src="docs/images/icon.png" width="56" align="top" alt=""> RouteDeck</h1>

*Called Visionary Router before version 1.2.0.*

A Windows desktop control panel for routing Visionary AV-over-IP encoders to one or more decoders. Pick a source, pick the screens, press **Route**.

![The Route page: Camera 1 selected as the source and three destinations selected](docs/images/route.png)

**[Download the installer (Setup.exe)](https://github.com/NukemBoyz/VisionaryRouter/releases/download/v1.2.0-beta.3/VisionaryRouter-Setup-win-x64-unsigned.exe)** · **[Download the portable version (.zip)](https://github.com/NukemBoyz/VisionaryRouter/releases/download/v1.2.0-beta.3/VisionaryRouter-Windows-x64.zip)** · [All releases](https://github.com/NukemBoyz/VisionaryRouter/releases)

> **Preview.** The downloads are 1.2.0-beta.3. They still carry the old name. This page describes 1.2.0, which is in the source but not released yet: one-click presets, input lights, **Check inputs** and arranging cards by dragging are new since the download, and Deck mode and groups are gone. Both are unsigned, so Windows may warn about them or block them. See [Preview validation](#preview-validation).

The screenshots on this page use example devices.

## Contents

- [Install and run](#install-and-run)
- [First-time setup: add your devices](#first-time-setup-add-your-devices)
- [Route video](#route-video)
- [Presets](#presets)
- [Settings](#settings)
- [If something goes wrong](#if-something-goes-wrong)
- [Build from source](#build-from-source)

## Install and run

You need a 64-bit Windows 10 or 11 PC (so far it has only been run on Windows 11) on the same network as the encoders and decoders. Nothing else has to be installed first: no browser, no .NET, no account.

### Option 1: installer

1. Download **[VisionaryRouter-Setup-win-x64-unsigned.exe](https://github.com/NukemBoyz/VisionaryRouter/releases/download/v1.2.0-beta.3/VisionaryRouter-Setup-win-x64-unsigned.exe)**.
2. Run it. It installs for the current user, so it does not ask for an administrator password.
3. Leave **Launch Visionary Router** ticked on the last page, or start it later from the Start menu or the Desktop shortcut.

To update, run a newer installer over the old one. To remove it, use **Settings > Apps > Installed apps** in Windows. Saved devices and settings are kept in both cases.

### Option 2: portable (no install)

1. Download **[VisionaryRouter-Windows-x64.zip](https://github.com/NukemBoyz/VisionaryRouter/releases/download/v1.2.0-beta.3/VisionaryRouter-Windows-x64.zip)**.
2. Right-click the ZIP and choose **Extract All**. Do not run it from inside the ZIP.
3. Open the extracted **Visionary Router** folder and double-click **VisionaryRouter.Desktop.exe**. Keep the `server` folder next to it.

### If Windows blocks it

This preview is not code-signed.

- **"Windows protected your PC" (SmartScreen)**: click **More info**, then **Run anyway**.
- **Smart App Control** blocks unsigned apps with no option to continue. This release cannot get past that; use a PC where Smart App Control is off.

### What starts

Opening the app also starts its routing engine in the background. The engine is the part that talks to the devices, and it stops when you close the window. Closing the app does not change what the screens are showing.

The dot at the top right shows the state: green with a count such as **8 of 10 online** when the engine is answering, red with **Engine not connected** when it is not.

## First-time setup: add your devices

The Route page is empty until the app knows your devices. Open the **Devices** page.

![The Devices page: a table of encoders and decoders with the row actions and the network scan below](docs/images/devices.png)

**Scan the network (quickest).** Under **Find devices on the network**, the box is already filled with this PC's subnet, for example `192.168.1.0/24`. Change it if the devices are on another subnet, then click **Scan and add**. Every Visionary device that answers is added and listed.

**Or add one by hand.** Click **Add device**, then enter a name, the device's IP address, and whether it is an encoder (a source) or a decoder (a destination). Leave the control port at 8000 unless the device was set to another one.

<img src="docs/images/add-device.png" alt="The Add device dialog" width="384">

Select a row to work on that device:

| Button | What it does |
| --- | --- |
| **Edit** | Change the name, IP address, type or port, or hide the device from the Route page |
| **Test connection** | Ask the device to answer, and show its model and firmware |
| **Identify** | Ask the device to show which unit it is |
| **↑ ↓** | Change the order the device appears in |
| **Stop video** | Clear the route on one decoder |
| **Web page** | Open the device's own page in a browser, for its settings. It asks for the device's own password |
| **Remove** | Remove the device from this app. The device itself is not changed |

### Which devices work

The app uses the control commands that Visionary documents for both its 4-Series and 5-Series. Each encoder shows the inputs its model has.

| Devices | Support |
| --- | --- |
| E4200, DuetE-2, D4200 | Tried on real units |
| E4100, DuetE, 4-Series wall plates, D4100, DuetD, DuetD-2 | Expected to work; not tried |
| E5000, E5100, E5200, DuetE-5, 5-Series wall plates, D5000, D5100, D5200, DuetD-5, DuetD5-WP | Expected to work from Visionary's 5-Series documents; not tried |
| MV4 and MV5 multiviewers, XB5 bridge | Not set up for. Add one by hand as a source or destination to try routing it. Multiviewer layouts cannot be controlled |

Visionary says both series take the same commands. We found no statement that a 4-Series encoder can stream to a 5-Series decoder or the other way round, so the app mentions it when such a route shows no picture.

**Firmware**: the **Devices** page shows each unit's version and says when Visionary lists a newer one for the 4-Series. The app does not install firmware. Visionary's guide updates the 4-Series with their Vision Lite program, which needs Java. Read it first: a unit updated to 2.3.169 cannot go back, and **the Vision Lite `.jar` file is not firmware and must never be uploaded to a unit through its web page**.

## Route video

1. On the **Route** page, click a **source** on the left.
2. Click one or more **destinations** on the right. **Select all** picks every destination, or every one found when a search is typed.
3. Press **Route**. The button says how many destinations it will change.

The result appears beside the Route button. Routes are checked against the devices rather than assumed to have worked, so a destination that did not confirm is named there.

Reading the cards:

- **Dot**: green is online, red is offline, grey is not yet known.
- **No signal** on a source: the encoder is online, but nothing is arriving on its selected input, so routing it shows no picture. Check that its source is on and plugged in.
- **Colour**: each source has its own colour. While a route is up, the source and every destination following it are highlighted in that colour, so two routes at once are two colours.
- **White outline and tick**: the card is picked for the next route.
- **Order**: drag a card. The others make room as it passes them, and the order is saved when you let go. Esc puts it back.
- **HDMI 1 / HDMI 2 / USB-C** on a source switches that encoder's input **immediately**. It does not wait for Route. USB-C is a third video input, for a laptop or tablet that can send video over USB-C.
- **Input lights**: green means a signal, amber means none, grey means not known yet. A **filled** light is live. A **ring** is what that input showed when it was last used or checked, because encoders report a signal only for the input they are using. Hover for details.
- **Check inputs** tries HDMI 1, HDMI 2 and USB-C on the picked source, or on every source when none is picked, and then goes back to the input it was on. It takes about 20 seconds, and the screens showing that source lose the picture meanwhile, so it asks first.
- Hover a card for its IP address and model.

**Search** filters both columns by name or IP address. Large systems show 12 sources and 12 destinations per page, and selections are kept as you change page.

The window works down to 620×420, so it can share a screen with other apps.

## Presets

A **preset** is a button at the top of the Route page that sends one source to the destinations you chose for it. One click routes it, without asking.

- **Make one**: pick a source and destinations on the Route page and click **New preset**, or click it with nothing picked and choose both in the box. Leave the name empty to name the button after its devices.
- **Use one**: click its button. The result appears beside the Route button, as for any route. Only the preset you used last is highlighted and says **Live**, for as long as all its destinations are following its source.
- **Arrange them**: drag a button among the others, or use **Move up** and **Move down** on the **Presets** page.
- **Change or delete one**: right-click its button, or use the **Presets** page.

![The Presets page: the list of presets with Route now, Edit and Delete](docs/images/presets.png)

A preset does not remember which input (HDMI 1, HDMI 2 or USB-C) the source was on. Deleting a preset does not change what the screens are showing.

## Settings

![The Settings page: routing engine details and network access](docs/images/settings.png)

- **Routing engine**: version, address, device counts and where the saved data is, with **Reconnect** and **Restart engine**.
- **Network access**: lets a browser or control system elsewhere on the network use this router. Choose the port and the network adapters, set an administrator password, then restart the engine. It uses HTTP Basic sign-in, so use it only on a trusted control network. Windows Firewall rules are managed separately.
- **Administrator password**: protects the router when other devices can use it, and is only needed for that. Once set, this app asks for it too when it opens. It is not the password of the encoders and decoders. **Clear password** removes it and switches network access off.
- **Stop all video**: clears the route on every enabled decoder, after asking you to confirm.
- **Start from scratch**: **Clear everything** removes every device, preset and setting from the app, including the password, after asking you to confirm. It keeps a backup copy beside the saved data and does not change the encoders and decoders.

Saved devices and settings are kept outside the app folder, normally in `C:\ProgramData\VisionaryRouter`, with a per-user fallback when that folder cannot be used.

## If something goes wrong

| What you see | What to do |
| --- | --- |
| **Engine not connected** | Click **Reconnect** on the Route page. If it stays red in the portable version, check that the `server` folder is still next to `VisionaryRouter.Desktop.exe`. |
| Every device is **Offline** | The PC and the devices are probably on different networks. Compare the PC's address with the devices' addresses, then use **Test connection** on one device. |
| The scan finds nothing | Check the subnet in the scan box matches the devices, for example `192.168.0.0/24` rather than `192.168.1.0/24`. |
| Route says a source **has no video signal** | The route was made, but the encoder has nothing to send. Wake or turn on the source, check its cable, and try the other inputs (HDMI 1, HDMI 2, USB-C) until the light turns green. A computer can show the encoder as a second monitor even when another input is selected. Check too that the cable goes to this encoder and not another one. |
| Route says **no video is reaching** a destination | The source has a signal, but it is not getting through the network. Check the switch's multicast settings: IGMP snooping needs an IGMP querier. |
| Route reports a destination as **not confirmed** | That decoder did not answer in time. Check its power and network, then route again. |
| **Already open** | Only one copy runs at a time. Switch to the window that is already open. |
| The app asks for a password, or says **Sign in needed** | An administrator password was set in Settings. Click **Sign in** and enter that password. A wrong password is reported in the box. |

## Preview validation

- The engine tests, desktop checks and click-throughs listed under [Build from source](#build-from-source) use a fake engine or the bundled simulator. They are software checks, not hardware validation. `HANDOFF.md` records the latest results.
- Tried on 2026-12-18 and 19 with an E4200, a DuetE-2 and two D4200 units on firmware 2.3.152: scanning, routing, presets and signal detection worked, with a picture on the screens. Stopping video and routing the same source again, **Check inputs** and USB-C video have not yet been confirmed on hardware.

## Build from source

Use the .NET 10 SDK on Windows:

```powershell
dotnet build VisionaryRouter.slnx -c Release
dotnet test tests/VisionaryRouter.Tests -c Release
dotnet run --project tests/VisionaryRouter.DesktopChecks -c Release
dotnet run --project tests/VisionaryRouter.DesktopPreview -c Release -- artifacts/preview
dotnet run --project tests/VisionaryRouter.DesktopPreview -c Release -- --live artifacts/preview
dotnet run --project tests/VisionaryRouter.DesktopPreview -c Release -- --sign-in artifacts/preview
dotnet run --project tests/VisionaryRouter.DesktopPreview -c Release -- --presets artifacts/preview
dotnet run --project tests/VisionaryRouter.DesktopPreview -c Release -- --icon artifacts/icon
dotnet run --project tests/VisionaryRouter.DesktopPreview -c Release -- --store artifacts/store-screenshots
./scripts/publish-desktop.ps1
./scripts/package-msix.ps1
```

`package-msix.ps1` builds the Microsoft Store package; see [Microsoft Store packaging](docs/MICROSOFT-STORE.md).

`DesktopPreview` writes a PNG of every page and dialog, drawn from made-up devices. It replaces the app's HTTP layer, so it never reaches the engine, the network or hardware. Use it to look at a UI change before running the app. With `--live` it instead drives the real window, off screen, against the engine already running on the PC (start the desktop app first). That mode sends one test-connection query to the first saved device and changes nothing that is saved. `--sign-in` and `--presets` click through signing in and presets against a fake engine.

The application icon is drawn in code by `DesktopPreview --icon` (see `Icon.cs`). To change it, edit that drawing, run the command, and copy `app.ico` to `src/VisionaryRouter.Desktop/app.ico` and `icon-256.png` to `docs/images/icon.png`.

The product version is set once, in `Directory.Build.props` (currently 1.2.0).

The desktop UI is built in code: `Theme.xaml` holds the colours and control styles, `Ui.cs` the shared elements and dialogs, `RouterWindow.cs` the shell, `RouterWindow.Engine.cs` the connection to the routing engine, one `RouterWindow.<Page>.cs` per page (Route, Devices, Presets, Settings).

The desktop uses WPF and a bundled local routing engine. The browser surface is disabled in desktop packages. No account or cloud service is needed to operate the router.

See [Microsoft Store packaging](docs/MICROSOFT-STORE.md), [privacy policy](docs/PRIVACY.md), [release/signing plans](docs/RELEASE-DISTRIBUTION.txt), and [legacy server/protocol documentation](docs/LEGACY-SERVER.md).

## License

[MIT](LICENSE). Bundled dependencies retain their [third-party licenses](licenses/README.txt).

This is an independent open-source project. It is not made, endorsed or supported by Visionary Solutions, Inc. "Visionary" and "PacketAV" are used only to say which devices the app controls, and remain the trademarks of their owner.
