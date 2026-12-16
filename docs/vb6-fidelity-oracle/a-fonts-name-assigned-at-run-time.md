## A Font's Name assigned at run time, on a form and a Label (2026-12-12, #6816, `/make`, native and p-code, SP6)

**The question.** #6816's program assigns `Font.Name` on its form. HexIDE assigns a control's Font only the names
measured so far: Times New Roman on a ListView, and the free-standing StdFont rows on
[a-controls-font-object.md](a-controls-font-object.md). Which names does a form's or a Label's Font take? How does it
spell them back, and what else changes with them?

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, run on the guest's console. Both builds logged every row of both
  runs identically.
- **The form:** Label1, with no Font block, on a form with no Font block of its own. The form starts as MS Sans Serif,
  8.25, Charset 0, Bold False, Weight 400. Each row ran in `Form_Load` under `On Error Resume Next`, and none raised an
  error.
- **Run 1:** for each name, the form's `Font.Name` is set to "Arial", then to the name, and `Font.Name` and `FontName`
  are read. The same is then done on `Label1.Font`.
- **Run 2:** for each row, the form's Font is set to the start name, Size 8.25 and Bold False. Then the name is
  assigned, and Name, Size, Charset, Bold and Weight are read.
- **The guest's fonts:** every name below except "NoSuchFont", " Arial" and "" is one of the 154 that `Screen.Fonts`
  lists on this guest, spelled as it spells them. [the-screen-object.md](the-screen-object.md) has that list's rows.

**Run 1.** The form and Label1 read the same in every row.

| Name assigned, after "Arial" | `Font.Name`, `FontName`, and `Label1.Font.Name` |
|---|---|
| `"Tahoma"`, `"Verdana"`, `"Segoe UI"`, `"Times New Roman"`, `"Wingdings"` | that name |
| `"Fixedsys"`, `"MS Sans Serif"`, `"Courier"`, `"Arial Black"`, `"Segoe UI Light"` | that name |
| `"arial"` | **"Arial"** |
| `"COURIER NEW"` | **"Courier New"** |
| `"NoSuchFont"`, `" Arial"`, `""` | "Arial" |

**Run 2,** on the form's Font.

| Start | Name assigned | Name | Size | Charset | Bold | Weight |
|---|---|---|---|---|---|---|
| Arial | `"Tahoma"` | Tahoma | 8.25 | 0 | False | 400 |
| Arial | `"Courier"` | Courier | **9.75** | 0 | False | 400 |
| Arial | `"Fixedsys"` | Fixedsys | **9** | 0 | False | 400 |
| Arial | `"MS Sans Serif"` | MS Sans Serif | 8.25 | 0 | False | 400 |
| Arial | `"Wingdings"` | Wingdings | 8.25 | **2** | False | 400 |
| Arial | `"Symbol"` | Symbol | 8.25 | **2** | False | 400 |
| Arial | `"Arial Black"` | Arial Black | 8.25 | 0 | **True** | **900** |
| Arial | `"Segoe UI Light"` | Segoe UI Light | 8.25 | 0 | False | **300** |
| Arial | `"Segoe UI Semibold"` | Segoe UI Semibold | 8.25 | 0 | **True** | **600** |
| Arial | `"@Malgun Gothic"` | @Malgun Gothic | 8.25 | 0 | False | 400 |
| Tahoma | `"NoSuchFont"` | **Arial** | 8.25 | 0 | False | 400 |
| Tahoma | `""` | **Arial** | 8.25 | 0 | False | 400 |
| Tahoma | `" Arial"` | Arial | 8.25 | 0 | False | 400 |
| Tahoma | `"arial"` | Arial | 8.25 | 0 | False | 400 |

**What the rows show.**
- **A name that `Screen.Fonts` lists is taken in any case, and reads back as the list spells it** (discriminating:
  `"arial"`, `"COURIER NEW"`; rules out a name kept as written). That includes raster families, GDI's separate
  families for a typeface's weights such as "Segoe UI Light", and an "@" name.
- **On a form's Font, a name the list doesn't hold reads back "Arial", even from Tahoma** (discriminating:
  `"NoSuchFont"`, `""`; rules out the name left unchanged). That differs from a free-standing StdFont, which
  [a-controls-font-object.md](a-controls-font-object.md) found unchanged after "No Such Font" and "". Whether "Arial"
  is VB6's choice or Windows' font mapper's on this guest wasn't measured. `" Arial"` can't say whether the space was
  trimmed or the name missed the list.
- **The new family can change the other members** (scope: the rows above):
  - a raster family's Size moved to 9.75 for Courier and 9 for Fixedsys, and stayed 8.25 for MS Sans Serif;
  - Wingdings and Symbol set Charset 2;
  - Arial Black, Segoe UI Light and Segoe UI Semibold set Weight to 900, 300 and 600. Bold read True at 600 and 900,
    and False at 300 and 400.

**Not measured:**
- run 2's members on a Label's Font, rather than the form's;
- a face of weight 500;
- a name with a trailing space;
- a family installed or removed while the program runs;
- `FontName = ...` with these names.

### What Name does to a font that's bold, italic, larger or symbol-charset, and GDI's font mapper as the rule (2026-12-12, #6816, runs 3 to 5, `/make`, native and p-code, SP6)

**The question.** The runs above assign Name to a plain, regular-weight font. A rule for Name also has to say what
happens to the members the program set before it: does Bold survive a new family? Does a size the new family can't
draw move? And which of the members the new family sets win over the old ones? Run 2 can't tell "the new family's
weight replaces the old" from "the old weight is kept unless the family has its own", because it always started from
400.

**The probe.**
- **Build:** VB6 SP6 with MSVBVM60 6.00.9848, `/make`, native code and p-code, on a clone of the oracle VM (Windows 10
  19044, oleaut32 10.0.19041.985). Both builds logged every row of all three runs identically.
- **Run 3:** for each row, the font is reset to Arial with no flags, set to the start name and size, and given the
  start's Bold, Italic, Underline and Strikethrough. It is read, the name is assigned, and it is read again. The rows
  ran on the form's `Font`, on `Label1.Font`, and on a `New StdFont`, all in `Form_Load`, in the logged-on session.
  **The three gave the same result in every row,** so the table shows each row once.
- **Run 4:** an unknown name on a font that has had no assignment: the form's Font, Label1's, a fresh `New StdFont`,
  and a StdFont that was then `Set` as Label1's Font.
- **Run 5:** a `New StdFont` in a project with only a module and `Sub Main` as its startup, so no form loads. Runs 4
  and 5 were also started a second time from the non-interactive session 0, as the 2026-11-18 StdFont run was.

**Run 3.** Changed members are in bold. Italic, Underline and Strikethrough came through every row as they were set.

| Start | Name assigned | Name | Size | Charset | Bold | Weight |
|---|---|---|---|---|---|---|
| Arial 8.25, Bold True (700) | `"Tahoma"` | Tahoma | 8.25 | 0 | True | 700 |
| Arial 8.25, Italic True | `"Tahoma"` | Tahoma | 8.25 | 0 | False | 400, Italic True |
| Arial 8.25, Underline and Strikethrough True | `"Tahoma"` | Tahoma | 8.25 | 0 | False | 400, both True |
| Arial Black 8.25 (Bold True, 900) | `"Tahoma"` | Tahoma | 8.25 | 0 | True | **700** |
| Segoe UI Light 8.25 (300) | `"Arial"` | Arial | 8.25 | 0 | False | **400** |
| Segoe UI Semibold 8.25 (Bold True, 600) | `"Arial"` | Arial | 8.25 | 0 | True | **700** |
| Wingdings 8.25 (Charset 2) | `"Arial"` | Arial | 8.25 | **0** | False | 400 |
| Arial 8.25, Bold True (700) | `"Arial Black"` | Arial Black | 8.25 | 0 | True | **900** |
| Arial 8.25, Bold True (700) | `"Segoe UI Light"` | Segoe UI Light | 8.25 | 0 | True | **700**, not 300 |
| Arial 14.25 | `"Courier"` | Courier | **12** | 0 | False | 400 |
| Arial 24 | `"Courier"` | Courier | **24** | 0 | False | 400 |
| Arial 14.25 | `"Fixedsys"` | Fixedsys | **9** | 0 | False | 400 |
| Arial 8.25, Bold True (700) | `"Fixedsys"` | Fixedsys | **9** | 0 | True | 700 |
| Courier 9.75 | `"Arial"` | Arial | 9.75 | 0 | False | 400 |
| Arial 14.25 | `"Tahoma"` | Tahoma | 14.25 | 0 | False | 400 |
| Arial 9 | `"Tahoma"` | Tahoma | 9 | 0 | False | 400 |
| Arial 8.25, Bold True (700) | `"NoSuchFont"` | Arial | 8.25 | 0 | True | 700 |
| Wingdings 8.25 (Charset 2) | `"NoSuchFont"` | **Wingdings** | 8.25 | **2** | False | 400 |

**Runs 4 and 5.** Every font started as MS Sans Serif, 8.25, Charset 0, Weight 400, except the two StdFonts first set
to Tahoma. No row raised an error, and session 0 gave the same as the logged-on session.

| Font | Name assigned | Reads back |
|---|---|---|
| the form's, Label1's, a fresh `New StdFont` | `"NoSuchFont"` (form: `"No Such Font"`) | **Arial**, 8.25 |
| a fresh `New StdFont` | `"arial"`; `""` | Arial, 8.25 |
| a `New StdFont` set to Tahoma | `"NoSuchFont"`; `""` | Arial, 8.25 |
| a `New StdFont` set to Tahoma, then `Set` as Label1's Font | `"NoSuchFont"` | Arial, 8.25, and Label1's Font reads Arial |
| from `Sub Main`, no form loaded: a fresh `New StdFont` | `"No Such Font"`; `""`; `5`; `"NoSuchFont"` | **Arial**, 8.25 |
| the same | `"Courier"` | Courier, 9.75 |

**GDI's font mapper reproduces every row.** Asked whether Windows' own font mapper gives these answers, a script on the
same guest built a `LOGFONTW` for each row and asked GDI to realize it. It called `CreateFontIndirectW`, selected the
font into a memory DC, and read `GetTextFaceW` and `GetTextMetricsW`. The request was:
- **face:** the name assigned;
- **height:** the start's size as an em height, `-Round(Size * 96 / 72)` pixels;
- **weight:** the start's weight;
- **italic, underline and strikeout:** the start's;
- **charset:** see the variants below.

From the answer it took Name from `GetTextFaceW`, Size as `(tmHeight - tmInternalLeading) * 72 / 96`, Weight as
`tmWeight` and Charset as `tmCharSet`. It ran over 32 rows: run 3's 18, and run 2's 14.

| Charset requested | Rows GDI reproduced | Rows it missed |
|---|---|---|
| `DEFAULT_CHARSET` (1) when the name is one of the 154 families `EnumFontFamilies` lists for the screen, case ignored; otherwise the font's current charset | **32 of 32** | none |
| `DEFAULT_CHARSET` always | 31 | Wingdings to `"NoSuchFont"`: GDI Arial, VB6 Wingdings |
| the font's current charset always | 30 | Wingdings to `"Arial"`, and Arial to `"Wingdings"` |
| `ANSI_CHARSET` (0) always | 30 | Wingdings to `"NoSuchFont"`, and Arial to `"Wingdings"` |

Requesting Weight as 700 when Bold is True and 400 otherwise, in place of the start's weight, reproduced the same rows
in every variant. No row tells those two requests apart.

**What the rows show.**
- **Assigning Name gives the font GDI realizes for it**, with every row measured here consistent with the first
  variant above. That makes Name the face GDI picks, not the text assigned. It makes Size the height GDI can draw that
  face at, Weight the face's weight, and Charset the face's charset.
- **Bold, Italic, Underline and Strikethrough carry over to the new family.** Bold reads True at weights 600, 700 and
  900, and False at 300 and 400.
- **A raster family's size moves to one it has.** Courier at 14.25 (19 pixels) moved to 12 (16 pixels), and at 24
  (32 pixels) stayed 24: twice its 16-pixel bitmap, as GDI scales a raster font by whole multiples.
- **A size the family can draw doesn't move back:** Courier's 9.75 stayed 9.75 under Arial.
- **An unknown name falls back within the current charset:** to Arial from a charset-0 font, and to Wingdings itself
  from Wingdings.

**What it doesn't show.** The model is fitted to these 32 rows, on one guest at 96 dots per inch with a Western code
page. Not measured:
- whether VB6 asks GDI this way, or reaches the same answers by another route;
- a guest at another DPI, or with an East Asian default charset;
- a face of weight 500;
- a family whose fonts don't include charset 0.

**An earlier row this doesn't reproduce.** [a-controls-font-object.md](a-controls-font-object.md)'s 2026-11-18 run
found a fresh StdFont **unchanged**, MS Sans Serif 8.25, after `"No Such Font"`, `""` and `5`. Runs 4 and 5 gave
**Arial** for all three on a fresh StdFont: with a form loaded and from `Sub Main` with none, and from the logged-on
session and session 0. The 11-18 run recorded the same MSVBVM60 build and also ran in session 0. Which guest it ran on
isn't recorded. What makes the two runs differ wasn't found. Both rows stand.

### Name on a font whose Charset came from the .frm or was set, on two guests (2026-12-12, #6816, run 6, `/make`, native and p-code, SP6)

**The question.** [the-fonts-a-form-names.md](the-fonts-a-form-names.md)'s 2026-10-17 run read `Font.Name =
"Wingdings"` on an Arial Label back as Arial, Charset 0. Runs 2 and 3 above read Wingdings, Charset 2. That Label's Font
came from its .frm, with `Charset = 0` written there. Every font in runs 2 to 5 took its charset from the default or
from an earlier Name. Does a charset that was set stop Name from taking the family's own?

**The probe.**
- **Build:** as runs 3 to 5. Both builds logged every row identically.
- **The guests:** the clone the runs above used, and the oracle VM itself, resumed from its saved state and saved again
  afterwards. Both reported MSVBVM60 6.00.9848, oleaut32 10.0.19041.985, Windows 10 19044 and code page 1252, and both
  logged every row identically.
- **The form:** Labels 2, 3 and 4 have a .frm Font block of Arial 18, Charset 0, Weight 400, as VB6 writes one. Label5
  has Wingdings 18, Charset 2, and Label6 has no Font block. Each row assigns one name to a font that nothing else
  has touched, in `Form_Load`, in the logged-on session.

| Font | Name assigned | Reads back |
|---|---|---|
| Label2, .frm block Arial 18, Charset 0 | `"Wingdings"` | **Wingdings**, 18, **Charset 2** |
| Label3, .frm block Arial 18, Charset 0 | `"Tahoma"` | Tahoma, 18, Charset 0 |
| Label4, .frm block Arial 18, Charset 0 | `"NoSuchFont"` | Arial, 18, Charset 0 |
| Label5, .frm block Wingdings 18, Charset 2 | `"Arial"` | Arial, 18, Charset 0 |
| Label6, no Font block (MS Sans Serif 8.25) | `"Wingdings"` | Wingdings, 8.25, Charset 2 |
| a fresh `New StdFont` | `"Wingdings"` | Wingdings, Charset 2 |
| a `New StdFont` after `.Charset = 0` | `"Wingdings"` | Wingdings, Charset 2 |
| a `New StdFont` after `.Name = "Arial"` | `"Wingdings"` | Wingdings, Charset 2 |
| a `New StdFont` after `.Charset = 0` | `"NoSuchFont"` | Arial, Charset 0 |
| a `New StdFont` set to Wingdings, then `.Charset = 2` | `"Arial"` | Arial, Charset 0 |
| the form's Font after `Font.Charset = 0` | `"Wingdings"` | Wingdings, Charset 2 |

No row raised an error, and every member not shown kept its value.

**What the rows show.**
- **A charset that was set doesn't stop Name from taking the family's own,** whether it came from the .frm or from an
  assignment (discriminating: Label2, and the two StdFonts set to Charset 0).
- **All 11 rows agree with the GDI model in [runs 3 to 5](#what-name-does-to-a-font-thats-bold-italic-larger-or-symbol-charset-and-gdis-font-mapper-as-the-rule-2026-12-12-6816-runs-3-to-5-make-native-and-p-code-sp6).**
- **The 10-17 row doesn't reproduce on either guest,** for the same shape, an Arial Label from its .frm. Neither does run
  5's disagreement with the 11-18 StdFont row: a StdFont set only to Charset 0 read Arial after `"NoSuchFont"` on both.
  The oracle VM and its clone agree, so neither older run's difference comes from the guest. The older rows stand,
  each with a note.

### Name given a value that isn't a String (2026-12-14, #6873, `/make`, native and p-code, SP6)

**The question.** Runs 1 to 6 above assigned Strings. What does a form's or a control's `Font.Name` do with a number,
a Boolean, a Date, Empty, Null or an Error?

**The probe.** A form with one TextBox, `Text1`, both with the default MS Sans Serif 8.25. Before each row the font
was given `Name = "MS Sans Serif"`, `Size = 8.25` and `Bold = False`, then `.Name = Pick(i)`, where `Pick` is a
Function returning a Variant. Each font was reached four ways: the form's `Font` and `Text1.Font` passed `ByVal ... As
StdFont`, `Text1.Font` held in a `Dim ob As Object`, and a `New StdFont`. Six more rows assigned literals early-bound.
Every row ran under `On Error Resume Next`, from `Sub Main` with the form shown, in session 0 on the oracle VM. Built
with `/make` on vb6.exe 6.00.9782 with MSVBVM60 6.00.9848, en-GB, as native code and as p-code: both logged every row
the same.

| Assigned, through the Variant | Err | Name afterwards | Size, Bold, Charset |
|---|---|---|---|
| `5`, `"5"`, `2.5`, `True`, `12345678`, `#1/2/2003#` | 0 | **Arial** | 8.25, False, 0 |
| `Empty`, `""` | 0 | **Arial** | 8.25, False, 0 |
| `Null` | **13** | MS Sans Serif, unchanged | 8.25, False, 0 |
| `CVErr(5)` | **13** | MS Sans Serif, unchanged | 8.25, False, 0 |

All four fonts gave the same answer in every row: the form's, the TextBox's early-bound and through `As Object`, and
the free-standing StdFont.

| Assigned, literally | Err | Name afterwards |
|---|---|---|
| `Text1.Font.Name = 5`, `Form1.Font.Name = 5` | 0 | **Arial** |
| `Text1.Font.Name = Null`, `Form1.Font.Name = Null` | **13** | MS Sans Serif |
| `Text1.FontName = 5` | **380** | MS Sans Serif |
| `Text1.FontName = Null` | **94** | MS Sans Serif |

**What it shows:**
- **Name takes any value that converts to a String, and then treats it as that String.** None of these names a face,
  so each realized as Arial, as an unknown name does in the runs above.
- **Null and an Error are 13, and leave the font alone.**
- **`FontName` is stricter than `Font.Name`:** a number is 380 there, and Null is 94.
- **The free-standing StdFont gave Arial again,** for `5` and `""` as for the rest. This is the third run on this
  build to do so, and the first on the oracle VM itself. The 2026-11-18 row in
  [a-controls-font-object.md](a-controls-font-object.md), which found it unchanged, still isn't reproduced.

**Not measured:** a value whose String names an installed face, which can only be a String, and off Windows.
