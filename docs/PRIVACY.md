# Privacy policy

RouteDeck (called Visionary Router before version 1.2.0) does not collect, send or sell any personal information. It has no accounts,
no advertising, no analytics and no crash reporting.

## What the app stores, and where

The app keeps the devices you add (names, IP addresses, control ports), your
presets, and its own settings in a database on your PC, normally
`C:\ProgramData\VisionaryRouter\router.db`. That data never leaves the PC except as described
below. Uninstalling the app leaves the database in place so a reinstall keeps your setup;
delete that folder to remove it.

If you set an administrator password for network access, only a salted hash of it is stored.

## What the app sends over the network

- **To your AV devices.** The app sends control commands to the encoders and decoders you add,
  and, when you choose to scan, to the addresses on the subnet you enter. All of this stays on
  your local network.
- **To itself.** The app's window talks to its own routing engine on the same PC
  (`localhost`).
- **Network access (off by default).** If you switch it on in Settings, browsers and control
  systems on your local network can sign in to the routing engine with the administrator
  password and see and change routes.

The app does not contact the developer, Microsoft or any other internet service.

## Contact

Questions about this policy: open an issue at
https://github.com/NukemBoyz/VisionaryRouter/issues

Last updated 2026-12-16.
