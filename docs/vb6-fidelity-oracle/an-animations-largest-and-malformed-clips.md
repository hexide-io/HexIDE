## An Animation's largest and malformed clips (2026-12-07, #6471, SP6)

**An Animation's `Open` neither decodes a clip's frames nor checks them.** It opened every clip below, with no error, in
20 ms or less: frames up to 46000 by 46000 pixels, a million frames, and chunks that run past the frame or are too
short. `Play` raised nothing either. The process's memory didn't grow with the frame's size or the number of frames.

#6471 asked how large a clip VB6 plays, so that a limit on HexIDE's decoding refuses nothing VB6 accepts. It found none.

**The probe.**
- **The software:** VB6.EXE 6.00.9782 (SP6) with MSCOMCT2.OCX, on the Win10-D clone of the oracle VM.
- **The form:** Form1 holding Animation1, a block of 2400 by 1200 twips with only its position, extents and `_Version`,
  as `in-box-controls-the-animation.md` has it.
- **The program:** a Sub Main that shows the form, then, under `On Error Resume Next`:
  - runs `Animation1.Open` on the clip its command line names, and records `Err.Number` and how long `Open` took by
    `Timer`;
  - runs `Animation1.Play 1` and records `Err.Number`;
  - runs `DoEvents` for 4 seconds, then writes both errors to a file and unloads the form.
- **How it was run:** one process per clip, started on the guest's console by a scheduled task, so the form was shown.
  - A screenshot taken during one run showed the form, with that clip's first frame drawn: a 32-pixel run of one
    colour.
  - From outside the process, every 50 ms: its peak commit (`PeakPagedMemorySize64`) and its peak address space
    (`PeakVirtualMemorySize64`).
- **The builds:** `/make` as native code for every row, and as p-code for five of them. The p-code rows matched.
- **The clips:** RLE8 AVIs written for the probe, with a 256-colour palette, an `idx1` index and no sound. Each frame's
  chunk is the smallest that says what the row describes. So a file is a few kilobytes, however large its frames are.

**Frame size and frame count:**

| Clip | File | Open | Play | Peak commit | Peak address space |
|---|---|---|---|---|---|
| 32 × 32, 4 frames, each an end of bitmap (`00 01`) | 1,360 B | 0, 0.016 s or less | 0 | 3 MB | 84 MB |
| 1000 × 1000, 2 frames | 1,308 B | 0 | 0 | 2 MB | 84 MB |
| 8000 × 8000, 16000 × 16000, 23000 × 23000 and 32000 × 32000, 2 frames each | 1,308 B | 0 | 0 | 2 to 3 MB | 84 MB |
| **46000 × 46000**, 2 frames | 1,308 B | **0** | **0** | 3 MB | 84 MB |
| 32 × 32, **1,000,000 frames**, each an end of bitmap | 26.0 MB | **0**, in 0.003 to 0.018 s | 0 | 3 MB | 109 MB |
| 32 × 32, **1,000,000 empty chunks** | 24.0 MB | **0**, in 0.003 s | 0 | 3 MB | 107 MB |

**Malformed chunks**, 32 × 32, 2 frames, both chunks the same:

| The chunk | Open | Play |
|---|---|---|
| a run of 64 pixels in a 32-pixel row (`40 01`) | 0 | 0 |
| a delta to (200, 200) (`00 02 C8 C8 00 01`) | 0 | 0 |
| an uncompressed 8-bit frame of one byte, where a whole frame is 1,024 | 0 | 0 |
| for comparison, a well-formed frame: two runs of 32 pixels (`20 05 00 01 20 06 00 01`) | 0 | 0 |

**What it shows:**
- **`Open` reads no frame.** A 46000 × 46000 frame at 8 bits needs 2.1 GB, more than a 32-bit process's 2 GB of address
  space. It opened, and the address space didn't move from 84 MB.
- **The file is mapped, not read.** A million-frame clip, 24 or 26 MB, added 23 to 25 MB of address space and no
  commit.
- **No frame size or frame count measured here is refused,** at `Open` or at `Play`.
- **A malformed chunk raises nothing,** at `Open` or `Play`.

**Not measured:**
- What a malformed chunk draws.
- Whether a frame larger than the screen is drawn at all, and how long drawing one takes.
- Clips larger than these, and 64-bit Windows' other limits.
- The same rows run in session 0, with no window shown, gave the same errors. They're not a substitute for the console
  rows: there the control never had a window to draw in.
