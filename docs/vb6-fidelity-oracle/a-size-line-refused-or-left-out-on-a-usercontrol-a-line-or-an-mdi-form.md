## A size line refused, or left out on a UserControl, a Line or an MDI form (2026-12-22, #6229, IDE and `/make`, native and p-code, SP6)

**Asked because** #6229 lists these shapes as not measured: a single refused size line, such as `Height = 1,5`; a
Line; controls on a UserControl; a UserControl itself; and an MDI form, its own size lines and its controls'.

**The probes.** VB6 SP6 (VB6.EXE 6.00.9782), in the Win10 oracle guest at 96 dpi, 15 twips a pixel. The guest's
culture was en-GB.
- **`/make` probes** za6229, zd6229, zf6229, zb6229 and zc6229 were built as native code and as p-code, and each
  run in the guest's console session. `Sub Main` loaded the form and logged sizes, showed it and logged them again.
  **Native code and p-code logged the same lines** in each.
- **IDE probes** r1 to r4 opened za6229's form in a fresh vb6.exe, driven with keys. Message boxes were read as
  text, and the saved files were read back.

### A refused size line

za6229's twips form held three refused lines, on controls on the form itself:

| Control | Refused line |
|---|---|
| List1, a ListBox | `Height = 1,5` |
| Text1, a TextBox | `Width = abc` |
| Command1, a CommandButton | `Height = 1,5` |

**`/make` refused the whole build,** native and p-code alike:

```
Errors during load. Refer to '<case folder>\Form1.log' for details
'<case folder>\Form1.frm' could not be loaded.
Build of 'za6229.exe' failed.
```

`Form1.log` named each refused line by its line number in the file:

```
Line 13: Property Height in List1 had an invalid value.
Line 25: Property Width in Text1 had an invalid value.
Line 29: Property Height in Command1 had an invalid value.
```

**In the IDE:**
- **The project opened with no message.** The box came when Shift+F7 opened the form's designer: "Errors during
  load. Refer to '…\Form1.log' for details", with OK and Help.
- **After OK, Ctrl+S opened Save File As,** named `Form1`, and `Form1.frm` was left as it was, refused lines and all.
- **Saved as `Saved.frm`** in the project's folder, the form held the values below, with its other lines as read:

| Control | Refused line | Saved |
|---|---|---|
| List1 | `Height = 1,5` | `Height = 450` |
| Text1 | `Width = abc` | `Width = 1200` |
| Command1 | `Height = 1,5` | `Height = 480` |

**What it says.**
- **These three are the values the same controls take with the line left out**
  ([the 2026-12-09 rows](a-size-line-left-out-controls-on-a-pixel-form-and-a-form-with-outer-lines.md#a-size-line-left-out-controls-on-a-pixel-form-and-on-a-form-with-outer-lines-2026-12-09-6229-ide-sp6)).
  That's the rule #4317 measured for a CommandButton's `Height` and a form's `ClientHeight`
  ([the 2026-12-02 rows](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#an-unreadable-line-before-a-readable-one-or-no-readable-line-in-the-ide-and-true-false-nan-and-infinity-by-type-2026-12-02-4317-ide-and-make-sp6)),
  now seen on a ListBox's `Height` and a TextBox's `Width` too. The ListBox's 450 is its missing-line value, not a
  height snapped to whole rows.
- **`1,5` is refused in this guest's en-GB culture.** Another probe in the same sitting, recorded with #7644, found
  that VB6 built under de-DE reads a comma as the decimal point in a `.frm`, as well as a period. So the two `1,5`
  rows are en-GB's answer, and `Width = abc` is the row that doesn't depend on the locale.

### A Line with no `X2` or `Y2` line, controls on a UserControl, and a UserControl with no size lines

zd6229 is za6229's form without its three refused lines, and zf6229 a second form of UserControls. Each row read the
same at load and once shown.

| Line | Its lines | Read as `X1,Y1 to X2,Y2` |
|---|---|---|
| Line1 | `X1 = 120`, `Y1 = 1800`, no `X2` or `Y2` | 120,1800 to 0,0 |
| Line2 | `X1 = 120`, `X2 = 2000`, `Y1 = 2100`, no `Y2` | 120,2100 to 2000,0 |

**Controls on the UserControls,** each with its size lines left out, but for the ListBox's `Width`. UserControl1's
`.ctl` has its Client and Scale lines at 3600 × 2400, and UserControl2's has none.

| Control | On | Width × Height |
|---|---|---|
| ListBox, `Width = 1215` | UserControl1 | 1215 × 450 |
| TextBox | UserControl1 | 1200 × 480 |
| ComboBox, `Style = 2` | UserControl1 | 1200 × 315 |
| CommandButton | UserControl1 | 1200 × 480 |
| Label | UserControl2, in each of UC2, UC and UB below | 1200 × 480 |

**The UserControls on the form.** UserControl2's `.ctl` has no Client or Scale lines, and holds one Label.

| Instance | Its `.ctl` | Its size lines on the form | Width × Height | ScaleWidth × ScaleHeight inside |
|---|---|---|---|---|
| UC1 | UserControl1 | `Width = 3600`, `Height = 2400`, `_ExtentX = 6350`, `_ExtentY = 4233` | 3600 × 2400 | 3600 × 2400 |
| UA | UserControl1 | none | **3000 × 1125** | 3000 × 1125 |
| UC2 | UserControl2 | none | **3000 × 1125** | 3000 × 1125 |
| UC | UserControl2 | `_ExtentX = 3528`, `_ExtentY = 1764` only | **3000 × 1125** | 3000 × 1125 |
| UB | UserControl2 | `Width = 2000`, `Height = 1000`, `_ExtentX = 3528`, `_ExtentY = 1764` | 2000 × 1000 | 1995 × 1005 |
| UD | UserControl1 | `Width = 2000`, `Height = 1000` only | 2000 × 1000 | 1995 × 1005 |

**What it says.**
- **A Line's missing `X2` or `Y2` read 0.** (scope: the rows above)
- **Controls on a UserControl took the twips form's values** for their missing lines: 450 for the ListBox's
  `Height`, 315 for the Dropdown List's, and 1200 × 480 for the others.
- **An instance with no `Width` or `Height` line read 3000 × 1125,** 200 × 75 pixels, whether its `.ctl` had Client
  lines or not, and whether the form gave it extents or not. (discriminating: UA, UC; rules out the `.ctl`'s own
  client size, and the extents, as where a missing size comes from)
- **Given `Width` and `Height`, an instance took them,** with extents or without. Its scale inside was that size in
  whole pixels: 2000 is 133.3 pixels and 1995 is 133, and 1000 is 66.7 and 1005 is 67.
- **What resisted explanation:** where 200 × 75 pixels comes from. It matches no other default on these pages.
  (no rule fits)

### An MDI form's aligned PictureBoxes with a size line left out, and an MDI form with no Client lines

**zb6229's MDIForm1** had `ClientWidth = 6000` and `ClientHeight = 4200`, and three aligned PictureBoxes:

| PictureBox | `Align` | Its size lines | At load | Once shown |
|---|---|---|---|---|
| PTop | Top | `Width = 6000`, no `Height` | 6015 × 480 | 6000 × 480 |
| PLeft | Left | `Height = 3000`, no `Width` | 1200 × 3255 | 1200 × 3240 |
| PBottom | Bottom | none | 6015 × 480 | 6000 × 480 |

MDIForm1 read 6240 × 4785 outside, with `ScaleWidth` 4740 and `ScaleHeight` 3180, at load and once shown.

**zc6229's MDIForm1** had `ClientLeft = 60` and `ClientTop = 345` but no `ClientWidth` or `ClientHeight` line, and
one top PictureBox saved at `Width = 6000` and `Height = 600`.
- MDIForm1 read 4920 × 3780 outside, with `ScaleWidth` 4620 and `ScaleHeight` 2535, at load and once shown.
- The PictureBox read 4695 × 600 at load and 4680 × 600 once shown.

**What it says.**
- **An aligned PictureBox's missing size line took the twips form's value for the side it keeps:** 480 for the
  height of a top or bottom box, and 1200 for the width of a left one. The side along the form's edge followed the
  MDI form: PLeft, saved at `Height = 3000`, read 3240 once shown, the 4200 less the two 480 boxes.
- **At load, each box was one pixel longer along its edge than once shown:** 6015 against 6000, 3255 against 3240,
  and 4695 against 4680. (no rule fits)
- **zc6229's MDI form ran with a client area of 4680 × 3195.** The top box once shown is 4680 wide, and 2535 +
  600 + 60 is 3195. The 60 is most likely the MDI client area's border, 2 pixels a side, as in zb6229, where
  6000 − 1200 − 60 is the 4740 read.
  Outside, 4920 × 3780 is that client area and 240 by 585 of frame, the same frame as zb6229's 6240 × 4785 around
  6000 × 4200.
- **What resisted explanation:** an ordinary form with no `ClientWidth` line, opened and saved in the IDE, saved
  4560 × 3015 for a sizable form with a title bar and no menu
  ([the 2026-12-03 rows](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-control-or-a-form-with-a-size-line-left-out-2026-12-03-6152-and-6147-ide-sp6)).
  This MDI form, run from a `/make` build, took 4680 × 3195. The two differ both in the root and in IDE against run,
  and these rows don't separate them. (no rule fits)

**Not measured:**
- a refused size line on other control classes, or in an IDE whose culture uses a comma;
- a UserControl in a container, or with a `ScaleMode` other than twips;
- a UserControl `.ctl` with no Client lines opened and saved in the IDE;
- an MDI form with no Client lines opened and saved in the IDE, and one with a menu;
- an aligned PictureBox on an ordinary form.

**In HexIDE:** these rows weren't read against main for this entry. #6229 holds them.
