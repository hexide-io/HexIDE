## More texts a .frm line can hold: the Single rule tested, TabIndex in hex and an unquoted Tag (2026-11-21, #4988, `/make`, SP6)

**The question.** [What an accepted text reads as, and more texts by type](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#what-an-accepted-text-reads-as-and-more-texts-by-type-2026-11-20-4988-make-sp6)
fitted a rule for a Single: VB6 refuses a text holding any character but digits, `.`, `+`, `-` and `e`, and otherwise
reads the longest number at the text's start, or 0. That page called the rule "fitted to these rows, not one I'd defend
beyond them". It left an upper-case `E` untried, and left three questions open:
- the value `TabIndex = &H3` sets;
- whether an unquoted text on a string property other than Caption is refused;
- more rows where candidate rules disagree.

**The probe:**
- **The software:** VB6 SP6, in the Win10 oracle guest.
- **Phase 1:** one `/make` of a form with:
  - 30 CommandButtons, each with one text as its `Left`, a Single;
  - five CommandButtons, each with one text as its `Tag`.
  The build failed, and its log listed the refused lines.
- **Phase 2:** a `/make` of the form without the refused lines, built native and p-code. Each EXE wrote every
  control's `Left` and `Tag` from `Form_Load`, and the two builds wrote the same 29 lines.
- **TabIndex:** a third form had five CommandButtons with `TabIndex` 0, 1, 2, `&H3` and 4. Native and p-code wrote the
  same five lines.

**`Left`, a Single.** Each value is in whole twips, because `Left` rounds half to even to whole twips (oracle PR
#5161). Where that rounding is what decided the value, the number before rounding is in brackets.

| Text | VB6 | Text | VB6 | Text | VB6 |
|---|---|---|---|---|---|
| `5E` | 5 | `+-5` | 0 | `1e2e3` | 100 |
| `5e2` | 500 | `-+5` | 0 | `.e5` | 0 |
| `5E2` | 500 | `++5` | 0 | `e5` | 0 |
| `5e+2` | 500 | `.5.5` | 0 (0.5) | `.` | 0 |
| `5e-1` | 0 (0.5) | `5..` | 5 | `-` | 0 |
| `1e+` | 1 | `1.5e` | 2 (1.5) | `+` | 0 |
| `1e-` | 1 | `5-5` | 5 | `-.` | 0 |
| `5.e2` | 500 | `5+` | 5 | `-5-` | −5 |
| `1.2.3e2` | 1 (1.2) | `1-2` | 1 | `--5.5e1` | 0 |
| `00012` | 12 | `1e39` | refused, "had an invalid value" | `-1e39` | refused, "had an invalid value" |

- **The rule holds on every new row.** The value is the longest number at the text's start, or 0 where none starts it.
  - An exponent needs a digit: `1e+` and `5E` read 1 and 5.
  - A second sign ends the number: `5-5` reads 5, and `-+5` reads 0.
  - A lone `.`, `+` or `-` reads 0, and so does a text starting with `e`.
- **An upper-case `E` works as `e` does:** `5E2` reads 500, as `5e2` does.
- **A number too big for a Single is refused:** `1e39` and `-1e39` both had "an invalid value".

**`Tag`, a string.**
- **Refused, logged as "Property Tag in G0 must be a quoted string":** `abc`, `5` and `(5)`.
- **`a b` was refused that way too,** and VB6 also logged "Syntax error: property b in G3 was missing an '='".
- **Read:** `"q"` reads `q`.
- So an unquoted Tag is refused as an unquoted Caption is, which answers #4988's open question for Tag.

**`TabIndex = &H3`.** With siblings at 0, 1, 2 and 4, the five buttons read 0, 1, 2, 3 and 4. `&H3` reads 3, and
nothing was renumbered.

**Not measured:**
- an unquoted text on string properties other than Caption and Tag;
- `&H` on other Integer properties;
- characters other than those tried, and texts with leading or trailing spaces.

**Where main differs.** Main `3f3ad5742` ran the phase 2 and TabIndex forms through a Debug `HexIDE.Standalone` on
Windows.
- **TabIndex:** main refuses `&H3`, and its renumbering then reads the buttons as 0, 1, 2, 0 and 3. VB6 reads 0, 1, 2,
  3 and 4.
- **Phase 2:** main never reached `Form_Load` and wrote nothing. It exited with code 0 and printed nothing about why.
  That wasn't investigated: main refuses most of the prefix-rule texts on purpose (slice 3, #5090).

## Lower-case property names, and a decimal comma by the build's locale (2026-12-22, #7596, #7644, `/make`, native and p-code, SP6)

### Lower-case property names (#7596)

**Asked because** HexIDE's carried UpDown reader matches saved property names by exact case. A block saved with
`left = 150` ran at 0, 0.

**The probe.** ca, VB6 SP6 `/make`, native code and p-code, each EXE run on the Win10 guest's console. Form1 holds a Frame
with:
- UpDown1 saved with `left = 150`, `top = 450` and `visible = 0   'False`;
- UpDown2 spelled as VB6 writes it, at 600, 450, with `Visible = 0`;
- Text1, a TextBox saved with `left = 1050`, `top = 450` and `visible = 0`.

UpDown3, on the form, is saved like UpDown1, at 2700, 450.

**The build logged no load error.** In `Form_Activate` and after `Show`, native and p-code alike:

| Control | Left, Top, Width, Height | Visible |
|---|---|---|
| UpDown1 | 150, 450, 255, 495 | False |
| UpDown2 | 600, 450, 255, 495 | False |
| Text1 | 1050, 450, 600, 285 | False |
| UpDown3 | 2700, 450, 255, 495 | False |

**So VB6 matches a saved property name whatever its case,** in an ActiveX control's block as in an intrinsic one's,
inside a container and on the form.

### A decimal comma, by the build's locale (#7644)

**Asked because** #7644 reads a .frm's numbers in the invariant culture. A review of it found that a `Size = 9,75`,
which HexIDE's main reads under de-DE, then fell back to 8. The question was what VB6 makes of a comma there.

**The probe.** fa, VB6 SP6 `/make`, native code and p-code. Form1 holds Labels whose Font blocks save
`Size = 9,75`, `9.75`, `12,5` and `8,25`, and a Line saved with `X1 = 100,5` and `X2 = 200.5`. Each was built twice:
under the guest's en-GB, and with `Set-Culture de-DE` first. The EXE ran on the console and read each `Font.Size` and
`X1` and `X2`. The guest's en-GB was restored afterwards, and its International values matched the copy saved before.

| Saved | Built under en-GB | Built under de-DE |
|---|---|---|
| `Size = 9,75` | **load error**: "Property Size in Font had an invalid value." | 9.75 |
| `Size = 9.75` | accepted | **9.75** |
| `Size = 12,5` | load error | 12 (MS Sans Serif's nearest size, it seems; not checked) |
| `Size = 8,25` | load error | 8.25 |
| `X1 = 100,5` | **load error**: "Property X1 in Line1 had an invalid value." | 100 |
| `X2 = 200.5` | accepted | 200 |
| `Size = Infinity` | load error | load error |
| `Size = 1.234,5` | load error | load error |

A load error fails the build: "Errors during load. … could not be loaded. Build of 'fa.exe' failed." The form's `.log`
names each line. So the en-GB values above come only from those logs. The Infinity and `1.234,5` rows are from two
earlier builds that also held them.

**What it shows:**
- **A period is always a decimal point.** Under de-DE, where the period is the group separator, `9.75` read 9.75, not 975.
- **The build locale's own decimal separator is also accepted.** Under de-DE, a comma reads as a decimal point. Under
  en-GB, a comma is a load error, not a group separator.
- **A group separator isn't accepted** in either locale: `1.234,5` was refused under de-DE too.
- **A Line's coordinates load as whole twips**, with the comma or the period alike.
- **The obvious guess was that a .frm is locale-free,** since VB6 writes `9.75` in its own templates. It is not, for
  reading. What VB6's IDE writes under de-DE needs a save from the IDE, and is not measured here.

**HexIDE.** Main reads a .frm's numbers in the process culture, which is invariant inside the IDE. There, `9,75` would read
as 975, with the comma taken as a group separator (reasoned, not run). Under de-DE in Standalone it read 9.75 (measured
by the review of #7644).

### Lower-case names for the rest of an UpDown's block, and in four other controls' blocks (2026-12-22, #7701, SP6)

**The probe.** One project for each name, and its twin with the name as VB6 writes it, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. No build logged a
load error. Each UpDown sat at 150, 450, beside TextBoxes with `TabIndex` 1 and 2 or 0 and 2.

| Saved in lower case in an UpDown's block | It read | Its twin read |
|---|---|---|
| `width = 600` | `Width` 600 | the same |
| `height = 900` | `Height` 900 | the same |
| `orientation = 1` | `Orientation` 1 | the same |
| `min = 5`, `max = 50`, `value = 7` | 5, 50 and 7 | the same |
| `tabindex = 1` | `TabIndex` 1, between the TextBoxes | the same |
| `tabindex = 0` | `TabIndex` 0 | the same, and so did a block with no `TabIndex` line |

`left`, `top` and `visible = 0` in lower case, in the block of a FlatScrollBar, an Animation, a DTPicker and an
ImageCombo: each read 150, 450 and False.

**So VB6 matched every lower-case name tried here** (scope: the rows above). The `tabindex` rows don't prove that name
is read: an UpDown with no `TabIndex` line gets the first free place, which is what each row holds.

### A number that only starts well, on other properties, and an unquoted String (2026-12-23, #7893, `/make`, native and p-code, SP6, and the IDE)

**The question.** `Left` reads the longest number its text starts with, or 0. Do `Top`, `Width`, `Height` and a Line's ends? Which texts
does that cover? What does `&H` do on an Integer, and an unquoted text on a String? And what does the IDE save? (hexide-docs,
sitting 9.)

| Text | Value | Tried on |
|---|---|---|
| `--5` | 0 | CommandButton `Top`, `Width`, `Height`; Line `X1`, `Y2` |
| `1.5.2` | 2 | the same |
| `5-`, `5e` | 5 | the same |
| `-5-` | -5 | CommandButton `Top`; Line `X1`, `Y2` |
| `705.5.2`; `705-`; `-.` | 706; 705; 0 | CommandButton `Top`, `Width`, `Height` |
| `1.5e` | 2 | Line `X1`, `Y2` |
| `--5-`, `-e5`, `E5`, `..`, `-` | 0 | CommandButton `Left` |
| `-5.5.5`; `1.5-`; `-5e`; `5E+`; `5e+-1` | -6; 2; -5; 5; 5 | the same |
| `1e2-`; `5E2-`; `5e1.5` | 100; 500; 50 | the same |

- **The rule for `Left` holds everywhere it was tried,** with the value rounded to whole twips. A `ScaleWidth` of `5-` on a PictureBox read
  840, its default scale.
- **`&H` reads as hexadecimal on every Integer and Long tried:** `DrawWidth`, `ScaleMode`, `Shape`, `BorderWidth`, `FillStyle`, `Index`, `Alignment`,
  `BackStyle`, `Appearance`, `BorderStyle`, `Value`, `MaxLength`, `HelpContextID`, `TabIndex`, `Max`, `LargeChange` and `Interval`. A trailing `&` is fine.

**An unquoted text on a String property is a load error,** and the property keeps its default. The log says `Property … must be a quoted
string` for `ToolTipText`, `Text`, `PasswordChar`, `DataField`, `Pattern`, `Caption`, `LinkItem` and `Tag`, and for `ToolTipText = 5`.

| `ToolTipText =` | The log |
|---|---|
| `"q" x` | `Syntax error: property x in … was missing an '='.` |
| `"q` and `'q'` | `Property ToolTipText in … could not be loaded.` |

**Two `Tag` lines, one readable:** the readable one stands, whichever comes first. `"good"` then `bad` gave `good`, and so did `bad` then `"good"`. Two
readable ones give the second.

**What the IDE saves:**
- **A position it read only the start of is saved as the number read, with no message.** `Left = 1.5.2` was saved as `2`, `--5` as `0` and `5-` as `5`,
  and `Top` the same.
- **An unquoted `Tag` is a load error,** with a `.log` file, and Ctrl+S then opens Save File As.

## A line that isn't a property, and a text whose quotes don't pair (2026-12-23, #7916, `/make`, p-code, SP6)

**The question.** [A TextBox's text broken over two lines](a-textboxs-multiline-and-scrollbars.md) stops the form from loading. What other
lines does VB6 refuse: one with no `=`, one with something after the closing quote, one with a single quote inside the text?

**The probe.** 34 projects, each a form with a Label and a TextBox: one as it should be, and 33 with a line changed or added. Each was built with `/make`. Where that
made an EXE, it wrote back the form's `Tag`, the Label's `Caption`, `Tag`, `ToolTipText`, `Width` and `Font`, and the TextBox's `Text` and
`Tag`. Where it didn't, the form's own log says why. p-code alone, since nothing here depends on how the code is compiled.

**The answer: every one refuses the form but those in the last table.** `/make` says "Errors during load", and no EXE is made.

| Line in the Label's block | What the log says |
|---|---|
| `Caption = "abc` | Property Caption in Label1 could not be loaded. |
| `Caption = "`, `Caption = """`, `Caption = "a""` | the same |
| `Caption =`, with nothing after it | the same |
| `Tag = "abc`, `ToolTipText = "abc` | the same, with their own names |
| `Caption = abc"` | Property Caption in Label1 must be a quoted string |
| `Caption = "abc" def` | Syntax error: property def in Label1 was missing an '='. |
| `Caption = "a "b" c"` | Syntax error: property b" in Label1 was missing an '='. |
| `Caption = "He said "hi""` | Syntax error: property hi"" in Label1 was missing an '='. |
| `garbage`; `two words`; `Second line"` | Syntax error: property garbage, two or Second in Label1 was missing an '='. |
| `= 5` | Property 5 in Label1 could not be loaded. |
| `Nonsense = 5` | The property name Nonsense in Label1 is invalid. |
| `Width = abc` | Property Width in Label1 had an invalid value. |
| `Width = "900` | Property Width in Label1 could not be loaded. |

**A text over two lines is two errors,** one for each line:

| The second line | Its error |
|---|---|
| `Second line"` | Syntax error: property Second in Text1 was missing an '='. |
| `a = b"` | The property name a in Text1 is invalid. |
| `Tag = b"` | Property Tag in Text1 must be a quoted string |

**On the form itself it's the same,** for `Tag = "abc`, for that over two lines, and for `garbage` among the form's own lines. `garbage`
between two controls stops the whole project: the log says the file could not be loaded.

**So after a closing quote only a comment may follow,** and what follows is otherwise read as the start of the next property.

**What loads:**

| Line | Read back |
|---|---|
| `Caption = "abc"  'note`, and `'a "note"` | `abc` |
| a blank line, and a line that is only `' a note` | nothing changes |
| in a `Font` block, `Name = "Arial` | MS Sans Serif at the block's size of 12, and nothing in the log |

The last is the odd one: the font's name is lost and nobody is told. A `garbage` line in the same block is a syntax error, "in Font".

**HexIDE,** run on main at 7877d6ab3:
- **A text left open** loads with its opening quote, `"abc`, for `Caption`, `Text`, `Tag` and `ToolTipText`, on a control and on the form.
- **`Caption = "abc"  'note`** shows `"abc"  'note`.
- **`Caption = "abc" def`** shows `"abc" def`.
- **`Caption =` and `Nonsense = 5`** load, and so do the two with quotes inside. Those read as somebody meant them: `He said "hi"`.
- **A line with no `=`** is passed over by the designer. The program doesn't run: "Syntax error".

**Not measured:** a `MultiLine` box's text; what the IDE does with such a form, where the page on
[a form that loaded with errors](a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#what-vb6-does-when-you-save-a-form-that-loaded-with-errors)
says what a save keeps.

### The same in a property bag, a UserControl, a library control, a citation and a comment (2026-12-24, #7916, `/make`, p-code, SP6)

**The question.** Does the rule above, that only a comment may follow a closing quote, hold for a citation of the companion file, inside a
`BeginProperty` block, and for a UserControl's own properties? What does a commented-out property do, and a line that only starts like `End`?

**The probe.** 33 projects like those above. Some add a TabStrip with one tab, or a UserControl of the project's own that saves a text
property, `Cap`. The form's `.frx` holds one text, `ABC`, at 0. Each EXE also wrote the tab's caption, and the UserControl's `Tag` and `Cap`.

| Line | Where | VB6 |
|---|---|---|
| `Text = "Form1.frx":0000 def` | TextBox | refused: property def in Text1 was missing an '='. |
| `Text = "Form1.frx":0000 "def"` | TextBox | refused: Text1 has a quoted string where the property name should be. |
| `Text = "Form1.frx":0000  'note` | TextBox | loads `ABC` |
| `Caption = "abc" 'was "Form1.frx":0002` | Label | loads `abc`, and the TextBox's citation at 0 still loads `ABC` |
| `Name = "Arial" def` | Font block | refused: property def in Font was missing an '='. |
| `Name = "Arial" 'x`, and `'x "y"` | Font block | loads as Arial |
| `Name = "` | Font block | loads, as MS Sans Serif at the block's size |
| `Caption = "abc" def`; `garbage` | the tab's block | refused: property def, or garbage, in Tab1 was missing an '='. |
| `Caption = "abc` | the tab's block | **loads, and the tab's caption is empty** |
| `Tag = "abc`; `Tag = "abc" def` | the UserControl | refused, as on a Label |
| `Cap = "own` | the UserControl | refused: Property Cap in UC1 could not be loaded. |
| `Cap = "own" def` | the UserControl | **loads as `own`** |
| `' note = 5`; `' Caption = "`; `' Caption = "zz"` | a Label, a Font block and a tab | a comment: loads, and changes nothing |
| `Endless`; `Beginning`; an `EndProperty` with no block open | Label | refused: property Endless in Label1 was missing an '='. |
| `Endless = 5`; `Beginning = 5` | Label | refused: The property name Endless in Label1 is invalid. |
| `End x` | Label | refused: the file could not be loaded |
| `End 'of it` | Label | ends the Label's block, and the next control loads |

**A library's controls** (2026-12-24, 55 more projects, `/make`, p-code), `MSCOMCTL.OCX`, `COMDLG32.OCX`, `TABCTL32.OCX` and `RICHTX32.OCX`. `x` is a value that loads when it's
written properly:

| Line | Tried on | VB6 |
|---|---|---|
| `P = "x` | a TreeView's `PathSeparator` and `Tag`, a CommonDialog's `FileName`, an SSTab's `TabCaption(0)` and `Tab(0).Control(0)`, a RichTextBox's `TextRTF` | refused: Property P in X1 could not be loaded. |
| `Bogus = "x`, a property it doesn't have | a TreeView, a Label | refused, the same. `Bogus = "x"` loads on the TreeView |
| `P = "x" def` | the same, but `Tag` | **loads as `x`** |
| `Tag = "x" def` | a TreeView | refused: property def in X1 was missing an '='. |
| `P = "x" 'a "note"` | all of them | loads as `x` |
| `Text = "x`, `Caption = "x`, `Key = "x` | a StatusBar's Panel, a Toolbar's Button | **loads, and the property is empty** |
| the same with ` def` after a closed text | those, and a ListView's ColumnHeader | refused, and names the block: property def in Panel1 was missing an '='. |
| `Name = "Courier New` in its Font block, or no `Name` at all | a TreeView | loads, as **Arial** at the block's size. A Label with no `Name` there gets MS Sans Serif |
| `Text = $"Form1.frx":ZZ` | a TextBox | refused: Property Text in X1 must be a quoted string |
| `Text = $"Form1.frx`; `Text = "Form1.frx" 0000` | a TextBox | refused: could not be loaded; property 0000 in X1 was missing an '='. |

**So there are three rules, and they don't depend on which property it is:**
- **A text left open refuses the form,** on any property of any control.
- **Inside a property block it's lost instead,** with nothing said: the property is empty, and a Font has a default name.
- **Something after a closed text refuses the form too,** but on a library control's or a UserControl's *own* property VB6 ignores it. `Tag` isn't one of those: VB keeps it.

### A `Width` or `Height` of `-5-` (2026-12-25, #7893, `/make`, native and p-code, SP6)

**The question.** `-5-` reads as -5 on `Top` and on a Line's ends. What does it do on a `Width` or a `Height`, which can't be negative?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row: a form with one CommandButton. Native and p-code logged the same lines.

| In the file | VB6 |
|---|---|
| `Width = -5-`; `Height = -5-`; both | the form doesn't load: "Property Width in Cb could not be set.", and the same for `Height` |
| `Width = -5` and `Height = -5` | the same |

**So it's read as -5 there too, and refused as -5 is.** (discriminating: the second row beside the first; rules out a refusal of the text itself, which would say the value is invalid)
