## Pictures on a CheckBox and an OptionButton, and what code may do with them (2026-12-26, #8896)

**The question.** A CheckBox and an OptionButton with `Style` 1 have the same pictures as a CommandButton. Which one do they show in which
state, and where? And what may a program do with these properties?

**The probes:**
- **Drawn:** four forms with 49 controls of 80 × 60 pixels, made with `/make` and run on the Windows 10 guest's console at 96 DPI. The
  pictures are bitmaps of 16 × 16 pixels in one colour each, given with `LoadPicture`. The window's picture was read pixel by pixel. The
  ones that are held got `BM_SETSTATE` in `Form_Load`.
- **In code:** 42 statements and reads on each of five controls, a CommandButton and a CheckBox with either `Style` and an OptionButton with 0.
  They're held in an `Object` variable. Native code and p-code gave the same.

**Which one is shown.** "Down" is `Value` 1 for a CheckBox and True for an OptionButton, or being held.

| | Up | Down |
|---|---|---|
| Enabled, both given | `Picture`, also with a CheckBox's `Value` 2 | `DownPicture` |
| Enabled, only `Picture` | `Picture` | `Picture` |
| Enabled, only `DownPicture` | none, and the caption is in the middle | `DownPicture` |
| Disabled, with a `DisabledPicture` | `DisabledPicture`, also without a `Picture` | `DisabledPicture` |
| Disabled, without one | `Picture` in two colours | `Picture` in two colours, never `DownPicture` |
| Disabled, only `DownPicture` | none | none, and the caption is in the middle |

- **A CommandButton is the same,** where down means held.
- **They stand where a CommandButton's do:** 14 pixels from the top and 32 from the left here, with the caption's line at 43. Down, the
  picture and the caption are 1 pixel further right and down.
- **The focus moves a CommandButton's picture and not theirs.** On a CommandButton with the black frame it's at 15, whether it has the focus
  or is the `Default` one. On a CheckBox with the focus it stays at 14.
- **`MaskColor` counts for all three pictures** when `UseMaskColor` is True, and for the two colours of a disabled one.
- **On a CheckBox that's on, the two colours cover the white dots of its face,** so a light picture is a plain rectangle. Under the masked
  part the dots go on, one pixel out of step with the others.
- **With `Style` 0** nothing is drawn, and the property keeps its picture.
- **A caption of one space** is a line like any other: the picture is at 14. Without a caption it's in the middle, at 21.

**The edge of a CommandButton that the mouse holds down.** The real mouse button was down when the picture was taken, on a form with five
buttons of 97 × 33 pixels.

| | The lines from the outside to the inside |
|---|---|
| `Style` 0, with `Appearance` 1 and 0 | the frame, 646464; then one line, A0A0A0, on all four sides |
| `Style` 1 | the frame, 150000; 696969 at the left and the top, FFFFFF at the right and the bottom; A0A0A0 and E3E3E3 |

- **The frame is there because the click gives the button the focus.** A `Style` 0 button that got `BM_SETSTATE` without the focus had no frame
  and was sunken, with the lines of `Style` 1.
- **150000 isn't a system colour.** Its red part is 21, which is the number of the system colour 3DDKSHADOW, 696969. So VB6 seems to take the
  number for the colour itself. The same frame is round a `Style` 1 button that has the focus or is the `Default` one.
- **The focus rectangle** is dotted, 4 pixels in from the button's sides, for both styles.

**In code,** the same for all five controls:

| Statement | |
|---|---|
| `TypeName(o.Picture)`, `o.Picture.Type`, `o.Picture Is Nothing`, none given | `Picture`, 0, False |
| `Set o.Picture = LoadPicture(…)`, or without `Set` | `Type` is 1 |
| `Set o.Picture = Nothing`, `o.Picture = Nothing`, `LoadPicture()` | `Type` is 0 |
| `Set o.Picture = Me.Icon` | `Type` is 3, and `o.Picture Is Me.Icon` |
| `o.Picture = 5`, `o.Picture = "x"` | error 13 |
| `Set o.Picture = Me`, `Set o.Picture = Me.Font` | error 481 |
| `Hex(o.MaskColor)`, `o.UseMaskColor`, untouched | `C0C0C0`, a Long, and False |
| `o.MaskColor = &H8000000F` | reads back the same |
| `o.MaskColor = "x"`; `= -1` | error 13; error 380, and it keeps its value |
| `o.UseMaskColor = 5`; `= "x"` | True; error 13 |

`DownPicture` was given without `Set` and cleared with `Set … = Nothing`, and `DisabledPicture` given with `Set` and cleared with
`LoadPicture()`. Both are like `Picture`.

**In the form's file.** VB6 SP6 (6.00.9782) opened a form with one button of each kind that had all five properties, and one of each with
`UseMaskColor` False and `MaskColor` `&H00C0C0C0&`. Each button's lines were in reverse alphabetical order. This is what it saved:
- **The lines are in alphabetical order:** `Caption`, `DisabledPicture`, `DownPicture`, `Height`, `Left`, `MaskColor`, `Picture`, `Style`,
  `TabIndex`, `Top`, `UseMaskColor`, `Width`. They're the same for all three kinds.
- **The `.frx` has the pictures in the order the form cites them,** so `DisabledPicture` comes first.
- **`UseMaskColor` False and `MaskColor` `&H00C0C0C0&` aren't written.**

The saved form and its companion are in `IDE/HexIDE.Runtime.Tests/TestData/ButtonPictures`. HexIDE saves both byte for byte the same, also
when it's given the lines backwards.

**In HexIDE:** all of this except three things:
- The frame with `Style` 1 is 646464, as with `Style` 0.
- The dots under the masked part are in step.
- `Set o.Picture = Me.Font` raises 13. That's what VB6 raises on a PictureBox that the code names, without an `Object` variable.
