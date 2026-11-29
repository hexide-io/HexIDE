## A bracketed name that starts with an underscore (2026-11-28, #5831, SP6)

**The obvious guess, and what it misses:** that HexIDE's grammars refusing `[_Sentinel]` as an Enum member means VB6
refuses it too. VB6 builds it, as #5831 records. But the opposite guess is wrong as well. VB6 doesn't accept an
underscore-led bracketed name wherever it accepts a bracketed one. Only an Enum member may have one, and a program
may then use it. Everywhere else measured here, VB6 refuses it as a declared name.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-28. Each row is a module of its own in a Standard EXE
with `Startup="Sub Main"`. It was written to the VM with CRLF line endings, and built with `/make` twice: as native code
(`CompilationType=0`) and as p-code (`CompilationType=-1`). The probes were built, not run.

| Row | Probe | Native | P-code |
|---|---|---|---|
| #5831 | An Enum member declared `[_Sentinel] = 2` | builds | builds |
| B1 | The same, read bare: `v = [_Sentinel]` | builds | builds |
| B2 | Members `[_First] = 0` and `[_Last] = 2`, read as `For i = [_First] To [_Last]` | builds | builds |
| B3 | Read qualified: `v = E1.[_Sentinel]` | builds | builds |
| control | The member unbracketed, `_Sentinel = 2` | **refused**: "Invalid character" | **refused**, the same |
| D1 | A local, `Dim [_x] As Long` | **refused**: "Line 3 : Syntax error" | **refused**, the same |
| D2 | A module-level variable, `Private [_x] As Long` | **refused**: "Line 2 : Expected: identifier" | **refused**, the same |
| D3 | A constant, `Private Const [_C] As Long = 1` | **refused**: "Line 2 : Expected: identifier" | **refused**, the same |
| D4 | A procedure, `Private Sub [_S]()` | **refused**: "Line 2 : Expected: identifier" | **refused**, the same |
| D5 | A `Type` member, `[_f] As Long` | **refused**: "Line 3 : Expected: expression or end of statement" | **refused**, the same |

Each refused row's `Line N` is the 0-based code-view count described in
[What `/make` writes to `/out`](what-make-writes-to-out-and-what-line-n-counts.md#what-make-writes-to-out-and-what-line-n-counts-2026-09-19),
and names the declaration line. D5's message is not D2's: inside `Type … End Type` the name was refused as something other
than an identifier.

B1, for example:

```vb
Attribute VB_Name = "Module1"
Option Explicit

Public Enum E1
    Foo = 1
    [_Sentinel] = 2
End Enum

Sub Main()
    Dim v As E1
    v = [_Sentinel]
End Sub
```

D1:

```vb
Attribute VB_Name = "Module1"
Option Explicit

Sub Main()
    Dim [_x] As Long
    [_x] = 1
End Sub
```

**Not measured:** what any of these reads as when the program runs. The member's value comes from its constant
expression, as [Enums](enums.md#enums-2026-09-03) records for every member, but no probe here ran.
