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
- `DoEvents` with another type character, or `DoEvents%()` with parentheses. `DoEvents&` is measured in the next section;
- `Chr$(13) + Chr$(10)` as a statement with no space, or another function called that way. Other functions called with a space are measured in the next section;
- a bang key holding `]`;
- a class's property as a file number or a For counter, or a leading-dot member in `With`. These are measured in the next section;
- `Implements <library>.<interface>`, also from the after-run;
- what VB6's IDE says for any of these, as opposed to `/make`.

**HexIDE, on main at `079c1c09c` (2026-12-15).** In a `HexIDE.Runtime.Tests` probe through `SyntaxChecker`:
- every shape here that VB6 builds is a "Syntax error";
- `Date` alone is a "Syntax error" too, where VB6 says "Invalid use of property";
- `For .n = 1 To 3` inside `With t` parses. VB6 wasn't asked about it.

### Type characters on call statements, members as file numbers and For counters, and bang-key punctuation (2026-12-16, #7209, `/make`, native and p-code, SP6)

**The question.** #7207 ran the shapes above and refused their neighbours, naming #7209:
- another name with a type character, called as a statement;
- a class's or a control's property as a file number or a For counter;
- `Next t.n` after a Type-member counter;
- a bang key holding other punctuation.

What does VB6 do with each?

**The probe.**
- **Build:** as above, VB6 SP6 (VB6.EXE 6.00.9782) `/make`, native code and p-code, each EXE run on the guest's
  console, Windows 10 at 96 dpi. **Native and p-code logged the same lines in every project.**
- **One project per shape that could fail to compile,** so that one refusal can't hide another. Each is a Standard
  EXE whose `Sub Main` runs under `On Error Resume Next` and logs `Err.Number` after each statement.
- **The program's own procedures log a line when they run:** `Private Sub UserSub()`,
  `Private Function UserFunction(ByVal n As Integer) As String` and
  `Private Function UserLong(ByVal n As Integer) As Long`.
- **Where a compile error was:** `/make`'s log numbers lines 2 below the line in the `.bas` file, the same in every
  project. Each failing project holds one probed statement, and its log named that statement's line.

*A name with a type character, called as a statement:*

| Project | Statement | `/make` | When it runs |
|---|---|---|---|
| c3 | `UserSub%` | builds | `UserSub` ran, `Err.Number` 0 |
| c4 | `UserFunction$ 1` | builds | `UserFunction` ran with 1, `Err.Number` 0 |
| c5 | `UserFunction% 1`, the `%` disagreeing with the Function's `As String` | builds | `UserFunction` ran with 1, `Err.Number` 0 |
| c11 | `UserLong& 1` | builds | `UserLong` ran with 1, `Err.Number` 0 |
| c17 | `FT& 1`, beside `Private Function FT%(ByVal n As Integer)` | builds | **`FT` ran with 1**, `Err.Number` 0 |
| c18 | `FT% 1`, beside the same | builds | `FT` ran with 1, `Err.Number` 0 |
| c7 | `Chr$ (13)`, beside the program's own `Private Function Chr(ByVal n As Integer) As String` | builds | **the program's `Chr` ran, with 13**, `Err.Number` 0 |
| c6 | `DoEvents&` | builds | `Err.Number` 0 |
| c8 | `UCase$ "a"` | builds | `Err.Number` 0 |
| c9 | `Trim$ (" a ")` | builds | `Err.Number` 0 |
| c10 | `Left$ "abc", 1` | builds | `Err.Number` 0 |
| c12 | `Left$ ("abc", 1)` | **fails:** "Syntax error" | |
| c1 | `Mid$ (s, 1)` | **fails:** "Syntax error" | |
| c13 | `Mid$ s, 1` | **fails:** "Syntax error" | |
| c19 | `Mid s, 1` | **fails:** "Syntax error" | |
| c20 | `Mid (s, 1)` | **fails:** "Syntax error" | |
| c2 | `Len& "a"` | **fails:** "Syntax error" | |
| c14 | `Len "a"` | **fails:** "Syntax error" | |
| c15 | `Len ("a")` | **fails:** "Syntax error" | |
| c16 | `Len& ("a")` | **fails:** "Syntax error" | |

*A member as a file number,* `x` below. Each project ran `Open p For Binary As #x`, `Put #x, 1, b` with `b = 42`,
`Get #x, 1, b` after `b = 0`, `Close #x`, and then `Put #x, 1, b` again. `x` held `FreeFile`, 1, in each.

| Project | `x` | When it runs |
|---|---|---|
| f1 | `h.n`, where `h` is a `New Holder` and `n` a `Property Get` and `Property Let` pair over a Private Integer | `Err.Number` 0 through `Close` and `b` read back 42, then **52** from the `Put` after `Close` |
| f2 | `h.n`, where `n` is the class's `Public n As Integer` | the same |
| f3 | `t.MaxLength`, where `t` is a `TextBox` variable set to a loaded form's TextBox | the same |
| f4 | `.n` inside `With t`, where `t` is a variable of a `Private Type` holding `n As Integer` | the same |
| f5 | `t.i.n`, where `t`'s Type has a member `i` of that Type | the same |

*A member as a For counter,* `For x = 1 To 3` … `Next`, logging `x` in the body and after it:

| Project | `x` | `/make` | When it runs |
|---|---|---|---|
| n1 | `h.n`, the Property pair | **fails:** "Variable required - can't assign to this expression", on the `For` line | |
| n2 | `h.n`, the Public field | **fails:** the same | |
| n3 | `t.MaxLength`, the TextBox | **fails:** the same | |
| n5 | `h.n`, the Public field, closed by `Next h.n` | **fails:** the same, on the `For` line | |
| n4 | `t.n`, where `t` is of a `Private Type` holding `n As Long`, **closed by `Next t.n`** | builds | the body ran with 1, 2 and 3, and `t.n` read 4 after, `Err.Number` 0 |

*A bang key holding punctuation,* such as `c![a+b]`, where `c` is a Collection keyed `"a+b"` and so on. Each read
was logged with `Err.Number`.

| Project | Inside the brackets | `/make` | When it runs |
|---|---|---|---|
| b1 | `a` and `b` around one of ``+ / * \ ^ & = < > , ; ( ) ! $ % @ ~ ? \| { } ` ``, one key each; and `![a/b]` inside `With c` | builds | each read its own item, `Err.Number` 0 |
| b2 | `a'b` | builds | read its item, `Err.Number` 0 |
| b3 | `a"b`, the key `"a""b"` | builds | the same |
| b4 | `a:b` | builds | the same |
| b5 | `a[b` | **fails:** "Syntax error" | |

**What the rows show:**
- **A call statement's type character isn't checked against what it calls.** A Sub took `%`, a Function declared
  `As String` took `%`, and a Function declared `FT%()` took `&` (c17). In an expression, #740 measured `F&()` for a
  `Function F%()` as the compile error "Type-declaration character does not match declared data type".
- **Intrinsics with a `$` form, and `DoEvents` with `&`, run as call statements.** What each computed wasn't logged.
- **A program's own `Chr` takes `Chr$ (13)`,** as it takes `Chr(13)`.
- **A parenthesised list of two after the space is a syntax error,** as `Left$ ("abc", 1)` shows. With
  `Chr$ (13) + Chr$(10)`, above, the space made the parentheses part of a single argument. `("abc", 1)` isn't an
  expression. This reading is inferred from the two rows.
- **`Mid` and `Len` weren't call statements in any form tried:** `Mid` and `Mid$` with their arguments in
  parentheses or not, and `Len` with `&` or without it, in parentheses or not. `Mid` is also a statement,
  `Mid$(s, 1, 1) = "x"`, which may be why. Why `Len` isn't one wasn't found.
- **Every member tried is a file number:** a class's property or Public field, a control's property, a With-relative
  member and a nested Type member.
- **A class's property or Public field, or a control's property, isn't a For counter:** each is
  "Variable required - can't assign to this expression". #6604 and #6804 measured the same for the With-relative
  forms.
- **`Next` may name a Type-member counter,** as it may name a variable.
- **A bracketed bang key holds every character tried but `[`.** That includes an apostrophe, a double quote and a
  colon, which elsewhere start a comment, a string and a new statement.

**Not measured:**
- what an intrinsic's call statement computes, or whether it raises the intrinsic's own runtime errors;
- `Next t.m` after `For t.n`, a different member;
- other intrinsics with a character, such as `Timer!` or `Date$`;
- a bang key holding `]`, a tab, or a character outside ASCII;
- an object, array or fixed-length String member as a file number.

**HexIDE, on main at `5b219d149` (2026-12-16).** Each shape ran through a throwaway `HexIDE.Runtime.Tests` class,
and f3 and n3 through a placed TextBox in `HexIDE.Runtime.Integration.Tests`. c17 to c20 weren't run.
- **c1 to c13 and c16** are the refusal naming #7209 (`IDE/HexIDE.Runtime/Interpreter/StatementExecutor.cs:6842`).
  **c14 and c15,** `Len` with no character, are a "Syntax error", as in VB6.
- **f1 to f4** are the refusal naming #7209 (`IDE/HexIDE.Runtime/Interpreter/ExpressionExecutor.cs:787`). **f5** is a
  "Syntax error".
- **n1 to n3** are the refusal naming #7209 (`StatementExecutor.cs:1830`). **n4 and n5,** each with a member after
  `Next`, are a "Syntax error".
- **The bang keys:** `?`, `` ` ``, `|`, `~`, `'` and `"` are a "Syntax error". `[` and the rest are the refusal
  naming #7209 (`ExpressionExecutor.cs:1702`).
- **The language server,** through `VbDiagnosticsProvider.GetDiagnostics`, was given c1, c3 to c6, c8 to c12, f1, f4,
  f5, n4, and the keys holding `+ / \ & = , ( ! $ { : ? ' "` and `![a/b]` in `With`. It flagged f5, n4, and the
  keys holding `?`, `'` and `"`. It flagged none of the others.

### A bang key holding `]`, a tab or a Windows-1252 letter (2026-12-22, #7252, `/make`, native and p-code, SP6)

**The question.** The section above found that a bracketed bang key holds every character tried but `[`, and left `]`,
a tab and a character outside ASCII unmeasured. HexIDE reads `c![a"]"b]` as the key `a"]"b`, taking `"]"` as a string
inside the brackets. Does VB6?

**The probe.** VB6 SP6 `/make`, native code and p-code, each EXE run on the guest's console. One project per shape that
could fail to compile, each a `Sub Main` with a Collection `c`. A read went to a Variant and was logged with
`Err.Number`. The source files are Windows-1252.

| Project | Keys added | Read | `/make` | When it runs |
|---|---|---|---|---|
| b6 | `a"`, `a"]"b`, `a"]` | `c![a"]"b]` | **fails:** "Syntax error" on that line | |
| b7 | `a`, `a]b` | `c![a]b]` | **fails:** "Syntax error" on that line | |
| b8 | `"a" & vbTab & "b"` | `c![a<tab>b]`, a real tab character | builds | **error 5**: no item with that key |
| b8b | b8's key, and `a b`, `ab`, `a`, `b` | the same | builds | error 5 again; the five keys were all there |
| b8c | `a` and `b` around 1 to 8 spaces, and b8's key | the same | builds | **the item keyed `a` + 4 spaces + `b`**, `Err.Number` 0 |
| b8e | `Chr$(233)`, é | `c![é]`, byte E9 in the file | builds | read its item, `Err.Number` 0 |

Native and p-code agreed on every row.

**What the rows show:**
- **A `]` inside a bracketed bang key is a compile error,** whether or not it sits between double quotes (b6, b7).
  A double quote doesn't make the brackets' text a string.
- **A tab inside the brackets reads as spaces, not as a tab** (b8c). The tab was the line's 13th character, so "to the
  next tab stop, 4 wide" and "always 4 spaces" both give 4 here. The rows don't separate them.
- **A Windows-1252 letter is an ordinary key character** (b8e).

**Not measured:** a tab at another column, other characters above 127, and a `]` in an unbracketed key such as `c!a`.
