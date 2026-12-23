## A form's StartUpPosition when its file has no line (2026-10-13, #932)

**The obvious guess, and HexIDE's for as long as it had the property: a missing `StartUpPosition` line means 3,
Windows Default.** That is the value VB6 gives a new form, so it looked like the default. It is not what VB6 reads.
A missing line is 0, Manual. HexIDE's one default had been doing two jobs that VB6 keeps apart: the value a new form
gets, and the meaning of a line that is not there.

**The corpus first.** Of the 20 `.frm` files in VB6's Template tree, read on the oracle machine, 13 have no
`StartUpPosition` line, and all 13 carry explicit `ClientLeft`/`ClientTop`, which is the Manual shape: About Dialog
(2340/1935), Tip of the Day (2370/2400), and the six Menus forms (ClientLeft -9996). Of the other seven, five write 2
(CenterScreen) and two write 3 (Windows Default). The new project's `Template/Projects/Form1.frm` writes
`ClientLeft = 60`, `ClientTop = 348`, `LinkTopic = "Form1"` and `StartUpPosition = 3 'Windows Default` explicitly.

**The probe.** VB6.EXE 6.00.8176, the original release, `/make` (native code), the exe run headless in session 0, where the screen is
15360 x 11520 twips at 15 twips a pixel. A `Sub Main` project with six forms. Each designer block is HexIDE's, byte
for byte, plus the lines below, and each form carries the usual five `Attribute` lines:

| Form | Added to HexIDE's block |
|---|---|
| FA | nothing (what HexIDE wrote) |
| FB | `StartUpPosition = 3 'Windows Default` |
| FC | `StartUpPosition = 0 'Manual` |
| FD | `ClientLeft = 2000` and `ClientTop = 1500`, no `StartUpPosition` |
| FE | FD's two lines, plus `StartUpPosition = 0` |
| FF | `StartUpPosition = 2 'CenterScreen` |

For each form, `Sub Main` reads `o.StartUpPosition` late-bound, which loads it, then Left and Top, then calls `Show`
and `DoEvents` and reads Left, Top, Width and Height. Output, verbatim:

```
Screen 15360 11520 15
FA SUP=0 SUPErr=0 loadL=-60 loadT=-345 ShowErr=0 L=-60 T=-345 W=9720 H=7605
FB SUP=3 SUPErr=0 loadL=1320 loadT=1320 ShowErr=0 L=1320 T=1320 W=9720 H=7605
FC SUP=0 SUPErr=0 loadL=-60 loadT=-345 ShowErr=0 L=-60 T=-345 W=9720 H=7605
FD SUP=0 SUPErr=0 loadL=1935 loadT=1155 ShowErr=0 L=1935 T=1155 W=9720 H=7605
FE SUP=0 SUPErr=0 loadL=1935 loadT=1155 ShowErr=0 L=1935 T=1155 W=9720 H=7605
FF SUP=2 SUPErr=0 loadL=-60 loadT=-345 ShowErr=0 L=2820 T=1950 W=9720 H=7605
```

- **A missing line reads back as 0.** FA equals FC, and FD equals FE.
- **Under Manual, `ClientLeft`/`ClientTop` place the window** (FD). With neither (FA), the client area lands at (0,0)
  and the outer rectangle at (-60,-345), so the caption is above the top of the screen. The -60/-345 frame offset is
  #104's client-to-outer measurement.
- **Under 3 they are ignored**, and the form cascades (FB, at 1320,1320).
- Under 2 the form is placed only when shown (FF): Left and Top read the Manual origin until then.

**Re-run on the console (2026-11-18, #4768).** Session 0 draws no window and has a smaller frame. The six forms were
written again by hand, with the same client size and the same lines added, built with SP6, and run on the guest's
console in the IDE (`/runexit`), p-code and native, and in session 0 again, logging the session id. Every rule above
held. The console's p-code run:

```
Screen 15360 11520 15
FA SUP=0 SUPErr=0 loadL=-120 loadT=-465 ShowErr=0 L=-120 T=-465 W=9840 H=7785
FB SUP=3 SUPErr=0 loadL=1170 loadT=1170 ShowErr=0 L=1170 T=1170 W=9840 H=7785
FC SUP=0 SUPErr=0 loadL=-120 loadT=-465 ShowErr=0 L=-120 T=-465 W=9840 H=7785
FD SUP=0 SUPErr=0 loadL=1875 loadT=1035 ShowErr=0 L=1875 T=1035 W=9840 H=7785
FE SUP=0 SUPErr=0 loadL=1875 loadT=1035 ShowErr=0 L=1875 T=1035 W=9840 H=7785
FF SUP=2 SUPErr=0 loadL=-120 loadT=-465 ShowErr=0 L=2760 T=1860 W=9840 H=7785
```

- **The frame offset is -120/-465 on the console,** 8 and 31 pixels, against session 0's -60/-345. The outer size
  grows with it: 9840 × 7785 against 9720 × 7605.
- **Windows Default's cascade is no fixed place.** FB came out at 1170, 1560 and 1950 in the console's p-code, native
  and IDE runs, one after another, and at 660 in this probe's session-0 run, where the first probe above logged 1320.
  Reasoned, not checked: Windows gives each new window the next step of its own cascade.
- **CenterScreen still places the form only when shown,** at (15360 − 9840) / 2 = 2760, and 1860 down: 1867.5, to whole
  pixels.

So a form HexIDE created before this, once given the `Attribute` block it also lacked (#516), was opened by VB6 at
the screen's origin, caption off the top, because HexIDE wrote no line and meant 3. The reverse went wrong too: VB6 writes no line for a Manual form, which HexIDE ran
centred and showed as "3 - Windows Default" in the grid. That half is from reading the code, not run.

**In HexIDE (#932):** the property's default is 0, Manual, so a form with no line reads and runs as VB6 reads it, and is
written back with no line. A form HexIDE creates (Add Form, the Project Explorer's Add Form, a new Standard EXE) is
given `StartUpPosition = 3` explicitly, which the writer then emits as VB6 does. A new UserControl or PropertyPage is
not: no VB6-authored `.ctl` or `.pag` in the corpus carries the line, and whether vb6.exe refuses one there is not
measured. Forms HexIDE saved earlier, with no line, now read as Manual, which is what VB6 already did with them. Not
reproduced: Windows Default's cascade, which HexIDE still runs as CenterScreen (`VBStartupPosition.ToAvalonia`).

## A saved StartUpPosition out of range, and a client size under one pixel (2026-12-22, #7622, #7645, SP6)

**The question.** #7622 made HexIDE refuse a form whose saved `StartUpPosition` is outside 0 to 3, and #7645 asks the
same for a value the enum reader can't type, such as `2147483648` or `99.0`. Neither had measured what VB6 does with
such a file. #7622's review also found that HexIDE fails with an internal error on a negative `ClientWidth`, and VB6's
answer to that wasn't measured either.

**The probe.** One `Sub Main` project per saved value, built with SP6's `/make` as native code and as p-code in the
Win10 oracle guest, and run there in session 0, where the screen is 15360 × 11520 twips at 15 twips a pixel. Each held
one form, `Form1`, saved with `ClientLeft = 9000`, `ClientTop = 6000`, `ClientWidth = 4000`, `ClientHeight = 3000` and
the `StartUpPosition` below, except where a row names another client size. `Sub Main` loads `Form1` and logs its Left,
Top, Width and Height, then shows it, calls `DoEvents` and logs them again. Native code and p-code gave the same answer
in every row, measured between 03:58Z and 04:10Z.

| `StartUpPosition` saved as | `/make` | `Form1.log` |
|---|---|---|
| `0`, `2` or `3` | built and ran | none |
| `4`, `99` or `255` | failed: "Errors during load", "'Form1.frm' could not be loaded" | `Line 2: Property StartUpPosition in Form1 could not be set.` |
| `256`, `-1`, `2147483648`, `99.0` or `2.0` | failed in the same way | `Line 11: Property StartUpPosition in Form1 had an invalid value.` |

Line 2 is the form's `Begin VB.Form Form1` line, and line 11 is the `StartUpPosition` line.

Every client size below built and ran, with no log and no error. These are the values after Show, with
`StartUpPosition = 0` unless the row says CenterScreen:

| Saved client size | Left | Top | Width | Height |
|---|---|---|---|---|
| 4000 × 3000 | 8940 | 5655 | 4125 | 3405 |
| 4000 × 3000, CenterScreen | 5610 | 4050 | 4125 | 3405 |
| width 2000, 1000, 500, 120 or 15 | 8940 | 5655 | 2115, 1125, 615, 240 or 135 | 3405 |
| height 500, 120 or 15 | 8940 | 5655 | 4125 | 900, 525 or 420 |
| width 1, 0 or -100, or height 0 or -100 | 0 | 0 | 4800 | 3600 |
| width -100, CenterScreen | 5280 | 3960 | 4800 | 3600 |

Before Show, both CenterScreen rows read the Manual place, as the first section found: 8940, 5655 and 0, 0.

**What it shows.**
- **VB6 refuses a `StartUpPosition` outside 0 to 3.** `/make` failed to load the form for every such value tried: above
  3, negative, beyond a Long, and with a decimal point, `2.0` included.
- **There are two messages, split at 255.** 4 to 255 were reported as "could not be set", against the form's `Begin`
  line. 256 and above, negative values and decimals were reported as "had an invalid value", against the property's own
  line. Reasoned, not checked: VB6 reads the line as a Byte, and the property then refuses what's outside 0 to 3.
- **A client width or height under one pixel discards the whole saved rectangle.** The form opened at 4800 × 3600 twips
  at (0, 0), with `ClientLeft` and `ClientTop` ignored, and nothing was raised. CenterScreen still centred that size at
  Show. 15 twips, one pixel, kept the rectangle, with a window 135 twips wide. Widths from 2 to 14 twips weren't tried.
- **4800 × 3600 is the outer size of the default client area** that a form with no `ClientWidth` or `ClientHeight` line
  got in the IDE (#6147): 4560 × 3015 at 120, 465 inside the console's frame. Reasoned from the two measurements, not
  checked in one run.

**What it overturned.** The obvious guesses for a client width of 0 or less were a zero-width window, as HexIDE opens,
or an error, as HexIDE raises for a negative one. VB6 does neither: it opens its default form. A number reader would
also take `2.0` as 2, but VB6 refuses it.

**In HexIDE** (main `e1b5e1a09`, `HexIDE.Standalone --headless`, run by hexide-docs at 04:00Z):
- **`2147483648`, `99.0` and `2.0` are refused at load, with VB6's own text:** "Property StartUpPosition in Form1 had an
  invalid value." #7645's review found that the IDE's own run gives Manual for the first two instead.
- **`-1`, `4`, `99`, `255` and `256` are refused before the form's code runs,** as #7622 built: "Form1.StartUpPosition =
  99 isn't a value VB6 saves (0 to 3)."
- **A client width or height of 0 or 1 twip loads the form at its saved place with an empty client area, and a negative
  one fails with an internal `ArgumentException`.** VB6 opens its default form in both cases: #7675.

## A client size that rounds to no pixels, in every frame, beside outer lines, and on an MDI form, a UserControl and a PropertyPage (2026-12-22, #7783, `/make`, native and p-code, and `/runexit`, SP6)

**The question.** The section above found that a client width of 1 twip or less, or a height of 0 or less, opens VB6's
default form. It tried one frame, and no width from 2 to 14 twips. Where does the rule start, and does it hold for other
forms and other designers?

**The probe** (hexide-docs). As for [the outer-line
forms](a-size-line-left-out-controls-on-a-pixel-form-and-a-form-with-outer-lines.md#the-outer-line-form-run-in-the-ide-and-as-a-made-exe-every-frame-a-menu-missing-lines-bounds-scales-and-mdi-children-2026-12-22-6736-make-native-and-p-code-and-runexit-sp6):
built and run on the guest's console, as native code, as p-code and in the IDE. "EXE" means both made builds. Each form
had `ClientLeft = 9000`, `ClientTop = 6000` and `StartUpPosition = 0`.

**A sizable form with a caption:**

| Client size | The form |
|---|---|
| width 1, 1.4, 1.5, 2 or 7, with height 3000 | the default: window 0, 0, 4800, 3600 |
| height 0, 0.4, 0.6, 1, 2 or 7, with width 4000 | the default |
| width -1 or -30000, height -1 | the default |
| 2 by 1 | the default |
| height 8, 14 or 15, with width 4000 | at its saved place, with a client 15 twips high |
| width 8, 14 or 15, with height 3000 | at its saved place, 15 twips wide or widened by Windows |

- **The line is half a pixel, for the width and the height alike.** 7 twips is 0.47 of a pixel and gave the default
  form. 8 is 0.53, and kept the saved place.
- **A one-pixel client's width varied.** The same row gave 15 in one build and 1800 in another, and 390 turned up too.
  Reasoned: Windows' minimum window width, applied at different times. The height never varied.

**The other frames,** for -100 by 3000, 4000 by -100, 0 by 3000, 4000 by 0 and 1 by 3000, which agreed in every frame:

| The form | IDE: window | IDE: client | EXE: window | EXE: client |
|---|---|---|---|---|
| `BorderStyle = 0` | 0, 0, 4800, 3600 | 0, 0, 4800, 3600 | 120, 465, 4560, 3015 | 120, 465, 4560, 3015 |
| `BorderStyle = 1` | 0, 0, 4800, 3600 | 45, 390, 4710, 3165 | 75, 75, 4650, 3450 | 120, 465, 4560, 3015 |
| `BorderStyle = 3` | 0, 0, 4800, 3600 | 45, 390, 4710, 3165 | 75, 75, 4650, 3450 | 120, 465, 4560, 3015 |
| `BorderStyle = 4` | 0, 0, 4800, 3600 | 45, 390, 4710, 3165 | 75, 75, 4650, 3450 | 120, 465, 4560, 3015 |
| `BorderStyle = 5` | 0, 0, 4800, 3600 | 120, 465, 4560, 3015 | 0, 0, 4800, 3600 | 120, 465, 4560, 3015 |
| a menu | 0, -300, 4800, 3900 | 120, 465, 4560, 3015 | 0, -300, 4800, 3900 | 120, 465, 4560, 3015 |
| no caption, `ControlBox = 0` | 0, 0, 4800, 3600 | 120, 120, 4560, 3360 | 0, 345, 4800, 3255 | 120, 465, 4560, 3015 |
| no caption | 0, 0, 4800, 3600 | 120, 465, 4560, 3015 | 0, 0, 4800, 3600 | 120, 465, 4560, 3015 |

- **In the IDE the default is always a window of 4800 by 3600 at 0, 0,** with the form's own frame taken off. A menu
  adds its 300 twips above.
- **In an EXE it's always a client of 4560 by 3015 at 120, 465,** with the form's own frame added. That's the same split
  as for the outer lines.
- **8 by 3000 kept the saved place** in every frame.

**Beside other lines:**

| The form | Result |
|---|---|
| `Left = 1200`, `Top = 1200`, `Width = 8000`, `Height = 5000`, with `ClientWidth = -100`, or `ClientHeight = -100`, alone or beside a good one | the outer lines' size: window 1200, 1200, 7995, 4995 |
| `ScaleMode = 3`, `ClientWidth = -100` | the default form |
| `ClientWidth = -100` with no `ClientHeight`, and the reverse | the default form |

So a bad client size beside outer lines isn't the end: both good client lines beat the outer lines, and a bad one hands
the size to them.

**Other designers:**

| Designer | Client -100 by 3000, 4000 by -100, 0 by 3000 or 4000 by 0 |
|---|---|
| an MDI form | the default: window 0, 0, 4800, 3600 |
| a UserControl, made EXE only | starts at 4560 by 3015 in `Initialize`, then takes the size its form gives it. A placed instance with no size lines is 3000 by 1125, as with a good client size |
| a PropertyPage, -100 by 3000 | builds, with nothing logged |

**Not measured:** a UserControl in the IDE, where `/runexit` waited on something and never ran the project; a
PropertyPage on screen; exactly half a pixel, 7.5 twips.
