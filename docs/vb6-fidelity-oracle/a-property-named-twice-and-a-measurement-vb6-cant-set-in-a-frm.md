## A property named twice, and a measurement VB6 can't set, in a .frm (2026-11-16, #4096, design-time, IDE, SP6)

**The question.** The `.frm` fuzzer (#4096) found forms HexIDE could load but not save stably: a property named twice in
one block, and a measurement too large to convert back. Which line VB6 takes, what it reports, and whether it will save
such a form, decide whether HexIDE may save it or must leave it read-only.

**Method:**
- **`/make`:** a form with a CommandButton, built headless with `/out`. Each form ran as its own project, and its `.log` was read afterwards. Where it built, the EXE read the values back.
- **The IDE:** three of the forms were opened in vb6.exe's IDE in the console session.
  1. Opening the designer (Shift+F7), as that's when the IDE reads the form's designer block.
  2. F5, with `Form_Load` writing the values to a file.
  3. Ctrl+S.

### Item 3: a property named twice in one block

| Form | `/make` | Values read back |
|---|---|---|
| `ClientHeight = 3000`, then `ClientHeight = 4000` | builds, no log | `ScaleHeight` 4005: **the last wins** |
| `ClientHeigHt = 3000`, then `ClientHeight = 4000` | builds, no log | 4005: the names match without regard to case |
| Command1 `Height = 375`, then `Height = 600` | builds, no log | 600 |
| Command1 `Caption = "First"`, then `Caption = "Second"` | builds, no log | `Second` |
| `caption = "First"`, then `Caption = "Second"` | builds, no log | `Second` |

**A duplicate on its own:**
- **Each line is applied in turn, so the last one wins.** Nothing warns.
- **In the IDE, Ctrl+S saves the file in place, with no dialog.** It writes one line, the value the control ends with: `ClientHeight = 4005`, snapped to whole pixels at 15 twips each.

**A duplicate whose value can't be read.** This is the fuzzer's shape.

| Form | `/make` | The IDE |
|---|---|---|
| `ClientHeight = 2000`, then `ClientHeight = abc` | **fails**: "Errors during load", "'Form1.frm' could not be loaded", build failed. The log reads `Line 5: Property ClientHeight in Form1 had an invalid value.` | The same log entry, and a message box, "Errors during load. Refer to '…\Bad2.log' for details". After OK the form opens, `ScaleHeight` is 1995, so **the readable line stands**, and the bad line is skipped. |
| `ClientHeigHt = 0`, then `ClientHeight = abc` | fails the same way, `Line 5` | not opened; going by the row above, it would keep 0 |
| `ClientHeight = abc`, then `ClientHeight = 2000` | fails, `Line 4` | not opened |

So a line VB6 can't read doesn't undo an earlier one. **It costs the whole form in a build, and only that one line in the IDE.**

### Item 5: a measurement too large

| Value | `/make` log |
|---|---|
| Command1 `Height = 40000` | builds; reads back 40000 |
| `Height = 1E+9` | builds; reads back 1E+09 |
| `Height = 2147483520`, the largest Single below 2^31 | builds; reads back 2.147484E+09 |
| `Height = 2147483584`, which is 2^31 as a Single | **fails**: `Line 11: Property Height in Command1 could not be set.` |
| `Height = 2147483647` | fails the same way: 2^31 as a Single |
| `Height = 3.7E+18`, and `3.755555555555555E+18` | fails, "could not be set" |
| `Height = 1E+30` | fails, "could not be set" |
| `Height = 1E+39`, beyond Single | fails, `Line 13: Property Height in Command1 had an invalid value.` |
| `Height = -1`, `-2147483648`, `-2147483649` | fails, "could not be set" |
| Command1 `Left = 3.7E+18`, `Left = 2147483648` | fails, "could not be set" |
| the form's `ClientHeight = 3.7E+18` | fails, `Line 2: Property ClientHeight in Form1 could not be set.` |

**The rules:**
- **The value is read as a Single.** A measurement is set when that Single is below 2^31. 2147483647 rounds up to 2^31 as a Single, so it fails, and 2147483520 is the largest that loads.
- **Height also refuses a negative.**
- **The two messages report different lines:**
  - "had an invalid value": the text isn't a number of the property's type. It names the **property's own line** (13).
  - "could not be set": it parses, but the object refuses it. It names the line of the **object's `Begin`** (11 for Command1, 2 for the form).
- **In the IDE, the refused property is left as if its line were absent.** Command1 with `Height = 3.7E+18` opened with `Height` 0 (F5 read 0), drawn as no button at all, and still in the Properties window's object list.

### What VB6 does when you save a form that loaded with errors

**Ctrl+S on such a form opens Save File As instead of saving.** It was measured on both damaged forms above.
- The dialog starts in the folder above the form's own, under the form's own name.
- The original `.frm` was left untouched.
- Saving to a new name wrote the values the form held: `Height = 0` for the refused button, and `ClientHeight = 1995` for the duplicate with the unreadable line.

The control is the duplicate-only form, which loaded clean: there, Ctrl+S saved in place. So **VB6 won't overwrite a form that loaded with errors unless you choose to.** It asks where to save, which keeps the damaged original unless you pick its name.

**What this overturned.** It was reasonable to guess VB6 refuses a duplicated property, or keeps the first. It takes
each line in turn, silently. And the refusal people remember, "Errors during load", turned out to cost the whole form
only in a `/make` build. The IDE opens the form, leaves the failed lines unset, and then declines to save it in place.

### Which values a .frm line can hold, by the property's type (2026-11-19, #4317, `/make`, SP6)

**The question.** "Had an invalid value" is the log entry for a line VB6 can't read, and the rows above measure one
case of it, `ClientHeight = abc`. Which other texts does VB6 refuse, and does it depend on the property's type?

**The probe.**
- **The software:** VB6 SP6 6.00.9782.
- **The form:** one form holding 28 CommandButtons. Each block names one property twice: a readable value, then the
  text under test on the next line.
- **The types:**
  - Height, a Single, with 15 texts;
  - TabIndex, an Integer, with 4;
  - BackColor, a colour, with 4;
  - Style, an enum, with 3;
  - Caption, a string, with 2.
- **The run:** one `/make` in session 0. It fails, because some lines are refused, and its log lists every refused line
  by number. A line with no log entry was accepted.

| Property | Refused: "had an invalid value" | Accepted: no log entry |
|---|---|---|
| Height (Single) | `abc`, `x`, `Fixed`, `5abc`, `1D2`, `1,5`, `"500"`, `&H10`, `&H10&`, `&O17`, `&H8000000F&` | `1e3`, `--5`, `1.5.2` |
| TabIndex (Integer) | `abc`, `1.5`, `"3"` | `&H3` |
| BackColor | `abc`, `"255"` | `255`, `&H02C0C0C0&` |
| Style (enum) | `abc`, `1.5`, `Graphical` | |
| Caption (string) | `abc` and `5`, logged as "must be a quoted string" | |

- **An empty value,** `Height =` with nothing after it, was logged as "could not be loaded", not "had an invalid value",
  and against the line after it (78 for a value on line 77).
- **What an accepted text sets isn't measured.** The build failed, so nothing read `--5` or `1.5.2` back.

**What it says.**
- **A word is refused for every type,** even the enum's own name: `Graphical` for Style.
- **A quoted value is refused on a property that isn't a string,** even a quoted number.
- **A number isn't always accepted.** An Integer or an enum refuses `1.5`. A Single refuses `1,5`, `1D2`, and `&H` and
  `&O` forms, where an Integer accepts `&H3`.
- **VB6 accepts some texts that don't look like numbers,** `--5` and `1.5.2` on a Single. I have no rule for which.

**Where HexIDE's reader and this disagree,** read from `FormDeserializer.cs` and `VbFrmFormatDeserializer.cs` on main
`d5c6dc78d`, not run:
- **HexIDE can't read these, though VB6 does:** `--5` and `1.5.2` on a Single, `&H3` on an Integer, and `255` on a
  colour.
- **HexIDE reads these, though VB6 refuses them:** `1,5` on a Single, read as a number with a thousands separator, and
  `1.5` on an Integer or an enum.

### An unreadable line before a readable one, or no readable line, in the IDE; and True, False, NaN and Infinity by type (2026-12-02, #4317, IDE and `/make`, SP6)

**The question.** Item 3 opened one shape in the IDE: a readable line, then an unreadable one. What does the IDE do
when the unreadable line comes first, or when no line can be read? And the section above left `True` and `False`
unmeasured, and the next one measured `NaN` and `Infinity` only on a Single.

**The IDE probe.** VB6 SP6 6.00.9782 in the Win10 oracle guest, driven in its console session. Each form held one
CommandButton, Command1, and each case opened the project in a fresh vb6.exe:
1. Shift+F7 opened the designer, and Esc closed any message box.
2. F5 ran the form. Its `Form_Load` wrote `ScaleHeight` and `Command1.Height` to a file and unloaded the form.
3. Ctrl+S, then Esc closed any dialog.

| The form's lines | Opening the designer | The run read | Ctrl+S |
|---|---|---|---|
| `ClientHeight = 3000`, Command1 `Height = 495`: the control | no message | ScaleHeight 3000, Height 495 | saved in place |
| `ClientHeight = 2000`, then `ClientHeight = abc` | "Errors during load". The log: `Line 5: Property ClientHeight in Form1 had an invalid value.` | ScaleHeight 1995 | Save File As |
| `ClientHeight = abc`, then `ClientHeight = 2000` | the same, logged against line 4 | **ScaleHeight 1995** | Save File As |
| `ClientHeight = abc`, then `ClientHeight = xyz` | the same, logged against lines 4 and 5 | **ScaleHeight 3015** | Save File As |
| no `ClientHeight` line | no message | ScaleHeight 3015 | saved in place, as `ClientHeight = 3015` |
| Command1 `Height = abc`, then `Height = 600` | the same, logged against line 12 | **Height 600** | Save File As |
| Command1 `Height = abc`, then `Height = xyz` | the same, logged against lines 12 and 13 | **Height 480** | Save File As |
| Command1 with no `Height` line | no message | Height 480 | saved in place, as `Height = 480` |

- **The message box** reads "Errors during load. Refer to '…\Form1.log' for details", with a warning icon, OK and Help.
- **After Esc closed Save File As,** each of the five forms was byte-identical to what was written.

**What it says:**
- **The IDE takes each readable line in turn, and skips an unreadable one wherever it falls.** A readable line after
  an unreadable one sets the property, just as one before it does.
- **A property with no readable line is left as if it had no line at all.** The form's 3015 and the button's 480 are
  what the rows with the line left out read.
- **Every form with an unreadable line loaded with errors, and Ctrl+S opened Save File As,** as Item 3's form did.

**The `/make` probe.** One form of 14 CommandButtons, each naming one text once, built with `/make`. The build fails,
and its log lists the refused lines. The one accepted text was built again on its own, as native code and as p-code.

| Property | Text | VB6 |
|---|---|---|
| Height (Single) | `True`, `False`, `true` | refused: "had an invalid value" |
| MousePointer (Integer) | `True`, `False`, `NaN`, `Infinity` | refused: "had an invalid value" |
| BackColor | `True`, `False`, `NaN`, `Infinity` | refused: "had an invalid value" |
| Style (enum) | `True`, `False` | refused: "had an invalid value" |
| Style (enum) | `1`, the control | accepted; both builds read back 1 |

- **No type takes these words.** A Single's `NaN` and `Infinity` were refused in the next section. `True` and
  `False` fit *A word is refused for every type*, in the section above.
- **MousePointer stands in for an Integer,** as it did in the next section.

**In HexIDE,** main `2a305dcc5`, read from `IDE/HexIDE.Runtime.Tests/DamagedFormPropertyTests.cs:119-139`, not run:
- **Read-only:** an unreadable line before a readable one, and a property with no readable line, hold the form
  read-only (`UnreadableDuplicate_WithoutEarlierReadableValue_RefusesSave`).
- **Also held:** `True`, `False`, `NaN` and `Infinity` after a readable BackColor (`OtherUnreadableDuplicates_RefuseSave`).
- **Why they were held:** #4317 held these shapes because VB6 hadn't been measured on them.

**Not measured:**
- what Save File As writes for these forms, since measured in the next section;
- other properties and controls in the IDE;
- `Yes`, `No` and other words on a Boolean property.

### What Save File As writes for an unreadable line first, or no readable line (2026-12-02, #4317, IDE, SP6)

**The question.** The section above found that these forms load with errors and Ctrl+S opens Save File As. What does
that save write?

**The probe.** The same forms and VB6 SP6 6.00.9782 in the Win10 oracle guest. Each case opened the project in a fresh
vb6.exe, opened the designer, closed the message box with Esc, pressed Ctrl+S, and typed a new name with its full path
into Save File As. The saved file was read.

| The form's lines | Save File As wrote |
|---|---|
| `ClientHeight = abc`, then `ClientHeight = 2000` | `ClientHeight = 1995`, once |
| `ClientHeight = abc`, then `ClientHeight = xyz`, with `ClientLeft = 60`, `ClientTop = 345`, `ClientWidth = 4800` | `ClientHeight = 3015`, **`ClientLeft = 120`, `ClientTop = 465`, `ClientWidth = 4560`** |
| Command1 `Height = abc`, then `Height = 600` | `Height = 600`, once |
| Command1 `Height = abc`, then `Height = xyz` | `Height = 480` |

- **Save File As writes the values the form holds,** as Item 3's form did. An unreadable line isn't kept.
- **With no readable `ClientHeight`, the form's whole client area is VB6's default,** not only its height. The
  readable `ClientLeft`, `ClientTop` and `ClientWidth` lines were dropped for 120, 465 and 4560.
- **That's what the form with no `ClientHeight` line wrote too.** Its Ctrl+S, in the section above, saved
  `ClientLeft = 120`, `ClientTop = 465`, `ClientWidth = 4560` and `ClientHeight = 3015`, though the file had said 60,
  345 and 4800. The section above recorded only its `ClientHeight`.
- **`ClientHeight = 2000` saved as 1995,** a whole number of pixels, as Item 3's form saved it.

**What resisted explanation.** A bare `Saved.frm` typed into the dialog wasn't saved beside the form. It landed in the
guest's virtual store for the 32-bit system folder, so the cases above typed the full path. Item 3's dialog had started
in the folder above the form's own.

**Not measured:** a form with `ClientWidth`, `ClientLeft` or `ClientTop` missing or unreadable while `ClientHeight` is
readable.

**In HexIDE:** not checked for the client area. #4317 holds these forms read-only today.

### What an accepted text reads as, and more texts by type (2026-11-20, #4988, `/make`, SP6)

**The question.** The section above found texts VB6 accepts that don't look like numbers, but couldn't read their
values, because the build failed. What does each accepted text set? And which other spellings that .NET reads as
numbers does VB6 refuse?

**The probe:**
- **The software:** VB6 SP6 6.00.9782, in the Win10 oracle guest.
- **The form:** 34 CommandButtons, each naming one text once, with no duplicates:
  - 20 on `Left`, a Single;
  - 8 on `MousePointer`, an Integer;
  - 6 on `BackColor`.

  `MousePointer` stands in for an Integer, because duplicate `TabIndex` values would renumber each other.
- **Phase 1:** one `/make` of every text. It fails, and the log lists the refused lines.
- **Phase 2:** a `/make` of only the accepted texts, built native and p-code. Each EXE wrote every control's value from
  `Form_Load`. The two builds wrote the same lines.

| Property | Text | VB6 |
|---|---|---|
| Left (Single) | `--5`, `---5`, `--5.5` | 0 |
| | `1.5.2`, `1.5.2.` | 2 |
| | `1.2.3.4` | 1 |
| | `1..5` | 1 |
| | `5-`, `+5`, `5e`, `5.` | 5 |
| | `1e` | 1 |
| | `.5` | 0 |
| | `1e3` | 1000 |
| | `-5` | −5 |
| | `(5)`, `NaN`, `Infinity` | refused: "had an invalid value" |
| | `- 5`, `5 5` | refused differently: `Syntax error: property 5 in C15 was missing an '='` |
| MousePointer (Integer) | `&H3`, `&H3&` | 3 |
| | `&O7` | 7 |
| | `3.`, `1.0`, `(3)`, `3-`, `--3` | refused: "had an invalid value" |
| BackColor | `255`, `&HFF`, `&HFF&` | 255 |
| | `16777215` | 16777215 (`&HFFFFFF`) |
| | `--255`, `255.0` | refused: "had an invalid value" |

**What it says:**
- **On a Single, a refusal depends on the characters, and the value on the text's start.**
  - Every accepted text uses only digits, `.`, `+`, `-` and `e`.
  - Every text refused as invalid holds some other character: a quote, `&`, `(`, a comma, or a letter other than `e`.
    That includes the rows above, such as `5abc`, `1D2`, `1,5`, `"500"` and `&H10`.
  - The value is the longest number at the start of the text, or 0 when there is none. That's how `--5` gives 0 and
    `1.5.2` gives 1.5.
  - No row contradicts this, but it's a rule fitted to these rows, not one I'd defend beyond them. Other characters,
    and an upper-case `E`, weren't tried.
- **A space ends the value.** `Left = - 5` makes VB6 read `5` as the next property's name, missing its `=`. The
  error is a syntax error, not an invalid value.
- **`Left` keeps whole twips.** `1.5.2` reads back 2 and `.5` reads back 0: 1.5 and 0.5 rounded half to even.
  - These rows don't show whether the rounding is the reader's or `Left`'s.
  - A font's `Size = 8.25` keeps its fraction, so not every Single is rounded.
- **An Integer is stricter than a Single.**
  - It refuses a decimal point, even in `1.0` and `3.`.
  - It refuses a trailing `-` and a doubled `-`, which a Single accepts.
  - Like a Single, it refuses parentheses.
  - It accepts `&H` and `&O`, which a Single refuses.
- **A colour takes a plain decimal and a short `&H`,** as well as the eight-digit `&H…&` VB6 writes. It refuses a
  decimal point.

**Where HexIDE's reader disagrees.** From main `1bec9d018`:
- *Run* in PowerShell: `ParseValue`'s parse of each text, `int.TryParse` and then `double.TryParse` with
  `NumberStyles.Any` less the thousands separator, invariant culture.
- *Read from the code, not run:* what `FormDeserializer` then does with it.

| Text | VB6 | HexIDE's parse | So HexIDE |
|---|---|---|---|
| Single `5-` | 5 | −5 | reads −5 |
| Single `(5)` | refused | −5 | reads −5 |
| Single `NaN`, `Infinity` | refused | NaN, ∞ | reads NaN, ∞ |
| Integer `3.`, `1.0` | refused | 3, 1 | reads 3, 1 |
| Integer `(3)`, `3-` | refused | −3 | reads −3 |
| Single `--5`, `1.5.2`, `5e`, `1e`, `1..5` | 0, 2, 5, 1, 1 | not a number | refuses |
| Integer `&H3`, `&H3&`, `&O7` | 3, 3, 7 | not a number | refuses |
| colour `255`, `16777215`, `&HFF`, `&HFF&` | 255, 16777215, 255, 255 | not a colour | refuses |

The first five rows are values VB6 never sets. The rest are refusals of values VB6 reads.

### A fractional position in twips, and in a container that isn't twips (2026-11-21, #4988, `/make`, SP6)

**The question.** The section above found `Left` keeping whole twips: `.5` read 0, and `1.5.2` read 2. Two things were
left open: whether the rounding is the reader's or the property's, and whether it's always half to even. It also left
open whether a position on a form that isn't in twips reads the same way.

**The obvious guess, and what overturned it.** #4988's slice 3 (#5090) left `Left = .5` open, saying that "HexIDE reads
0.5 twips". That was read from the code and not run, and it was repeated on #4988 as a wrong value on main. Run on main
`084ab0365`, a CommandButton with `Left = .5` reads 0, as VB6's does. Main's model keeps the 0.5 twips. Then reading
`Left` rounds the pixels, times 15, half to even (`ControlPositions.Read`), which I read from the code. The rows below
are where main and VB6 really differ.

**The probes:**
- **The software:** VB6 SP6 6.00.9782, in the Win10 oracle guest.
- **The builds:** each project built with `/make` native and p-code. Each EXE wrote every control's value from
  `Form_Load`, then assigned values to a few controls and wrote what each read back.
- **Native and p-code wrote the same lines in all four probes.**
- **Probe A, a form in twips:**
  - 43 CommandButtons, 7 Labels and 5 Shapes, each with one fractional `Left`, `Top`, `Width` or `Height`, and one
    more CommandButton and Label, with whole values, for the assignments;
  - a Line with fractional ends;
  - assignments of Doubles to a CommandButton's `Left` and `Width`, a Label's `Left` and the Line's `X1`.
- **Probes B and C, a form whose scale isn't twips:** each form ran twice, once as `ScaleMode = 3` (pixels) and once as
  `ScaleMode = 0`.
  - The user scale was `ScaleWidth` 100.5, `ScaleHeight` 50.25, `ScaleLeft` 0.5 and `ScaleTop` −0.25, over a
    `ClientWidth` of 9000.
  - Each value read back was converted to twips with the form's own `ScaleX` and `ScaleY`, after taking off `ScaleLeft`
    and `ScaleTop`.
  - Probe B's user-scale run printed `ScaleX(Left)` without taking off `ScaleLeft`. Its twips there were worked out
    from the printed `Left` in the same way.
- **Probe D, a PictureBox whose scale differs from its form's:** button X sits in the PictureBox, and button Y on the
  form.
  - A pixel form holding a twips PictureBox.
  - A twips form holding a pixel PictureBox.

**In a twips container, at load,** read back with every `TypeName` Single:

| Control and property | .frm text, then what VB6 reads |
|---|---|
| CommandButton `Left` | `.5` 0, `0.5` 0, `1.5` 2, `2.5` 2, `3.5` 4, `4.5` 4, `0.4` 0, `0.6` 1, `0.49` 0, `0.51` 1, `1.49` 1, `1.51` 2, `2.5001` 3, `0.25` 0, `0.75` 1, `100.5` 100, `101.5` 102 |
| | `-0.5` 0, `-1.5` −2, `-2.5` −2, `-0.4` 0, `-0.6` −1, `-0.51` −1 |
| | `3.4999999` 4, `0.50000001` 0, `1.25e1` 12, `1.5e0` 2 |
| CommandButton `Top` | `.5` 0, `1.5` 2, `2.5` 2, `-0.5` 0, `0.6` 1, `3.4999999` 4 |
| CommandButton `Width` | `600.5` 600, `601.5` 602, `600.4` 600, `600.6` 601, `0.5` 0, `1.5` 2 |
| CommandButton `Height` | `300.5` 300, `301.5` 302, `300.6` 301, `0.5` 0 |
| Label `Left` | `.5` 0, `1.5` 2, `2.5` 2, `-0.5` 0, `0.6` 1 |
| Label `Width`, `Height` | `600.5` 600, `300.5` 300 |
| Shape `Left` | `.5` 0, `1.5` 2, `2.5` 2, `-0.5` 0 |
| Shape `Width` | `600.5` 600 |
| Line `X1`, `X2`, `Y1`, `Y2` | `100.5` 100, `101.5` 102, `200.5` 200, `2.5` 2 |

**In a twips container, on assignment** of a Double, with no error on any row:

| Target | Value assigned, then what VB6 reads back |
|---|---|
| CommandButton `Left` | 0.5 0, 1.5 2, 2.5 2, 3.5 4, −0.5 0, −1.5 −2, 0.4 0, 0.6 1, 3.4999999 4, 100.5 100, 0.50000001 0 |
| CommandButton `Width` | 600.5 600, 601.5 602, 600.4 600, 600.6 601 |
| Label `Left` | 0.5 0, 1.5 2, 2.5 2, 3.5 4, −0.5 0, −1.5 −2, 0.4 0, 0.6 1, 3.4999999 4, 100.5 100 |
| Line `X1` | 0.5 0, 1.5 2, 2.5 2, −0.5 0, 0.6 1 |

**In a container that isn't twips, at load.** The .frm value is twips here too, whatever the container's scale. The
pixel and user forms gave the same twips on every row:

| Control and property | .frm text, then the twips VB6 holds |
|---|---|
| CommandButton `Left` (probe B) | `8.5` 8, `9.5` 9, `10.4` 10, `10.6` 10, `.5` 0, `-0.5` 0, `1.5` 1 |
| CommandButton `Left` (probe C) | `10.9` 10, `11.5` 11, `12.5` 12, `0.9` 0, `-1.6` −1, `-1.5` −1, `-2.5` −2, `-0.9` 0, `-30.5` −30, `-31.5` −31 |
| CommandButton `Top`, `Width`, `Height` (probe C) | `-8.9` −8, `41.9` 41, `26.5` 26 |
| Label `Left`, `Top`, `Width` (probe B) | `2.5` 2, `8.5` 8, `41.5` 41 |
| Label `Left`, `Top`, `Width`, `Height` (probe C) | `3.9` 3, `8.9` 8, `42.5` 42, `25.9` 25 |

**In a container that isn't twips, on assignment** to a CommandButton's `Left`, in the container's units:
- **On the pixel form:** 0.5 read 0.5333334 (8 twips), 1.5 read 1.466667 (22), 2.5 read 2.533333 (38), 8.5 read
  8.533334 (128), 0.6 read 0.6 (9), and 0.25 read 0.2666667 (4).
- **On the user-scale form:** 0.5 read 0.5, 1.5 read 1.505, 2.5 read 2.498833, 8.5 read 8.495334, 0.6 read 0.6005, and
  0.25 read 0.2543333.

**Which container decides,** from probe D:

| Form | Control | .frm `Left`, `Top`, `Width`, `Height` | Twips VB6 holds |
|---|---|---|---|
| pixels | X, in a twips PictureBox | `9.5`, `10.6`, `41.5`, `26.5` | 10, 11, 42, 26 |
| pixels | Y, on the form | `9.5`, `2010.6`, `41.5`, `26.5` | 9, 2010, 41, 26 |
| twips | X, in a pixel PictureBox | `9.5`, `10.6`, `41.5`, `26.5` | 9, 10, 41, 26 |
| twips | Y, on the form | `9.5`, `2010.6`, `41.5`, `26.5` | 10, 2011, 42, 26 |

**What it says:**
- **In a twips container, a position is whole twips, rounded half to even after the value becomes a Single.**
  - This holds at load and on assignment alike. So it's the property's rounding, not the reader's, which answers the
    section above.
  - It's the same for windowed CommandButtons, windowless Labels and Shapes, and a Line's ends.
  - **Half to even:** `2.5`, `4.5`, `100.5` and `-2.5` give 2, 4, 100 and −2. Half away from zero would give 3, 5, 101
    and −3.
  - **A Single first:** `3.4999999` gives 4 and `0.50000001` gives 0, because each becomes the Single 3.5 or 0.5
    before rounding. Rounding the Double would give 3 and 1. This is shown for `Left` and `Top` at load, and for `Left`
    assigned on a CommandButton and a Label. The other properties and controls weren't given such a value.
- **In a container whose scale isn't twips, a position read from the .frm truncates toward zero to whole twips.**
  - `-1.6` and `-0.9` give −1 and 0, which rules out rounding down. `11.5` and `-1.5` give 11 and −1, which rules out
    rounding half to even.
  - Pixels and a user scale are measured. Scale modes 2 and 4 to 7 weren't tried.
- **An assignment there still rounds to the nearest whole twip.** Four of the six pixel rows land on half twips, and go
  to even: 7.5 to 8, 22.5 to 22, 37.5 to 38, 127.5 to 128.
- **The control's own container decides, not the form.** A twips PictureBox on a pixel form rounds, and a pixel
  PictureBox on a twips form truncates.

**What resisted explanation.** Why a position loaded into a container that isn't twips truncates, where an assignment
to the same control rounds. I have no rule for it, only the rows.

**Not measured:**
- a value within a Single's precision of a whole twip in a container that isn't twips, such as `10.99999999`;
- scale modes 2 and 4 to 7;
- what the VB6 IDE shows in the Properties window for such a form. What it saves was measured on 2026-11-30, below.

**Where main differs.** Main `084ab0365` ran the same `.frm` files on Windows through a Debug `HexIDE.Standalone`.
Probes A, C and D were run, and B wasn't.
- **Twips container:** every row matches, except the Single rows:
  - at load, `Left` `3.4999999` and `0.50000001` read 3 and 1, and `Top` `3.4999999` reads 3;
  - on assignment, `Left = 3.4999999` reads 3 on the CommandButton and the Label, and `Left = 0.50000001` reads 1 on
    the CommandButton.
- **Container that isn't twips, at load:** main rounds half to even where VB6 truncates.
  - `10.9`, `11.5`, `0.9`, `-1.6`, `-1.5`, `-0.9` and `-31.5` read 11, 12, 1, −2, −2, −1 and −32. VB6 reads 10, 11, 0,
    −1, −1, 0 and −31.
  - The Label's `3.9`, `8.9` and `25.9` read 4, 9 and 26, against VB6's 3, 8 and 25.
  - The CommandButton's `-8.9` and `41.9` read −9 and 42, against VB6's −8 and 41.
  - In probe D, the controls that truncate on VB6, Y on the pixel form and X in the pixel PictureBox, read 10, 11 or
    2011, 42 and 26 on main.
- **Container that isn't twips, on assignment:** all twelve rows match.

**Seen in passing.** Probe D's PictureBox has `Width = 3100` and the default border. Its `ScaleWidth` read 3045 in
twips and 203 in pixels on VB6, and 3040 and 202.6667 on main. The probe didn't read the PictureBox's own `Width`, so
these rows don't say where the 5 twips come from.

**Also seen in passing.** In probe C, `For Each c In Me.Controls` listed the CommandButton W00 before the Label B00 on
VB6, though the .frm has B00 first. Main listed them in the file's order. B00 had no `TabIndex` line. One pair isn't
enough for a rule about the collection's order.

### What VB6's IDE saves for a fractional position (2026-11-30, #4988, IDE, SP6)

**The question.** The section above measured what a program reads at run time, built with `/make`. It left open what
VB6's IDE does with such a form: whether its designer holds the file's fraction, and what it writes on save. That decides
where HexIDE should apply the whole twips, on #4988.

**The rig.** VB6 SP6 6.00.9782 in the Win10 oracle guest. Each form, a CommandButton and a Label on a 4800 × 3600-twip
client, was opened in a fresh vb6.exe. A character was typed and deleted in its code window to make the form dirty, and
`Ctrl+S` saved it.

| Form | Control and property | .frm text, then what the IDE saved |
|---|---|---|
| twips | CommandButton `Left`, `Top`, `Width`, `Height` | `3.4999999` 4, `0.50000001` 0, `1215.5` 1216, `300.5` 300 |
| twips | Label `Left`, `Top`, `Width`, `Height` | `2.5` 2, `601.5` 602, `1200.4` 1200, `300.6` 301 |
| `ScaleMode = 3` (pixels) | CommandButton `Left`, `Top`, `Width`, `Height` | `10.9` 10, `2010.6` 2010, `1215.9` 1215, `375.5` 375 |
| `ScaleMode = 3` (pixels) | Label `Left`, `Top`, `Width`, `Height` | `3.9` 3, `-1.6` −1, `1200.9` 1200, `300.5` 300 |

**What it says:**
- **The IDE saves whole twips, by the same two rules a running program reads.** In twips, the value becomes a Single,
  then rounds half to even: `3.4999999` to 4, `1215.5` to 1216, `2.5` to 2. In pixels, it truncates toward zero:
  `10.9` to 10, `1215.9` to 1215, `-1.6` to −1.
- **Each row fits the rule `/make` found at load** in the section above, which also measured `3.4999999` and
  `0.50000001` on `Left`. This rig doesn't tell whether the designer holds whole twips from the load or rounds as it
  writes. The Properties window would tell, and it isn't measured.
- **The pixel form's positions are still written in twips:** the saved `Width = 1215` is 81 pixels. That agrees with the
  section above, which found a .frm position is twips whatever the container's scale.

**Not measured:**
- what the Properties window shows for such a control before the save;
- whether the IDE also marks a form dirty on load because of a fraction, without the code edit.

### What the Properties window does with a Left, Top, Width or Height out of range (2026-12-02, #5762, design-time, IDE, SP6)

**The question.** The sections above measure what VB6 does with an out-of-range measurement already in a `.frm`. What
does its Properties window do when one is typed? It could refuse the value, clamp it, or take it as written. HexIDE
takes it as written (#5762), and the answer decides the fix.

**The rig.** VB6 SP6 6.00.9782 in the Win10 oracle guest, at 15 twips a pixel, driven in its console session.
- **The form:** a 4800 × 3600-twip twips form holding one CommandButton, Command1, at Left 1200, Top 1200, Width 1215
  and Height 495. Each case opened the project in a fresh vb6.exe.
- **The keys:**
  1. Tab selected Command1 in the designer, and F4 focused the Properties window.
  2. Ctrl+Shift+L, H, W or T, pressed as often as needed, moved to the property's row.
  3. The value was typed and Enter pressed. Esc then closed any message box, and Ctrl+S saved.
- **The control:** Left typed as 1000 saved `Left = 1000`, so the keys reached the row.
- **What was read:** the message box and the grid from screenshots, and the saved `.frm`.

| Property | Typed | Message box | Saved |
|---|---|---|---|
| Left | `-1` | none | `-1` |
| Left | `99990` | none | `99990` |
| Left | `100005`, `200010` | none | `1.00005e5`, `2.00010e5` |
| Left | `-100005` | none | `-1.00005e5` |
| Left | `245745`, `245760`, `300000`, `1000000`, `100000000`, `2147483520` | none | `2.45745e5` |
| Left | `-245760`, `-245775`, `-300000`, `-1000000`, `-100000000`, `-2147483520` | none | `-2.45760e5` |
| Left | `-2147483649` | none | **`2.45745e5`** |
| Left | `2147483648`, `1e15` | "Overflow" | `1200`: unchanged |
| Left | `1E+39` | "Invalid property value" | `1200`: unchanged |
| Width | `300000`, `2147483520` | none | `2.45745e5` |
| Width | `2147483648` | "Overflow" | `1215`: unchanged |
| Width | `-1` | "Invalid property value" | `1215`: unchanged |
| Height | `2147483520` | none | `2.45745e5` |
| Height | `2147483648` | "Overflow" | `495`: unchanged |
| Height | `-1` | "Invalid property value" | `495`: unchanged |
| Top | `2147483520` | none | `2.45745e5` |
| Top | `-300000` | none | `-2.45760e5` |
| Top | `2147483648` | "Overflow" | `1200`: unchanged |

- **The message boxes** are titled "Microsoft Visual Basic". "Overflow" has a warning icon, and "Invalid property value"
  an error icon, each with OK and Help. Those are the texts of VB6's run-time errors 6 and 380, reasoned from the text:
  the box shows no number.
- **Where the box appeared,** the grid still showed the typed text behind it. After Esc, the saved value was the old
  one.
- **The clamped rows** showed `2.45745e5` in the grid, and the status bar read `2.46e5, 1200` with the button moved off
  the form.

**What it says:**
- **A typed position or size is clamped to −16384 to 16383 pixels,** −245760 to 245745 twips at 15 twips a pixel. Left
  and Top take the whole range. Width and Height are clamped at 245745 and refused below zero. Nothing tells the user.
- **It's refused only beyond that:**
  - "Overflow" for a value whose Single is 2^31 or more: `2147483648` and `1e15`. 2147483520, the largest Single below
    2^31, is clamped instead. That's the bound #4096 found at load, above.
  - "Invalid property value" for a negative Width or Height, and for `1E+39`, which is beyond a Single.
  - Either way the property keeps its old value.
- **VB6 writes a position or size of 100000 or more in exponent form,** with six significant digits, trailing zeros kept
  and a lowercase `e`: `1.00005e5`, `2.00010e5`, `-2.45760e5`. 99990 is written in full. That's a different writer from
  the ProgressBar's `Max`, which keeps fixed form up to 1,000,000 and drops trailing zeros (*How VB6's save writes a
  fractional or large Max*, `in-box-controls-the-progressbar.md`). Within the clamped range, six digits hold every whole
  twip, so nothing is lost.

**What resisted explanation.** `-2147483649`, whose Single is exactly −2^31, was clamped to the top of the range,
`2.45745e5`, where `-2147483520` went to the bottom. A sign lost at −2^31 would fit, but I have no measurement that shows
where.

**Not measured:**
- the bound at another scaling. 16383 pixels suggests the bound is in pixels, so at 150% it would be 163830 twips, but
  only 15 twips a pixel was tried;
- a form or container whose scale isn't twips;
- a form's own Left, Top, Width or Height, and other controls;
- a value that isn't a number, such as `abc`;
- what a running program does when it assigns the same values.

**In HexIDE,** read from main `2a305dcc5`, not run:
- `DesignerSizeValidation.Refuses` refuses only a negative Width or Height
  (`IDE/HexIDE.Core/Components/DesignerSizeValidation.cs:8`).
- `DesignPositions.ToPixels` refuses only twips that aren't finite (`IDE/HexIDE.Runtime/AvaloniaInterop/DesignPositions.cs:49`).
- So a typed `1e15` is written to the form as it stands (#5762, measured there).

### A form's own Left, Top, Width and Height typed out of range (2026-12-07, #6140, design-time, IDE, SP6)

**Asked because** the section above measured a CommandButton, and a form is a top-level window, which Windows may bound
differently (#6140).

**The probe.** A clone of the oracle guest (VB6.EXE 6.00.9782), its screen 1920 by 1200 pixels. Each case was a
Standard EXE whose `Form1` was twips, `ClientWidth` 4560, `ClientHeight` 3015, `ClientLeft` 120, `ClientTop` 465 and
`StartUpPosition` 3, loaded from disk in a fresh vb6.exe.
- **The keys:** Shift+F7 opened the designer with the form selected, and F4 the Properties window. Ctrl+Shift+W three
  times reached Width, Ctrl+Shift+H twice Height, Ctrl+Shift+L once Left, and Ctrl+Shift+T twice Top. The value was typed
  and Enter pressed, then Esc, then Ctrl+S.
- **What was read:** the Properties window's edit box and any message box, by window text, and the saved `.frm`. The
  in-range rows confirm each key sequence reached its row.

| Property | Typed | Message box | The row then read | Saved |
|---|---|---|---|---|
| Width | `6000` | none | `6000` | `ClientWidth` 5760 |
| Width | `300000`, `2147483520` | none | `28800` | `ClientWidth` 28560 |
| Width | `2147483648` | "Overflow" | | `ClientWidth` 4560: unchanged |
| Height | `4000` | none | `4000` | `ClientHeight` 3420 |
| Height | `300000`, `2147483520` | none | `18000` | `ClientHeight` 17415 |
| Height | `2147483648` | "Overflow" | | `ClientHeight` 3015: unchanged |
| Left | `1000` | none | `1000` | `ClientLeft` 1125 |
| Left | `300000` | none | `2.45745e5` | `ClientLeft` `2.45865e5` |
| Left | `-300000` | none | `-2.45760e5` | `ClientLeft` `-2.45640e5` |
| Top | `1000` | none | `1000` | `ClientTop` 1470 |
| Top | `300000` | none | `2.45745e5` | `ClientTop` `2.46210e5` |
| Top | `-300000` | none | `-2.45760e5` | `ClientTop` `-2.45295e5` |

- **Each typed Left or Top dropped the `StartUpPosition` line from the save,** so the form went to Manual.
- **The saved `Client` values differ from the typed ones by the window's frame,** read from the rows: Width by 240,
  Height by 580 and 585, Left by 125 and 120, Top by 470 and 465. The 5-twip differences weren't looked into.

**What the rows settle:**
- **A form's Width and Height are bounded by the screen, not by a control's 16383 pixels.** 300000 twips became 28800
  and 18000, which is 1920 and 1200 pixels, this guest's screen. Whether the bound follows a different screen wasn't
  measured, so the rule "the screen's size" is reasoned from one screen.
- **A form's Left and Top take a control's bounds:** 16383 and −16384 pixels, saved in the exponent form, as the section
  above found for a CommandButton.
- **2^31 twips is "Overflow" for a form, as for a control,** and leaves the value unchanged.

**Not measured:** a screen of another size; a form whose ScaleMode isn't twips; Width or Height of `-1`; a form at run
time.

**In HexIDE.** #6140.

### A control or a form with a size line left out (2026-12-03, #6152 and #6147, IDE, SP6)

**The question.** A `.frm` that VB6 writes always holds a control's `Width` and `Height`, and a form's four `Client`
lines. What does the IDE hold and save when one of them is missing? Two rows are measured already, in *An unreadable
line before a readable one, or no readable line, in the IDE* and *What Save File As writes for an unreadable line
first, or no readable line*. A CommandButton with no `Height` line held and saved 480. A form with no `ClientHeight`
line saved VB6's whole default client area.

**The probe.** VB6 SP6 6.00.9782 in the Win10 oracle guest, driven in its console session. Each case opened its project
in a fresh vb6.exe. Shift+F7 opened the designer, F5 ran the form, and Ctrl+S saved it. `Form_Load` wrote each control's
`Left`, `Top`, `Width` and `Height`, or the form's scale, to a file and unloaded the form. No case showed a message
box, and every Ctrl+S saved in place. The values below are read from the saved files. On a twips form, the run read
the same numbers.

**The controls.** Thirteen intrinsic controls on one twips form, each given `Width = 1710` and `Height = 765` (the
ComboBox 315) unless the line was left out:

| Class | No `Width` line | No `Height` line |
|---|---|---|
| CommandButton, TextBox, Frame, Label, CheckBox, OptionButton, PictureBox, Image, Shape | 1200 | 480 |
| ListBox | 1200 | 450 |
| ComboBox | 1200 | 315 |
| HScrollBar | 1275 | 255 |
| VScrollBar | 255 | 1275 |

- **Each line is read on its own.** With no `Width` line, the control kept its `Height` line, and the other way round.
  With neither, it took both values in the table. `Left` and `Top` were kept.
- **No `Left` or `Top` line:** 0, and the save wrote `Left = 0` and `Top = 0`.
- **The save wrote every value,** so the saved files carry `Width` and `Height` lines that the loaded ones didn't.
- **The ListBox's 450 is two whole rows:** 60 twips and two rows of 195 in MS Sans Serif 8.25.
  - **With Arial 12,** whether it was the form's font or the control's own, it was 330: 60 and one row of 270.
  - **With `IntegralHeight = False`,** it was 480.
  - **These fit the rule for Controls.Add's ListBox:** 480 less 60, in whole rows, at least one (*What Add makes*,
    `controls-add-and-controls-remove.md`).
- **Other settings left the table as it is.** With neither line, these took 1200 and 480 too:
  - CommandButton, CheckBox and OptionButton with `Style = 1`;
  - a TextBox with `MultiLine`, `BorderStyle = 0` and `ScrollBars = 3`;
  - a Frame with `BorderStyle = 0`;
  - a Label with `AutoSize` and `BorderStyle = 1`;
  - a PictureBox with `AutoSize` and no picture;
  - an Image with `Stretch` and `BorderStyle = 1`;
  - a Shape with `Shape = 3`.

  A ComboBox with `Style = 1` (Simple Combo) took 315. With Arial 12 on the form or on each control, every class but the
  ListBox kept its row in the table, the ComboBox's 315 included.
- **Inside a container, the values are twips.** In a Frame, they were the table's. In a PictureBox with
  `ScaleMode = 3` (Pixel), the run read a CheckBox, Label and Shape as 80 × 32, a ComboBox as 80 × 21 and a VScrollBar
  as 17 × 85. The save wrote 1200 × 480, 1200 × 315 and 255 × 1275.

**A ListBox in each font Controls.Add was measured in.** Measured after the rows above, in the same way: one twips
form held fourteen ListBoxes, each with `Width = 1710`, no `Height` line, `IntegralHeight` left at its default and a
Font block of its own.

| The ListBox's font | Held and saved | That is 60 twips and |
|---|---|---|
| MS Sans Serif 8.25 | 450 | two rows of 195 |
| MS Sans Serif 9.75 | 300 | one row of 240 |
| MS Sans Serif 12 | 360 | one row of 300 |
| MS Sans Serif 13.5 | 420 | one row of 360 |
| Microsoft Sans Serif 8.25 | 450 | two rows of 195 |
| Tahoma 8.25 | 450 | two rows of 195 |
| Tahoma 9.75 | 300 | one row of 240 |
| Verdana 8.25 | 450 | two rows of 195 |
| Arial 8.25 | 480 | two rows of 210 |
| Arial 9.75 | 300 | one row of 240 |
| Arial 12 | 330 | one row of 270 |
| Times New Roman 12 | 345 | one row of 285 |
| Courier New 9.75 | 300 | one row of 240 |
| Segoe UI 9 | 285 | one row of 225 |

- **Each is the height Controls.Add gave a ListBox on a form in that font** (*What Add makes*,
  `controls-add-and-controls-remove.md`). So a ListBox with no `Height` line follows Add's rule in all fourteen, not
  only in the two fonts above, which read 450 and 330 again here.
- **The run read the same numbers,** and the save wrote a `Height` line for each.

**The form.** The form held no controls, and its file gave `ClientHeight = 2010`, `ClientLeft = 60`, `ClientTop = 345`
and `ClientWidth = 4800`, less the line left out:

| Line left out | The save wrote |
|---|---|
| `ClientWidth` | `ClientHeight = 3015`, **`ClientLeft = 120`, `ClientTop = 465`**, `ClientWidth = 4560` |
| `ClientLeft` | `ClientLeft = 0`; the other three as given |
| `ClientTop` | `ClientTop = 0`; the other three as given |

- **With no `ClientWidth` line, the whole client area is VB6's default,** as it is with no `ClientHeight` line (*What
  Save File As writes*). The readable `ClientHeight`, `ClientLeft` and `ClientTop` were dropped.
- **The position is dropped too.** A form at `ClientLeft = 3000` and `ClientTop = 4000` saved 120 and 465 with no
  `ClientWidth` line. So did one with no `ClientHeight` line. Each did with `StartUpPosition = 0`, and the
  `ClientWidth` one also with 3.
- **The run read** a scale of 4560 by 3015 for every form missing `ClientWidth` or `ClientHeight`. With
  `StartUpPosition = 0`, it read the form's `Left` and `Top` as 0, not 3000 and 4000.

**No `Client` lines at all.** Two more forms, measured the same way after the rows above:

| The form's file | The run read | Ctrl+S saved |
|---|---|---|
| `Caption`, `LinkTopic` and `StartUpPosition = 3`, and no `Client` lines | a scale of 4560 by 3015 | `ClientHeight = 3015`, `ClientLeft = 120`, `ClientTop = 465` and `ClientWidth = 4560`, with `ScaleHeight = 3015` and `ScaleWidth = 4560` |
| An MDI child: `Caption` and `MDIChild = -1`, and no `Client` lines | a scale of 6765 by 3420, in each of three runs | the same four `Client` lines and two `Scale` lines |

- **The MDI child's project** started on it (`Startup="Form1"`), and its MDIForm1 gave `ClientWidth = 9015` and
  `ClientHeight = 6015`.
- **Its designer showed it at 0, 0 and 4800 × 3600** on the toolbar, and the Properties window read `Height` as 3600.
  Ctrl+S from that designer saved the lines, and the guest's write time for `Form1.frm` changed.
- **Ctrl+S straight after the run didn't save it.** The run ended with MDIForm1 unloaded, and Ctrl+S then saved
  MDIForm1 and left `Form1.frm` without the lines. A try that opened Form1's designer before the run left it the same.
  Only opening the designer after the run saved Form1.

So every form missing `ClientWidth` or `ClientHeight`, an MDI child included, took VB6's four values, whatever its other
`Client` lines said. Every one of those forms was sizable, with a title bar and no menu; the next rows show that other
shapes take other values.

**Other window shapes, and a checkbox ListBox.** Measured after the rows above, the same way. Each form's file gave
`Caption = "Form1"` unless the row says otherwise, `ClientHeight = 2010`, `ClientLeft = 60` and `ClientTop = 345`, no `ClientWidth` line, and what the
first column adds:

| The form also had | The run read | Ctrl+S saved `ClientLeft`, `ClientTop`, `ClientWidth`, `ClientHeight` |
|---|---|---|
| `BorderStyle = 0` | a scale of 4800 by 3600; `Width` 4800, `Height` 3600 | 0, 0, 4800, 3600 |
| `BorderStyle = 1` and `MaxButton = 0` | 4710 by 3165; 4800 and 3600 | 45, 390, 4710, 3165 |
| `BorderStyle = 3`, with `MaxButton`, `MinButton` and `ShowInTaskbar` all 0 | 4710 by 3165; 4800 and 3600 | 45, 390, 4710, 3165 |
| `BorderStyle = 4`, with the same three | 4710 by 3165; 4800 and 3600 | 45, 390, 4710, 3165 |
| `BorderStyle = 5`, with the same three | 4560 by 3015; 4800 and 3600 | 120, 465, 4560, 3015 |
| one menu, `mnuFile` | 4560 by 3015; 4800 and **3900** | **225, 870**, 4560, 3015 |
| `Caption = ""` and `ControlBox = 0`, so no title bar | 4560 by 3360; 4800 and 3600 | 120, 120, 4560, 3360 |
| `Caption = ""` alone | 4560 by 3015; 4800 and 3600 | 120, 465, 4560, 3015, and no `Caption` line |
| `ControlBox = 0` alone | 4560 by 3015; 4800 and 3600 | 120, 465, 4560, 3015 |
| `WindowState = 2` | 4560 by 3015; 4800 and 3600 | 120, 465, 4560, 3015 |
| `ScaleHeight = 2010` and `ScaleWidth = 4800` | 4560 by 3015; 4800 and 3600 | 120, 465, 4560, 3015, with `ScaleHeight = 3015` and `ScaleWidth = 4560` |

- **The obvious guess was one default client area for every form,** as the rows above suggested. It holds for a
  sizable frame (`BorderStyle` 2 or 5) with a title bar and no menu, and not otherwise.
- **Without the menu, each fits a form of 4800 by 3600 less its frame:** 120 twips at each side and the bottom, and
  465 at the top, for `BorderStyle` 2 and 5; 45 and 390 for 1, 3 and 4; none for 0; and 120 at the top too with no
  title bar.
- **The title bar goes only when the caption is empty and there's no control box.** Either alone left the sizable
  form's values.

A twips form with all four `Client` lines held three ListBoxes, each with `Width = 1215` and no `Height` line:

| The ListBox | Held and saved |
|---|---|
| `Style = 1` (Checkbox), MS Sans Serif 8.25 | 285 |
| `Style = 1`, Arial 12 | 360 |
| `Style = 0`, MS Sans Serif 8.25 | 450, as in the table above |

- **A checkbox ListBox doesn't take the plain one's height.** 285 is 60 twips and one row of 225 (15 pixels), where
  the plain ListBox's row is 13 pixels; 360 is one row of 300 (20 pixels), where the plain one's is 18.


**What resisted explanation.**
- **The scroll bars differ from Controls.Add's.** Controls.Add makes them 1200 × 240 and 240 × 1200 (*What Add makes*),
  but loaded here with no size lines they were 1275 × 255 and 255 × 1275. The other classes match Add's 1200 × 480,
  its ListBox rule and its ComboBox's 315.
- **An Arial 12 ComboBox held and saved 315,** the height of the default font's.
- **The MDI child ran at 6765 by 3420.** Its MDIForm1's client area was 9015 by 6015, and how the one follows from
  the other wasn't measured.
- **The menu.** The form grew to 3900 high and kept the sizable client area, 4560 by 3015, but at 225 and 870. Neither
  position fits the frame arithmetic above, and a menu bar on another frame wasn't tried.
- **A Fixed ToolWindow (4) took the Fixed Single's values,** and a Sizable ToolWindow (5) the sizable form's, at run
  time too. Why a tool window's frame counts as the other two's wasn't looked into.

**Found along the way.**
- **A ListBox given `Height = 765` held and saved 645,** whole rows in MS Sans Serif 8.25.
- **The save wrote the Label, Image and Shape blocks after the others,** in a form that listed them among them.
- **The PictureBox's `ScaleWidth = 262` was saved as 263.** The probe's value was a pixel short of its client width.

**Not measured:**
- a ComboBox with `Style = 2` (Dropdown List);
- a ListBox in a font other than the fourteen in the table above;
- other controls: the Timer, the Line, the Data and OLE controls, the filesystem controls, in-box ActiveX controls and
  UserControls;
- an MDI form, a UserControl or PropertyPage, and a form that also records its outer `Left`, `Top`, `Width` and `Height`;
- an unreadable `ClientWidth` or `Width` line. An unreadable `ClientHeight` or `Height` line loaded as if there were no
  line (*An unreadable line before a readable one*).

**In HexIDE,** at main `703ac336c`, loaded through `FormDeserializer` and saved through `FormSerializer` in a scratch
program:
- **A control with no `Width` or `Height` line held 0,** and the save wrote no line for it. The exception was a Simple
  Combo, which held 315 from its whole-rows rule.
- **No `Left` or `Top` line:** 0, and no line saved.
- **No `ClientWidth` line:** a width of 0, and the readable three were kept. No `ClientLeft` or `ClientTop` line: 0,
  and no line saved.
- **A ListBox given `Height = 765`** held 765.

### What VB6's IDE writes for a fractional value under a comma-decimal locale (2026-12-22, #7671, IDE, SP6)

**The question.** Built under de-DE, VB6 reads a `.frm`'s fractional values with a comma as well as a period (measured 2026-12-22, docs PR #7662).
Does its IDE then write them with the locale's comma, as `Size = 9,75`, so that the file no longer builds under en-GB?

**The rig.** VB6 SP6 6.00.9782 in the Win10 oracle guest, driven through its console.
- **The form:** `ScaleMode = 0` (User) with `ScaleWidth = 1000.5` over a 4560-twip client and `ScaleHeight = 3015`. It
  holds a Label whose font is MS Sans Serif `Size = 9.75`, and a Line saved at `X1 = 100.5`, `X2 = 500.25`,
  `Y1 = 600.5` and `Y2 = 1200.75`.
- **The steps:** in a fresh vb6.exe, open the designer, then Save Form1.frm As a new file. The same steps ran under
  de-DE, then under en-GB.
- **The locale:** set with `Set-Culture` and checked with a probe EXE started on the same console just before each run.
  Under de-DE it printed `CStr(1.5)` as `1,5`, with `GetUserDefaultLCID` 1031. Under en-GB it printed `1.5`, with 2057.
  The guest's culture was then restored, and `HKCU\Control Panel\International` matched its saved copy.

**The saves.** The two files were byte for byte the same (1225 bytes each, the same hash), and every value used a period:

| Line in the source | Saved under de-DE and en-GB |
|---|---|
| `ScaleWidth = 1000.5` | `ScaleWidth = 1000.5` |
| Font `Size = 9.75` | `Size = 9.75` |
| Line `X1 = 100.5` | `X1 = 100.489` |
| Line `X2 = 500.25` | `X2 = 500.25` |
| Line `Y1 = 600.5` | `Y1 = 600` |
| Line `Y2 = 1200.75` | `Y2 = 1201` |

**What it says:**
- **VB6's IDE writes a period under de-DE.** So a form it saves builds under any locale, though it reads a comma too.
- **The Line's coordinates come back as whole twips, written in the form's scale.** A user unit across is
  4560 / 1000.5 twips:
  - `X1 = 100.5` is 458.04 twips, kept as 458, which is 100.489 units;
  - `X2 = 500.25` is 2280 twips exactly, so it's unchanged;
  - down, a unit is a twip, and 600.5 and 1200.75 became 600 and 1201.

  That fits [the IDE's whole twips for a fractional position](#what-vb6s-ide-saves-for-a-fractional-position-2026-11-30-4988-ide-sp6),
  with 600.5 rounding half to even. Only these four values were tried, so it's a fit, not a rule.

**Not measured:** sv-SE and other comma locales, a `.frx`-held value, and a project saved with Save Project rather than
Save As.

### Negative fractions, and fractions inside a container, on every scale (2026-12-22, #7707, `/make`, SP6)

**The question.** A form on any scale but twips truncates a fractional position
([A fractional `Height` on the other ListBox shapes](a-listboxs-loaded-height-in-whole-rows.md#a-fractional-height-on-the-other-listbox-shapes-2026-12-22-7707-make-and-ide-sp6),
oracle PR #7749). That entry left open whether a negative one truncates toward zero on the five scales it added, and what
a PictureBox on one of them does to the controls it holds.

**The probe.** VB6 SP6 (6.00.9782) on the Win10 guest at 96 dpi, `/make`, native code and p-code, each value read at load
through the container's `ScaleX` and `ScaleY`.
- **A form in each scale** (`ScaleMode` 0 to 7), with CommandButtons at `Left = -120.9`, `Top = -121.5` and at
  `Left = -0.9`, `Top = -1.5`.
- **A twips form holding a PictureBox in each scale.** The PictureBox holds two CommandButtons and a plain ListBox saved at
  `Height = 652.9`, which reads 645 if the line is rounded and 652 if it's truncated.
- **The container's scale against the form's:** a twips PictureBox on an inch form, and a Frame on a pixel form, holding the
  same controls.

| The controls' container | `-120.9` | `-121.5` | `-0.9` | `-1.5` | `121.5` | `181.5` | `1201.5` | `375.9` | List 652.9 |
|---|---|---|---|---|---|---|---|---|---|
| a twips form | **-121** | **-122** | **-1** | **-2** | | | | | |
| a form on any of the other seven scales | -120 | -121 | 0 | -1 | | | | | |
| a twips PictureBox, on a twips or an inch form | **-121** | **-122** | | | **122** | **182** | **1202** | **376** | **645** |
| a Frame, on a pixel form | **-121** | **-122** | | | **122** | **182** | **1202** | **376** | **645** |
| a PictureBox on any of the other seven scales, on a twips form | -120 | -121 | | | 121 | 181 | 1201 | 375 | 652 |

All values are twips. Native code and p-code agreed on every row.

**What it shows:**
- **Truncating is toward zero:** -120.9 becomes -120, and -0.9 becomes 0. Rounding down would give -121 and -1.
- **The control's own container decides, not the form.** A twips PictureBox or a Frame rounds on a form that isn't twips, and
  a PictureBox on another scale truncates on a form that is.
- **A Frame counts as twips,** whatever the form's scale.

**Not measured:** the IDE's save of these rows, a Frame on the other scales, and any other container.

**In HexIDE,** run on a branch from main `c94ade99c` that leaves Frames alone: a control inside a Frame keeps its fraction.

### A decimal comma on an MDI form, and in a UserControl's own properties (2026-12-22, #7768, `/make`, native and p-code, SP6)

**Asked because** VB6 reads a comma in an ordinary form's `Font` `Size` and a Line's coordinates under de-DE, and refuses it under en-GB. HexIDE assumed the
same for these two places.

**The probe.** VB6 SP6 `/make`, as native code and as p-code, on the Win10 guest's desktop on 2026-12-22 (hexide-int). The guest's regional format was set
before VB6 started, and each EXE ran under the format it was built under. The two builds agreed.

| In the file | en-GB | de-DE |
|---|---|---|
| an MDI form's PictureBox, `Font` `Size = 9,75` | doesn't load: "Property Size in Font had an invalid value." | 9.75 |
| a Line in it, `X1 = 100,5` | doesn't load: "Property X1 in Line1 had an invalid value." | 100 |
| a UserControl's own `Font` property, `Size = 9,75`, read by `ReadProperty` | doesn't load: "Property Size in Font had an invalid value." | 9.75 |
| a UserControl's own number, `Num = 2,5` | doesn't load: "Property Num in Box1 had an invalid value." | 2.5, as a Currency |
| each of them with a period | 9.75, 100, 9.75 and 2.5 | the same |

- **So the locale decides, as on an ordinary form,** and a period reads under both.
- **`X1 = 100.5` reads 100** with a period too: half to even, as above.
- **Each message names the property's own line.**
