## More constructs VB6 builds that HexIDE's grammars refused (2026-11-29, #5871 to #5875, SP6)

**The obvious guess, overturned again:** that a construct HexIDE's grammars refuse is one VB6 refuses too. As with
[the first five](five-constructs-vb6-builds-that-hexides-grammars-refused.md#five-constructs-vb6-builds-that-hexides-grammars-refused-2026-11-28-5831-to-5835-sp6),
the corpus pilot found these, and VB6 builds every one. HexIDE's refusals are the pilot's measurements on main of
2026-11-28, as each issue records them, and are not repeated here.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-29. Each row is its issue's example, verbatim, as a
module of its own in a Standard EXE with an empty `Sub Main` added. It was written to the VM with CRLF line endings, and
built with `/make` twice: as native code (`CompilationType=0`) and as p-code (`CompilationType=-1`). Every row built both
ways. The probes were built, not run.

| Issue | Construct | Native | P-code |
|---|---|---|---|
| #5871 | `Debug.Print c. _`, then `Count` on the next line | builds | builds |
| #5871 | `Debug.Print c _`, then `. _`, then `Count` | builds | builds |
| #5871 | `Debug.Print c _`, then `! _`, then `k` | builds | builds |
| #5872 | `If x Then Else` | builds | builds |
| #5872 | `If x Then: Else` | builds | builds |
| #5872 | `If x Then Else Debug.Print 3` | builds | builds |
| #5872 | `ElseIf y Then Debug.Print 4`, inside a block `If` | builds | builds |
| #5872 | `If x Then 100 Else 200`, two line numbers as targets | builds | builds |
| #5873 | A `Type` member `Scale As Single` | builds | builds |
| #5873 | A `Type` member `Circle As Integer` | builds | builds |
| #5873 | A `Type` member `PSet As Byte` | builds | builds |
| #5874 | An empty `Do` … `Loop Until n < 1` | builds | builds |
| #5875 | `r = c!x!y!z`, a chained bang on the right of an assignment | builds | builds |

Each build wrote "Build of 'p.exe' succeeded." to its `/out` log and left `p.exe`. The harness's control is in
[A `#Const` with a Null operand, and a day-first date](conditional-compilation.md#a-const-with-a-null-operand-and-a-day-first-date-2026-11-29-5876-5877-sp6),
measured in the same run: an unparsable line under `#If 1` is "Syntax error".

#5871's bang row, for example:

```vb
Public Sub Bar3()
    Dim c As New Collection
    c.Add 2, "k"
    Debug.Print c _
        ! _
        k
End Sub
```

**Not measured:** what any of these does when run, including where `If x Then 100 Else 200` jumps.
