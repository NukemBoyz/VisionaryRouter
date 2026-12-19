# Visionary PacketAV API notes

What this application relies on, and how confident we are in each part.

## Wire format

Human-readable key/value pairs separated by `&`, wrapped in a `CMD=START` / `CMD=END`
envelope. **Keys are case-sensitive.**

```
CMD=START&UNIT.ID=ALL&QUERY.STATUS=TRUE&CMD=END
```

Responses come back as ampersand-separated pairs, usually with a leading `&`:

```
&STREAM.HOST=192.168.8.101&API.STATUS=SUCCESS_QUERY
```

The API is reachable over HTTP GET, HTTP POST, UDP unicast, and UDP multicast. This
application uses **UDP unicast on port 8000** — no HTTP authentication to deal with, and it
suits short control exchanges.

The documented API multicast address is `226.0.0.19`.

## Commands used

| Purpose | Command |
|---|---|
| Liveness / status | `CMD=START&UNIT.ID=ALL&QUERY.STATUS=TRUE&CMD=END` |
| Full config dump | `CMD=START&UNIT.ID=ALL&QUERY.ALL=TRUE&CMD=END` |
| Read current source | `CMD=START&UNIT.ID=ALL&QUERY.KEY=STREAM.HOST&CMD=END` |
| Route a decoder | `CMD=START&UNIT.ID=ALL&STREAM.HOST=<encoder-ip>&VW.ACTIVE=FALSE&STREAM.CONNECT=TRUE&CMD=END` |
| Select encoder input | `CMD=START&UNIT.ID=ALL&STREAM.VIDEO=<HDMI1\|HDMI2\|USB-C>&STREAM.CONNECT=TRUE&CMD=END` |
| Identify (flash LEDs ~10s) | `CMD=START&UNIT.ID=ALL&UNIT.FU=TRUE&CMD=END` |

A successful switch answers something like:

```
&STREAM.CONNECT=queue_next_switch&API.STATUS=SUCCESS
```

`queue_next_switch` is the important detail: the endpoint has *accepted* the command, not
completed it. Verification has to wait for the switch to settle, which is why the routing
service delays before reading `STREAM.HOST` back and retries a few times.

## The routing model

A decoder is routed by telling it which encoder IP to follow. The encoder is never told
anything. One-to-many is the same command sent to each decoder separately; there is no group
concept on the endpoints.

## Keys we read

`UNIT.ID`, `UNIT.MODEL`, `UNIT.SERIAL`, `UNIT.FIRMWARE`, `UNIT.FIRMWARE_DATE`,
`UNIT.MAC_ADDRESS`, `IP.ADDRESS`, `STREAM.MODE`, `STREAM.HOST`, `API.STATUS`.

Not every field applies to every model, and firmware updates add fields. The parser keeps
every key it receives rather than only the ones listed here, and never fails on an unknown
one.

`API.STATUS` has several success variants (`SUCCESS`, `SUCCESS_QUERY`, …), so success is
matched on the `SUCCESS` prefix rather than an exact value.

On 2026-09-13, D4200 firmware 2.3.152 returned `API.STATUS=SUCCESS_QUERY_X` for a successful
`QUERY.KEY=STREAM.HOST`. The existing prefix match handled this correctly.

E4200 and DuetE-2 documentation defines `STREAM.VIDEO` values `AUTO`, `HDMI1`, `HDMI2`, and
`USB-C`. The operator UI intentionally exposes the three fixed physical inputs and verifies a
selection by querying `STREAM.VIDEO` after switching.

Inputs by model, from the product pages (December 2026): E4200, DuetE-2, E5200 and DuetE-5 have two HDMI and one
USB-C; DuetE5-WP-C and DuetE5-WP-C-BT have one HDMI and one USB-C; the other encoders and wall plates have one HDMI.
`ModelCatalog` holds this. Which `STREAM.VIDEO` values the WP-C models use is assumed, not documented.

The 5-Series API document (3.x, number 25-00186-042) has the same port, frame, `STREAM.HOST` route, `STREAM.VIDEO`
values and `QUERY.VIDEO_TIMING`. It adds `STREAM.HOST_VIDEO`, `_AUDIO` and `_USB` for routing each separately. The
E5200/D5200 manual describes `STREAM.HOST_LINKED`: when FALSE, `STREAM.HOST` alone does not route the picture.

From Visionary's 4-Series release notes (VLite 2.3.169, read 2026-12-19): 2.3.159 adds "Independent Routing
Controls", and 2.3.169 converts to encrypted firmware images, after which a unit must stay on 2.3.169 or later. MV4
multiviewers have API commands for borders, position and moves, but the documents we have do not describe them.

`AUTO` follows `STREAM.VIDEO_PRIORITY` (1-6, the order in which the three inputs are tried). The HDMI loop-out has
its own pair, `VIDEO.HDMI_OUT` and `VIDEO.HDMI_OUT_PRIORITY`, so it does not follow `STREAM.VIDEO`. API 2.x rev 37
lists no key or query for a signal on an input that is not selected: `QUERY.VIDEO_TIMING` takes only `TRUE`, and on
an encoder "Not Available" means no HDMI video. The same document says HTTP GET requires authentication. It states
no such requirement for UDP, and tested 2.3.152 units answer UDP without a password.

## Volatility

API changes are volatile unless explicitly saved. For routing that is exactly what we want,
so route commands never include `SAVE` or `UNIT.SAVE`. `VisionaryCommand.Build` throws if
anything tries to add them.

## Model naming

```
E4100  E4200  E5100  E5200  DuetE-*    encoders
D4100  D4200  D5100  D5200  DuetD-*    decoders
```

Classification is rule-based (`DuetE`/`DuetD` first, then first letter `E`/`D`) rather than a
model lookup table, so hardware released after this was written still classifies. A bare
`Duet` with no role letter returns Unknown on purpose — that hardware can be either.

## Confidence

**Documented and relied upon:** the key/value format, UDP port 8000, the `STREAM.HOST`
routing model, `STREAM.CONNECT`, `QUERY.KEY`, group routing by commanding each decoder,
status and query behaviour, and the identify command. The 5-series uses the same API and
port as the 4-series.

**Partially confirmed on hardware.** On 2026-09-13, the probe successfully queried one E4200
encoder and two D4200 decoders running firmware 2.3.152. Routing encoder `192.168.0.16` to
decoders `192.168.0.18` and `192.168.0.19` was acknowledged by both decoders, and both then
reported `STREAM.HOST=192.168.0.16`. Visual confirmation and broader acceptance testing are
still required.

The simulator in this repository was written from the same documentation as the application,
so it cannot independently validate protocol assumptions — it agrees with them by construction.

**Sensitive query output.** The tested E4200/D4200 firmware includes a `UNIT.PASSWORD` value
in `QUERY.ALL`. The probe currently prints the raw response and the UDP transport can log raw
responses at Debug level. Redact password/credential fields before distributing logs or using
full-query output in a production UI.

**Worth obtaining:** Visionary makes the full API available to qualified system integrators
through their support. The public 4-series specification is enough to build routing, but get
the current package before extending into 5-series configuration territory.

## Network requirements (not our problem, but adjacent)

Visionary recommends IGMP snooping on all switches, an IGMP querier on at least one, jumbo
frames, managed switches, and separate VLANs for AV-over-IP, audio, and control. Published
bandwidth is roughly 200–300 Mbps for 1080p60 and 250–750 Mbps for 2160p30.

This application carries no video — only small control datagrams. So a working control path
and a broken video path are different failures, and the UI is built to make that distinction
visible: a decoder can report the correct `STREAM.HOST` while the display shows nothing, and
that points at multicast, IGMP, switch configuration, HDCP, or EDID — not at the router.

## Sources

- Visionary AV-over-IP products — https://visionary-av.com/products/av-over-ip/
- Visionary FAQ / network recommendations — https://visionary-av.com/faq/
- E5200 / D5200 user manual — https://visionary-av.com/wp-content/uploads/2024/10/VISIONARY-ED5200-UserManual-241023.pdf
- Public 4-series / Duet control protocol specification — https://audiobrains.com/data/visionarysolutions/others/duet_4X00_controiprotcol_2_x.pdf
- Bitfocus Companion module request with 5-series API reference — https://github.com/bitfocus/companion-module-requests/issues/1587
