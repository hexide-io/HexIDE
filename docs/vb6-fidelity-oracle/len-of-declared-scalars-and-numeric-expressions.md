## Len of declared scalars and numeric expressions (#780)

Provenance: issue #780's body records module-level probes on vb6.exe; its later comment records a repeat during
#987 with native and p-code agreeing. These are supplied measurements, not new runs for this fix.

| Operand | Len |
|---|---|
| Byte variable holding 5 | 1 |
| Integer variable holding 5 | 2 |
| Long or Single variable holding 5 | 4 |
| Double or Currency variable holding 5 | 8 |
| Date variable holding #1/1/2000# | 8 |
| Boolean variable holding True | 2 |
| String variable holding "12345" | 5 |
| Empty Variant | 0 |
| Variant holding Integer 5; holding 12345 | 1; 5 |

The body's zero-initialised Single, Double, Currency, Integer and Date variables returned 4, 8, 8, 2 and 8.
`Len(12345)`, `Len(i + 0)`, `Len(1 / 3)` and `Len(CSng(1) / 3)` fail compilation with
"Variable required - can't assign to this expression". HexIDE raises that compile error when the call executes.
The comment also measured `LenB(i)` for Integer as 2 and `LenB(s)` for String "12345" as 10; LenB remains unimplemented.
No inference about fields, array elements, qualified or parenthesised variables is made from these probes.

### Procedure declarations reading a later Const (#894)

Provenance: hexide-io/HexIDE#894 records two independent vb6.exe SP6 `/make` measurements with identical
results. In `Sub Main`, `Const A = B + 1` before `Const B = 2` fails at A: "Variable not defined" with
Option Explicit, "Constant expression required" without it. `Dim a(N) As Long` before `Const N = 3`
fails at the Dim with the same respective messages.

With module `Const B = 10`, Option Explicit and procedure `Const A = B + 1` before `Const B = 2`,
VB6 instead reports "Duplicate declaration in current scope" at the local B. A local `Const B = 2`
with no earlier use builds and reads 2. These are compile refusals; HexIDE checks the expressions at
procedure entry. Other procedure expression rules are unchanged by #894.

Unmeasured combinations left unchanged: a later local shadowing a module Const without Option Explicit,
and a Dim bound reading a module Const before the local shadow. Qualified reads and other procedure
constant-expression restrictions are outside these measurements.

### Len of a member of a With target (2026-12-22, #7583, `/make`, native and p-code, SP6)

**The question.** `Len(.N)`, where the With target is an object: the declared size, or the text's length?

Each row was its own project (hexide-docs, on the Win10 guest). The class has `Public N As Long` holding 9,
`S As String` holding `"abc"`, `V As Variant` holding the Long 12, `D As Double` holding 1.5, an Integer property `PI`
returning 9 and a String property `PS` returning `"abcd"`.

| `Len(.member)` | `With` a variable `As K` | `With` an `Object` or a Variant |
|---|---|---|
| `N`, a Long | compile error "Variable required - can't assign to this expression" | 1 |
| `D`, a Double | the same compile error | 3 |
| `PI`, an Integer property | the same compile error | 1 |
| `S` | 3 | 3 |
| `V` | 2 | 2 |
| `PS` | 4 | 4 |

| Target | Member | VB6 |
|---|---|---|
| `Form1` | `Caption`, `Tag` | 5 and 0, their text's length |
| `Form1` | `Width`, and a `Public Pub As Long` of the form's | the same compile error |
| `Form1.Text1` | `Text` | 5 |
| `Form1.Text1` | `Left`, `Enabled` | the same compile error |

`LenB` gave twice the length wherever `Len` gave one. A With target changes nothing: these are the answers the same
member gives when it's named in full.

**Named in full, measured 2026-12-23** (SP6, `/make`, native and p-code, each row a project of its own):

| Written in a standard module | VB6 |
|---|---|
| `Len(Form1.Width)`, `LenB(Form1.Width)`, `Len(f.Width)` with `f As Form1`, `Len((Form1.Width))` | the same compile error |
| `Len(Form1.Pub)`, a `Public Pub As Long` of the form's | the same compile error |
| `Len(Form1.Text1.Left)`, `Enabled` or `TabIndex` | the same compile error |
| `Len(App.Major)`, `Len(Err.Number)`, `Len(Screen.TwipsPerPixelX)` | the same compile error |
| `Len(Form1.Any1)`, a `Public Any1` of the form's, Empty | 0 |
| `Len(Form1.Txt)`, a `Public Txt As String`; `Len(Form1.Text1.Text)`; `Len(Form1.Text1.Tag)` | the text's length |
| `Len(o.Width)`, with `o As Object` | 4, the length of its text: a late-bound member is a Variant |
| `Len(Forms.Count)` | 1, the length of its text |
| `Len(Module1.G)`, a `Public G As Long` of a module's | 4, its size |
