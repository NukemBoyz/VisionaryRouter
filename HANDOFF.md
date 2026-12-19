# Visionary Router — Implementation Handoff

**Canonical repository:** https://github.com/NukemBoyz/VisionaryRouter
**Last audited:** 2026-10-25
**Audited commit before this documentation update:** `2729806` (`main`)
**Hardware status:** initial E4200/D4200 query and routing validation completed; visual and full acceptance testing remain. The clear-then-reroute fix of 2026-09-14 is simulator-tested only - the bench link dropped before it could be confirmed on the decoders that showed the fault.

This file is the continuity point for Codex, Claude, or another engineer. Read it with `README.md` before changing the project. Treat the code and tests as authoritative when an older planning document disagrees.

## Current State

The first functional vertical slice is already implemented. This is not a research-only folder.

Implemented:

- .NET solution with Core, Server, Simulator, Probe, and Tests projects
- Visionary command builder and tolerant response parser
- UDP unicast transport with timeout, retry, cancellation, sender-IP filtering, and per-endpoint locking
- Manual device add/edit/delete, probe, identify, enable/disable, and friendly names
- SQLite-backed device persistence
- Verified 1-to-1 and 1-to-many decoder routing with bounded concurrency
- Per-decoder partial-failure results
- Decoder `STREAM.HOST` polling and encoder health polling
- Detection of externally changed routes
- Source-centric browser UI, device page, and diagnostics page
- Simplified Operators tab with only source cards, destination cards, and routing action
- Live UI updates using Server-Sent Events (SSE)
- Fake Visionary endpoints, including deliberate timeout and accepted-but-not-switched failures
- Standalone real-hardware probe CLI
- Route/source color visualization in the UI
- Verified per-encoder HDMI 1, HDMI 2, and USB-C input controls
- Explicit IPv4 `/24` device scan that adds confirmed endpoints and refreshes existing matches
- Decoder groups and routing presets, stored as JSON in the `Settings` table
- Optional HTTP basic authentication, required before the UI may bind to all interfaces
- Diagnostics UI for selecting specific listening interfaces by stable Windows adapter ID
- SQLite-backed Web UI port selection with automatic startup collision recovery
- Tested self-contained Windows x64 ZIP requiring no installed .NET runtime or installer
- Guided self-contained Windows x64 installer with Windows Service integration, port and LAN
  access prompts, password-file ACLs, a Private/LocalSubnet firewall rule, shortcuts, upgrade
  handling, and data-preserving uninstall
- Self-contained Ubuntu x64/ARM64 packages with interactive systemd installation
- Credential redaction at the protocol boundary

Not implemented:

- Full real-hardware acceptance testing (basic E4200/D4200 routing has passed)
- Visual confirmation that a routed display actually changes picture
- Multicast discovery on `226.0.0.19`
- Traditional matrix view
- Backup/export/import
- HTTPS (basic authentication exists; the transport is still plain HTTP)
- Capability profiles for distinct 4-Series/5-Series/X5K behaviors

## Verified Build State

On 2026-10-25, using Windows x64 and SDK `10.0.400`:

```text
dotnet build VisionaryRouter.slnx --configuration Release --no-restore
Build succeeded. 0 warnings, 0 errors.

dotnet test VisionaryRouter.slnx --configuration Release
Passed: 97, Failed: 0, Skipped: 0.
```

The Windows installer also compiled successfully with Inno Setup 6.7.3. The repository was
clean at `2729806` before the installer/service implementation began.

## Runtime and Packaging Decision

Every project targets `net10.0`, and the direct Microsoft package references are `10.0.11`.
The deployment choice is now a self-contained Windows x64 package, so the operator machine
does not need an installed .NET runtime. Preserve `net10.0` unless the owner explicitly asks
for a coordinated retarget and full regression pass.

`scripts/publish-windows.ps1` runs Release tests, publishes using
`Properties/PublishProfiles/Windows-x64.pubxml`, and creates both
`artifacts/VisionaryRouter-win-x64.zip` and
`artifacts/VisionaryRouter-Setup-win-x64.exe`. The installer is built with Inno Setup 6,
runs the same self-contained executable as an automatic Windows Service, and can configure
the Web UI port, initial password-protected LAN binding, and a program-scoped TCP firewall
rule for Private networks and `LocalSubnet`. The deployed PC needs no .NET runtime. The
installer is not currently code-signed.

`scripts/publish-ubuntu.ps1` builds `linux-x64` and `linux-arm64` self-contained archives.
Each contains an interactive installer, uninstaller, quick-start guide, and hardened systemd
unit. Linux deployment uses `/opt/visionary-router` for application files,
`/var/lib/visionary-router` for durable data, and `/etc/visionary-router` for protected
configuration. Server-side invariant globalization removes the ICU package dependency.

## Implemented Architecture

```text
Visionary endpoints / simulator
          |
          | UDP unicast, normally port 8000
          v
VisionaryRouter.Core
  Protocol/VisionaryCommand.cs
  Protocol/VisionaryResponse.cs
  Protocol/VisionaryUdpTransport.cs
  Devices/VisionaryDeviceClient.cs
  Routing/RoutingService.cs
          |
          v
VisionaryRouter.Server
  Minimal ASP.NET Core APIs
  DeviceRegistry + SQLite DeviceStore
  PollingService
  EventStream (SSE)
  static HTML/CSS/JavaScript UI
```

The early design proposed React/TypeScript and SignalR. The implemented UI deliberately uses plain HTML/CSS/JavaScript with no Node build and SSE for server-to-browser updates. This is working and should not be rewritten merely to match the planning document.

## Protocol Contract Used by the Code

```text
UDP control port: 8000
Documented multicast control address: 226.0.0.19
Frame start: CMD=START
Frame end: CMD=END
Fields: ampersand-separated KEY=VALUE pairs
Keys: case-sensitive
```

Commands generated by `VisionaryCommand`:

```text
CMD=START&UNIT.ID=ALL&QUERY.STATUS=TRUE&CMD=END
CMD=START&UNIT.ID=ALL&QUERY.ALL=TRUE&CMD=END
CMD=START&UNIT.ID=ALL&QUERY.KEY=STREAM.HOST&CMD=END
CMD=START&UNIT.ID=ALL&STREAM.HOST=<ENCODER_IP>&VW.ACTIVE=FALSE&STREAM.CONNECT=TRUE&CMD=END
CMD=START&UNIT.ID=ALL&UNIT.FU=TRUE&CMD=END
```

The route command is sent to each decoder. One encoder to many decoders is a set of independent decoder operations. A switch acknowledgement is not sufficient: `RoutingService` waits, queries `STREAM.HOST`, and only reports `Verified` when it equals the requested encoder IP.

The command builder refuses `SAVE`, `UNIT.SAVE`, `UNIT.RESET`, and `UNIT.REBOOT`. Routine switching must remain volatile. Do not add persistence writes without confirming current official API semantics and receiving an explicit product requirement.

`VisionaryResponse.Parse` redacts credential-bearing fields before returning, so a secret disclosed by an endpoint never enters application memory. Tested firmware returns `UNIT.PASSWORD` in `QUERY.ALL`, and raw responses reach the probe console, debug logs, the HTTP API and the browser activity panel. Redaction is therefore done once at the boundary rather than at each of those call sites. See `VisionaryRedaction`; the simulator reproduces the disclosure so the behavior is testable without hardware. Do not add a code path that returns the unredacted text.

## Runtime Defaults

```text
Web UI: http://localhost:8088
Listen on selected network interfaces: none (localhost only)
Open browser on start: true
UDP query timeout: 1000 ms
UDP retry count: 1 additional attempt
Route verification delay: 400 ms
Route verification retries: 3
Verification retry interval: 400 ms
Maximum route/poll concurrency: 8
Decoder route poll interval: 3 seconds
Encoder heartbeat interval: 10 seconds
```

Portable deployments can use **Diagnostics → Network Access**. It lists every active IPv4 adapter,
allows the operator to select only the interfaces that should serve the UI, and requires an
administrator password before any non-loopback interface can be saved. Selections and the
PBKDF2-SHA256 password hash are stored in SQLite; plaintext passwords are never stored.
Adapter IDs, rather than DHCP addresses, are persisted and resolved at the next startup.
Changes require an application restart. Localhost always remains enabled.

The Windows installer can initialize all-interface LAN access with a password stored in an
ACL-restricted file under `C:\ProgramData\VisionaryRouter`; its firewall rule is restricted
to Private networks and the local subnet. The operator can later narrow application binding
to selected adapters in Diagnostics. The legacy `Router:ListenOnAllInterfaces=true`
configuration is still supported and requires
`Router:AdminPassword`; the server throws at startup rather than serving an unauthenticated
control surface to the LAN. The transport is still plain HTTP, so use this only on trusted
networks. The application itself does not create or modify firewall rules; that privileged
work stays in the installer.

The SQLite database is normally:

```text
C:\ProgramData\VisionaryRouter\router.db
```

If that location cannot be created, the server falls back to the current user's local application-data `VisionaryRouter` folder.

## Running Locally

From the repository root, open two terminals:

```text
dotnet run --project src/VisionaryRouter.Simulator
dotnet run --project src/VisionaryRouter.Server
```

The simulator exposes fake endpoints on loopback addresses in the `127.0.0.10`–`127.0.0.24` range. The README identifies the intentionally broken endpoints. Add the simulated devices from the Devices page and exercise verified and failed routes.

Run checks with:

```text
dotnet build VisionaryRouter.slnx --configuration Release
dotnet test VisionaryRouter.slnx --configuration Release
```

## First Real-Hardware Gate

Use the probe before trusting the server UI:

```text
dotnet run --project src/VisionaryRouter.Probe -- info <DECODER_IP>
dotnet run --project src/VisionaryRouter.Probe -- info <ENCODER_IP>
dotnet run --project src/VisionaryRouter.Probe -- route <DECODER_IP> <ENCODER_IP>
```

Record the complete raw TX/RX output, endpoint models, firmware versions, and whether the display actually changes. `STREAM.HOST` matching is necessary but does not prove that multicast video, HDCP, EDID, or display output is working.

Required hardware acceptance sequence:

1. Probe one encoder and one decoder.
2. Route Encoder A to Decoder 1 and visually confirm picture plus API verification.
3. Route Encoder B to Decoder 1 and confirm again.
4. Route one encoder to at least three decoders.
5. Include one powered-off decoder and confirm partial failure without blocking others.
6. Change a route in Vision Lite and confirm this UI reconciles within a few seconds.
7. Restart the application and confirm it does not send route commands.
8. Test representative 4-Series and 5-Series/X5K units if both families are in scope.

## Production API Validation

Request the current official **5-Series/X5K API specification** from Visionary Solutions before production release. Confirm at minimum:

- UDP port and response source behavior
- Exact `STREAM.HOST` routing semantics
- `STREAM.CONNECT` acknowledgement values
- Empty/no-route representation
- `QUERY.STATUS`, `QUERY.ALL`, and `QUERY.KEY` responses
- `UNIT.SAVE` and volatility behavior
- Model and firmware metadata keys
- Differences between 4-Series, 5-Series, Duet, and X5K devices

The simulator was built from the same public documentation as the application. It validates our software behavior, not the vendor protocol assumptions.

## Important Implementation Rules

1. Keep raw protocol construction inside `VisionaryCommand`.
2. Keep socket behavior inside `VisionaryUdpTransport`.
3. Preserve unknown response keys and case sensitivity.
4. Keep one outstanding query per endpoint.
5. Keep network calls asynchronous, cancellable, and timed out.
6. Verify routes from decoder-reported `STREAM.HOST`.
7. Never auto-route at startup.
8. Return independent results for every decoder in a multi-route.
9. Preserve the distinction between `AssignedEncoderIp` and decoder-reported `CurrentEncoderIp`.
10. Do not claim hardware validation based on simulator results.
11. Do not expose destructive or configuration-changing commands in V1.
12. Preserve unrelated user changes and keep the handoff current.

## Recommended Next Work

The highest-value next step is to finish **real-hardware validation**, starting with visual
confirmation of the successful API routes recorded below. Then test source changes, partial
failure, external Vision Lite changes, and application restart behavior.

The next product milestone should be presets/scenes and decoder groups, since the core routing
view is working well and those features reuse the verified route engine. After that, add
Windows Service packaging, backup/export, and authentication/HTTPS before enabling LAN-wide
tablet access. Leave multicast discovery behind a clearly experimental action until it is
validated on the target network and bound to an explicitly selected NIC.

## Known Planning-vs-Code Differences

| Topic | Early plan | Implemented state |
|---|---|---|
| Framework | .NET 8 in original request; plan later mentioned .NET 10 | All projects use .NET 10 |
| Frontend | React + TypeScript | Plain HTML/CSS/JavaScript |
| Realtime updates | SignalR | Server-Sent Events |
| Persistence | SQLite/EF Core suggested | Direct `Microsoft.Data.Sqlite` store |
| Discovery | Planned multicast/subnet phases | Explicit `/24` unicast scan built; multicast not built |
| Windows Service | Planned | Not built |

These are not automatically defects. Evaluate them against deployment needs before replacing working code.

## Source Documents

- `README.md` — operator/developer overview and simulator workflow
- `docs/VISIONARY_API_NOTES.md` — compact protocol assumptions, confidence, and public sources
- `docs/VISIONARY_AV_ROUTER_PLAN.md` — broad original architecture and future roadmap; partially aspirational

## Handoff Maintenance

At the end of each meaningful work session:

1. Update `Current State`, `Verified Build State`, `Recommended Next Work`, and the work log.
2. Include the exact last successful test/build command.
3. Record hardware models/firmware and raw protocol differences when tested.
4. Record blockers with exact error text and the last successful step.
5. Commit code and documentation together when appropriate.

## Work Log

### 2026-09-13 — repository audit

- Located the actual implementation repository after initially inspecting the research-only `Vis_con` folder.
- Confirmed five projects in `VisionaryRouter.slnx` and 42 tracked files before this update.
- Confirmed all projects target .NET 10.
- Release build passed with zero warnings and zero errors.
- All 50 tests passed.
- Confirmed simulator-only status and identified the unbuilt roadmap items above.
- Added this canonical handoff and linked it from the README.

### 2026-09-13 — first hardware route

- Probed E4200 encoder `192.168.0.16` and D4200 decoders `192.168.0.18` and `192.168.0.19`, all on firmware 2.3.152.
- Routed encoder `.16` to both decoders. Both acknowledged `queue_next_switch` and verified `STREAM.HOST=192.168.0.16`.
- Observed successful query status variant `API.STATUS=SUCCESS_QUERY_X`; the parser's `SUCCESS` prefix behavior is correct.
- Observed that `QUERY.ALL` returns a `UNIT.PASSWORD` value. Raw probe/debug output must be redacted before logs are shared or productionized.
- Visual display confirmation is still pending from the operator.

### 2026-09-13 — full application hardware test

- Started `VisionaryRouter.Server` from the Release build at `http://localhost:8088`; process remains running for operator testing.
- Added four real devices to the SQLite database: E4200 Encoder 1 (`192.168.0.16`), DuetE-2 Encoder 2 (`192.168.0.17`), D4200 Decoder 1 (`192.168.0.18`), and D4200 Decoder 2 (`192.168.0.19`). All run firmware 2.3.152, report multicast mode, and were online.
- Routed Encoder 1 to both decoders through `POST /api/routes`, exercising the actual server, registry, routing service, UDP transport, persistence, and API response path.
- Application result: 2 verified, 0 failed. Both decoders reported `STREAM.HOST=192.168.0.16`, and the API mapped the current source name to `Encoder 1`.
- The pre-existing eight simulator records remain in the database and appear offline while the simulator is stopped. They were intentionally preserved rather than deleted without owner direction.
- The WebUI was queued/opened at `http://localhost:8088` for hands-on operator testing.

### 2026-09-13 — fullscreen and responsive routing UI

- Added a header fullscreen toggle using the browser Fullscreen API, including live Enter/Exit labeling, Escape synchronization, accessibility state, and an unsupported-browser fallback.
- Added adaptive spacing and responsive routing tile grids. At tablet width, stacked Sources and Destinations panels use multiple tile columns; narrow phones use compact single-column tiles and a sticky Route bar.
- Visually tested the live UI at 768×1024 and the narrow default in-app viewport.
- Confirmed fullscreen entry and exit in the running application.
- Browser console check returned no warnings or errors.
- Release build passed with zero warnings/errors and all 50 tests passed.

### 2026-09-13 — encoder input selection and device scan

- Added verified encoder input switching for `HDMI1`, `HDMI2`, and `USB-C` using `STREAM.VIDEO=<input>&STREAM.CONNECT=TRUE` followed by a `QUERY.KEY=STREAM.VIDEO` readback.
- Encoder input state is populated during probe, cached in SQLite for display continuity, and reconciled during encoder polling.
- Added an explicit Devices-page IPv4 `/24` scan. It probes 254 host addresses with bounded concurrency, adds only confirmed Visionary responses, uses endpoint IDs as default names, classifies models, enriches metadata, refreshes existing matches, and avoids duplicate IP records.
- Live empty-database scan of `192.168.0.0/24` found and added E4200 `192.168.0.16`, DuetE-2 `192.168.0.17`, and D4200 devices `192.168.0.18` and `192.168.0.19`.
- A second scan found the same four devices, added zero duplicates, refreshed all four, and left the total at four.
- Both live encoders accepted and verified `STREAM.VIDEO=HDMI1`. The API also correctly rejected input selection against decoder records.
- Visually verified the encoder buttons and the responsive scan UI in the running browser; the browser showed scan progress and the final 0-added/4-refreshed result.
- Forced Release rebuild succeeded with zero warnings/errors. Test suite now passes 55 tests.

### 2026-09-13 — commit of pending work and credential redaction

- Found the previous session's work entirely uncommitted: 20 modified files, 1155 insertions, plus `HANDOFF.md`, `BasicAuthenticationMiddleware.cs`, `DiscoveryService.cs` and `RoutingConfigurationStore.cs` untracked. Committed it unmodified as `d81201b` before making any changes, so the hardware-validated state is recorded separately from the follow-up.
- Fixed the credential disclosure recorded earlier the same day. `UNIT.PASSWORD` from `QUERY.ALL` was reaching the probe console and its parsed key dump, the `raw` field of `POST /api/devices/{id}/probe`, the browser activity log line `<device> responded: <raw>`, and `UDP RX` debug logging. It had been documented but not remediated.
- Redaction is applied in `VisionaryResponse.Parse`, so the value does not survive into the application and no later call site can leak it by omission. `VisionaryRedaction` matches `PASSWORD`, `PASSWD`, `PASSPHRASE`, `SECRET`, `CREDENTIAL` and `TOKEN` against key names only. A bare `KEY` is deliberately not matched: `QUERY.KEY` is a command parameter and blanking it would break route verification.
- The simulator's `QUERY.ALL` now returns a `UNIT.PASSWORD` value, matching observed 2.3.152 behavior, so redaction can be regression-tested without hardware.
- Verified end to end against the simulator: the endpoint transmitted `UNIT.PASSWORD=sim-password-should-never-be-displayed` and `probe info 127.0.0.10` printed `***REDACTED***` in both the raw line and the parsed dump.
- Corrected this handoff, which had drifted: groups, presets and authentication were listed as not implemented despite existing, and the recorded test count was stale.
- `dotnet build VisionaryRouter.slnx --configuration Release` — 0 warnings, 0 errors.
- `dotnet test VisionaryRouter.slnx --configuration Release` — 76 passed, 0 failed.
- Still outstanding and unchanged: nobody has confirmed a display actually changes picture when routed.

### 2026-09-14 — device-name editor focus fix

- Fixed the Devices page rebuilding its tables during a live SSE update while an operator was typing a friendly name. Replacing the focused input caused partial text and moved the cursor away from the field.
- Device-table rendering now pauses only while a `.name-input` has focus. The completed name still saves through the existing change handler, and the next live update redraws normally.
- Browser-tested by keeping an unsaved temporary name focused while forcing a real encoder probe/SSE update. The same input remained connected and focused with the complete value; the page was then reloaded so the test value was never saved.
- `node --check src/VisionaryRouter.Server/wwwroot/app.js` passed.
- `dotnet build VisionaryRouter.slnx --configuration Debug` — 0 warnings, 0 errors.
- `dotnet test VisionaryRouter.slnx --configuration Debug --no-build` — 80 passed, 0 failed.

### 2026-09-14 — simplified Operators tab

- Added an Operators tab that exposes only online/enabled source cards, online/enabled destination cards, and a Route button. It intentionally omits physical input switching, clear-route actions, filters, groups, presets, device management, and diagnostics.
- The Operators and full Routing tabs share the same selected source/destinations and live device state; there is no duplicate routing model.
- Verified that selecting a source and destination enables the Operator Route button without issuing a route during the test.
- Tightened the four-tab mobile header layout. At a 322px viewport, document width now equals viewport width with no horizontal overflow.
- Browser console check returned no warnings or errors.
- `node --check src/VisionaryRouter.Server/wwwroot/app.js` passed.
- `dotnet build VisionaryRouter.slnx --configuration Debug` — 0 warnings, 0 errors.
- `dotnet test VisionaryRouter.slnx --configuration Debug --no-build` — 80 passed, 0 failed.

### 2026-09-14 — interface-specific Web UI access

- Added **Diagnostics → Network Access** with an explicit checkbox for each active IPv4
  interface. Localhost is always enabled; no external interface is selected by default.
- Interface choices are persisted in SQLite by stable Windows adapter ID and resolved to
  current IPv4 addresses at startup, so Wi-Fi and Ethernet can be exposed independently.
- Enabling any external interface requires an administrator password. The password is stored
  only as a salted PBKDF2-SHA256 hash and protects the whole UI/API after restart using
  username `admin`.
- Current machine choices shown by the UI include Wi-Fi `192.168.1.29` and Ethernet
  `192.168.0.67`. To serve the operator's phone, select Wi-Fi, set the password, save, restart,
  and ensure Windows Firewall permits inbound TCP 8088 on the Wi-Fi network.
- The application deliberately does not create Windows Firewall rules. Basic authentication
  is still transported over plain HTTP and is intended only for a trusted LAN.
- Browser-verified the panel in the live app at the narrow phone/tablet layout. All adapters
  rendered unchecked by default and the browser console contained no warnings or errors.
- `node --check src/VisionaryRouter.Server/wwwroot/app.js` passed.
- Release Server build passed with 0 warnings and 0 errors.
- Test suite passes 84 tests, including password hashing/verification and malformed-hash
  rejection.

### 2026-09-14 — no-install Windows package

- Added a `win-x64`, self-contained, compressed single-file publish profile. The distributable
  executable is named `VisionaryRouter.exe`; no .NET runtime, SDK, Node, SQLite service, or
  installer is required on the target PC.
- Added `scripts/publish-windows.ps1`, which validates all target paths, runs Release tests,
  publishes the application, and creates `artifacts/VisionaryRouter-win-x64.zip`.
- Included `README-FIRST.txt` in the package with double-click startup, shutdown, LAN access,
  firewall, authentication, and persistent-data instructions.
- Final archive size is approximately 44.1 MB. Archive contents were inspected and confirmed
  to include the executable, Web UI assets, configuration, and quick-start file.
- Smoke-tested the packaged executable directly in Production mode: `/` returned HTTP 200,
  the expected page title was present, the API loaded all four devices, and all four polled
  online. The running process name is `VisionaryRouter`.
- Release tests passed: 84 passed, 0 failed, 0 skipped.
- Diagnosed the first desktop-launch failure as a port collision with the development package
  that this session had left running on port 8088; the desktop archive itself was complete.
- Added a per-Windows-session named mutex. A second launch now opens the existing localhost UI
  (when browser auto-open is enabled) and exits with code 0 instead of colliding on the port.
- Rebuilt both the repository artifact and the copies on the owner's Desktop. Verified the
  Desktop executable is the process serving port 8088, all four devices are online, and a
  second launch exits successfully while the primary instance remains reachable.

### 2026-09-14 — configurable Web UI port

- Added a validated Web UI port field to **Diagnostics → Network Access**. Ports 1024–65535
  are accepted, stored in SQLite, and applied with interface changes after restart.
- Startup checks active TCP listeners. If the requested port is occupied by another
  application, Visionary Router selects and saves the next available port rather than
  terminating; the console and diagnostics API report the active port.
- The active port is stored separately so a second launch opens the primary instance even
  when a new port selection is waiting for restart.
- Network URLs returned after saving use the requested port. The UI reminds operators that
  Windows Firewall rules must match it.
- Added deterministic port validation, selection, collision, and wraparound tests. The suite
  now passes 97 tests with 0 failures and 0 skipped.
- Rebuilt and replaced both the extracted Desktop package and Desktop ZIP, then ran the
  updated portable executable against all four online devices.

### 2026-09-14 — Ubuntu Server packages

- Added self-contained `linux-x64` and `linux-arm64` publish targets for Intel/AMD NUCs and
  64-bit Raspberry Pi systems. Neither package requires an installed .NET runtime.
- Added an architecture-checking interactive installer that creates a dedicated unprivileged
  `visionary-router` service account, installs under `/opt/visionary-router`, keeps durable
  state under `/var/lib/visionary-router`, and protects configuration under
  `/etc/visionary-router`.
- Added a hardened systemd unit with automatic restart, filesystem protection, a private temp
  directory, restricted address families, and a writable data-directory exception.
- First installation asks for a Web UI port and password, reads the password through a
  root-owned file rather than a process environment variable, bootstraps authenticated LAN
  access, and offers to add a UFW rule when UFW is active. Interface selection can then be
  narrowed through Diagnostics.
- Added an uninstaller that preserves the database by default and removes it only with an
  explicit `--purge` option. Re-running the installer upgrades the app while preserving data
  and the existing password.
- Ubuntu shell syntax checks passed and systemd-analyze accepted the unit syntax. WSL's
  mounted source permissions produced expected warnings that the installer normalizes during
  installation.
- The first Linux smoke test exposed an ICU dependency. Enabled invariant globalization in
  the Ubuntu profile, rebuilt, and then ran the x64 ELF successfully in Ubuntu without ICU.
  HTTP `/api/system/status` returned 200 on port 18088 using `/tmp` data.
- Verified first-run server mode separately: it bound `0.0.0.0:18089`, rejected an
  unauthenticated request with HTTP 401, and accepted username `admin` plus the configured
  password with HTTP 200.
- Both archives include the app, Web UI assets, installer, uninstaller, service unit,
  architecture marker, and Ubuntu quick-start guide. Release tests remain 97/97 passing.

### 2026-09-14 — clear-then-reroute produced no video

- Operator report: routing an encoder to both decoders worked, then Clear followed by routing the same encoder produced no picture. Routing a different encoder worked, and routing back to the first worked. Clear followed by the same source failed again.
- Reproduced and traced on hardware. Re-routing a decoder to the encoder it already holds answers `&STREAM.HOST=NO_CHANGE&STREAM.CONNECT=ALREADY_CONNECTED&API.STATUS=SUCCESS` and does nothing, including after `STREAM.CONNECT=FALSE`. The decoder keeps the correct `STREAM.HOST` and passes no video.
- The old verification could not see this. `STREAM.HOST` is a setting rather than a connection and read back correctly throughout, so the route was reported Verified against a black display.
- Confirmed with `QUERY.VIDEO_TIMING`: encoder `192.168.0.16` reported a live 3840x2160 30Hz table while decoder `192.168.0.18` reported `Not Available`. That query is the only reliable proof a route took effect and is now part of verification.
- `STREAM.CONNECT` is not usable as a state check: `QUERY.KEY=STREAM.CONNECT` returns `NOT_DEFINED`, and a bare `STREAM.CONNECT=TRUE` returns `NO_VALID_API_COMMAND`.
- Recovery requires `STREAM.HOST` to actually change. `RoutingService` now detects the no-op reply and moves the decoder to a parking address and back, confirming each step by reading the address back. Fixed sleeps are not sufficient - switches are queued, and a second command issued too early is coalesced with the first. During investigation that left a decoder parked on the intermediate address with nothing on screen until it was restored.
- The parking address is not another encoder, so a re-establish does not flash an unrelated source onto the display.
- HDCP was eliminated as a cause: the encoder reports `HDCP: [Off]`.
- The simulator reproduces the wedge. Without it the suite would keep passing a case that fails on hardware.
- **Not verified on hardware.** The bench Ethernet link went down mid-session - all four endpoints became unreachable over raw UDP, the adapter left the Up list, and Windows began routing `192.168.0.0/24` out of Wi-Fi on a different subnet. The fix passes against the simulator only and still needs the original failing sequence re-run on the real decoders.
- That outage is also the argument for the outstanding control-NIC binding item: with Ethernet, Wi-Fi, Tailscale, IPVanish, WSL and two Hyper-V adapters present, the application depends on the OS choosing the right path, and the OS chose wrong.
- `dotnet build VisionaryRouter.slnx --configuration Release` — 0 warnings, 0 errors.
- `dotnet test VisionaryRouter.slnx --configuration Release` — 97 passed, 0 failed.

### 2026-10-25 — guided Windows installer and service

- Checked the other working copies: their `main`, the local checkout, and freshly fetched
  `origin/main` all resolved to commit `2729806`; there was no newer copy to merge.
- Added Windows Service hosting through `Microsoft.Extensions.Hosting.WindowsServices` while
  preserving the existing double-click portable behavior.
- Added an Inno Setup wizard that installs the self-contained application under Program
  Files, configures an automatic-recovery Windows Service, asks for the Web UI port, and can
  bootstrap password-protected LAN access.
- Optional LAN access creates a TCP-only Windows Firewall rule scoped to the executable
  (not a port, so a port changed later in Diagnostics keeps working), Windows Private
  profiles, and `LocalSubnet`. Endpoint control remains
  outbound UDP and does not receive a broad inbound exception.
- The installer writes the initial password to a ProgramData file and restricts its ACL to
  LocalSystem and local administrators. The password is never passed on a command line.
- Added Start Menu and optional desktop Web UI shortcuts. Uninstall removes the service,
  firewall rule, shortcuts, and application files, and explicitly asks before deleting the
  durable SQLite data.
- Extended `scripts/publish-windows.ps1` to create both the portable ZIP and
  `VisionaryRouter-Setup-win-x64.exe`; `-SkipInstaller` remains available to build only the
  portable package.
- `dotnet test VisionaryRouter.slnx --configuration Release` — 97 passed, 0 failed, 0 skipped.
- Inno Setup 6.7.3 compilation succeeded. The resulting installer is approximately 44 MB.

### 2026-12-18 — desktop installer fixes

- The desktop app created the mutex `LocalVisionaryRouterDesktop` (missing backslash) while the installer
  looked for `Local\VisionaryRouterDesktop`, so Setup and the uninstaller could not tell it was running.
  The app now uses the intended name. The installer checks both names, so it also notices beta.3 and earlier.
- `scripts/publish-desktop.ps1` now puts `LICENSE` and `licenses\` in the package and leaves out `.pdb` files and
  `appsettings.Development.json`. `package-msix.ps1` relied on its own copies of those steps; they were removed there.
- Checked on one Windows 11 PC (Smart App Control off): 97 engine tests and 13 desktop checks pass. Setup refuses to
  run while the fixed app or beta.3 is open; the uninstaller refuses while the app is open. Install, update over the
  top, uninstall (saved data kept) and reinstall all work without administrator rights.
- The installed app scanned, added and routed simulated devices. Not tested on hardware. The version is still
  1.2.0-beta.3, so raise it before releasing this build.

### 2026-12-18 — desktop sign-in fix

- Found in live use: with an administrator password set, the sign-in box closed without checking the password. After
  a typing mistake or a closed box the app only showed "Engine not connected" and raw 401 errors.
- The box now checks the password with the engine, reports a wrong one and stays open. While signed out, the top bar
  says "Sign in needed" and every page offers **Sign in**. Polling pauses until then and never opens a box by itself.
- `DesktopPreview --sign-in` checks this against `FakeEngine`, or against the engine running on the PC when
  `VISIONARY_TEST_PASSWORD` is set. 18 checks pass with `FakeEngine` and 14 with the real packaged engine; 97 engine tests and 13 desktop checks pass.
- Bench, read-only status queries: E4200 `192.168.0.16`, DuetE-2 `.17`, D4200 `.18` and `.19` all answered (2.3.152),
  and the installed app had found and saved all four by scanning.

### 2026-12-18 — warn when there is no video

- Found on the bench: six decoder switches verified while both encoders reported `VIDEO.TIMING=Not Available` on HDMI1,
  so the screens stayed blank. The engine logged that, but the app said "All confirmed".
- Routing now also reads the encoder's signal. The route and preset results carry a `warning` that names a source
  without a signal, or the displays no video reaches. The desktop shows it instead of "All confirmed".
- A switched decoder gets up to about 5 s to lock on before it is reported, and no wait when the source has no signal.
- Encoders that are online without a signal say **No signal** on the Route page and in Deck mode. Changing the input
  makes the signal unknown until the next heartbeat, so the old input's state is not shown for the new one.
- The simulator's encoders have nothing on USB-C, to try this without hardware.
- 101 engine tests (4 new), 13 desktop checks and 18 sign-in checks pass. Not yet seen on hardware with a live source.

### 2026-12-18 — input lights, and the first live picture

- Live result: with a laptop on the DuetE-2's (`.17`) HDMI2 input and that input selected, the encoder reported
  3840x2160 30Hz and both D4200 decoders reported receiving it. The operator confirmed the picture on Decoder-2.
  The blank screens before that came from the source being on another input and encoder than the ones selected.
- The selected input on an encoder card has a light: green for a signal, amber for none, grey while unknown. The API
  cannot report a signal on an input that is not selected (see `docs/VISIONARY_API_NOTES.md`), so those have no light.
- The no-signal warning now also suggests another input. Encoders are checked every 5 s instead of 10 s.
- 101 engine tests, 15 desktop checks and 18 sign-in checks pass. USB-C video has not been tried on hardware.

### 2026-12-18 — every input has a light, Check inputs, and saving groups

- Every input on an encoder card has a light. Filled is live (the selected input). A ring is what that input showed when
  last used or checked. Compared on the E4200: `QUERY.ALL` is identical with and without a signal, and
  `QUERY.AUDIO_INFO` and `QUERY.LINK_INFO` say nothing about inputs, so there is no live reading for the others.
- **Check inputs** (`POST /api/devices/{id}/check-inputs`, `InputCheckService`) tries each input and goes back. It
  interrupts the picture, so it asks first. It refuses an encoder on AUTO, which cannot be put back, allows one change
  at a time, is not cancelled with the request, and reports a failure to return. The app cannot be closed while it runs.
- Groups could not be saved after routing: they used the Route page's picks, which every route clears. Destinations
  are now ticked on the Groups & presets page, and the page lists the routes a preset will save.
- `DesktopPreview --saved` clicks through groups and presets, against `FakeEngine` or, with `VISIONARY_TEST_SIMULATOR`
  set, against the running engine if every saved device is on a loopback address.
- 106 engine tests, 16 desktop checks, 18 sign-in checks and 11 group and preset checks pass. Check inputs has not been
  run on hardware.

### 2026-12-18 — the process ends with the main window

- Seen once in live use: the window was closed and the engine had stopped, but `VisionaryRouter.Desktop.exe` stayed, with
  no window and an idle message loop. It held the mutex, so reopening would have said "Already open" and Setup refused.
  The trigger is unknown: closing normally, with the sign-in box open, and with the deck open all ended the old build.
- `Program.cs` now sets `ShutdownMode.OnMainWindowClose`, so a leftover window object can no longer keep the process.
- On the packaged engine with simulated devices: Check inputs, a switch refused meanwhile, and saving, using, recalling
  and deleting a group and a preset all pass, including reading the recalled routes back from the decoders.

### 2026-12-18 — presets are buttons; groups and Deck mode are gone

- At the owner's request. A preset is one source and its destinations, shown as a button at the top of the Route page.
  One click routes it, without asking. **New preset** starts from what is picked. Right-click edits, as does the new
  Presets page. A button says Live while every destination reports following its source.
- Engine: `PUT /api/presets/{id}` edits in place, and recall now returns a result per decoder. Presets saved earlier
  with several sources still work; editing one makes it use a single source.
- Removed from the desktop: `DeckWindow.cs`, the Groups & presets page, their document and pictures. The group API and
  the browser UI that uses it are unchanged, so saved groups stay in the database but the desktop does not show them.
- `DesktopPreview --presets` replaces `--saved`. 108 engine tests, 11 desktop checks (the 8 for the deck are gone), 18
  sign-in checks and 14 preset checks pass. Presets have not been pressed on hardware.

### 2026-12-19 — presets confirmed on hardware

- Installed on the owner's PC and tried with the E4200, DuetE-2 and two D4200 units: the owner reports that the preset
  buttons switch the real screens. Before that, all 16 preset checks passed on the packaged engine with the simulator.
- Still to confirm on hardware: Stop video followed by the same source (the 2026-09-14 fix), Check inputs, USB-C video.

### 2026-12-19 — arranging, route colours, clearing the password, starting from scratch

- Presets, sources and destinations can be dragged onto one another to arrange them (`RouterWindow.Arrange.cs`). The
  Presets page also has Move up and Move down. New: `POST /api/presets/order`.
- A source and every destination reported as following it are highlighted in the source's colour. Being picked is now a
  white outline and a tick, so the two can be seen at once.
- Only the preset used last is marked Live, while its routes hold. The engine remembers which (`ActivePreset`).
- **Clear password** (`DELETE /api/network/password`) also switches network access off, because the engine refuses to
  serve other devices without a password. **Clear everything** (`POST /api/system/reset`) copies the database to
  `router-backup-<time>.db` beside it, then removes all devices and settings. Both restart the engine, and both refuse
  when the password or network access comes from the engine's configuration.
- `DesktopPreview --reset` drives both on an engine it starts itself, and only with a temporary data folder.
- 111 engine tests, 13 desktop checks, 18 sign-in checks and 20 preset checks pass, and on the packaged engine 13 reset
  checks and all preset checks. The tests raise the drop itself; a drag with a real mouse has not been tested.

### 2026-12-19 — version 1.2.0-beta.4

- Covers everything from 2026-12-18 and 19 above. Pushed to `main`; no release or tag was made, so the README's
  download links still point to beta.3. The two installer scripts and `publish-windows.ps1` carry the version too.

### 2026-12-19 — version 1.2.0-beta.5: more models, firmware information, live dragging

- `ModelCatalog` gives each model its series and inputs, from Visionary's product pages. An encoder with one input shows
  its light and no switch, and Check inputs tries only the inputs a model has. Unknown models keep all three.
- The public 5-Series API document (3.x) and the E5200/D5200 manual show the same port, route, input and timing commands.
  Only an E4200, a DuetE-2 and two D4200 have been tried. A route without a picture now also mentions mixed series, or a
  5-Series decoder in independent mode (`STREAM.HOST_LINKED=FALSE`).
- The Devices page shows firmware, and says when a 4-Series unit is behind 2.3.169, the version on Visionary's E4200 page.
  That page says updated units must stay on 2.3.169 or later, and 2.3.160 to 2.3.168 need support's help. The app never
  installs firmware: neither API document has a command for it. Visionary's 4-Series guide uses Vision Lite (Java), and
  warns that its `.jar` is not firmware and must never be uploaded to a unit. The app and README say so too.
- Cards and presets rearrange live: the dragged one follows the pointer and the others move as it passes their middle.
  Saved on release, undone with Esc. Replaces the earlier drag and drop.
- 148 engine tests, 15 desktop checks, 18 sign-in checks and the preset checks pass; the preset and reset checks also
  pass on the packaged engine. The drag steps are tested; a drag with a real mouse is not.

### 2026-12-19 — RouteDeck 1.2.0: new name, UI pass, Store preparation

- The owner chose the name RouteDeck for the Microsoft Store; see `docs/MICROSOFT-STORE.md`. Everything people see in the
  desktop app and its installer has it. Files, folders, the mutexes, the data folder, the repository and the older
  server packages keep VisionaryRouter. An update stays in its old folder, and its shortcuts take the new name.
- UI: input names and lights share the card's width; cards are larger whenever all of them fit; search appears above 8
  devices; New preset sits after the presets; an empty system opens on a panel that scans the network; device actions
  are grouped and the scan is one row; presets are drawn as rows; Settings uses two columns when there is room.
- `scripts/package-msix.ps1` builds. The owner chose not to test the package as an installed app before submitting.
- The Store page is called AV over IP RouteDeck, the app and Start menu RouteDeck. Both names are reserved in Partner Center
  for one product (Store ID 9NJD7RZB8XMF), submitted for certification on 2026-12-19
  (package 1.2.99.0, free, all markets). It goes public automatically if it passes.
- 148 engine tests, 15 desktop checks, 18 sign-in checks and the preset and reset checks pass, the last two also on the
  packaged engine. The app was also started and closed from the unpacked Store package, not as an installed one.
