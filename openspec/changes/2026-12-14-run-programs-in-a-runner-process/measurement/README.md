# Measurements for the runner design

Taken on 2026-12-14 on Windows, with other work running, with the desktop at 150% scaling (144 DPI),
at `01e6fc9a1` (v0.10.0). Every number here is quoted in `design.md`.

## The runners

Published as `publish.yml` publishes the win-x64 runner, once per architecture:

```sh
cd IDE
dotnet publish HexIDE.Standalone -f net11.0 -c Release -r win-x86 -o <out>/standalone
dotnet publish HexIDE.Standalone -f net11.0 -c Release -r win-x64 -o <out>/standalone-x64
```

| Runner | `file` says | Size |
|---|---|---|
| win-x86 | `PE32 executable for MS Windows 6.00 (GUI), Intel i386` | 115,824,651 bytes |
| win-x64 | `PE32+ executable for MS Windows 6.00 (GUI), x86-64` | 122,837,003 bytes |

The x86 runner isn't large-address-aware: its PE characteristics read `0x0102`, without `0x0020`.

## Drawing at x86

`capture.ps1 -Runner <exe> -Project <vbp> -OutDir <dir>` starts the runner on a project, waits for its first visible
window, and reports whether the process is under WoW64, its working set, and each window's size and DPI. It captures each
window with `PrintWindow(hwnd, hdc, PW_RENDERFULLCONTENT)`, per-monitor DPI-aware, so sizes and pixels are physical.

`compare.ps1 -A <png> -B <png>` counts the pixels that differ. `one-pixel.ps1` makes a copy with one pixel inverted, for a
positive control.

| Project | Runner | WoW64 | Working set | Window | Pixels differing from x64 |
|---|---|---|---|---|---|
| `demo/battleship-forms` ("New game") | x86 | True | 175 MB | 418 × 272 px, DPI 144 | 0 of 113,696 |
| `demo/battleship-forms` | x64 | False | 229 MB | 418 × 272 px, DPI 144 | |
| `demo/notepad-forms` ("Untitled - Notepad") | x86 | True | 181 MB | 682 × 536 px, DPI 144 | 0 of 365,552 |
| `demo/notepad-forms` | x64 | False | 219 MB | 682 × 536 px, DPI 144 | |
| positive control: the x86 battleship capture with one pixel inverted | | | | | 1 of 113,696 |

`demo/neon-aurora` declares `midiOutOpen` and stops at once in both runners, with the same compile-error box:
"Sub or Function not defined (midiOutOpen)". That's #6383 in this repository's own demo.

A first capture, taken without DPI awareness, read the windows at two-thirds of their size and cropped them. That was the
capturing script, not the runner.

## Start-up

From `Process.Start` to the first visible window of the runner's process, polled every 100 ms:

| Project | x86 | x64 |
|---|---|---|
| `demo/notepad-forms` | 8.7, 7.8, 7.8 s | 10.1, 7.9, 7.7 s |
| one empty form | not measured | 1.8, 2.4, 2.9 s |
| `--check` on `notepad-forms` (no window, no code parsed) | 0.61, 0.38 s | 0.27, 0.26 s |

A cold parse of `frmNotepad`'s 344 lines of code by the interpreter, in a test process, took 2,474 ms, and the next two
parses 735 and 655 ms. Filed as #6997.

## The x86 CI leg

The advisory job `runtime (windows-x86, advisory)` (#6806) on `6b4673f72`, run 49196247150:

| Suite | Total | Passed | Failed | Skipped |
|---|---:|---:|---:|---:|
| `HexIDE.Runtime.Tests` | 16,258 | 16,193 | 0 | 65 |
| `HexIDE.Runtime.Integration.Tests` | 8,427 | 8,419 | 0 | 8 |

`HexIDE.Runtime.Integration.Tests` draws with Skia for real: `UseHeadlessDrawing = false`
(`IDE/HexIDE.Runtime.Integration.Tests/TestApp.cs:52`).
