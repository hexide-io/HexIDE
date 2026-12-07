## ReDim with an enum type: the enum's own name, not Long (2026-12-07, #6400, `/make`, native and p-code, SP6)

**Asked because** an array declared with an enum type is a Long array (`enums.md`, oracle PR #6405), and VB6's ByRef
check treats an enum and Long as one type (`enums.md`, *An enum and Long passed ByRef*). Does `ReDim … As` treat them
as one type too? A lane run of #6400 made `Dim a() As MyEnum` a Long array, and HexIDE then refused
`ReDim a(2) As MyEnum` as "Can't change data types of array elements".

**The probe.** One Standard EXE per row, each a `Module1` with `Sub Main` and `Option Explicit`, built with `/make` as
native code and as p-code on a clone of the oracle guest (VB6.EXE 6.00.9782). Each build that succeeded was run, and wrote
its line to a file. The module declared `Public Enum MyEnum` (`meA = 1`, `meB = 2`) and `Public Enum EOne` (`e1A = 1`).
Each row then stored `2.6` in element 1 and printed it with `TypeName` of the array.

| Row | The declarations | Native | P-code |
|---|---|---|---|
| R1 | `Dim a() As MyEnum`, then `ReDim a(2) As MyEnum` | builds; `3 Long()` | builds; `3 Long()` |
| R2 | `ReDim b(2) As MyEnum`, with no `Dim` | builds; `3 Long()` | builds; `3 Long()` |
| R3 | `Dim a() As Long`, then `ReDim a(2) As MyEnum` | "Compile Error … Can't change data types of array elements" | the same |
| R4 | `Dim a() As MyEnum`, then `ReDim a(2) As Long` | "Compile Error … Can't change data types of array elements" | the same |
| R5 | `Dim a() As MyEnum`, then `ReDim a(2) As EOne` | "Compile Error … Can't change data types of array elements" | the same |

**What the rows settle:**
- **`ReDim … As` an enum makes a Long array,** whether it redimensions an array declared with that enum (R1) or
  declares one itself (R2). A store of 2.6 rounds to 3.
- **To `ReDim`'s type check, an enum is its own type.** A Long array can't be redimensioned as an enum, an enum array
  can't be redimensioned as Long, and one enum's array can't be redimensioned as another's (R3, R4, R5). This differs
  from the ByRef check, which takes every enum as Long.

**Not measured:** `ReDim Preserve` with an enum `As` clause; an in-box enum such as `VbMsgBoxStyle`; an enum array
declared at module level, or as a Type's field.

**In HexIDE.** #6400.
