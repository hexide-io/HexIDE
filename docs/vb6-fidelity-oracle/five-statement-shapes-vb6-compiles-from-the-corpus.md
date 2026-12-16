## Five statement shapes VB6 compiles, from the corpus (2026-12-15, #7036, `/make`, native and p-code, SP6)

**The question.** hexide-res's after-run for #7036 left projects that stop HexIDE with "Syntax error" on code that
looked valid. res reported each shape and kind, without corpus text. Does VB6 compile each shape, and what does it do
when it runs?

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782) `/make`, native code and p-code, each EXE run on the guest's console,
  Windows 10 at 96 dpi. **Native and p-code logged the same lines.**
- **Five projects, one shape each, so that one refusal can't hide another.** Each is a Standard EXE with one module,
  `Option Explicit`, and a `Sub Main` under `On Error Resume Next` that logs each result with `Err.Number`.

**Logged:**

| Project | Statement | `/make` | When it runs |
|---|---|---|---|
| qn1 | `DoEvents%`, alone as a statement | builds | `Err.Number` 0 |
| qn1 | `If a = 0 Then Chr$ (13) + Chr$(10)`, with `a = 0`: a space before the first parenthesis | builds | **`Err.Number` 13** after it |
| qn1 | `If a = 1 Then Chr$ (13) + Chr$(10)` inside a block If's first arm, with an `Else` arm below | builds | |
| qn1 | `Chr$ (13) + Chr$(10)`, alone as a statement | builds | **`Err.Number` 13** after it |
| qn2 | `c![a-b]`, `c![a.b]` and `c![a b]`, `c` a Collection keyed `"a-b"`, `"a.b"` and `"a b"` | builds | 1, 2 and 3, `Err.Number` 0 |
| qn2 | `![a-b]` and `![a.b]` inside `With c` | builds | 1 and 2, `Err.Number` 0 |
| qn3 | `Open … For Binary As #t.n`, `Put #t.n, 1, b`, `Get #t.n, 1, b` and `Close #t.n`, `t` a variable of a `Private Type` holding `n As Integer` | builds | `b` read back 42 after Put wrote it, `Err.Number` 0 |
| qn4 | `For t.n = 1 To 3` … `Next`, `t` a variable of a `Private Type` holding `n As Long` | builds | the body ran with 1, 2 and 3, and `t.n` read 4 after `Next`, `Err.Number` 0 |
| qn5 | `Date`, alone as a statement | **fails:** "Compile Error in File '…\Module1.bas', Line 11 : Invalid use of property" | |

**What the rows show:**
- **A type character on `DoEvents` doesn't stop it being a statement.**
- **A function called as a statement takes everything after the space as its argument list.** `Chr$ (13) + Chr$(10)`
  compiles, so VB6 reads it as `Chr$` called with one argument, `(13) + Chr$(10)`. Adding a Long to a one-character
  String that isn't a number would be the 13 it raised. The reading is inferred from the 13. The argument's value was
  not logged.
- **A bracketed bang key may hold a hyphen or a dot,** as it may a space, and does inside `With` too.
- **A file number may be a Type member,** in `Open`, `Put`, `Get` and `Close`.
- **A For counter may be a Type member.** It behaves as a variable counter does, ending one past the limit.
- **`Date` alone is VB6's own compile error,** "Invalid use of property", so a project holding it doesn't build.

**Not measured:**
- `DoEvents` with another type character, or `DoEvents%()` with parentheses;
- `Chr$(13) + Chr$(10)` as a statement with no space, or another function called that way;
- a bang key holding `]`;
- a class's property as a file number or a For counter, or a leading-dot member in `With`;
- `Implements <library>.<interface>`, also from the after-run;
- what VB6's IDE says for any of these, as opposed to `/make`.

**HexIDE, on main at `079c1c09c` (2026-12-15).** In a `HexIDE.Runtime.Tests` probe through `SyntaxChecker`:
- every shape here that VB6 builds is a "Syntax error";
- `Date` alone is a "Syntax error" too, where VB6 says "Invalid use of property";
- `For .n = 1 To 3` inside `With t` parses. VB6 wasn't asked about it.
