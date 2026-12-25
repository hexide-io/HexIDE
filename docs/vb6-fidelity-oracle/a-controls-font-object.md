## A control's Font object (2026-10-27, #934)

**The question.** In HexIDE, a Label's or TextBox's `Font` reads Null, and on every other control it reads the font's
name as a String, so `Me.Font.Size` cannot be read. In vb6.exe, which controls have a Font? What is it, what is its
default member, and does assigning one share the object or copy it?

**The probe.** A form holding one of each intrinsic control, none with a Font block, and a Label whose block says Arial
12, Weight 700, Italic. The program reads each control's `Font` into an Object and logs `TypeName`, its members, and
`FontName` and `FontSize`. Then it makes a series of writes. Built native and p-code, run in the probe runner's session,
and every row agreed.

| Control | `Font` |
|---|---|
| The form, Label, TextBox, CommandButton, CheckBox, OptionButton, ComboBox, ListBox, Frame, PictureBox, DriveListBox, DirListBox, FileListBox, Data | `TypeName` **"Font"**: Name "MS Sans Serif", Size the **Currency** 8.25, Bold and Italic False, Weight 400, Charset 0 |
| The same controls' `FontSize` | the **Single** 8.25 |
| The Label with the Arial block | "Arial", Currency 12, Bold True, Italic True, Weight 700 |
| HScrollBar, VScrollBar, Timer, Shape, Line, Image | **438**: they have no Font |

**The default member is Name, and a control's Font is one object:**

| Statement | vb6.exe |
|---|---|
| `v = Label1.Font`, `CStr(Label1.Font)` | the String "MS Sans Serif" |
| `Label1.Font Is Label1.Font` | True |
| `Label1.Font = "Arial"` | sets the name: `Font.Name` and `FontName` read "Arial" |
| `Label1.Font.Size = 12`, then `FontSize` and `Font.Size` | 12 and 12 |
| `Label1.FontSize = 10`, then both | 9.75 and 9.75: the whole-pixel size, as #1343 measured |
| `Label1.FontBold = True`, then `Font.Bold` and `Font.Weight` | True, 700 |
| `Set f = Label1.Font: f.Size = 14`, then `Label1.FontSize` | 14.25: `f` is the Label's own font |
| `Set Text1.Font = Label1.Font`, then `Text1.FontName`, `Text1.FontSize` | Arial, 14.25 |
| then `Label1.Font.Size = 9`, then `Text1.FontSize` and `Text1.Font Is Label1.Font` | **9, True**: the two now share one Font |
| `Set Command1.Font = sf`, a `New StdFont` set to Courier New 11 | "Courier New", 11.25 |
| then `sf.Size = 20`, then `Command1.FontSize` and `Command1.Font Is sf` | **20.25, True**: the control holds the StdFont itself |
| `TypeName(Me.Font)`, and `Me.Font Is Label1.Font` | "Font", False |
| `Set Label1.Font = Nothing` | **380**, and the font is unchanged |

So a Font is an object with Name as its default member, and its Size is a Currency. `Set` makes the control hold the
object it is given, not a copy, so a change through either name reaches every control that holds it. A Font is not
shared with the form until it is set: `form-font-inheritance.md` measured `Command1.Font Is Form1.Font` False too.

### A free-standing StdFont's assignments (2026-11-18)

**The probe.**
- **Build:** vb6.exe 6.00.9782 with MSVBVM60 6.00.9848, `/make` native and p-code in session 0. The two builds logged all 48 rows identically.
- **Each row:** a fresh `Set f = New StdFont`, the row's assignments under `On Error Resume Next`, then the error and every member read back.
- **The starting font** reads MS Sans Serif, 8.25, Weight 400, Charset 0, no flags. It's recorded in "A StdFont in a bag" on the PropertyBag page.
- **Every member is read in every row,** so only the members that changed are shown.

**Name.**

| Assignment | Error | Reads afterwards |
|---|---|---|
| `"Verdana"`, `"Times New Roman"` | none | that name, 8.25, Charset 0 |
| `"Wingdings"`, `"Symbol"` | none | that name, 8.25, **Charset 2** |
| `"Courier"` | none | Courier, **9.75** |
| `"No Such Font"`, `""`, `5` | none | **unchanged**: MS Sans Serif, 8.25 |
| `Null` | **13** | unchanged |

**Not reproduced on 2026-12-12 (#6816):** on a clone of the oracle VM, with the same MSVBVM60 build, a fresh StdFont read **Arial**, 8.25 after each of `"No Such Font"`, `""` and `5`, from session 0 as here and from the logged-on session. [a-fonts-name-assigned-at-run-time.md](a-fonts-name-assigned-at-run-time.md#what-name-does-to-a-font-thats-bold-italic-larger-or-symbol-charset-and-gdis-font-mapper-as-the-rule-2026-12-12-6816-runs-3-to-5-make-native-and-p-code-sp6) has those rows. What makes the two runs differ wasn't found.

**Size.**

| Assignment | Error | Reads afterwards |
|---|---|---|
| `12` | none | MS Sans Serif, 12 |
| `9` | none | **Arial**, 9 |
| `14` | none | **Arial**, 14.25 |
| `7.5` | none | **Small Fonts**, 7.5 |
| `20` | none | **Arial**, 20.25 |
| `1` | none | **Arial**, 1.5 |
| `2048` | none | **Arial**, 2048.25 |
| `2160` | none | **Arial**, 2160 |
| `"11"` | none | **Arial**, 11.25 |
| `0`, `-1` | **380** | unchanged |
| `100000` | **6** | unchanged |
| `"x"`, `Null` | **13** | unchanged |
| `Name = "Arial"`, then `Size = 12` | none | Arial, 12 |
| `Name = "Arial"`, then `Size = 7` | none | Arial, **6.75** |

**Bold, Italic, Underline and Strikethrough.**

| Assignment | Error | Reads afterwards |
|---|---|---|
| `Bold = True`, then `Bold = False` | none | Bold False, Weight 400, and Name **Arial** |
| `Bold = 1`, `Bold = "True"` | none | Bold True, Weight 700, and Name **Arial** |
| `Bold = Null` | **13** | unchanged |
| `Italic`, `Underline` or `Strikethrough = True`, then `= False` | none | that flag False, Name MS Sans Serif |

**Weight.**

| Assignment | Error | Reads afterwards |
|---|---|---|
| `0`, `100`, `550` | none | Weight **400**, Bold False |
| `551`, `900`, `1000` | none | Weight **700**, Bold True, Name MS Sans Serif |
| `700` | none | Weight 700, Bold True, and Name **Arial** |
| `-1`, `32767` | **380** | unchanged |

**Charset.**

| Assignment | Error | Reads afterwards |
|---|---|---|
| `0`, `1` | none | Charset 0, MS Sans Serif |
| `128` | none | Charset 128, Name **MS PGothic** |
| `255` | none | Charset 255, Name **Arial** |
| `256`, `-1` | **380** | unchanged |
| `Name = "Verdana"`, then `Charset = 2` | none | Charset 2, Name **Wingdings** |

**What these say, read as measured:**
- **A failed assignment changes nothing.** Every error row reads the starting font afterwards.
- **A name with no font behind it is not an error:** the font keeps its name.
- **Size and Weight are rounded to what the font has,** and the font named can change with them. MS Sans Serif keeps 12, but 9, 14 and 20 read as Arial, and 7.5 reads as Small Fonts.
- **Weight reads only 400 or 700.** 550 and below read 400; 551 and above read 700.
- **Charset can change the name:** 2 gives Wingdings, 128 MS PGothic, 255 Arial.

**What resisted explanation.** `Weight = 700`, `Bold = 1` and `Bold = "True"` leave the name reading Arial, and so does `Bold = True` then `False`. But `Weight = 551`, `900` and `1000` leave it reading MS Sans Serif, with the same Weight 700 and Bold True. Measured, but no rule I would defend.

**Not measured:**
- the same assignments on a control's Font;
- Sizes between those above;
- names outside ASCII;
- a machine with another ANSI code page.

### A form's own Font, unqualified, in its code (2026-12-12, #6816, `/make`, native and p-code, SP6)

**The question.** In a form's code, is a bare `Font` the form's Font, and can a program assign through it? A real
program sets `Font.Name` and `Font.Size` in its `Form_Load`, which HexIDE stops with 424, "Can't find variable Font".

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, run on the guest's console. Both builds logged every row
  identically.
- **The form:** Label1, with no Font block, on a form with no Font block of its own. The form is the startup object,
  and its `Form_Load` ran each row under `On Error Resume Next`, in the order below.

| Row | VB6 |
|---|---|
| before any change: `Me.Font.Name`, `Me.Font.Size`, `Label1.Font.Name` | "MS Sans Serif", 8.25, "MS Sans Serif" |
| `Font.Name = "Arial"`, then `Me.Font.Name` | "Arial" |
| `Font.Size = 12`, then `Me.Font.Size` | 12 |
| `Font.Bold = True`, then `Me.FontBold` | True |
| then `Me.FontName`, `Me.FontSize` | "Arial", 12 |
| then `Label1.Font.Name`, `Label1.Font.Size` | "MS Sans Serif", 8.25 |
| `Me.Font.Name = "Courier New"`, then `Font.Name` | "Courier New" |
| `Font Is Me.Font` | True |
| `TypeName(Font)` | "Font" |
| `FontName = "Arial"`, then `Font.Name` | "Arial" |
| at the end: `Font.Name`, `Font.Size`, `Font.Bold` | "Arial", 12, True |

So in this form's code, a bare `Font` is `Me.Font`, for reads and for assignments to its members. Changing it left
Label1's font as it was, though Label1 took the form's font when the form loaded, as
[form-font-inheritance.md](form-font-inheritance.md) records (scope: the rows above).

**Not measured:** `Set Font = ...` unqualified; a bare `Font` in a UserControl's or a class's code; a bare `Font` in a
form that has a control named `Font`.

### Every member written, on nine controls and a form, and `Set` to Nothing (2026-12-22, #7585, `/make`, native and p-code, SP6)

**The question.** The section on a free-standing StdFont left "the same assignments on a control's Font". HexIDE refuses
most of them, and `Underline` and `Strikethrough` reads (#7585). It also refuses `Set Me.Font = Nothing`, which wasn't
measured.

**The probe** (hexide-docs). A Label, TextBox, CommandButton, CheckBox, OptionButton, Frame, ListBox, ComboBox and
PictureBox, each twice: once with no Font block, and once with Arial 12, bold and underlined. Every row read all eight
members back through `Font`, then `FontName`, `FontSize`, `FontBold`, `FontItalic`, `FontUnderline` and
`FontStrikethru`. Built and run on the Win10 guest's console. The two builds agreed.

**The nine kinds of control gave the same answers in every row:**

| Assignment, in this order | Saved with no Font block | Saved as Arial 12, bold, underlined |
|---|---|---|
| as loaded | MS Sans Serif 8.25, Weight 400, nothing else set | Arial 12, Weight 700, Underline True |
| `Font.Underline = True`, `Font.Strikethrough = True`, `Font.Italic = True` | each reads True | each reads True |
| `Font.Bold = True` | Weight 700 | Weight 700 |
| `Font.Size = 14` | **13.5** | **14.25** |
| `Font.Bold = False` | Weight 400 | Weight 400 |
| `Font.Weight = 700`, then `400` | Bold True, then False | Bold True, then False |
| `Font.Charset = 161` | **the name becomes Arial**, Charset 161 | Arial, Charset 161 |
| `Font.Underline = False` | False, the rest unchanged | the same |

**The scalar aliases always agreed with the object,** and the object is live both ways: `CmA.FontUnderline = True`
showed in a variable holding `CmA.Font`, and `f.Size = 18` through that variable showed in `CmA.FontSize`.

**Values,** each assigned to Arial 12 with nothing else set. A Label, a TextBox and the form gave the same in every row:

| Member | Taken | Refused |
|---|---|---|
| `Size` | 0.5, 1 and 1.4 as 1.5; 8.4 as 8.25; 9; 10.3 as 10.5; `CCur(11)` and `CDate(11)` as 11.25; 1638; 1639 as 1638.75; 2160; 3000; `"12"` | 380: 0, -1, Empty, True. 6: 70000. 13: `"abc"`, `""`, Null, a form, an array, an Error value |
| `Bold` | True for 5, 0.4, 0.6, `"True"` and `"1"`; False for 0 and Empty | 13: `"x"`, Null, a form, an array, an Error value |
| `Underline` | True for 5 and 0.6; False for Empty | 13: `"x"`, Null |
| `Weight` | 400 for 0, 1, 100, 300, 549, 550, 550.5 and Empty; 700 for 551, 600, 900, 1000 and `"700"` | 380: -1, 1001, 32767, True. 6: 40000. 13: `"x"`, Null |
| `Charset` | 0 for 0, 1 and Empty; 2, as Wingdings; 128, as MS PGothic; 161; 204; 238; 255; `"161"` | 380: 256, -1. 6: 40000. 13: Null |

- **A refused value changes nothing.**
- **Null is 13 for every member,** as for a free-standing StdFont, and not 94.
- **Between a charset and a name, order matters.** In the row after `Charset = 128`, `Name = "Arial"` was assigned while
  the Charset was still 128, and the name read MS PGothic.

**`Set` and `Let` of the whole Font:**

| Statement | Result |
|---|---|
| `Set Form1.Font = Nothing`, the same through `As Object`, and `Set Me.Font = Nothing` | **380**, font unchanged |
| `Set` a Label's or a PictureBox's `Font = Nothing` | 380, font unchanged |
| `Form1.Font = Nothing`, a Let | 13 |
| `Set Form1.Font = Form1` | 13 |
| `Set Form1.Font = New StdFont` | MS Sans Serif 8.25, plain. The controls keep their own fonts |
| `Set LbA.Font = TxA.Font`, then `TxA.Font.Size = 14` and `.Underline = True` | both controls change: they share the object |

**A list's height after its font grows:** a ListBox 495 high, given `Font.Size = 18`, became **60** high. A ComboBox
became 555. A list *loaded* that low in a large font is given one row, so 60 was a surprise. Measured, but no rule I
would defend.

**Not measured:** a printer's font; a Font held by a control that has been removed.

### `Font.Size = 9` depends on the font (2026-12-23, #7585, `/make`, native and p-code, SP6)

**The question.** A row above has `Label1.Font.Size = 9` reading back as 9, and `FontSize = 9` is 8.25. Do the two differ? (hexide-docs, on the Win10 guest, at 96 DPI.)

| The font | Set | `Font.Size` and `FontSize` then |
|---|---|---|
| MS Sans Serif | `Font.Size = 9` | **8.25** |
| MS Sans Serif | `Font.Size = 12` | 12 |
| Arial | `Font.Size = 9` | 9 |

**They don't differ.** MS Sans Serif is a bitmap font with no 9-point size, and both give the nearest one it has. The row above had put the Label in Arial first. It's right, and was read here
as a rule about `Font.Size`, which had HexIDE storing a 9 that VB6 never gives this font.

## A ListView's Font, written at run time (2026-12-22, #7585, `/make`, native and p-code, and IDE, SP6)

**The question.** The sections above wrote the fonts of VB6's own controls. A ListView is an OCX: are its `Font`'s
members written the same way, and has it the scalar aliases?

**The probe.** `LvA` started as MS Sans Serif 8.25, run on the Win10 guest's console on 2026-12-22 (hexide-docs), as
native code, as p-code and in the VB6 IDE, in this order. `f` is a `New StdFont`, and `o` the ListView in an `Object`
variable.

| Statement | `LvA.Font` then |
|---|---|
| `Form1.LvA.Font.Size = 14` | MS Sans Serif 13.5, plain, Weight 400, Charset 0 |
| `Form1.LvA.Font.Name = "Arial"` | Arial 13.5, plain, Weight 400, Charset 0 |
| `Form1.LvA.Font.Bold = True` | Arial 13.5, bold, Weight 700, Charset 0 |
| `Form1.LvA.Font.Italic = True` | Arial 13.5, bold, italic, Weight 700, Charset 0 |
| `Form1.LvA.Font.Underline = True` | Arial 13.5, bold, italic, underline, Weight 700, Charset 0 |
| `Form1.LvA.Font.Strikethrough = True` | Arial 13.5, bold, italic, underline, strikethrough, Weight 700, Charset 0 |
| `Form1.LvA.Font.Weight = 400` | Arial 13.5, italic, underline, strikethrough, Weight 400, Charset 0 |
| `Form1.LvA.Font.Charset = 161` | Arial 13.5, italic, underline, strikethrough, Weight 400, Charset 161 |
| `Set Form1.LvA.Font = Form1.TxB.Font` | MS Sans Serif 8.25, plain, Weight 400, Charset 0 |
| `Form1.TxB.Font.Size = 18` | MS Sans Serif 18, plain, Weight 400, Charset 0 |
| `Set Form1.LvA.Font = Nothing` | MS Sans Serif 8.25, plain, Weight 400, Charset 0 |
| `Set Form1.LvA.Font = f` | MS Sans Serif 8.25, plain, Weight 400, Charset 0 |
| `f.Size = 20` | MS Sans Serif 19.5, plain, Weight 400, Charset 0 |
| `Form1.LvA.Font = f` | MS Sans Serif 19.5, plain, Weight 400, Charset 0 |
| `Set Form1.LvA.Font = Form1` | **13**; MS Sans Serif 19.5, plain, Weight 400, Charset 0 |
| `Form1.LvA.Font = Nothing` | **13**; MS Sans Serif 19.5, plain, Weight 400, Charset 0 |
| `o.FontSize = 10` | **438**; MS Sans Serif 19.5, plain, Weight 400, Charset 0 |
| `o.FontName = "Tahoma"` | **438**; MS Sans Serif 19.5, plain, Weight 400, Charset 0 |
| `Set o.Font = Form1.TxB.Font` | they're the same object |

- **Each member is written as a Label's is,** rounding to the bitmap font's sizes included.
- **`Set` shares the object:** changing `TxB.Font.Size` or `f.Size` afterwards changed the ListView's.
- **`Set LvA.Font = Nothing` is accepted,** and gives MS Sans Serif 8.25. A Label refuses it with 380.
- **It has no `FontSize`, `FontName` or `FontBold`.** Reading or writing one through an `Object` is 438.
