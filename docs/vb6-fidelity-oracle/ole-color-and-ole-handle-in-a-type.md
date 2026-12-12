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
