# RouteDeck on the Microsoft Store

The Store gets an MSIX package built by `scripts/package-msix.ps1`. Microsoft signs it after
certification, so no certificate is needed. The GitHub installer and zip are separate and
stay unsigned.

**Name.** The app was called Visionary Router up to 1.2.0-beta.5. That is another company's
brand, and developers report that other companies' product names are rejected in Store titles
even with "for" in front. RouteDeck is neutral; the listing says which hardware it needs and
that it is not affiliated. Files, folders and the repository keep the old name.

The Store page is called **AV over IP RouteDeck**, so people can find it by what it does. The Start menu and the
app itself say **RouteDeck**. Both names are reserved for the same product (Store ID 9NJD7RZB8XMF).

**Status.** Version 1.2.99.0 was submitted for certification on 2026-12-19. The next upload needs a higher version.

## 1. Name and identity

Reserve the name in Partner Center, then open **Product management > Product identity** and
copy **Package/Identity/Name**, **Package/Identity/Publisher** (starts with `CN=`) and
**PublisherDisplayName**. A reserved name is released if nothing is submitted within three months.

## 2. Build the package

```powershell
./scripts/package-msix.ps1 -IdentityName '<Package/Identity/Name>' -Publisher '<CN=...>' -PublisherDisplayName '<publisher display name>'
```

It writes `artifacts\msix\VisionaryRouter_<version>_x64.msix` and `artifacts\msix\store-icon-300.png`.

- **Version**: from `Directory.Build.props`. 1.2.0-beta.5 becomes 1.2.5.0, and 1.2.0 becomes
  1.2.99.0. Every upload must be higher than the last; pass `-Version` to override.
- **Tools**: MakeAppx and MakePri come from an installed Windows SDK, or from the
  `Microsoft.Windows.SDK.BuildTools` NuGet package once any project has fetched it.

## 3. Listing (English)

**Short description**

> Send video from your Visionary AV-over-IP encoders to any screen in the building. Pick a source, pick the screens, press Route, or set up one-click presets.

**Description**

> Requires Visionary AV-over-IP encoders and decoders (4-Series or 5-Series) on your local network. RouteDeck does nothing without them.
>
> RouteDeck is a simple control panel for routing video. Pick a source on the left, pick one or more screens on the right, and press Route. Each source has its own colour, and the screens showing it are highlighted in the same colour, so you can see the whole room at a glance.
>
> • Scan your network to find encoders and decoders and add them all at once
> • Send one source to one screen or to many
> • Make presets: one-click buttons that send a source to the screens you choose
> • Switch an encoder between its HDMI and USB-C inputs, with a light that shows when it has a signal
> • Every route is checked with the device. If a screen did not switch, or a source has no video, RouteDeck says so
> • Drag sources, screens and presets into the order you want
>
> RouteDeck runs entirely on your PC and your local network. It has no account, no ads and no cloud service. It never changes device configuration or firmware.
>
> Tried with the E4200, DuetE-2 and D4200. Other 4-Series and 5-Series encoders, decoders and wall plates use the same published commands and are expected to work, but have not been tried.
>
> RouteDeck is an independent app. It is not made, endorsed or supported by Visionary Solutions, Inc. Product names are used only to say which devices it works with.
>
> Privacy policy: https://github.com/NukemBoyz/VisionaryRouter/blob/main/docs/PRIVACY.md

**What's new**: First release on the Microsoft Store.

**Search terms** (up to seven): AV over IP, video routing, matrix switcher, encoder decoder, video wall control, HDMI over IP, AV control

## 4. Screenshots

Five 1366×768 PNGs, made by
`dotnet run --project tests/VisionaryRouter.DesktopPreview -c Release -- --store artifacts/store-screenshots`
from made-up devices.

| File | Caption |
| --- | --- |
| store-1-route.png | Pick a source, pick the screens, press Route. |
| store-2-route-confirmed.png | Each source has a colour, shared by every screen showing it. |
| store-3-devices.png | Scan the network to find your encoders and decoders. |
| store-4-presets.png | Presets send a source to your chosen screens in one click. |
| store-5-settings.png | Runs on your PC. Network access is off until you switch it on. |

Store logo: `artifacts\msix\store-icon-300.png`.

## 5. Properties

| Field | What to enter |
| --- | --- |
| Category | Utilities + tools, no subcategory (neither choice fits) |
| Price | Free |
| Markets | All, including future ones |
| Publishing | As soon as it passes certification |
| Personal information | Yes. The app collects none, but Partner Center requires a privacy policy for the package's capabilities and only offers the link box with this answer |
| Privacy policy URL | `https://github.com/NukemBoyz/VisionaryRouter/blob/main/docs/PRIVACY.md` |
| Website | `https://github.com/NukemBoyz/VisionaryRouter` |
| Support contact | `https://github.com/NukemBoyz/VisionaryRouter/issues` |
| System requirements | Windows 10 version 1809 or later, x64. Visionary AV-over-IP encoders and decoders on the same network |
| Age rating (IARC) | No violence, fear, sexuality, gambling, drugs or crude humour; no communication between users, shared content, location sharing, purchases or web browsing |

## 6. Restricted capability justification (`runFullTrust`)

> RouteDeck is a Windows desktop app (WPF, .NET 10) packaged as MSIX. It starts a bundled routing engine as a separate local process and sends UDP control commands to AV-over-IP encoders and decoders on the user's local network. It does not need administrator rights.

## 7. Notes for certification

> RouteDeck controls Visionary AV-over-IP encoders and decoders on the local network, which testers will not have. No account or sign-in is needed, and the app can be reviewed without the hardware:
>
> 1. Start RouteDeck. With no devices it opens on "Find your encoders and decoders".
> 2. Click "Add a device by its IP address" and add an Encoder named Camera at 127.0.0.2. Then, on the Devices page, add a Decoder named Screen at 127.0.0.3. Both show as Offline, which is correct: nothing answers at those addresses.
> 3. On the Route page click Camera, then Screen, then "+ New preset" and Save. The preset appears as a button. Routing reports that the screen did not answer, which is also correct.
> 4. Settings shows the routing engine's status. "Clear everything" returns the app to its first start.
>
> Network access from other devices is off by default, and the engine then listens on localhost only. The package's firewall rule covers private and domain networks, for users who switch that access on.
>
> The app collects no personal information. Privacy policy: https://github.com/NukemBoyz/VisionaryRouter/blob/main/docs/PRIVACY.md

## 8. Known gaps

- Store policy 10.1.1 (version 7.20) bars "marketing or descriptive text" in titles, so AV over IP RouteDeck could be
  rejected. RouteDeck is reserved as the fallback.
- Nobody has run the package as an installed app. That needs Developer Mode or a signed test
  package. The owner chose to skip it on 2026-12-19, so Microsoft's certification is its first run.
- The Windows App Certification Kit has not been run on it.
- The Store and GitHub versions share `C:\ProgramData\VisionaryRouter` and cannot run at the same
  time. That a Store install picks up existing devices is expected, but not tested.
