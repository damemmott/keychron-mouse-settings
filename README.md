# Keychron DPI

A tiny Windows tray app for changing the DPI of a Keychron gaming mouse
(tested on the **Keychron G6 HE UltraLight Wireless Mouse**).

No vendor software, no installer, no runtime to download — one ~70 KB
executable that talks to the mouse directly over USB HID.

![window](docs/screenshot.png)

## Quick start

```powershell
git clone https://github.com/damemmott/keychron-dpi.git
cd keychron-dpi
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1   # needs nothing but Windows
.\dist\KeychronDpi.exe
```

## Features

- **Frosted-glass window**: the panel is translucent and shows a live, blurred,
  darkened snapshot of whatever is behind it (an iOS-style glass look), with
  hairline-outlined controls floating on top. It re-samples every couple of
  seconds while the window is open — and skips the work entirely when nothing
  behind it has moved.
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

## Usage

1. Run `dist\KeychronDpi.exe`. The window opens; the tray icon appears.
2. Drag the slider, type a value, or click a preset. The change is written to
   the mouse after a short debounce (~350 ms) and read back for confirmation.
3. Right-click a preset to save the DPI you are currently using.
4. Close the window to keep it in the tray; use the tray icon (or menu) to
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
| `dist\KeychronDpi.exe` | ~69 KB | the tray app (WinForms, .NET Framework 4.8) |
| `dist\kbd-diag.exe`  | ~62 KB | console diagnostics / manual control |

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

**The glass backdrop** (`Glass` in `src/Ui.cs`) is rendered by hand, because
Windows' own acrylic/mica backdrops only show through windows that draw with
alpha — plain GDI content, which is what WinForms gives you, is painted over
them. Every 2 s while the window is open it:

1. copies the screen rectangle behind the window (`CopyFromScreen`, 44 px of
   margin),
2. replaces the window's own pixels with an edge-extended fill, so the app never
   blurs itself into its own background,
3. runs two separable sliding-window box blurs (radius 13 ≈ a Gaussian),
4. tints it 75 % toward the panel colour and adds a soft top sheen, then
5. installs the result as the form's `BackgroundImage`, which is also what the
   transparent child controls paint themselves against.

Controls draw translucent white fills on top of that, so they pick up whatever
colour is behind them. A sparse ring of 40 pixels around the window is sampled
before any of the heavy work: if it matches the previous sample, the blur is
skipped entirely, which is what keeps the cost near zero when nothing behind the
window is moving. The DPI box is a native edit control and cannot be
transparent, so its background is set to the average colour of the glass
underneath it.

Code lives in `src/`:

| file | contents |
| --- | --- |
| `Hid.cs` | HID enumeration, overlapped read/write, feature reports (P/Invoke) |
| `Keychron.cs` | the mouse protocols (8k / 4k / 1k), model table, DPI read/write |
| `Ui.cs` | theme, glass backdrop, slider, preset buttons, toggle, main window |
| `Program.cs` | tray icon, menu, config, single-instance handling, polling |

`src/Keychron.cs` also carries implementations of Keychron's *4k* and *1k*
protocols so other Keychron mice work unchanged.

## Notes and limitations

- Works over the 2.4 GHz receiver (verified) and should behave the same over
  USB; Bluetooth is not supported by these protocols.
- Only the DPI stage currently active on the mouse is changed; the other four
  stages are left untouched.
- Settings are stored per user in `HKCU\Software\KeychronDpi`
  (`Preset0`–`Preset4`, `WindowX`, `WindowY`).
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
22 cases across four tags (build artifacts, tray lifecycle, HID detection, UI-to-hardware
interaction), driven by a dependency-free PowerShell runner that writes a JUnit report and window
screenshots. The hardware cases skip automatically when no mouse is attached, and GitHub Actions
runs the rest on every push:

```powershell
git clone https://github.com/damemmott/keychron-dpi.git
git clone https://github.com/damemmott/keychron-dpi-test-suite.git
cd keychron-dpi && powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
cd ..\keychron-dpi-test-suite && powershell -NoProfile -ExecutionPolicy Bypass -File .\run-tests.ps1
```
