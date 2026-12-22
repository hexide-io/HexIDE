## What `/make` says for a syntax error or an unbalanced block (2026-11-20, #4415, SP6)

**The probe.** vb6.exe SP6, `/make`, native code and p-code giving the same message on the same line in all 36 rows.
Each row was a project of its own, so only its one mistake was reported.
- **Inside a procedure,** each row was one bad line in `Private Function PF() As Variant`, after
  `Dim x As Variant, i As Long, c As New Collection`.
- **"Line"** below means the line VB6 reports in the `/make` log.

**What was guessed, and overturned.** The card that put #4415 to the maintainer expected "Expected: …" for many of
these. That came from the oracle's other pages, which record "Expected: end of statement" and the like 17 times. In a
loaded module built with `/make`, every malformed statement inside a procedure said plain `Syntax error`. "Expected: …"
appeared only for two broken declarations at module level. The other pages' "Expected:" rows are worth re-reading with
that in mind. Some come from lines typed in the IDE, whose line-by-line check is a different path (reasoned, not
measured).

**1. A malformed statement inside a procedure is `Syntax error`, at its own line.** That held in all 19 rows:

| Statement | | Statement | |
|---|---|---|---|
| `x = ` | Syntax error | `If x 1 Then x = 2` | Syntax error |
| `x = = 1` | Syntax error | `For i = 1 10` | Syntax error |
| `x = 1 2` | Syntax error | `For i 1 To 10` | Syntax error |
| `x = 1 +` | Syntax error | `Dim` | Syntax error |
| `x = (1 + 2` | Syntax error | `Dim y As` | Syntax error |
| `x = 1)` | Syntax error | `Exit` | Syntax error |
| `x = Mid$("abc", 1` | Syntax error | `On Error` | Syntax error |
| `If x = 1` (no `Then`), then a block and `End If` | Syntax error, at the `If` | `GoTo` | Syntax error |
| `ReDim` | Syntax error | `Const K 5` | Syntax error |
| `Do` / `Loop Until` (no condition) | Syntax error, at the `Loop Until` | | |

**2. An unbalanced block has VB6's own message.**

| Mistake | Message | Line |
|---|---|---|
| `If x = 1 Then` with no `End If` | **Block If without End If** | the procedure's `End Function` |
| `For i = 1 To 3` with no `Next` | **For without Next** | `End Function` |
| `Do` with no `Loop` | **Do without Loop** | `End Function` |
| `Select Case x` / `Case 1` with no `End Select` | **Select Case without End Select** | `End Function` |
| `With c` with no `End With` | **Expected End With** (no colon) | `End Function` |
| a stray `Next` | **Next without For** | its own |
| a stray `Loop` | **Loop without Do** | its own |
| a stray `End If` | **End If without block If** | its own |
| a stray `Case 1` | **Case without Select Case** | its own |
| a stray `Else` | **Else without If** | its own |
| a stray `Wend` | **Wend without While** | its own |
| a stray `End With` | **End With without With** | its own |

**3. At module level:**

| Module text | Message | Line |
|---|---|---|
| `Private Sub Foo()` and a statement, with no `End Sub` | **Expected End Sub** | after the module's last line |
| `x = 1` | **Invalid outside procedure** | its own |
| a stray `End Sub` | **Invalid outside procedure** | its own |
| `Private Sub Foo(` then `End Sub` | **Expected: identifier** | the `Sub` line |
| `Private Function G() As` then `End Function` | **Expected: type name** | the `Function` line |

**An unterminated string isn't on this list:** `x = "abc` compiled. That's measured on
[the line-continuation page](line-continuations-and-statement-separators.md).

**Not measured:**
- which message wins when one module has both a malformed statement and an unbalanced block;
- nesting, such as an `If` left open inside a `For` that's closed;
- the same mistakes typed into the IDE's code window, which checks each line as it's entered. Since measured: see [the next section](#the-same-mistakes-at-f5-and-typed-into-the-code-window-2026-11-21-830-sp6).

### The same mistakes at F5, and typed into the code window (2026-11-21, #830, SP6)

**The question.** #830 asked what the IDE says for a syntax error found when a program starts. "Not measured" above asked the same for a line typed into the code window.

**The probe:**
- **The IDE:** vb6.exe SP6, on the guest's console, driven by keys. Each case was a fresh IDE and a project of one form, read back from the dialog's own controls and the window titles.
- **At F5:** the bad line was in the saved `Form_Load`, after `Debug.Print "load"`. F5, then OK.
- **Typed:** under Auto Syntax Check, the default, a new `Private Sub T()` was typed into the form's code. Then the bad line was typed into it and Enter pressed.

| Line | At F5 | Typed, on Enter |
|---|---|---|
| `If Then` | Compile error: **Syntax error** | Compile error: **Expected: expression** |
| `x = 1 +` | Syntax error | Expected: expression |
| `If x = 1`, no `Then` | Syntax error | **Expected: Then or GoTo** |
| `Dim y As` | Syntax error | not typed |

**The dialog is the same in both:**
- its title is "Microsoft Visual Basic";
- its text is "Compile error:", a blank line, and then the message;
- its buttons are OK and Help;
- it names no module and no line.

**At F5:**
- **The IDE's title read `[run]` while the dialog showed,** and `[break]` after OK.
- **The code window's current line was the bad line,** in all four. In the screenshot of the `If x = 1` case it was selected from its first column to its end, indentation included.
- **Nothing in the procedure had run.** The `Debug.Print "load"` before the bad line printed nothing: the Immediate window was empty in the screenshot of the `If x = 1` case. That's one case.

**Typed:**
- **The dialog came as the line was left,** and the IDE stayed in `[design]`.
- **After OK, the line stayed as typed.**

**What it shows:** **the IDE at F5 says what `/make` says,** plain "Syntax error" for every malformed statement. That's the same as the table at the top of this page, `Dim y As` included. **The "Expected: …" wording came from the line-by-line check of a line as it's typed:** in all three typed rows, and in none of the four at F5. The remark above, that some "Expected:" rows on other pages come from lines typed in the IDE, now has a measurement behind it.

**Not measured:**
- an unbalanced block at F5, since measured in [A syntax error beside procedures that compile](a-compile-error-met-while-a-program-runs.md#a-syntax-error-beside-procedures-that-compile-2026-12-17-7204) (#7204);
- a line typed with Auto Syntax Check turned off;
- the line's colour in the code window.

## A syntax error outside any procedure, at F5 and Ctrl+F5 (2026-12-22, #7370, IDE, SP6)

**The question.** An error inside a procedure waits for the procedure's first call
([#7204](a-compile-error-met-while-a-program-runs.md#a-syntax-error-beside-procedures-that-compile-2026-12-17-7204)).
At F5, is one outside any procedure reported at the start, at the module's first use, or never? In which mode does it
leave the IDE, on which line, and what runs first? Does Ctrl+F5 differ?

**The probe:**
- **The IDE:** VB6.EXE 6.00.9782 (SP6), in a logged-on console session, with Compile On Demand and Background Compile
  both on. Each case was a fresh IDE and a project of its own, with one mistake.
- **The program:** Form1 is the startup form. Its `Form_Load` logs `load begin`, calls Module2's `Early`, which logs
  `early`, then logs `load end`. Its one-shot Timer logs `tick begin`, calls Module2's `Late`, which logs `late begin`
  and `late end`, then logs `tick end`. The logging Sub has a module to itself. Nothing refers to Module3, whose one
  procedure is `NeverCalled`.
- **What was recorded:** the box, the log when it came up, and after OK the title, the selection, the current statement
  and what a second F5 did.

**F5.** Every box is titled *Microsoft Visual Basic*, reads "Compile error:" over the message below, and offers OK and
Help.

| Where the mistake is | The box | Log by then | After OK |
|---|---|---|---|
| **In a declarations section** | | | |
| `Public badDecl As`, in Module2, which the program uses | Expected: New or type name | nothing | **[design]** |
| the same, in Module3, which it doesn't | the same | nothing | **[design]** |
| `Private badDecl As`, in Form1 | the same | nothing | **[design]** |
| `End If`, in Module2 | Invalid outside procedure | nothing | **[design]** |
| **After a procedure** | | | |
| `End If`, after `Early` and before `Late` | Only comments may appear after End Sub, End Function, or End Property | `load begin` | **[break]** |
| `End If`, after `Late`, the module's last procedure | the same | to `tick begin` | **[break]** |
| `End If`, after `Timer1_Timer`, Form1's last | the same | to `load end` | **[break]** |
| `End If`, after `NeverCalled`, in Module3 | **none** | everything, to `tick end` | [run] |
| `Public Function Broken() As` and `End Function`, after `NeverCalled` | **none** | everything, to `tick end` | [run] |
| **Inside a procedure,** the control | | | |
| `End If` in `Late` | End If without block If | to `tick begin` | [break] |

The two programs with no box were watched for 8 s or more after `tick end`.

**After OK:**
- **In [design],** the bad declaration's line was red, with the caret at its end and nothing selected. The `End If` in
  the declarations section was selected. A second F5 showed the same box again; that was tried on the first row only.
- **In [break],** the `End If` was selected, and **the current statement was the declaration of the procedure above it:**
  `Early`, `Late` and `Timer1_Timer`. F5 showed the same box again, and nothing more was logged.

**Ctrl+F5,** on the first, third and fifth rows' projects and the control's: the same message each time, at once, with
nothing logged and [design] after OK.

**`/make`** refused all ten projects. Its message was F5's wherever F5 gave one. For the two that F5 ran, it was "Only
comments may appear after End Sub, End Function, or End Property" for the `End If`, at its own line, and **"Syntax
error"** for `Broken`, at the `Function` line.

**Readings:**
- **A mistake in a declarations section stops F5 before any code runs,** whether or not the program uses the module, and
  leaves the IDE in design mode.
- **A line after a procedure's end counts as part of that procedure.** It's reported when the procedure is first called,
  before any of its statements run, and the break is on that procedure's declaration. If nothing calls the procedure,
  F5 runs the program and says nothing.
- So the rule isn't "at the module's first use", which the fifth row alone would fit. The sixth and seventh rule it out:
  Module2 had been used, and Form1 was running, before the box came.
- **The wording follows the same line.** `End If` is "Invalid outside procedure" in a declarations section, "Only
  comments may appear after…" once a procedure has ended, and "End If without block If" inside one. That also fits
  `Broken`: table 3 at the top of this page has "Expected: type name" for a broken `Function` header, and here, after a
  procedure, the same kind of header is plain "Syntax error". Where table 3's header stood wasn't recorded, so that part
  is reasoned.

**What was overturned:** the four rules written down before the run. They were at the start into design mode, at the start
into break mode, at the module's first use, and at the first call past the bad line. No one of them gives every row.

**In HexIDE** (read from the code, not run): F5 refuses to start for every row but the control's, and leaves the IDE in
design mode. So the declarations rows match, and the others don't (#7370, D39 in `docs/debugger-vb6-divergences.md`).

**Not measured:**
- `NeverCalled` or `Broken` being called, in the row with the broken header. It doesn't show whether the header belongs
  to the procedure above it or is a procedure of its own;
- a valid declaration, such as `Dim x As Long`, after a procedure;
- any of these in a class module or a UserControl, or with Compile On Demand off;
- taking the line out during the break, and continuing.
