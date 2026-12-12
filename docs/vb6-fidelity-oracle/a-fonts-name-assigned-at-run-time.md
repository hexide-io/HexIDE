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
