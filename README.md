# Keychron Mouse Settings

A tiny Windows tray app for changing the DPI of a Keychron gaming mouse
(tested on the **Keychron G6 HE UltraLight Wireless Mouse**) — plus macros,
profiles and a battery readout.

No vendor software, no installer, no runtime to download — one ~90 KB
executable that talks to the mouse directly over USB HID.

![window](docs/screenshot.png)

## Quick start

Grab `KeychronDpi.exe` from the [latest release](../../releases/latest) and run it,
or build it yourself — nothing but Windows is needed:

```powershell
git clone https://github.com/damemmott/keychron-mouse-settings.git
cd keychron-mouse-settings
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1   # needs nothing but Windows
.\dist\KeychronDpi.exe
```

## Features

- **Two tabs**: the DPI controls you already had, plus a **Macros** tab.
- **Macros**: build a sequence of key presses, mouse clicks and delays, either
  by **recording** what you type (Esc stops, nothing leaks to the focused app)
  or by adding steps one at a time. Name it, then **assign it to a mouse
  button** — Middle, Back or Forward. The button plays the macro while the app
  runs (in the tray is fine) and behaves normally when it is not running.
- **Profiles**: a profile is a named set of macros *and* DPI presets. Create,
  rename or switch profiles from the dropdown; switching loads that profile's
  presets into the slider, the buttons and the registry.
- **Slider** across the mouse's full range (50–40,000 in steps of 50 for the G6 HE),
  committed when you let go of the handle.
- **Type an exact DPI** into the big number box and press Enter (or click away).
  Clicking the box selects the current value so typing replaces it.
- **Preset buttons**: 400 / 800 / 1600 / 3200 / 6400 by default.
  Click to apply; **right-click a preset to store the current DPI into it**.
  Presets are remembered in the registry (`HKCU\Software\KeychronDpi`).
- **Battery**: the mouse's battery level is read from the receiver every few
  seconds — even while the window is hidden — and shown as a pill in the title
  bar (green ≥ 30 %, amber ≤ 30 %, red ≤ 15 %, blue while charging, grey when
  the mouse is asleep). Hover it for a detail tip. **Hovering the tray icon**
  shows `Keychron DPI - <dpi> DPI - <battery> %`.
- **System tray**: closing the window hides it instead of exiting, so it can be
  summoned again with a single click on the tray icon (or by launching the exe
  again — the second copy just re-opens the first one).
- **Tray menu**: open, the five presets (apply without opening the window),
  *Start with Windows*, and Exit.
- **Start with Windows** toggle writes the usual `HKCU\...\Run` entry
  (`--tray` starts it hidden, straight to the icon).
- Status line shows the model, connection (2.4 GHz / USB) and active stage,
  with the **battery pill** beside it; both refresh every few seconds while the
  window is open (the tray tooltip stays fresh even when it is hidden).
- DPI-aware window that reattaches itself if the receiver is unplugged and
  plugged back in.

![macros](docs/macros.png)

## Usage

1. Run `dist\KeychronDpi.exe`. The window opens; the tray icon appears.
2. Drag the slider, type a value, or click a preset. The change is written to
   the mouse after a short debounce (~350 ms) and read back for confirmation.
3. Right-click a preset to save the DPI you are currently using.
4. On the **Macros** tab: **New** to create a macro, **● Record** then type the
   keys (Esc stops), or **+ 100 ms** / **Left click** to add steps by hand.
   Pick a button in **Assign to** and press **Assign** to bind it.
5. Close the window to keep it in the tray; use the tray icon (or menu) to
   bring it back. Use **Exit** in the tray menu to quit for real.

## Building

Requires nothing but the C# compiler that ships with Windows
(.NET Framework 4.x, `csc.exe`).

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

This regenerates `app.ico` and produces:

| file | size | purpose |
| --- | --- | --- |
| `dist\KeychronDpi.exe` | ~89 KB | the tray app (WinForms, .NET Framework 4.8) |
| `dist\kbd-diag.exe`  | ~82 KB | console diagnostics / manual control |

`kbd-diag.exe` prints the detected model, range, step, stage and battery, and
can set the DPI by hand:

```powershell
.\dist\kbd-diag.exe            # read current state (model, DPI, battery, stage)
.\dist\kbd-diag.exe --set 1600 # apply a DPI
.\dist\kbd-diag.exe --verbose  # dump the raw protocol replies
```

## How it works

The app talks to the mouse's HID interface directly (vendor 0x3434). The
G6 HE receiver enumerates as a "TurboLink 8K" device using Keychron's
*8k* protocol: command report `0xB3` / answer `0xB4`, settings report `0xB5` /
answer `0xB6` on usage page `0xFFC1`.

- The model, range and step come from the pairing query (`0xB5 0x03`).
- The battery percentage and charging flag come from the status reply
  (`0xB3 0x06`, byte 19: `percent | 0x80` while charging), which is polled
  every 3 seconds — including while the window is hidden, so the tray tooltip
  always has a current reading.
- The DPI is **written** with command `0x48` (the X/Y stage block) on report
  `0xB3`. Command `0x40` on `0xB5` is rejected by this firmware (ACK code 7).
- The DPI is **read back** with command `0x49`, which returns all five stages
  plus the active stage; the status report's stage data is stale, so `0x49` is
  authoritative.

**Macros and profiles** are stored in JSON at
`%APPDATA%\KeychronDpi\profiles.json` (`src/Profiles.cs`). A profile holds its
own DPI presets, its macro list and its button assignments; the active
profile's presets are mirrored into `HKCU\Software\KeychronDpi` so the tray
menu, older builds and the test suite all see them where they always have.
The registry also wins on startup, which is what keeps an external edit (or a
test teardown) from being overwritten by a stale copy.

Macros run in the app, not in the mouse — Keychron's on-board macro protocol is
undocumented, so this stays honest about what it does (`src/MacroEngine.cs`):

- a **low-level mouse hook** watches Middle / Back / Forward and, when one of
  them has a macro assigned, plays it and swallows the button; unassigned
  buttons pass straight through, so the mouse behaves normally;
- a **low-level keyboard hook** is installed only while recording: it captures
  key down/up pairs, swallows them so nothing types into the focused window,
  and stops on Esc (Esc is not recorded);
- playback runs on a worker thread with `keybd_event` / `mouse_event`, stamped
  with a marker so a recording session can never capture its own playback.

Code lives in `src/`:

| file | contents |
| --- | --- |
| `Hid.cs` | HID enumeration, overlapped read/write, feature reports (P/Invoke) |
| `Keychron.cs` | the mouse protocols (8k / 4k / 1k), model table, DPI read/write |
| `Profiles.cs` | profile / macro model and the JSON store, registry migration |
| `MacroEngine.cs` | mouse + keyboard hooks, macro recording and playback |
| `Ui.cs` | theme, tab bar, slider, preset buttons, macro page, main window |
| `Program.cs` | tray icon, menu, config, single-instance handling, polling |

`src/Keychron.cs` also carries implementations of Keychron's *4k* and *1k*
protocols so other Keychron mice work unchanged.

## Notes and limitations

- Works over the 2.4 GHz receiver (verified) and should behave the same over
  USB; Bluetooth is not supported by these protocols.
- Only the DPI stage currently active on the mouse is changed; the other four
  stages are left untouched.
- Macros play **while this app is running** (the tray counts as running); they
  are not written to the mouse, because Keychron's on-board macro protocol is
  undocumented. With the app closed the buttons behave normally.
- Settings are stored per user in `HKCU\Software\KeychronDpi`
  (`Preset0`–`Preset4`, `WindowX`, `WindowY`) and profiles/macros in
  `%APPDATA%\KeychronDpi\profiles.json`.
- The mouse must be on (receiver plugged in). If it sleeps, the window shows
  "Mouse not found" and retries automatically.

## Verified on

Windows 11 (26300), Keychron G6 HE receiver `3434:d05a`, firmware protocol v6:
preset clicks, typed entry, slider drag, right-click preset save, tray
hide/re-open, single-instance re-launch and the startup toggle were all
exercised end to end against the real mouse (`tools\finaltest.ps1`).

## Testing

An automated sanity suite lives in
**[`damemmott/keychron-dpi-test-suite`](https://github.com/damemmott/keychron-dpi-test-suite)** —
25 cases across four tags (build artifacts, tray lifecycle, HID detection, UI-to-hardware
interaction), driven by a dependency-free PowerShell runner that writes a JUnit report and window
screenshots. The hardware cases skip automatically when no mouse is attached, and GitHub Actions
runs the rest on every push:

```powershell
git clone https://github.com/damemmott/keychron-mouse-settings.git
git clone https://github.com/damemmott/keychron-dpi-test-suite.git
cd keychron-mouse-settings && powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
cd ..\keychron-dpi-test-suite && powershell -NoProfile -ExecutionPolicy Bypass -File .\run-tests.ps1
```
