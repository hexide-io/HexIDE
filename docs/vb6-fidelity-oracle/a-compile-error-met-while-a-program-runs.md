## A compile error met while a program runs, with Compile On Demand on and off (2026-11-21, #833, IDE, SP6)

**The question.** A program can reach code that doesn't compile while it runs, such as a call to a Sub that doesn't
exist. HexIDE shows that in its run-time error dialog and lets the run carry on (divergence D22, #833). What does VB6's
IDE do at F5, with Compile On Demand on and off? Which box appears, with which buttons? Does the IDE reset or break,
and where? Does any code after the failing call run? And what of a syntax error?

**The probe:**
- **The IDE:** VB6.EXE 6.00.9782 (SP6), in the console session of a clone of the oracle guest. It was driven through
  the console agent, as "Reaching the VB6 *IDE*, not just the compiler" in the README describes.
- **Compile On Demand:** set in the registry value `CompileOnDemand` (HKCU, `Software\Microsoft\VBA\Microsoft Visual
  Basic`) before each IDE started, and set back to the guest's 1 afterwards. Background Compile stayed on throughout.
- **Each row was a fresh IDE:** F5, a wait of 4 s, then Enter on whatever box was up.
- **What was recorded** after F5, after Enter, and 3 s later:
  - the IDE's title;
  - every window of the VB6 process, with its texts;
  - the program's log;
  - a screenshot.
- **Builds:** this is IDE behaviour, so there is no native or p-code build to compare.

**The three programs.** Each is a Standard EXE with `Form1` as its startup. `Form1` has a Timer at 1500 ms, and `L`, a
Public Sub in `Module1`, appends a line to a log.

| Program | Where the code that doesn't compile is |
|---|---|
| **A** | `Module2`: `Public Sub CallsMissing()` runs `L "in callsmissing"`, then `NoSuchSub`, then `L "after nosuchsub"`. The Timer's handler runs `Timer1.Enabled = False`, `L "tick before"`, `CallsMissing`, `L "tick after"` |
| **B** | `Form1` itself: the Timer's handler calls `NoSuchSubInForm` in place of `CallsMissing` |
| **C** | `Module2`, as in A, but with the syntax error `synX = (1 +` in place of `NoSuchSub` |

`Form_Load` runs `L "load"` in every program.

**The box** is the same in every row, apart from its second line. It is titled *Microsoft Visual Basic*, reads
"Compile error:" over "Sub or Function not defined" (A and B) or "Syntax error" (C), and offers **OK and Help only**.
There is no Debug or End button.

| Program | Compile On Demand | When the box came | Log by then | After OK |
|---|---|---|---|---|
| A | on | at the Timer's call to `CallsMissing`, with the IDE in *[run]* and the box owned by `Form1` | `load`, `tick before` | **[break].** The execution point is on `Public Sub CallsMissing()`, and `NoSuchSub` is selected |
| A | off | at once, with the IDE in *[design]* | nothing | **[design].** `NoSuchSub` is selected, with no execution point |
| B | on | at the tick, before the handler's first statement | `load` | **[break].** The execution point is on `Private Sub Timer1_Timer()`, and `NoSuchSubInForm` is selected |
| B | off | at once, in *[design]* | nothing | [design], with `NoSuchSubInForm` selected |
| C | on | at the call to `CallsMissing` | `load`, `tick before` | [break] at `Public Sub CallsMissing()`, with `synX = (1 +` selected |
| C | off | at once, in *[design]* | nothing | [design], with `synX = (1 +` selected |

In every row, 3 s after OK nothing more had been logged. `tick after`, `in callsmissing` and `after nosuchsub` never
ran.

**From that break (program A, Compile On Demand on):**

| Key | Result |
|---|---|
| F5 | The same box at once, with the IDE in *[run]*. Nothing more was logged |
| OK, then F8 | The same box again |

So the run can't get past the procedure. Its first statement never runs, and only End or Reset leaves the break.

**Readings:**
- **With Compile On Demand on, the error comes when the procedure that holds it is first called,** before any of its
  statements run.
  - Code that compiles runs first. In program B, `Form_Load` ran, and its sibling in the same module failed only when
    the Timer called it.
  - This is consistent with compiling each procedure on its first call. Whether the rest of `Module2` compiles at the
    same moment isn't told apart here, since `CallsMissing` is its only procedure.
- **With Compile On Demand off, F5 compiles everything first.** The box comes before any code runs, and the IDE stays
  in design mode.
- **The box offers OK and Help only.**
  - With Compile On Demand on, the IDE is in break mode after OK. The execution point is on the failing procedure's
    declaration line, and the offending code is selected.
  - With it off, the IDE is in design mode after OK, with the same selection.
- **A syntax error behaves the same way.** With Compile On Demand on, it doesn't stop F5. It's reported when its
  procedure is first called.

### A syntax error beside procedures that compile (2026-12-17, #7204)

**The question.** Programs A to C above have the failing code in a procedure with no compiling sibling in its module,
or a missing Sub rather than a syntax error. So they don't tell whether Compile On Demand compiles a procedure or its
whole module when it first meets it. #7204's corpus projects have an `End If` with no block `If` in a form's event Sub,
beside procedures that compile. Does the program run, and where does the error come?

**The probe:**
- **The IDE:** VB6.EXE 6.00.9782 (SP6), in the console session of the Win10-D clone of the oracle guest, through the
  console agent as above.
- **Compile On Demand:** on. The guest's `CompileOnDemand` value read 1 before the run, and nothing changed it.
  Background Compile was the guest's own setting.
- **Each case was a fresh IDE:** F5, a wait of 5 s, the box's text copied, Enter, a wait of 2.5 s, then the IDE's
  title and a screenshot.
- **The programs:** each is a Standard EXE whose `Form1` has a Timer at 1500 ms. `L`, a Public Sub in `Module1`,
  appends a line to a log beside the project.

| Case | The code | Log by the box | The box | After OK |
|---|---|---|---|---|
| **A** | `Form1`: `Form_Load` runs `L "load"` and calls `GoodInForm`, a Sub in the same form that runs `L "goodform"`. `Timer1_Timer` runs `Timer1.Enabled = False` and `L "tick"`, then a line `End If` with no block `If` | `load`, `goodform` | at the tick, with the IDE in *[run]*: "Compile error:" over "End If without block If", OK and Help | **[break].** The execution point is on `Private Sub Timer1_Timer()`, and `End If` is selected |
| **B** | `Module2` holds `GoodInMod`, which runs `L "goodmod"`, and `BadInMod`, which runs `L "in bad"`, then `End If`, then `L "after"`. `Form_Load` runs `L "load"` and calls `GoodInMod`. The Timer's handler logs `tick before`, calls `BadInMod`, then logs `tick after` | `load`, `goodmod`, `tick before` | at the call to `BadInMod`, the same box | [break], on `Public Sub BadInMod()`, with `End If` selected |
| **D** | As B, but the call is `BadArg Side("x")`. `Side`, a Function in `Module2`, logs `arg x` and returns its argument. `BadArg` logs `in bad` and its argument, then has the `End If` | `load`, `tick before`, `arg x` | at the call to `BadArg`, the same box | [break], on `Public Sub BadArg(ByVal v As String)` |
| **C** | As D. After OK, Delete removed the selected `End If`, and F5 continued | `load`, `tick before`, `arg x` (as D) | as D | after F5, *[run]*, and the log went on `in bad x`, `after`, `tick after` |
| **E** | `Form_Load` itself runs `L "load"`, then has the `End If` | nothing | at once, with the IDE in *[run]* and no form shown | [break] |

In C, `arg x` is in the log once. The fix and F5 didn't evaluate the argument again.

**Readings:**
- **With Compile On Demand on, a procedure that doesn't compile doesn't stop the program.** The rest of its module runs:
  a sibling in the same form (A) and a sibling in the same standard module (B). So the unit compiled on first use is
  the procedure, not its module, for a block error as for a missing Sub.
- **The error comes when the procedure is first called, before any of its own statements run,** as for programs A to C
  above. In A, `tick` never logged, though it comes before the `End If`.
- **The caller's arguments are evaluated before the box** (D), and only once, even when the procedure is fixed in the
  break and the run goes on (C).
- **Fixing the procedure during the break and pressing F5 runs it** from its first statement, and the caller then
  carries on (C).
- **A broken `Form_Load` is still a run** (E). The IDE goes to *[run]*, the box comes before the form is shown, and OK
  leaves the IDE in break mode, not design mode.

**An error outside any procedure** was measured on 2026-12-22: a line after a procedure's end counts as that procedure's
own, and a mistake in a declarations section stops the start ([the rows](what-make-says-for-a-syntax-error-or-an-unbalanced-block.md#a-syntax-error-outside-any-procedure-at-f5-and-ctrlf5-2026-12-22-7370-ide-sp6)).

### Start With Full Compile, Ctrl+F5 (2026-12-18, #7311)

**The question.** With Compile On Demand on, F5 runs the code that compiles and reports a procedure that doesn't only
when it's first called (cases A and B above). Does Ctrl+F5, Start With Full Compile, do the same, or does it compile
the whole project before anything runs?

**The probe:**
- **The IDE:** VB6.EXE 6.00.9782 (SP6), in the console session of the Win10-D clone of the oracle guest, through the
  console agent as above.
- **Compile On Demand:** on. The guest's `CompileOnDemand` and `BackgroundCompile` values both read 1 before the runs.
- **The programs:** cases A and B of the section above, unchanged, and three more, below the first table.
- **Each case was a fresh IDE:** the IDE's title, then Ctrl+F5, a wait of 5 s, the title, the top-level windows and
  the box's text, Enter, a wait of 2.5 s, then the title, the top-level windows and the selection, copied with Ctrl+C.
  No screenshots.

| Case | Log by the box | The box | After OK |
|---|---|---|---|
| **A** (`End If` in `Form1`'s `Timer1_Timer`) | nothing: no log file came back | at once, with the IDE in *[design]* and no form shown: "Compile error:" over "End If without block If", OK and Help | **[design].** `End If` is selected, in `Form1`'s code |
| **B** (`End If` in `Module2`'s `BadInMod`) | nothing | the same, at once, in *[design]* | [design], with `End If` selected in `Module2`'s code |

With F5, the same two programs logged `load` and `goodform` (A) and `load`, `goodmod` and `tick before` (B) before
the box, and OK left the IDE in break mode.

**Code the run never reaches, and a missing Sub (same sitting).** In each of these, `Form1`'s `Form_Load` logs `load`,
and its Timer handler disables the Timer and logs `tick`.

| Case | The code | Start | Log | The box | After OK |
|---|---|---|---|---|---|
| **C** | `Form2`, which nothing shows, has a `Form_Click` with an `End If` and no block `If` | Ctrl+F5 | nothing | at once, in *[design]*: "End If without block If" | [design], with `End If` selected in `Form2`'s code |
| **C** | the same project | F5 | `load`, `tick` | none: the IDE was in *[run]* 5 s later, with `Form1` shown | |
| **D** | `Class1`, which nothing creates, has a Public Sub with an `End If` and no block `If` | Ctrl+F5 | nothing | at once, in *[design]*: "End If without block If" | [design], with `End If` selected in `Class1`'s code |
| **E** | as program A of the first section: the Timer logs `tick before` and calls `CallsMissing` in `Module2`, which calls `NoSuchSub` | Ctrl+F5 | nothing | at once, in *[design]*: "Sub or Function not defined" | [design], with `NoSuchSub` selected |

**Readings:**
- **Ctrl+F5 compiles the whole project before any code runs, with Compile On Demand on.** The error that F5 met only
  at the procedure's first call came at once, before `Form_Load`.
- **That includes code the run would never reach.** A form nothing shows (C) and a class nothing creates (D) were
  compiled, and their errors refused the start. With F5, the same form's error never surfaced at all.
- **It's a compile, not a syntax check:** a missing Sub (E) refused the start too, with the same box as a syntax error.
- **It then ends as F5 does with Compile On Demand off** (programs A to C in the first section): after OK the IDE is
  in design mode, not break mode, with the offending line selected.

### In HexIDE

D22 in `docs/debugger-vb6-divergences.md` and #833 record what HexIDE does. It shows the error in its run-time error
dialog, with End enabled and Continue, Debug and Help not, and closing the dialog any other way leaves the run going.
That wasn't checked again for this page.

### Not measured

- Background Compile off, with Compile On Demand on;
- a call reached from a click rather than a Timer;
- whether the IDE's other ways of starting a run from design mode compile the whole project first, as Ctrl+F5 does:
  Step Into (F8), Run To Cursor (Ctrl+F8) and Restart (Shift+F5).

## Where VB6 shows an error in a local declaration (2026-12-25, #8233, IDE and `/make`, SP6)

**The question.** `Main` calls `Inner`, and one of `Inner`'s local declarations is at fault. Does VB6 show the call, or the declaration?

**The probe.** VB6 SP6 (6.00.9782), in the IDE on a Windows 10 guest on 2026-12-25 (hexide-vb6), with its default options, and `/make` for each as native code and as p-code. The
module is `Sub Main` with `Debug.Print 1` and `Inner`, then `Sub Inner` with a good `Dim`, `Debug.Print 2` and the line below. In the IDE: F5, OK on the box, then what was selected
in the code window was copied.

| The line in `Inner` | The box, after "Compile error:" | Selected after OK |
|---|---|---|
| `Dim a As Nowhere` | User-defined type not defined | `a As Nowhere` |
| `Dim a As New Nowhere` | User-defined type not defined | `a As New Nowhere` |
| `Const c = Len(App.Path)` | Constant expression required | `Len` |
| `Dim a(5 To 1) As Integer` | Range has no values | `a(5 To 1) As Integer` |
| `Dim n As Long`, with `Dim n As Integer` above it | Duplicate declaration in current scope | `n As Long` |

- **VB6 shows the declaration itself,** never the call to its procedure. It selects the part at fault, without the word `Dim`. (scope: the rows above)
- **It's met as the program runs.** The title bar read `[run]` behind the box, and `[break]` after OK, with the call to `Inner` reached.

**`/make` names the same line,** in nine programs, native and p-code alike. The number is the code window's, counted from 0, as
[the page on `/out`](what-make-writes-to-out-and-what-line-n-counts.md) has it:

| The declaration | Message | The line is |
|---|---|---|
| `Dim a As Nowhere`; `Dim a As New Nowhere`; `Static a As Nowhere` | User-defined type not defined | its own |
| `Sub Inner(Optional a As Nowhere)` | User-defined type not defined | the `Sub` line |
| `Const c = Len(App.Path)`; `Const c = d + 1` | Constant expression required | its own |
| `Dim a(5 To 1) As Integer` | Range has no values | its own |
| `Dim a(n) As Integer`, `n` a variable | Constant expression required | its own |
| `Dim a As Long`, with `Dim a As Integer` above it | Duplicate declaration in current scope | the second one's |

**Not measured:** the same with Compile On Demand off; a `Public Const` in a class (#6609); an error in a module's own declarations.

**In HexIDE,** by #8233, on 2026-12-23: the message gives the line of the call to the procedure, or no line when `Main` itself holds the declaration.
