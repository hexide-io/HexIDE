## Assigning to a control property (2026-10-12, #768)

Measured to decide what `Label1.Caption = 5` stores, and what every other property does with a value of another
type. Real `vb6.exe` 6.00.8176 (the original release), guest locale **en-GB** (decimal point `.`, thousands separator `,`).

**Harness.** One Standard EXE, `Startup="Form1"`, with `Label1`, `Text1`, `Command1`, `Check1` and a disabled
`Timer1` (Interval 500). Four `/make` runs over PowerShell Direct, each `Form_Load` writing a log and ending
with `End`. The exe ran in the guest's session 0. Nothing here needs painting, so the interactive-session rig was
not needed. Every probe is one line under `On Error Resume Next`:

```vb
Label1.Caption = "(unset)": Err.Clear: Label1.Caption = 5: e = Err.Number: W "Label.Caption = 5", e, Label1.Caption
```

So each row resets the property first, and a refused assignment shows as the reset value, unchanged. `W` logs
the value read back, its `TypeName`, and the `Err.Number` the assignment raised.

### A String property takes CStr of anything

| Assignment | Reads back | Err |
|---|---|---|
| `Label1.Caption = 5` / `= -7` / `= Variant 42` | `5` / `-7` / `42` | 0 |
| `= 1.5` | `1.5` (the locale's decimal separator) | 0 |
| `= CSng(1) / 3` | `0.3333333` | 0 |
| `= 1E+20` / `= 12345678901234#` / `= CCur(2.5)` | `1E+20` / `12345678901234` / `2.5` | 0 |
| `= 0.1 + 0.2` / `= CSng(1E+7)` | `0.3` / `1E+07` | 0 |
| `= True` / `= False` | `True` / `False` | 0 |
| `= Empty` | (empty string) | 0 |
| `= #1/2/2003#` / `= #10:30:00 AM#` / `= #1/2/2003 10:30:00 AM#` | `02/01/2003` / `10:30:00` / `02/01/2003 10:30:00` | 0 |
| `= Null` | `(unset)`, **unchanged** | **94** |
| `Text1.Text`, `Command1.Caption`, `Check1.Caption`, `Me.Caption` `= 5` | `5` | 0 |
| `Text1.Text = Null`, `Me.Caption = Null` | unchanged | **94** |
| `Label1.Tag = 5` / `= True` / `= CSng(1) / 3` | `5` / `True` / `0.3333333`, **`TypeName` String** | 0 |
| `Label1.Tag = Null` | unchanged | **94** |

**This is coercion-on-store, exactly** (see that section): a String property behaves as `Dim s As String : s = x`,
Null included. And **`Tag` is a String**, not a Variant: `TypeName(Label1.Tag)` is `String` after `Tag = 5`.

### A numeric property converts, and refuses what it cannot convert before changing

| Assignment | Reads back | Err |
|---|---|---|
| `Label1.Left = "300"` | `300` (`Single`) | 0 |
| `Label1.Left = "abc"` / `= ""` | unchanged | **13** |
| `Label1.Left = Null` | unchanged | **94** |
| `Label1.Left = Empty` / `= True` | `0` / `-1` | 0 |
| `Label1.Left = 1.5` / `= "1.5"` / `= 2.5` / `= 2.4` | **`2`** / **`2`** / **`2`** / `2` | 0 |
| `Label1.Left = "1,5"` | **`15`** | 0 |
| `Label1.Left = 1E+20` | unchanged | **6** |
| `Timer1.Interval = "1000"` / `= 2.5` / `= 3.5` | `1000` / `2` / `4` (`Long`) | 0 |
| `Timer1.Interval = "abc"` / `= Null` / `= 3000000000#` | unchanged | 13 / 94 / **6** |
| `Timer1.Interval = 65535` | `65535` | 0 |
| `Timer1.Interval = 65536` / `= True` | unchanged | **380** |

### An enum or colour property converts, then range-checks with 380

| Assignment | Reads back | Err |
|---|---|---|
| `Check1.Value = 1` / `= "1"` / `= 2` | `1` / `1` / `2` (`Integer`) | 0 |
| `Check1.Value = 1.5` / `= 1.6` / `= 2.5` | `2` / `2` / `2` | 0 |
| `Check1.Value = 2.6` / `= 3` / `= -1` / `= True` | unchanged | **380** |
| `Check1.Value = "abc"` / `= ""` / `= Null` / `= 40000` | unchanged | 13 / 13 / 94 / **6** |
| `Label1.MousePointer = n`, n from 0 to 15, and 99 | `n` | 0 |
| `Label1.MousePointer = -1`, `16`, `17`, `98`, `True` | unchanged | **380** |
| `Label1.MousePointer = "2"` / `= 40000` | `2` / unchanged | 0 / 6 |
| `Check1.Appearance = 0` / `= 1` | `0` / `1` | 0 |
| `Check1.Appearance = -1`, `2`, `3`, `True` | unchanged | **380** |
| `Label1.BackColor = "255"` / `= 255.6` / `= "&HFF"` | `255` / `256` / `255` (`Long`) | 0 |
| `Label1.BackColor = True` / `= -2` | unchanged | **380** |
| `Label1.BackColor = 1E+20` / `= Null` | unchanged | 6 / 94 |

The OLE_COLOR range, probed byte by byte:

| High byte | Low 24 bits accepted | Refused (380) |
|---|---|---|
| `&H00` (RGB) | any | |
| `&H01` (palette index) | `&H000000` to `&H00FFFF` | `&H010000` and above (`&H1010000`, `&H1FFFFFF`) |
| `&H02` (palette-relative RGB) | any (`&H2000000`, `&H2000001`, `&H2FFFFFF`) | |
| `&H80` (system colour) | `&H00` to `&H18` | each of `&H80000019` to `&H80000020` (probed one by one for #774), `&H80000030`, `&H80000100` |
| `&H03`, `&H04`, `&H7F`, `&HC0`, `&HFF` | | all (`&H3000000`, `&H4000000`, `&H7FFFFFFF`, `&HC0000000`, `&HFF000000`) |

That is OLE's own colour validation, as far as it was probed. `&H18` is `COLOR_INFOBK`, the last entry of the
table VB6 exposes; the refusal from `&H19` on is measured, not inferred from Windows' `COLOR_*` numbering, which
has a hole at `&H19` and goes on past it.

**A palette colour is kept as given** (measured for #774): `&H1000001` reads back `16777217`, `&H100000F`
`16777231`, `&H100FFFF` `16842751`, `&H2000001` `33554433` and `&H2FFFFFF` `50331647`, each the same Long that was
assigned. What it paints as was not measured.

### The rule

**A property assignment is coercion-on-store into the property's type, plus a range check that a declared variable
does not have.** The conversion raises 13, 94 or 6 exactly as `Dim x As T : x = value` would. A value that converts
but is not one the property accepts is **380, Invalid property value**, and that is how `True` fails for an enum:
it converts to -1. The order matters and is measured: `Check1.Value = 40000` is **6**, not 380, so the Integer
conversion comes before the range check. Nothing is changed when either step refuses.

### What this overturned, or found

- **`Left` is not a Single inside, though it reads back as one.** `Left = 1.5` reads back 2, and so does 2.5
  (half to even). `Left = 1E+20`, which a Single holds easily, is Overflow. A position is held as a whole number
  of twips in a Long. That twips are the unit is inferred from the default ScaleMode, since the probe did not
  change it.
- **`"1,5"` is fifteen**, not one and a half, and not an error: in the en-GB locale the comma is a thousands
  separator, and VB6 skips it. HexIDE's string-to-number rule allows none and raises 13 (#770). Not probed: a
  locale whose decimal separator is the comma.
- **`MousePointer` 4, 5, 13 and 14 are accepted.** `VBCursorType`'s comment called them gaps in VB6's numbering.
  They are not (#120). Their names and pointers are measured under "MousePointer's names and pointers".
- **`Tag` is a String.** HexIDE declared it as an object and stored whatever it was given.
- **`CStr` of a Date leaves out what is zero.** A midnight date has no time, and a time has no date. HexIDE wrote
  both (#771). A Single shows seven significant digits and a Double fifteen. HexIDE showed more (#772). Both were
  fixed by #779; see "Turning a number or a date into text".

### Measured for the review of #774

The same harness, three more `/make` runs, with an `HScrollBar` added (Min 0, Max 100, and a second set in the
`.frm` to Min 100, Max 0).

**A scroll bar's `Value` is range-checked, from a String too, and either way round:**

| Assignment (Min 0, Max 100, reset to 10) | Reads back | Err |
|---|---|---|
| `HScroll1.Value = "50"` / `= 100` / `= "100"` | `50` / `100` / `100` | 0 |
| `= 101` / `= 150` / `= "150"` / `= -1` / `= "-1"` | `10`, **unchanged** | **380** |

| Assignment (Min 100, Max 0, reset to 100) | Reads back | Err |
|---|---|---|
| (as loaded) `Min`, `Max` | `100`, `0` | 0 |
| `Value = 50` / `= 0` / `= 100` / `= "50"` | `50` / `0` / `100` / `50` | 0 |
| `= 150` / `= -1` / `= True` | unchanged | **380** |
| `= "abc"` | unchanged | 13 |
| `= Empty` | `0` | 0 |
| `= 2.5` / `= 99.5` | `2` / `100` (half to even) | 0 |

So a bar whose Min exceeds its Max is legal, and the range check takes the two either way.

**A Boolean property is CBool**, and CBool of Empty is False:

| Expression or assignment | Value | Err |
|---|---|---|
| `CBool(Empty)` | `False` | 0 |
| `CLng(Empty)` / `CDbl(Empty)` | `0` (Long) / `0` (Double) | 0 |
| `CBool("")` | | 13 |
| `Command1.Enabled = Empty` / `= 0` (reset to True) | `False` / `False` | 0 |
| `Command1.Enabled = Null` / `= ""` | `True`, **unchanged** | **94** / **13** |

**.NET's NaN and Infinity are not VB6 numbers:**

| Expression or assignment | Value | Err |
|---|---|---|
| `CDbl("NaN")`, `CDbl("Infinity")`, `CDbl("-Infinity")`, `CLng("NaN")` | | **13** |
| `CDbl("1E+400")` | | **6** |
| `Label1.Left = "NaN"` / `"Infinity"` / `"-Infinity"` / `"1.#INF"` / `"1.#QNAN"` | unchanged | **13** |
| `Val("NaN")` | `0` (Double) | 0 |

**A hex String wraps at the target's width, and a trailing `&` in it is refused:**

| Expression | Value | Err |
|---|---|---|
| `CLng("&H8000000F")` / `CDbl("&H8000000F")` / `Val("&H8000000F")` | `-2147483633` (Long / Double / Double) | 0 |
| `CLng("&HFFFFFFFF")` / `CLng("&O37777777777")` | `-1` | 0 |
| `CLng("&H100000000")` | | 6 |
| `CDbl("&H100000000")` | `4294967296` | 0 |
| `CLng("&HFFFF")` / `CLng("&H8000")` / `CLng("&H10000")` | `65535` / `32768` / `65536` | 0 |
| `CInt("&HFFFF")` | `-1` (Integer) | 0 |
| `CDbl("&H10&")`, `CLng("&HFFFF&")`, `CLng("&H8000000F&")` | | **13** |
| `Text1.BackColor = "&H8000000F"` / `= "-2147483633"` | `-2147483633` (Long), a system colour | 0 |
| `Text1.BackColor = "&H8000000F&"` | unchanged | 13 |

**The width depends on the function and on the value, measured on 2026-10-27 (#788).** Twenty-five hex and octal
Strings went through each of eight functions, and then eleven more with leading zeros. Native and p-code agreed on every
row. V is the digits' unsigned value:

| String | `CInt` | `Val` | `CLng` | `CDbl`, `CCur`, `CSng`, `CDec` | `CByte` |
|---|---|---|---|---|---|
| `&H7FFF`, `&O77777` | 32767 | 32767 | 32767 | 32767 | 6 |
| `&H8000`, `&O100000`, `&h8000` | **-32768** | **-32768** | 32768 | 32768 | 6 |
| `&HFFFF`, `&O177777` | **-1** | **-1** | 65535 | 65535 | 6 |
| `&H10000`, `&H18000`, `&O200000` | 6 | 65536, 98304, 65536 | 65536, 98304, 65536 | the same | 6 |
| `&H7FFFFFFF` | 6 | 2147483647 | 2147483647 | 2147483647 | 6 |
| `&H80000000`, `&H8000000F` | 6 | -2147483648, -2147483633 | the same | the same | 6 |
| `&HFFFFFFFF`, `&O37777777777` | **-1** | -1 | -1 | -1 | 6 |
| `&H100000000`, `&O40000000000` | **0** | **0** | **6** | **4294967296** | **0** |
| `&HFFFFFFFFF` | **-1** | **-1** | 6 | 68719476735 | 6 |
| `&HFF`; `&H1` | 255; 1 | 255; 1 | 255; 1 | 255; 1 | 255; 1 |
| `&H08000`, `&H000000008000`, `&H0FFFF` to `&H00000FFFF`, `&O0177777`, `&O00000000000177777` | as `&H8000` and `&HFFFF` | the same | the same | the same | 6 |
| `&H0000000FFFFFFFF`, `&H000000100000000` | as `&HFFFFFFFF` and `&H100000000` | the same | the same | the same | the same |
| `" &H10"`, `"&H10 "` | 16 | 16 | 16 | 16 | 16 |
| `"&H 1"`; `"&H"`; `"&HG"` | 13 | 1; 0; 0 | 13 | 13 | 13 |

So the width follows the value, not the number of digits. Leading zeros change nothing:
- **V up to &HFFFF:** `CInt` and `Val` read it as a 16-bit signed number, as the literal `&H8000` is. The other
  functions read it as V, so `CLng("&H8000")` is 32768 while `Val("&H8000")` is -32768.
- **V up to &HFFFFFFFF:** every function reads it as a 32-bit signed number, and then range-checks it for its type.
- **V above &HFFFFFFFF:** `CInt`, `CByte` and `Val` keep its low 32 bits, `CLng` raises 6, and `CDbl`, `CCur`, `CSng` and
  `CDec` take V whole.

Why `CLng` refuses what `CInt` wraps, we can't say. The rows are as measured. `"&H8000" + 0` is the Double 32768, which
follows `CDbl`.

**A colour reads back as its Long, and a hex literal is typed by its digits:**

| Statement, after `Text1.BackColor = &HFF` | Value | Err |
|---|---|---|
| `Text1.BackColor` | `255` (Long) | 0 |
| `Text1.BackColor = 255` / `Text1.BackColor = vbRed` | `True` / `True` | 0 |
| `Text1.BackColor + 1` | `256` (Long) | 0 |
| `Text1.BackColor = &HFF00` | unchanged | **380** |

**A control where a value is wanted is its default property:**

| Statement | Result | Err |
|---|---|---|
| `s = Text1` / `s = Label1` (s As String) | `"Text1"` / `"Label1"`, the Text and the Caption | 0 |
| `v = Text1` / `v = Command1` / `v = Check1` (v As Variant) | `"Text1"` String / `False` Boolean / `0` Integer | 0 |
| `Label1 = "x"` / `Text1 = "y"` / `Check1 = 1` | Caption `x` / Text `y` / Value `1` | 0 |

**`ListIndex` is an Integer with a range of -1 to ListCount - 1**, the same in a ListBox and a ComboBox (one more
`/make` run, three items added in `Form_Load`, and an empty ListBox beside them):

| Assignment (three items, reset to 0) | Reads back | Err |
|---|---|---|
| `List1.ListIndex = 2` / `= -1` / `= "1"` | `2` / `-1` / `1` | 0 |
| `= True` / `= Empty` | `-1` / `0` | 0 |
| `= 1.5` / `= 2.5` | `2` / `2` (half to even) | 0 |
| `= 3` / `= "3"` / `= -2` | `0`, **unchanged** | **380** |
| `= 40000` | unchanged | **6**: an Integer overflows before the range is checked |
| `= Null` / `= "abc"` | unchanged | 94 / 13 |
| `Combo1.ListIndex = 2` / `= "1"` / `= -1` | `2` / `1` / `-1` | 0 |
| `Combo1.ListIndex = 3` / `= -2` | unchanged | 380 |
| `List2.ListIndex = -1`, empty list | `-1` | 0 |
| `List2.ListIndex = 0` / `= -2`, empty list | `-1`, unchanged | 380 |

**`CBool` reads a number in a String as `CDbl` does** (one more expression batch): `CBool("NaN")`,
`CBool("Infinity")`, `CBool("-Infinity")` and `CBool("1.#INF")` are 13, `CBool("1E+400")` is 6, and `CBool("&H10")`
is `True`. `CStr(Empty)` is `""`.

### What the review's measurements overturned

- **`&HFF00` is not a green.** A test written for #774 restored `&HFF00` through a Variant and expected it back.
  VB6 refuses it with 380, because four hex digits make an Integer literal, and `&HFF00` is -256, which is no
  colour. The Long `&HFF00&` is the green. That was our own expectation, and it was wrong.
- **A trailing `&` belongs to the literal, not to a String.** HexIDE trimmed it from `"&H10&"`; VB6 raises 13.
- **The width a hex String wraps at follows the target.** `CLng("&HFFFF")` is 65535, and `CInt("&HFFFF")` is -1.
  Whether `CInt` wraps at 16 bits for more than four digits was not measured.
- **`CDbl("1E+400")` was Infinity in HexIDE**, where VB6 raises 6. .NET parses it to Infinity without complaint,
  exactly as it parses the word `"Infinity"`.
- **`Enabled = Empty` is False with no error.** HexIDE raised 13, because its CBool sent Empty through the
  String-to-number parse. The code comment beside it already said False.

### HexIDE, after #774

Property assignment goes through `VbNumeric.CoerceOnStore` and the measured range checks above, in
`AvaloniaInteroperability.ConvertForAssignment` (and `CheckScrollBarValue` for a scroll bar's `Value`).
`HexIDE.Integration.Tests` `PropertyAssignmentTests` covers, through real controls and the interpreter:
- the String-property rows, the Single, Double, Currency and Decimal ones included, since #779;
- the position, `Interval`, scroll bar `Value`, `Enabled`, `CheckBox.Value`, `MousePointer` (read-back and errors, since #769) and
  `BackColor` rows, the colour checked as stored and as left unchanged;
- copying a colour from one control to another, through a Variant, and into a caption;
- Null into `Tag`, and the two `Tag` idioms below.

`ConversionFunctionsTests` covers CBool of Empty, the NaN and Infinity spellings, and `CDbl("1E+400")`.

`ListIndex` is range-checked as measured, and it and a scroll bar's `Value` convert as an Integer, so
`ListIndex = 40000` is 6. That the scroll bar's `Value` is 6 there too is inferred from its `TypeName`, Integer, and
was not measured. `Tag = Empty` stores `""`; it used to end the run as Internal error 51. `CBool` reads its number
through `CDbl`'s parse.

A Date into a String property is written as `CStr` writes it, in the program's locale: `Label1.Caption = #1/2/2003#`
reads back `02/01/2003` under en-GB, as measured above. It was refused until the interpreter had the user's locale
(#777, #794), because before that it would have put the month first on every machine.

**Refused with `NotImplementedException`, rather than answered wrong:**
- **A palette colour** (#786), from any type. HexIDE has no colour that holds one.
- **Superseded by #787:** `Value` on a scroll bar whose Min exceeds its Max now maps onto an ascending
  Avalonia range in reverse, preserving the loaded value and the measured assignments above.
- **A control, an array or an object on the right** of a property assignment. For a control, VB6 reads its default
  property (#790). (Superseded for a class instance and the in-box objects by #840, "An object used as a value": a
  class with no default member raises 438, one with a default member is refused naming #174, and Err stands for its
  Number. A control and an array are still refused here.)
- **A colour read from a Timer or a scroll bar** (#801). VB6 gives neither control a colour, but both bind one as
  every templated control does, so the read would give black. Until #795 a Label's and a TextBox's colours were
  refused here too, because neither loaded them where a read could find them; both read back now, as measured
  under "A Label's colours, read back and painted".

**Where HexIDE still differs:**
- ~~**`Tag` holds what it is given**, not a String: `Tag = 5` reads back the Integer 5, where VB6 has `"5"`. Making
  it a String waits on #211, because `If Tag = 1` and `Tag + 1` rely on it.~~ It is a String since #7539, converted
  as every String property is, and both idioms still work. An unset `Tag` reads back `""`, and Null is 94, as in VB6.
- ~~**Positions are not rounded to whole twips** (#791).~~ They are since #933, which holds them in twips at the
  property: see *A control's position at run time*.
- **A comma in a numeric String** (#770).
- **A hex String** (#788): `BackColor = "&H8000000F"` is an Overflow, and `"&H8000000F&"` is accepted.
- **Reading a control as a value** outside a property assignment (`s = Text1`) gives a .NET type name (#790).
- **Not measured:** `Label1.Caption = o` with `o` set to `Nothing` never reaches the conversion in HexIDE; what
  VB6 raises there is unmeasured.

### What a palette colour paints as (2026-11-21, #786, SP6)

**The question.** "A palette colour is kept as given" above measured the read-back and left the painting open. #786 needs both before HexIDE can keep such a colour.

**The probe.** A form and a PictureBox, each with `AutoRedraw = True`. Each colour was assigned to `BackColor`, then `Cls` painted it, and `Point(30, 30)` read the pixel back from the persistent image. Every colour ran once with the form loaded and not shown, and again after `Form1.Show`. A second project saved palette colours in the `.frm`: the form's `BackColor &H01000005&`, a Label's `BackColor &H02FFFFFF&` and `ForeColor &H01000001&`, and a PictureBox's `BackColor &H02808080&`. Built with `/make` on vb6.exe SP6 as native code and as p-code, the two logged the same lines, and the form and the PictureBox agreed in every row.

| Assigned | Reads back | `Point` |
|---|---|---|
| `&HFF` | `&HFF` | `&HFF` |
| `&H1000000` | `&H1000000` | `&H0` |
| `&H1000001` | `&H1000001` | `&H1` |
| `&H1000007` | `&H1000007` | `&H7` |
| `&H100000F` | `&H100000F` | `&HF` |
| `&H10000FF` | `&H10000FF` | `&HFF` |
| `&H2000001` | `&H2000001` | `&H1` |
| `&H20000FF` | `&H20000FF` | `&HFF` |
| `&H2808080` | `&H2808080` | `&H808080` |
| `&H2FFFFFF` | `&H2FFFFFF` | `&HFFFFFF` |
| `&H8000000F` | `&H8000000F` | `&HF0F0F0`, this guest's button face |

| Saved in the `.frm` | Reads back after `Load` | `Point` after `Cls` |
|---|---|---|
| Form `BackColor &H01000005&` | `&H1000005` | `&H5` |
| PictureBox `BackColor &H02808080&` | `&H2808080` | `&H808080` |
| Label `BackColor &H02FFFFFF&`, `ForeColor &H01000001&` | `&H2FFFFFF`, `&H1000001` | not drawn |

**What it shows.** **A palette colour paints as the RGB of its low three bytes,** whether its high byte is `&H01` or `&H02`, assigned at run time or saved in the `.frm`. The property keeps the Long it was given in every case.

**Overturned:** `&H1000001` is index 1 of a palette, and the default palette's entry 1 is a dark red. It painted as `&H1`, almost black, so no palette was consulted.

**Not measured:**
- the display's colour depth. The guest's display wasn't read, and a 256-colour display may well resolve indexes against a palette. That's reasoned, not checked.
- a Label's painting, because `Point` reads a form or PictureBox;
- `PaletteMode` and `Palette`.

### Reading `Tag` back: a typed String early-bound, a Variant late-bound (2026-12-21, #7539, SP6)

**The question.** `Tag` stores a String, as measured above. Read back, does it compare as a typed String or as a
Variant? `Select Case` and the comparison operators answer differently for the two, as the oracle pages on typed
selectors and on comparing a String with a number record. #7539's first-pass review derived the answers from those
rules, and they were measured here before HexIDE's tests pinned them.

**The probe.** One `Sub Main` project with a form holding `Label1`, loaded but never shown, built with `/make` on
vb6.exe 6.00.9782 (SP6) as native code and as p-code, both under `On Error Resume Next`. It wrote 231 lines each,
the two runs were identical, and `Err` was 0 on every line. Each row read the property three ways:
- early-bound, as `Form1.Label1.Tag`;
- through `Dim o As Object`;
- through `Dim ov As Variant`, both `Set` to `Form1.Label1`.

The comparisons used `Dim v`, with `v = 9`, an Integer. The same rows ran for `Caption`, for `Dim s As String` and
for a Variant holding the same String, as controls.

`TypeName` was `String` all three ways in every row.

`Select Case`, after `Label1.Tag = 5`:

| Case | early-bound | through `As Object` or `As Variant` |
|---|---|---|
| `5 To 5` | matches | matches |
| `Is > 1` | matches | matches |
| `Is < 10` | **Case Else** | matches |

`Select Case`, after `Label1.Tag = "10"`, and the same after `Label1.Tag = 10`:

| Case | early-bound | through `As Object` or `As Variant` |
|---|---|---|
| `10 To 10` | matches | matches |
| `Is > 9` | **Case Else** | matches |
| `9 To 11` | **Case Else** | matches |
| `Is > 1` | matches | matches |

Comparisons, with `X` the property read each way:

| Expression | `Tag = 5`, early-bound | `Tag = 5`, late-bound | `Tag = "10"`, early-bound | `Tag = "10"`, late-bound |
|---|---|---|---|---|
| `X < v` | True | **False** | True | **False** |
| `X > v` | False | **True** | False | **True** |
| `X = v` | False | False | False | False |
| `X < 9` | True | True | False | False |
| `X > 9` | False | False | True | True |
| `X = 10` | False | False | True | True |
| `X = 5` | True | True | False | False |

"Late-bound" is `o.Tag` and `ov.Tag`, which agreed in every row. `Tag = 10` gave the same rows as `Tag = "10"`.

**What it shows.**
- **Early-bound, `Tag` reads as a typed String,** exactly as `Caption` and `Dim s As String` did in every row.
  - `Select Case` converts each Case value to a String and compares text, so `"10"` isn't `Is > 9`.
  - Compared with a Variant number, it compares as text, so `"10" < v` is True with `v` 9.
- **Through `As Object` or `As Variant`, it reads as a Variant holding a String,** exactly as `o.Caption` and a
  Variant holding the String did.
  - `Select Case` compares numerically.
  - Against a Variant number, the number is the smaller, so `o.Tag < v` is False.
  - Against a typed number, it compares numerically.

**Nothing overturned.** Every row agrees with the typed-selector and String-against-number rules, and with the
review's derivation. Recorded so that HexIDE's tests pin measured rows, not derived ones.

#### Which reads are early-bound, empty and non-numeric Strings, and a class's members (2026-12-21, #7539, SP6)

**The question.** The rows above read `Tag` by name and through `As Object` or `As Variant`. Which other paths to a
control read it as a typed String, and which as a Variant? And what do the two give for an empty or non-numeric
String compared with a number? #7539's third brief treated only `As Object` and `As Variant` as late-bound. These
rows were measured before its result was judged.

**The probes.** Two more `Sub Main` projects, built and run as above, native code and p-code. Their outputs were
identical: 226 lines and 106 lines. Each line records `Err`, which was 0 except where a table says otherwise. The
comparisons again used `v = 9`, a Variant holding an Integer.
- The first set `Label1.Tag` and `Label1.Caption` to `"10"`, `""` and `"abc"`, and read them back through more paths.
- The second added `Label2`, a control array with one element (`Index` 0), and read both labels from `Sub Main` and
  from a `Public Sub` in the form's own code.

**Which paths read early-bound.** The deciding rows were `"10"`, where `Case Is > 9` gives Case Else early-bound and
matches late-bound, and `X < v` is True early-bound and False late-bound; and `""`, where `X = 1` raises 13
early-bound and is False late-bound. Every path gave one column or the other in all three rows:

| Read | From | Reads as |
|---|---|---|
| `Form1.Label1.Tag` | `Sub Main` | typed String |
| `lb.Tag`, with `Dim lb As Label` | `Sub Main` | typed String |
| `lv.Tag`, with `Dim lv As VB.Label` | `Sub Main` | typed String |
| `Form1!Label1.Tag` | `Sub Main` | typed String |
| `Form1.Label2(0).Tag`, a control-array element | `Sub Main` | typed String |
| `f1.Label1.Tag`, with `Dim f1 As Form1` | `Sub Main` | typed String |
| `.Tag` inside `With Form1.Label1` | `Sub Main` | typed String |
| `Label1.Tag`, `Me.Label1.Tag`, `Me!Label1.Tag`, `Label2(0).Tag` | the form's code | typed String |
| `o.Tag`, with `Dim o As Object` | `Sub Main` | Variant |
| `c.Tag`, with `Dim c As Control` | `Sub Main` | Variant |
| `Form1.Controls("Label1").Tag` | `Sub Main` | Variant |
| a `For Each` variable over `Form1.Controls`, declared `As Control` or `As Variant` | `Sub Main` | Variant |
| `fm.Label1.Tag`, with `Dim fm As Form` | `Sub Main` | Variant |
| `Controls("Label1").Tag`, `Me.Controls("Label1").Tag` | the form's code | Variant |

`Caption` split the same way by name, through `As Object`, through `As Control` and through `Controls("Label1")`, the
four paths it was read through. `TypeName` was `String` on every path.

**Empty and non-numeric Strings.** "Early-bound" is `Form1.Label1.Tag`; "late-bound" is every Variant path above,
which agreed in every row:

| Expression | `Tag = ""`, early-bound | `Tag = ""`, late-bound | `Tag = "abc"`, early-bound | `Tag = "abc"`, late-bound |
|---|---|---|---|---|
| `X = 1` | **error 13** | False | **error 13** | False |
| `X < 9` | **error 13** | False | **error 13** | False |
| `X = 10` | **error 13** | False | **error 13** | False |
| `X < v` | True | False | False | False |
| `X > v` | False | True | True | True |
| `Select Case X`, `Case Is > 9` | Case Else | matches | matches | matches |

**A class's members through `As Object`.** A class with `Public N As Integer`, set to 5 in `Class_Initialize`, and
`Public Property Get P() As Integer`, returning 5, read as `X * 7000`:

| Read | `X * 7000` |
|---|---|
| `typed.P` and `typed.N`, with `Dim typed As Class1` | **error 6** |
| `ob.P` and `ob.N`, with `Dim ob As Object` | Long, 35000 |
| `va.P` and `va.N`, with `Dim va As Variant` | Long, 35000 |

**What it shows.**
- **In these rows, a read was early-bound wherever the control's own class was known where it was written.** That
  covers a variable declared as the class, a control named on a form whose class is known (`Form1`, `Me`, a variable
  `As Form1`), with `.` or `!`, and a control-array element.
- **It was late-bound wherever the receiver was typed `Object`, `Variant`, `Control` or the generic `Form`, or came
  from the `Controls` collection.** Those reads were Variants.
- **Early-bound, an empty or non-numeric String compared with a number raises 13,** as a typed String does. Late-bound
  it raises nothing: `<` was False and `>` against `v` True, so the String came out as the greater.
- **A class's Integer members are Variants through `As Object` or `As Variant` too.** Their product widened to Long
  as Variant arithmetic does, where the typed product overflowed.

**What it overturned.** #7539's third brief took only a Variant or an `As Object` variable as late-bound. So
`As Control`, `As Form`, and a `For Each` variable declared `As Control` would have read as typed Strings, raising 13
on `c.Tag = 1` with an empty `Tag`. VB6 gives False there.

#### A form's own saved `Tag` (2026-12-21, #7551, SP6)

**The probe.** A `Sub Main` project, built and run as above, native code and p-code, with identical output and `Err`
0 on every line. `Form1` was saved with `Tag = "saved"` on its own `Begin VB.Form` block, and `Form2` with no `Tag`
line. Each form's `Form_Load` wrote `TypeName(Me.Tag)` and the value, and `Sub Main` wrote the same after `Load`.
Neither form was shown. A second project, built and run the same way with the same result in both builds, held an
`MDIForm` saved with `Tag = "parent"` and an MDI child saved with `Tag = "child"`. `Sub Main` loaded the child, which
loaded the `MDIForm` first: its `MDIForm_Load` line came out first.

| Form | In `Form_Load` | In `Sub Main` after `Load` |
|---|---|---|
| `Form1`, saved `Tag = "saved"` | `String`, `saved` | `String`, `saved` |
| `Form2`, no saved `Tag` | `String`, empty | `String`, empty |
| an MDI child, saved `Tag = "child"` | `String`, `child` | `String`, `child` |
| the `MDIForm`, saved `Tag = "parent"` | `String`, `parent`, in `MDIForm_Load` | `String`, `parent` |

**What it shows.** A form's saved `Tag`, an MDI child's and an `MDIForm`'s included, is in place by the time its
load event runs, as a String. With none saved, it reads as an empty String, as the Locals window's `Me` rows record
for an unset form.

#### Fields, array elements, `CallByName`, and other String getters (2026-12-21, #7539, SP6)

**The question.** #7539's first-pass reviews found more paths whose binding the rows above don't settle: a read
through a UDT field or an array element, `CallByName`, and String getters other than `Tag` and `Caption`.

**The probes.** Two more `Sub Main` projects, built and run as above, native code and p-code, with identical output:
67 lines at 12:53Z and 18 lines at 14:31Z. Each line records `Err`, which was 0 except where a table says otherwise.
`Label1.Tag` was `"10"`, or `""` where a row says so, and `v` was a Variant holding 9.

**Reads that were Variants.** For `Tag = "10"`, `Select Case X` with `Case Is > 9` matched and `X < v` was False. For
`Tag = ""`, `X = 1` was False with no error. `TypeName` was `String` throughout.

| Read | Declared |
|---|---|
| `CallByName(Form1.Label1, "Tag", VbGet)` | |
| `h.obj.Tag` and `h.va.Tag`, and `.Tag` inside `With h.obj` | a `Private Type` with `obj As Object` and `va As Variant` |
| `ao(0).Tag`, `av(0).Tag` and `ac(0).Tag` | `Dim ao(0) As Object`, `av(0) As Variant`, `ac(0) As Control` |
| `ha.ac(0).Tag`, directly and inside `With ha.ac(0)`; `Tag = "10"` only, and `Select Case` directly only | a `Private Type` with `ac(0) As Control` |
| `CallByName(Form1.Combo1, "List", VbGet, 0)` and `CallByName(Form1.List1, "List", VbGet, 0)`, each list holding `"10"`; `X < v` only, and `TypeName` for the ComboBox | |

**Reads that were typed Strings,** each holding `"10"`: `Case Is > 9` took Case Else and `X < v` was True. Holding
`""`, `X = 1` raised **error 13**.

| Read | Declared or set |
|---|---|
| `Form1.Text1.Text`, `Form1.Text1.SelText`, `Form1.Combo1.Text`, `Form1.List1.Text`, `Form1.List1.List(0)` | the form's own controls |
| `Form1.Combo1.List(0)` (`X < v` only) | the form's own control |
| `al(0).Tag`, `Tag = "10"` only | `Dim al(0) As Label`, `Set` from `Form1.Controls("Label1")` (both rows) and, separately, from `Form1.Label1` (`X < v`) |

With `Text1.Text = "T1"` and `Dim at(0) As TextBox` set from `Form1.Controls("Text1")`, `at(0) = 2` and `at(0).Text = 2`
both raised **error 13**.

**A class member through a typed UDT field.** A `Private Type` with `cl As Class1`; `Set ov = New Class1`, with
`Dim ov As Variant`; `Set hc.cl = ov`; `hc.cl.N = 5`. Then `hc.cl.N * 7000` and `hc.cl.P * 7000`, with `P` a
`Property Get` returning the Integer 5, both raised **error 6**.

**A form into an `As Control` reference.**

| Statements | Result |
|---|---|
| `Dim acs(0) As Control`, `Set acs(0) = Form1.Label1`, then `Set acs(0) = Form1` | **error 13**; `TypeName(acs(0))` still `Label` |
| `Dim c As Control`, `Set c = Form1.Label1`, then `Set c = Form1` | **error 13**; `TypeName(c)` still `Label` |
| `Dim aob(0) As Object`, `Set aob(0) = Form1` | no error; `TypeName(aob(0))` `Form1` |

**What it shows.**
- **A read's binding came from the declaration it was read through, not from where the object came from.** A
  control taken from `Controls(...)` read early-bound once stored in an `As Label` or `As TextBox` array. An object
  taken from a Variant read early-bound through an `As Class1` field: its Integer product overflowed.
- **UDT fields and array elements declared `Object`, `Variant` or `Control` read late-bound,** directly and through
  `With` alike.
- **`CallByName`'s result was a Variant** for each control and property tried.
- **TextBox `Text` and `SelText`, ComboBox `Text` and `List(i)`, and ListBox `Text` and `List(i)` read as typed
  Strings early-bound,** as `Tag` and `Caption` do.
- **A form can't be `Set` into an `As Control` reference:** error 13, and the old reference stays. `As Object` takes it.

**What it overturned.** A first-pass review of HexIDE's round 4 suspected that `Set acs(0) = Form1` raising 13 was a
regression. VB6 raises the same 13, so it's right.

#### Slots of any class, `Controls` lookups, `As Form`, parameters and results (2026-12-21, #7539, SP6)

**The question.** Two more first-pass reviews of #7539 (lane g, on rounds 5 and 6) found paths the rows above don't
settle:
- typed slots of other classes and other shapes;
- other spellings of a `Controls` lookup;
- a control array reached through `Controls` or a generic `As Form`;
- a form held in an array;
- parameters and Function results;
- `CallByName`'s call type 3;
- control-class fields in a Type.

**The probes.** Three more `Sub Main` projects, built and run as above, native code and p-code, with identical output:
26 lines at 16:03Z, then 70 and 16 at 18:07Z. The third held only Type fields, so that a compile error there couldn't
take the others' rows with it. It compiled. Each line records `Err`, which was 0 except where a table says otherwise.

The form held:
- `Label1`, its `Tag` `"10"`;
- a control array `Label2(0)`, its `Tag` `"10"`;
- `Label3`, with no `Tag` saved;
- `Text1`, `Combo1` and `List1`, each list holding `"10"`.

`v` was a Variant holding 9. `Class1` had `Public N As Integer`, set to 5, and a `Property Get P() As Integer`
returning 5.

**Late** below means `X < v` was False and `Select Case X` matched `Case Is > 9`: a Variant. **Early** means True and
Case Else: a typed String.

**Typed slots, filled from a late-bound source.** Every Type below is a `Private Type` in a standard module.

| Slot | `Set` from | Read | Result |
|---|---|---|---|
| a Type field `cls(0) As Class1` | `ov`, a Variant holding `New Class1` | `ha.cls(0).P * 7000`, `ha.cls(0).N * 7000` | **error 6**, both |
| a Type field `lab(0) As Label` | `Form1.Controls("Label1")` | `ha.lab(0).Tag` | early |
| a Type field `tb As TextBox`, with `Text1.Text = "T1"` | `Form1.Controls("Text1")` | `ht.tb = 2`, `ht.tb.Text = 2` | **error 13**, both |
| `ReDim rl(0) As Label` | `Form1.Controls("Label1")` | `rl(0).Tag` | early |
| `Dim acb(0) As ComboBox` | `Form1.Controls("Combo1")` | `acb(0).List(0)` | early |
| Type fields `lb As Label` and `cb As ComboBox` | `Form1.Controls("Label1")` and `("Combo1")` | `hl.lb.Tag`, `hl.cb.List(0)` | early; `TypeName` `Label` and `ComboBox` |
| a Type field `vl(0) As VB.Label` | `Form1.Controls("Label1")` | `hl.vl(0).Tag` | early |
| Type fields `c As Control` and `vc(0) As VB.Control` | `Form1.Label1` | `hl.c.Tag`, `hl.vc(0).Tag` | late |

**Forms held in arrays.** `Set ov = Form1`, with `ov` a Variant.

| Declared, and filled with | `X(0).Label1.Tag` |
|---|---|
| `Dim fa(0) As Form` with `Form1`, `Dim fb(0) As Form` with `ov`, `ReDim rfa(0) As Form` with `Form1` | late |
| `Dim f1a(0) As Form1` with `Form1`, `Dim f1b(0) As Form1` with `ov`, `ReDim rf1a(0) As Form1` with `ov` | early |

**`Controls` lookups and control arrays.** `Dim co As Object` with `Set co = Form1.Controls`; `Dim fm As Form` with
`Set fm = Form1`.

| Read | Result |
|---|---|
| `Form1.Controls.Item("Label1").Tag`, `Form1.Controls!Label1.Tag`, `co("Label1").Tag`, `co.Item("Label1").Tag` | late |
| `co("Label2").Item(0).Tag`, `co.Item("Label2").Item(0).Tag`, `co("Label2")(0).Tag`, `Form1.Controls("Label2").Item(0).Tag` | late |
| `fm.Label1.Tag`, `fm.Label2(0).Tag`, `fm.Label2.Item(0).Tag` | late |
| `Form1.Label2.Item(0).Tag` | early |

**Parameters and Function results.** Each `Sub` or `Function` is `Public`, in a standard module. Each argument or
result is `Form1.Label1`, or `Form1` for a form.

| Declared | Read | Result |
|---|---|---|
| `ByVal c As Control`, passed an `As Control` variable and, separately, `Form1.Label1`; `c As Control` (ByRef); `ByVal c As Object` | `c.Tag` | late |
| `ByVal c As Label` | `c.Tag` | early |
| `ByVal fp As Form`; `ByVal fp As Form1` | `fp.Label1.Tag` | late; early |
| a Function `As Control` or `As Object`; `As Label` | `F().Tag` | late; early |
| a Function `As Form`; `As Form1` | `F().Label1.Tag` | late; early |

**`CallByName`.** With `Dim typed As Class1`, `CallByName(typed, "P", VbGet) * 7000` and the same for `N` were each a
**Long 35000**, and `TypeName(CallByName(typed, "P", VbGet))` was `Integer`. Call type 3, `VbMethod Or VbGet`, read
late each time: `CallByName(Form1.List1, "List", 3, 0)`, the same on `Combo1`, and `CallByName(Form1.Label1, "Tag", 3)`.

**An empty `Tag`.** `X = 1` read `Label3.Tag`.
- It raised **error 13** through `Form1.Label3.Tag`, an `As Label` array element, `With Form1.Label3`, and `With` an
  `As Label` element.
- It was **False with no error** through a Type field `As Object`, an `As Object` array element, an `As Control` array
  element, `CallByName(Form1.Label3, "Tag", VbGet)`, and `With` an `As Object` variable.

**What it shows.**
- **The declaration decided, for every class and every shape of slot tried:** a scalar, an array by `Dim` or `ReDim`,
  a Type field, and a Type's array field. A specific class read early, however the object arrived, whether a project
  class or a control class, `VB.`-qualified or not. `Object`, `Variant`, `Control` and a generic `Form` read late.
- **A parameter and a Function result are slots too.** Their own declared type decided, not the argument's binding.
- **A generic `Form` made its controls late-bound,** named, indexed, or through a control array's `.Item`. That held
  for a form in a variable, an array, a parameter or a Function result. `As Form1` kept them early.
- **Every lookup on the `Controls` collection was late-bound,** whatever the spelling, and whether the name was a
  control or a control array. The form's own names read early, `Form1.Label2.Item(0)` among them.
- **`CallByName`'s result was a Variant whatever the call type,** holding the member's own type: an Integer property
  gave an Integer.

**What it overturned.**
- HexIDE's fifth round of #7539 applied the declaration rule to Label and TextBox arrays only. VB6 applies it to
  every class tried, ComboBox and `Class1` included, and to every slot shape tried.
- HexIDE's sixth round read a `ByVal c As Control` parameter and an `As Control` Function result early-bound, because
  it carried the argument's binding in. VB6 reads both late, as it reads an `As Control` variable. An `As Label`
  parameter reads early: the parameter's own declaration decides.
- #3924 refused Type fields declared as a control class other than TextBox, their behaviour unmeasured. VB6 compiles
  `As Label` and `As ComboBox` fields and reads them early, and takes a `Set` into a `VB.Control` or `VB.Label` array
  field.

**HexIDE:** #7539 pins the rows it reproduces, form arrays included (they moved back from #7624; see the next
section). #7617 (`Controls!Name` in a dotted chain) and #7624 (call type 3 on a ComboBox, and control-class Type
fields) hold the rest.

#### A numeric or Boolean `Tag` through every slot, and whole arrays of objects through a Variant (2026-12-21, #7539, SP6)

**The question.** Lane g's review of #7539's round 7b found that every comparison above had set `Tag = "10"`. Does a
numeric or Boolean `Tag` read any differently through those slots? And can a whole array of controls be copied through a
Variant into an array declared as another control class?

**The probe.** One `Sub Main` project, built and run as above, native code and p-code, with identical output: 144 lines
at 20:12Z, 154 at 20:18Z and 202 at 20:20Z, each run adding rows to the one before. `Form1` held `Label1` and a control
array `Label2(0)`. `v` was a Variant holding 9. Every path was read three times, after `Form1.Label1.Tag` and
`Form1.Label2(0).Tag` were set to `10`, to `"10"`, and to `True`. Every `Err` was 0.

**Late** below means `X < v` was False and `Select Case X` matched `Case Is > 9`. **Early** means True and Case Else.

| Read | `Tag = 10` | `Tag = "10"` | `Tag = True` |
|---|---|---|---|
| `TypeName(Form1.Label1.Tag)` | `String` | `String` | `String` |
| `Form1.Label1.Tag`, `Form1.Label2.Item(0).Tag` | early | early | False, matches |
| `o.Tag` with `o As Object`; `Form1.Controls("Label2").Item(0).Tag`; with `co As Object` set to `Form1.Controls`: `co("Label2").Item(0).Tag`, `co("Label2")(0).Tag`, `co.Item("Label2").Item(0).Tag` | late | late | False, matches |
| with `fm As Form` set to `Form1`: `fm.Label2.Item(0).Tag`, `fm.Label2(0).Tag` | late | late | False, matches |
| `c.Tag` in a `Sub` taking `ByVal c As Control`, passed an `As Control` variable and, separately, `Form1.Label1` | late | late | False, matches |
| `fp.Label1.Tag` in a `Sub` taking `ByVal fp As Form`, passed `Form1` | late | late | False, matches |
| a Function `As Control` read as `GetCtl().Tag`; one `As Form` read as `GetFrm().Label1.Tag` | late | late | False, matches |
| `c.Tag` in a `Sub` taking `c As Control` (ByRef), passed an element of `Dim ac(0) As Control`, a Type field declared `c As Control`, and an `As Control` variable | late | late | False, matches |
| `X(0).Label1.Tag` for `Dim X(0) As Form` and `ReDim X(0) As Form`, each `Set` to `Form1` and, separately, to a Variant holding `Form1` | late | late | False, matches |
| the same for `Dim X(0) As Form1` and `ReDim X(0) As Form1` | early | early | False, matches |

**More slots** (22:09Z, the same `Form1`, `Tag = "10"`; native code and p-code identical, every `Err` 0), from lane g's
review of #7539's round 8:

| Read | VB6 |
|---|---|
| with `g As Object` and, separately, `gv As Variant`, each `Set` to `Form1.Controls("Label2")`: `g(0).Tag`, `g.Item(0).Tag`, `gv(0).Tag` (`g(0) Is Form1.Label2(0)` was True) | late |
| `z.Tag` in a `Sub` taking `z As Control` (ByRef), passed a Type field declared `c As Control` that was still `Nothing`, after `Set z = Form1.Label1` inside the `Sub`; and the field itself afterwards | late |
| `fp.Label1.Tag` and `fp.Label2(0).Tag` in a `Sub` taking `fp As Form` (ByRef), passed an element of `Dim a(0) As Form` set to `Form1`; and `a(0).Label1.Tag` itself | late |

**Whole arrays through a Variant.** `Dim s(0) As A, d() As B, x As Variant`, `Set s(0) = Form1.Label1`, `x = s`,
`d = x`, with `Tag = "10"`:

| A | B | `TypeName(x)` | `d = x` | `TypeName(d(0))`, `UBound(d)` | `d(0).Tag` |
|---|---|---|---|---|---|
| `Label` | `Control` | `Object()` | no error | `Label`, 0 | late |
| `Control` | `Label` | `Object()` | no error | `Label`, 0 | early |
| `Label` | `Object` | `Object()` | no error | `Label`, 0 | late |
| `Label` | `Label` | `Object()` | no error | `Label`, 0 | early |
| `Control` | `Control` | `Object()` | no error | `Label`, 0 | late |

**`TypeName` and `VarType` of a Variant holding an object array** (20:28Z, a second project with a class `Class1`;
native code and p-code identical, no errors). `Dim s(0) As T, x As Variant`, `Set s(0)` to an object of that type,
`x = s`:

| `T` | `TypeName(x)` | `VarType(x)` |
|---|---|---|
| `Class1`, `Object`, `Label`, `Control`, `Collection`, `Form`, `Form1`; and `Label` with no element set | `Object()` | 8201 |
| `Variant`, its element `Set` to `Form1.Label1` | `Variant()` | 8204 |

**Whole arrays of other classes through a Variant** (22:00Z and 22:01Z, two more projects whose `Form1` held `Label1`,
`Text1` and `Command1`, each with `Tag = "10"`; native code and p-code identical). The same
`Dim s(0) As A, d() As B, x As Variant`, `x = s`, `d = x`:

| A, element | B | `d = x` | `TypeName(d(0))` | `d(0).Tag` |
|---|---|---|---|---|
| `TextBox`, `Text1` | `Control` | no error | `TextBox` | late |
| `Control`, `Text1` | `TextBox` | no error | `TextBox` | early |
| `TextBox`, `Text1` | `Object` | no error | `TextBox` | late |
| `CommandButton`, `Command1` | `Control` | no error | `CommandButton` | late |
| `Control`, `Command1` | `CommandButton` | no error | `CommandButton` | early |
| `Control`, `Text1` | `Label` | no error | `TextBox` | early |
| `TextBox`, `Text1` | `Label` | no error | `TextBox` | early |
| `Label`, `Label1` | `TextBox` | no error | `Label` | early |
| `Control`, `Label1` | `Object` | no error | `Label` | late |
| `Object`, `Label1` | `Label` | no error | `Label` | early |
| `Object`, `Label1` | `Control` | no error | `Label` | late |
| `Label`, none set | `Control` | no error | `Nothing` | error 91 |
| `Collection`, `New Collection` | `Control` | no error | `Collection` | error 438 |
| `Collection`, `New Collection` | `Label` | no error | `Collection` | **crashed the process** (see below) |
| `Label`, `Label1` | `Collection` | no error | `Label` | not read |
| `Integer`, 7 | `Label` | **error 13**; `d` left unallocated (`UBound` raises 9) | | |
| `Variant`, `Label1` | `Label`, and separately `Control` | **error 13**; `d` left unallocated | | |

**Form and class arrays** (22:06Z, another project with a class module `Class1`; native code and p-code identical).
Copy and `TypeName` only, with no member read after the crash below. Every copy raised no error:

| A, element | B | `TypeName(d(0))` |
|---|---|---|
| `Label`, `Label1` | `Form1` | `Label` |
| `Form1`, `Form1` | `Label` | `Form1` |
| `Form`, `Form1` | `Form1` | `Form1` |
| `Form1`, `Form1` | `Form` | `Form1` |
| `Class1`, `New Class1` | `Label` | `Class1` |
| `Label`, `Label1` | `Class1` | `Label` |
| `Class1`, `New Class1` | `Collection` | `Class1` |
| `Object`, `New Class1` | `Class1` | `Class1` |
| `Class1`, `New Class1` | `Object` | `Class1` |
| `Form1`, `Form1` | `Control` | `Form1` |

**Unset elements** (22:09Z). `Dim s(2) As Label`, `s(0)` set to `Label1`, `s(1)` never set and `s(2)` `Set` to
`Nothing`, copied through a Variant into an `Object()` and, separately, a `Control()`. In both, `d(1)` and `d(2)` each
gave `TypeName` `Nothing`, `IsObject` True, `VarType` 9 and `Is Nothing` True: an element never set and one set to
`Nothing` read the same.

`UBound(d)` was 0 after every copy that succeeded. The one row native code and p-code answered differently was
`Select Case` on a selector that raised an error under `On Error Resume Next`: native code took Case Else and p-code
neither, as [an object used as a value](an-object-used-as-a-value.md) records.

**The crash.** With a `Collection` copied into a `Label()`, reading `d(0).Tag` ended both builds' process with no error
raised and no further output: an early-bound `Label` member read on an object that isn't a control. The probe was rerun
without that read, and without the same read on the `Collection()` destination, to measure the rest. That is a defect,
not behaviour to reproduce.

**What it shows.**
- **A numeric `Tag` is a String `Tag`.** `Tag = 10` stores `"10"`, and every path read it exactly as it read
  `Tag = "10"`.
- **A Boolean `Tag` doesn't tell the bindings apart.** `"True"` compared False with a Variant 9 and matched
  `Case Is > 9` through early and late paths alike, so those rows check only that `Tag` holds a String.
- **The declaration decided for form arrays,** `Dim` or `ReDim`, set directly or through a Variant: `As Form` late,
  `As Form1` early.
- **An array of objects in a Variant is an `Object()`,** 8201, whatever its element class.
- **A Variant carries an array of objects into any object array.** VB6 copied an `Object()` held in a Variant whatever
  the source and destination classes, forms, `Collection` and class modules included, without checking the elements. The
  destination's own declaration decided how its elements read, even when an element was of another class. Only a source
  that isn't an array of objects, `Integer()` or `Variant()`, raised 13.

**What it overturned.** HexIDE's own premise. #7539's round 7 compared main's runtime with the branch's using
`Tag = "10"` only, and found main read the paths above early, as the branch did. With `Tag = 10`, main stored the
number, so it gave VB6's late answer on those paths where the branch didn't. Only the numeric row showed it. Round 8
then copied whole arrays through a Variant only between the Label pairings measured first, as though VB6 checked the
classes. It doesn't check them at all.

**HexIDE:** #7539 pins these rows. `TypeName` of an object array held in a Variant (`Variant()` in HexIDE, `Object()` in
VB6) is #7633.

**Where HexIDE knowingly differs: the crash.** Reading an early-bound control member on an element that isn't a control,
such as `d(0).Tag` with a `Collection` in a `Label()`, raises error 438, "Object doesn't support this property or
method", where VB6 crashed. VB6's crash is a defect, and HexIDE reproduces intended behaviour rather than defects. 438
is what a late-bound read of a missing member gives, here and in VB6 (the `Collection` in a `Control()` row above).

#### Every way a slot is declared, as a specific class and as `Control`, `Form`, `Object` and `Variant` (2026-12-22, #7539, SP6)

**The question.** The sections above measured binding one slot shape at a time, and each HexIDE round on #7539 that
followed met a shape nobody had measured. Does the same rule hold in every declaration form VB6's grammar has, and in
the forms it implies?

**The probe.** 39 `Sub Main` projects, one per declaration form, built and run as above as native code and as p-code at
01:30Z to 01:46Z. Native code and p-code gave identical output, and no `Err` was raised except the error 6 that probe C
looks for. Each project held a class `Class1`, whose `P` returns Integer 5, a second class `Class2`, and `Form1` with
`Label1` and a control array `Label2(0)`, each with `Tag = "10"`. `v` was a Variant holding 9. Each form was declared
with each type below and read with one of three probes:
- **C:** `New Class1` in the slot, then `X.P * 7000`. Early-bound, Integer times Integer overflows with error 6.
  Late-bound, it gives 35000.
- **L:** `Form1.Label1` in the slot, then `X.Tag < v`. True early-bound, False late-bound.
- **F:** `Form1` in the slot, then `X.Label1.Tag < v`. True early-bound, False late-bound.

**Pattern A** is: C read early through `Class1`, and late through `Object` and `Variant`; L early through `Label`, late
through `Control`, `Object` and `Variant`; F early through `Form1`, late through `Form`, `Object` and `Variant`. `T`
below is the declared type, and `X` the probe's object.

| Declaration form | VB6 |
|---|---|
| `Dim s As T` in a `Sub`, `Set s = X`, read `s` | pattern A |
| `Static s As T` | pattern A |
| `Private m As T` at module level | pattern A |
| `Public m As T` at module level | pattern A |
| `Dim s(0) As T`, read `s(0)` | pattern A |
| `Dim s() As T`, `ReDim s(0)`, read `s(0)` | pattern A |
| `ReDim s(0) As T` (declaring), read `s(0)` | pattern A |
| `Private m(0) As T` at module level, read `m(0)` | pattern A |
| `Dim s As New Class1`; `Private m As New Class1` | early, both |
| `Sub P(q As T)` (ByRef), passed a variable `Dim a As T` | pattern A |
| `Sub P(ByVal q As T)`, passed `X` | pattern A |
| `Sub P(Optional ByVal q As T)`, passed `X` | pattern A |
| `Sub P(Optional ByVal q As T)`, omitted, `Set q = X` inside | pattern A |
| `Sub P(Optional q As T)` (ByRef), omitted, `Set q = X` inside | pattern A |
| `Sub P(ParamArray a())`, passed `X`, read `a(0)` | late, each probe |
| `Sub P(a() As T)`, passed `Dim arr(0) As T`, read `a(0)` | pattern A |
| `Property Set PS(ByVal q As T)` in a standard module, `Set PS = X`, read `q` | pattern A |
| `Function F() As T`, read `F()` | pattern A |
| `Function F() As T()`, read `F()(0)` | late, every type and probe |
| `Property Get G() As T` in a standard module, read `G` | pattern A |
| `Property Get G() As T` in a class `Class2`, read `o.G` (`o As Class2`) | pattern A |
| `Function F() As T`, read `F` inside its own body after `Set F = X` | pattern A |
| `Public M As T` in `Class2`, read `o.M` | pattern A |
| Type member `m As T`, read `h.m` | pattern A |
| Type member `m(0) As T`, read `h.m(0)` | pattern A |
| Type member `d() As T`, `ReDim h.d(0)`, read `h.d(0)` | pattern A |
| Type member `d() As T`, filled by `x = src: h.d = x` from `Dim src(0) As T`, read `h.d(0)` | pattern A |
| Type member `m As New Class1`, read `h.m` | early |
| nested Type: `inner As HI`, `HI` holding `m As T`, read `h.inner.m` | pattern A |
| `For Each e In col` with `Dim e As T` over a `Collection` holding `X` | pattern A |
| `With s` on `Dim s As T`, read `.member` | pattern A |
| `With New Class1`, read `.P` | early |
| `col(1)` and `col.Item(1)` of a `Collection` holding `X` (no declaration) | late, both spellings, each probe |
| `Me.P` in `Class2`; `Me.Label1.Tag` in `Form1` | early, both |
| `Label1` and `Label2(0)` in `Form1`'s own code; `Form1.Label2(0)` from a module | early, all three |
| event handler parameter: `Event E(ByVal q As T)` in `Class2`, `RaiseEvent E(X)`, handler `src_E(ByVal q As T)` in `Form1` (`WithEvents src As Class2`) | pattern A |
| `Private WithEvents we As Class2` in `Form1`, read `we.P` | early |
| in `Form1`'s code, `P Label1` and `P Me` to a module `Sub P(q As T)` and `Sub P(ByVal q As T)` | pattern A's L and F cells, ByRef and ByVal alike |
| `P Form1.Label1` and `P Form1` from a module to `Sub P(q As T)` (ByRef) | pattern A's L and F cells |

**Measured first** (01:25Z, two smaller projects, native code and p-code identical), and the same in the matrix:
- a `Function FC(x As Variant) As Control()` and a `Function FL(x As Variant) As Label()`, each returning an array
  through a Variant: `FC(x)(0).Tag` and `FL(x)(0).Tag` both read late;
- a Type member `d() As Class1` filled through a Variant, a Type member `c As New Class1`, and an omitted
  `Optional ByVal c As Class1` set inside: each overflowed, so early;
- in `Form1`'s code, `ReadIt Label1` and `ReadIt Me.Label1` to `Sub ReadIt(c As Control)`, and `ReadF Me` to
  `Sub ReadF(fm As Form)`: late;
- a `Label()` element passed to `Sub PL(c As Label)`: early.
- `ReadIt (Label1)`, with the control in parentheses, didn't compile, native code or p-code: `Type mismatch`. The
  parentheses pass the control's default property, its `Caption`.

**What it shows.**
- **The declaration decided, in every form.** Through a slot declared as a specific class, whether a class module, a
  control class or a form, the read was early. Through `Control`, `Form`, `Object` or `Variant` it was late. How the
  object reached the slot changed nothing: assigned, passed ByRef or ByVal, supplied or omitted and set later, returned,
  iterated, raised in an event, or copied through a Variant.
- **One exception: an array-returning Function's element, indexed directly, read late whatever its declared class.** A
  scalar Function result declared `As Label` read early.
- **A ParamArray element and a Collection item read late.** Neither has a declaration of its own.
- **`Me`, a form's own controls, `As New` (local, module and Type member), `With New` and a `WithEvents` variable read
  early.**

**What it overturned.** The rule as HexIDE first wrote it for #7539's round 9 said a Function result declared as a
specific class reads early. That holds for a scalar result, not for an element of an array result indexed straight from
the call. Round 9 also showed why a matrix was needed: it fixed 135 of these cells and lost 12, all in forms whose
declaration it didn't carry. Those were an omitted `Optional`, a Function's own return variable read in its body, a Type
array filled through a Variant, a Type member `As New`, and a `WithEvents` variable.

**HexIDE:** #7539 pins every cell. Type members declared as a control or form class are still refused under #3924, and
#7624 holds them. `ReadIt (Label1)` is #7667.

#### A Type's `As New` field passed on, a project-qualified class, a bang lookup through a parameter, a form's own Label member, and a class named like a control (2026-12-22, #7539, SP6)

**The question.** #7539's round 10 matched the matrix above in every cell, and its review then found five shapes the
matrix hadn't measured. These are a Type's `As New` field passed to a parameter, a class named with its project
(`As PQ.Class1`), a `!` lookup through a parameter, a form's own `Label` member read through `As Form`, and a project
class named `Image` or `Label`. Does the declaration still decide in each?

**The probe.** Seven `Sub Main` projects, built and run as above as native code and as p-code between 04:10Z and 04:20Z.
Native code and p-code gave identical output. The probes are the matrix's: C overflows with error 6 early-bound and
gives 35000 late-bound, and a `Tag < v` read is True early-bound and False late-bound. `Label1.Tag` was given `"10"`,
and again `10`, in the bang project.

| Shape | VB6 |
|---|---|
| `Private Type T` with `m As New Class1`; `h.m.P * 7000`; `h.m` passed to `Sub RR(q As Class1)` and to `Sub RV(ByVal q As Class1)` | early, all three |
| project `Name="PQ"`: `Dim s As PQ.Class1`; `ByVal q As PQ.Class1`; `q As PQ.Class1`; an omitted `Optional q As PQ.Class1`, set inside; `Function FQ() As PQ.Class1`, read `FQ().P` | early, all five |
| `Form1` passed to `q As Object`, `q As Variant` and `q As Form`, then `q!Label1.Tag < v` and `q.Label1.Tag < v` | late, bang and dot alike |
| `Form1`, and `GF()` declared `As Form1`, passed to `q As Form1`, then `q!Label1` and `q.Label1`; `Dim g As Form1`, `g!Label1`; `Form1!Label1` | early, bang and dot alike |
| in `Form1`: `Public AliasLabel As Label`, set to `Label1`; `Property Get AL() As Label`; `Property Get ALO() As Object`. Read through `Dim fm As Form`: `fm.Label1`, `fm.AliasLabel`, `fm.AL` | late, all three |
| the same through `Dim f1 As Form1`: `f1.AliasLabel`, `f1.AL`; `f1.ALO` | early, early; `ALO` late |
| a project class named `Image`, or `Label`, with `P` returning Integer 5: `Dim s As Image`, `s.P`; `Dim arr(0) As Image`, `arr(0).P` | `TypeName` `Image`; `P` is 5, and `* 7000` overflows, both ways |

The numeric and quoted `Tag` gave the same answers, since a `Tag` holds a String either way (above).

**What it shows.**
- **The rule held in all five shapes.** The declaration of the slot being read decided, and the way the object got there
  didn't. That covers a Type field passed on, a qualified class name, and a Function result passed ByRef.
- **`!` binds as `.` does.** `q!Label1` was late through `Object`, `Variant` and `Form`, and early through `Form1`.
- **A form's own member read through `As Form` is late,** whether it's a control, a public variable declared `As Label`,
  or a getter declared `As Label`. Through `As Form1` the member's own declaration decides: `As Label` early,
  `As Object` late.
- **A project's class takes the name over the control.** A class named `Image` or `Label` bound to the project's class,
  early, in a scalar and in an array alike.

**HexIDE:** #7539's last round pins these rows. A form's own member read through `As Form`, which VB6 reads late, is
#7677.

#### A bang on a held `Controls` collection, `CallByName` with 3, and a project class named `Control` (2026-12-22, #7539, SP6)

**The question.** Astra's review of #7539's round 11 found three more shapes the matrix hadn't measured: a `!` lookup
through a `Controls` collection held in a variable, `CallByName` given the literal call type 3, and a project class
named `Control`. What does VB6 do with each?

**The probe.** Six `Sub Main` projects, built and run as above as native code and as p-code at 08:3xZ, with the matrix's
probes. Native code and p-code gave identical output. `Form1.Label1.Tag` was `"10"` in one project of each pair and `10`
in the other, and the answers matched.

| Read | VB6 |
|---|---|
| `co!Label1.Tag < v`, `co("Label1")…` and `co.Item("Label1")…`, with `Dim co As Object` set to `Form1.Controls` | late (False), all three |
| `cv!Label1.Tag < v`, with `Dim cv As Variant` set to `Form1.Controls` | late |
| `Form1.Controls!Label1.Tag < v` | late |
| `CallByName(Form1, "Label1", VbGet).Tag < v`; `CallByName(Form1.Combo1, "List", VbGet, 0) < v` with `"10"` listed | late, both |
| `CallByName(c, "F", VbGet) * 7000` and `CallByName(c, "F", 3) * 7000`, with `F` a public Integer field holding 5 | 35000, late, both |
| in project `PQ`, a class `Control` whose `P` returns Integer 5: `Dim a(0) As PQ.Control`, `a(0).P * 7000`; `Dim s As PQ.Control`, `s.P * 7000` | error 6, early, both |

**What it shows.**
- **A `Controls` collection's items read late,** through `!`, the default and `Item` alike. Each is a Variant, as a
  Collection's item is.
- **`CallByName` with 3 reads late, as with `VbGet` (2).** Its result is a Variant either way.
- **A project class named `Control` is that class.** Declared with its project's name, it reads early, as `Image` and
  `Label` did in the section above.

**HexIDE:** #7539 pins the `Controls` rows and the `PQ.Control` array. `CallByName` with 3 and `Form1.Controls!Label1`
are #7677's, and #7617 holds the dotted `Controls!Name` form.

## A parameter typed by project-qualified class reads the class's own member (2026-12-22, #7697, `/make`, native and p-code, SP6)

**The probe.** Project `PQ`, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. `Class1` has a public `V` of 22, and implements `IGet`, whose `V` it answers
with 11. One `Class1` was passed as a `Class1`, as an `IGet` and as an `Object`, and each procedure read `q.V`.

| Parameter | passed as `Class1` | as `IGet` | as `Object` |
|---|---|---|---|
| `ByVal q As PQ.Class1` | 22 | 22 | 22 |
| `ByVal q As Class1` | 22 | 22 | 22 |
| `ByVal q As PQ.IGet` | 11 | 11 | 11 |
| `ByVal q As IGet` | 11 | 11 | 11 |
| `ByVal q As Object` | 22 | **11** | 22 |

`ByRef q As PQ.Class1`, passed a `Class1`, read 22. The qualifier changed nothing. An `IGet` passed `As Object` kept its
interface.

## What an array of objects is called (2026-12-22, #7633, `/make`, native and p-code, and IDE, SP6)

`TypeName` and `VarType` of an array declared `As` a class, an interface, `Object`, `Label`, `Control`, `Collection`,
`Form`, `Form1`, `StdFont` and `StdPicture`: **`Object()` and 8201 for all ten** (run on the Win10 guest's console on
2026-12-22 (hexide-docs), as native code, as p-code and in the VB6 IDE). It made no difference whether the array was
read directly or from a Variant, had its element set or not, or was a dynamic array never given a size. An array of
`Variant` is `Variant()` and 8204, even with a `Label` in it.
