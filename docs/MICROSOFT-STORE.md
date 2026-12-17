# Publishing to the Microsoft Store

The Store gets an MSIX package built by `scripts/package-msix.ps1`. Microsoft signs the package
after certification, so no code-signing certificate is needed for the Store. The GitHub
installer and zip stay as they are (unsigned) and are separate from the Store build.

## 1. Reserve the name and copy the identity

1. In Partner Center, create the app and reserve its name.
   "Visionary Router" uses another company's brand. Store policy 10.1.1 and 11.2 forbid
   implying a relationship that does not exist, so a name such as
   *AV Router for Visionary devices* is safer, with the not-affiliated line in the description.
2. Open the app's **Product management > Product identity** page and copy three values:
   - **Package/Identity/Name**
   - **Package/Identity/Publisher** (starts with `CN=`)
   - **Package/Properties/PublisherDisplayName**

## 2. Build the package

```powershell
./scripts/package-msix.ps1 -IdentityName '<Package/Identity/Name>' -Publisher '<CN=...>' -PublisherDisplayName '<publisher display name>' -DisplayName '<reserved app name>'
```

It writes `artifacts\msix\VisionaryRouter_<version>_x64.msix` and `artifacts\msix\store-icon-300.png`.

- **Version**: derived from `Directory.Build.props`. 1.2.0-beta.3 becomes 1.2.3.0, and the
  final 1.2.0 becomes 1.2.99.0. Every Store upload must be higher than the last; pass
  `-Version` to override.
- **Tools**: MakeAppx and MakePri come from an installed Windows SDK or from the
  `Microsoft.Windows.SDK.BuildTools` NuGet package cache.
- **Logos**: drawn from the same code as the app icon (`DesktopPreview --msix-assets`).

What the package contains: the desktop app, its routing engine in `server\`, the licences, 72
logo images and `resources.pri`. Its manifest declares `runFullTrust` (a desktop app) and an
inbound firewall rule for the engine on private and domain networks only.

## 3. Check it before uploading

- Run the **Windows App Certification Kit** (part of the Windows SDK) against the package.
- Install it on a test PC to try it. A local install needs the package signed with a
  certificate whose subject matches `-Publisher`, trusted on that PC, or Developer Mode and
  `Add-AppxPackage -Register` on the unpacked folder.
- Things to confirm in that test: the engine starts; the device list is saved and survives a
  restart; LAN access works from another device once switched on.

## 4. Fill in the Store submission

| Field | What to enter |
| --- | --- |
| Packages | The `.msix` file |
| Privacy policy URL | `https://github.com/NukemBoyz/VisionaryRouter/blob/main/docs/PRIVACY.md` |
| Age rating | The IARC questionnaire: no violence, no user-generated content, no purchases; it controls hardware on the local network |
| Description | Start with the hardware requirement (below), then what it does. Add: "Not made, endorsed or supported by Visionary Solutions, Inc." |
| Screenshots | The six PNGs in `artifacts\store-screenshots` (1366×768), made by `dotnet run --project tests/VisionaryRouter.DesktopPreview -c Release -- --store artifacts/store-screenshots` |
| Store logo | `artifacts\msix\store-icon-300.png` |
| System requirements | Windows 10 version 1809 or later, x64; Visionary AV-over-IP encoders and decoders on the same network |

Suggested first line of the description:

> Requires Visionary AV-over-IP encoders and decoders on your local network.

### Restricted capability justification (`runFullTrust`)

> Visionary Router is a desktop (WPF) application. It starts a bundled local routing engine and
> sends control commands to AV-over-IP encoders and decoders on the user's local network. It
> does not require administrator rights.

### Notes for certification

> This app controls Visionary AV-over-IP encoders and decoders on the local network, which the
> testers will not have. Without them, the app opens normally and every page can be used: the
> Route page shows "No sources yet", the Devices page can add a device by IP address (it then
> shows as offline), and Settings shows the routing engine's status. Deck mode opens from the
> top right. Network access is off by default; the engine listens on localhost only.

## Known gaps

- The package has not yet been installed or run on a PC, and the certification kit has not
  been run on it.
- Store users who earlier installed the GitHub version keep their data, because both use
  `C:\ProgramData\VisionaryRouter`. This is expected but not yet tested under MSIX.
