## OLE_COLOR and OLE_HANDLE as a Type member's type (2026-12-12, #6817, `/make`, native and p-code, SP6)

**The question.** `OLE_COLOR` is the type the OLE Automation library, stdole2, gives colours. Can a user-defined Type
have a member of that type, and what does the member hold? HexIDE runs `Dim c As OLE_COLOR`, but stops at a Type
with an `OLE_COLOR` member with "User-defined type not defined", naming no type.

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, run on the guest's console. Both builds logged every row
  identically.
- **The first project** references OLE Automation (stdole2.tlb), as a new VB6 project does. Its form declares three
  Private Types, a module-level variable of the first, and runs each row in `Form_Load` under `On Error Resume Next`:
  - `Swatch`: `Label As String`, `Shade As OLE_COLOR`;
  - `Pair`: `A As OLE_COLOR`, `B As Long`;
  - `HType`: `Hd As OLE_HANDLE`.

  Module1 declares a Public Type with one `Shade As OLE_COLOR` member, and a Public variable `gT` of it.
- **The second project** has no references. Its form's `Form_Load` holds `Dim c As OLE_COLOR`.

| Row | VB6 |
|---|---|
| a local `Swatch`: `s.Shade = vbRed`, read back | 255 |
| the module-level `Swatch`: `mS.Shade = vbBlue`, read back | 16711680 |
| `VarType(s.Shade)`, `TypeName(s.Shade)` | 3, "Long" |
| `Len(p)`, `LenB(p)` for a `Pair` | 8, 8 |
| `p.A = &H80000005`, read back | -2147483643 |
| `p.A = -1`, read back | -1 |
| `p.A = 4294967295#` | **6** |
| `p.A = "abc"` | **13** |
| `Dim c As OLE_COLOR`, `c = vbGreen`, then `VarType(c)` | 3 |
| an `OLE_HANDLE` member: `h1.Hd = 7`, read back, then `VarType(h1.Hd)` | 7, 3 |
| the Public Type in Module1: `gT.Shade = 99`, read back | 99 |
| the second project, with no reference to OLE Automation | **compile error "User-defined type not defined"** at `Dim c As OLE_COLOR` |

So in these rows an `OLE_COLOR` or `OLE_HANDLE` member is a Long: 4 bytes, `VarType` 3, a Long's range with overflow
6 past it, and 13 for a String that isn't a number. A system colour such as `&H80000005` keeps its sign bit. The name
`OLE_COLOR` comes from the OLE Automation reference, since the project without it didn't compile (scope: the rows
above).

**Not measured:** `OLE_HANDLE` in a project with no OLE Automation reference; stdole2's other aliases, such as
`OLE_XPOS_PIXELS` and `OLE_OPTEXCLUSIVE`; an `OLE_COLOR` parameter or function result.

## stdole's other types in a project with no references (2026-12-14, #6864, `/make`, native and p-code, SP6)

**The question.** The rows above showed that `OLE_COLOR` needs the OLE Automation reference. Do stdole's other types
need it too, or does VB6 bind some of them without it? `Picture` and `StdFont` are common in real forms, so the obvious
guess, "every stdole type needs the reference", had to be checked name by name. A single `OLE_COLOR` row looks the same
under that guess and under "only some do".

**The probe.** One project per row, each with one standard module whose `Sub Main` holds the line, built with `/make`
as native code and as p-code, and the EXE run. Each project's `.vbp` has **no `Reference=` line at all**, unless the row
says otherwise. Native code and p-code agreed on every row.

| Row | VB6 |
|---|---|
| with the OLE Automation reference: `Dim p As Picture`, then `TypeName(p)` | `Nothing`: the cross-check |
| `Dim c As OLE_COLOR` | **compile error "User-defined type not defined"**, as in the rows above. `/make`'s log names Line 4 for this row and each local row below |
| `Dim h As OLE_HANDLE` | the same compile error |
| a module-level `Private f As StdFont` | the same compile error, reported at line 0 |
| `Dim p As Picture` | the same compile error |
| `Dim q As StdPicture` | the same compile error |
| `Dim d As IPictureDisp` | the same compile error |
| `Dim t As Font` | the same compile error |
| `Dim u As IFontDisp` | the same compile error |
| `Dim p As stdole.StdPicture`, qualified by the library's name | the same compile error |
| `Dim o As Object`, `Set o = LoadPicture()`, then `TypeName(o)` and `o.Type` | `Picture` and 0: no error |

**What the rows show:**
- **Every stdole type tried needs the reference:** a scalar alias, a class, a dispatch interface and an alias of one
  alike. Naming the library doesn't help.
- **`LoadPicture` works without the reference,** and returns a picture whose `TypeName` is `Picture`. The function is
  VB's own, so only the type *names* go with the reference.

So the guess held, for these nine names. `/make`'s log gave the module-level declaration's error as Line 0, and every
local one as Line 4. Why the two differ wasn't explored.

**Not measured:** stdole's other names without the reference, such as `OLE_XPOS_PIXELS`, `OLE_OPTEXCLUSIVE` and
`OLE_TRISTATE`; a parameter or a function result of one of these types; `New StdFont`.

**HexIDE, on main at `01e6fc9a1` (2026-12-14), read and not run:** `VB6InBoxTypes.TryResolve` resolves stdole's names
whatever the project references, so each of these declarations runs (#6864).

### stdole's other names without its reference, as a Type's field and as a variable (2026-12-22, #7583, `/make`, native and p-code, SP6)

Thirteen names, each in two projects with no OLE Automation reference: as the one field of a `Public Type`, and as a
local `Dim` (hexide-docs, on the Win10 guest).

`OLE_COLOR`, `stdole.OLE_COLOR`, `OLE_HANDLE`, `OLE_XPOS_PIXELS`, `OLE_TRISTATE`, `OLE_CANCELBOOL`, `OLE_OPTEXCLUSIVE`,
`OLE_ENABLEDEFAULTBOOL`, `StdFont`, `StdPicture`, `IFontDisp`, `Font` and `Picture`: **every one of the 26 projects
failed with "User-defined type not defined".** `/make` named the Type's line for the field, and the `Dim`'s for the
variable.

So a Type's field is no exception: stdole's names all go with the reference.

### stdole's names in a parameter and a Function's result (2026-12-22, #7583, `/make`, native and p-code, and IDE, SP6)

`Sub S(c As OLE_COLOR)`, `Function F() As OLE_COLOR`, `Sub S(c As StdFont)`, `Function F() As StdFont` and
`Sub S(ByVal c As Picture)`, each in its own project with no OLE Automation reference, all failed with **"User-defined
type not defined"** at that line (hexide-docs, on the Win10 guest). So the names go with the reference in every
position, as a Type's field and a `Dim` do above.

### Each of the libraries' names as a parameter and as a result (2026-12-23, #7994, `/make`, native and p-code, SP6)

**The question.** `OLE_COLOR` is a Long. What are stdole's other names, when a parameter or a Function's result is declared as one?

**The probe.** For each of 24 names: `Optional ByVal c As <name>` omitted, `ByVal c As <name>` given 2.6 and "abc", and a
Function's result left alone, assigned 2.6 and assigned "abc". The project has a reference to OLE Automation. Both builds logged the same.

| Is a | Names | 2.6 becomes |
|---|---|---|
| Long | `OLE_COLOR`, `OLE_HANDLE`, `OLE_TRISTATE`, `OLE_XPOS_PIXELS`, `OLE_YPOS_PIXELS`, `OLE_XSIZE_PIXELS`, `OLE_XPOS_HIMETRIC`, `OLE_XSIZE_HIMETRIC`, `VbCompareMethod`, `VbMsgBoxResult`, `VbDayOfWeek` | 3 |
| Single | `OLE_XPOS_CONTAINER`, `OLE_YPOS_CONTAINER`, `OLE_XSIZE_CONTAINER`, `OLE_YSIZE_CONTAINER` | 2.6 |
| Boolean | `OLE_OPTEXCLUSIVE`, `OLE_CANCELBOOL`, `OLE_ENABLEDEFAULTBOOL`, `FONTBOLD`, `FONTITALIC`, `FONTUNDERSCORE`, `FONTSTRIKETHROUGH` | True |
| Currency | `FONTSIZE` | 2.6 |
| String | `FONTNAME` | "2.6" |

- **An omitted one has its type's own zero,** and `IsMissing` is False. So has a result that's never assigned.
- **"abc" is error 13,** but for `FONTNAME`, which holds it.
- **A ByRef one is the same:** omitted, a `VbCompareMethod` is the Long 0.
- **A project's own Enum of the same name comes first,** as `Enum VbDayOfWeek` did here.

### stdole's names with the reference, as a field and as a variable (2026-12-23, #7583, `/make`, native and p-code, SP6)

One project with the OLE Automation reference declares each name as a field of a Public Type and as a local variable (hexide-docs, on the Win10 guest). It builds, and `TypeName` says the
same of the two:

| `TypeName` | Names |
|---|---|
| `Long` | `OLE_COLOR`, `stdole.OLE_COLOR`, `OLE_HANDLE`, `OLE_XPOS_PIXELS`, `OLE_TRISTATE` |
| `Boolean` | `OLE_CANCELBOOL`, `OLE_OPTEXCLUSIVE`, `OLE_ENABLEDEFAULTBOOL` |
| `Nothing` | `StdFont`, `StdPicture`, `IFontDisp`, `Font`, `Picture` |
