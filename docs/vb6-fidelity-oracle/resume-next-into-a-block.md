## Resume Next into a block (2026-10-12, #839)

**The question.** Under `On Error Resume Next`, what does VB6 do when the condition or header of a block statement
raises? This covers If, ElseIf, Select Case, Do, While, For, For Each and With. HexIDE skipped the whole statement, so a
program relying on Resume Next carried on down a path VB6 would not take, with no error.

**The answer, in one line:** VB6 goes on at the next statement, and for a block statement that is the first statement
inside it. So the block runs.

### A new axis: native code and p-code

Every probe in this file before this one was built as **native code**, and several were also run in the IDE (the App
section, #174's and #840's, #847's, #874's, #882's and the Join and Filter rounds). What is new here is the p-code
build. `/make` honours the project's `CompilationType`,
and a `.vbp` with no `CompilationType` line builds native code with VB6's default optimisations: overflow checks on.
Five probes here were each built several ways, and for the first time the two compiled forms give different answers.

- **Native code, the harness's default.** No `CompilationType` line, or `CompilationType=0`.
- **Native code with integer overflow checks removed.** `CompilationType=0` plus `OverflowCheck=-1`.
- **P-code.** `CompilationType=-1`.

Each probe starts with a tell that proves which build ran: `Dim ov As Integer: ov = 32767: ov = ov + 1` under Resume
Next.
- Native code without overflow checks gives -32768 and error 0.
- Both other builds give 32767 and error 6.

The probes told the two native builds apart with this tell, and the two compiled forms apart with the For evaluation
order below.

**And the IDE.** `VB6.EXE /runexit probe.vbp` runs a project in the IDE, as F5 does, and closes VB when the program
ends. It works from PowerShell Direct's session 0, with no window or agent, because the probe writes its own results
file. Two points about running it that way:
- VB6.EXE exits with 0xC000041D (`STATUS_FATAL_USER_CALLBACK_EXCEPTION`) as it closes there, after the program has
  finished.
- A probe must not raise an unhandled error, which would leave the IDE waiting on a modal no one can see.

**Four of these probes were run in the IDE, and it gave p-code's answer in every row**, including every row where
native code differs. So in the tables below, the p-code column is also the IDE's, which is what HexIDE emulates. Where
the compiled forms differ, HexIDE follows p-code.

### The probes

All of them are `Sub Main` programs, built with `vb6.exe /make` on the Win10 guest and run. Each result is written to a
file.
- `Boom()` is a Function `As Long` whose body is `Boom = 1 / 0`, so calling it raises 11.
- `T(label, v)` appends `label` to a trail and returns `v`, which shows what was evaluated and in what order.
- `s` is a **String** holding `"abc"`, `z` is 0, and `k` is an instance of a class with no default member.

`s` must be a String. A Variant holding `"abc"` does not raise in `s > 1`: VB6 compares it as greater than any number,
without converting it (recorded on #211).

Every statement ran under `On Error Resume Next` unless a row says otherwise.

Unless a table has a column for each mode, native code, p-code and the IDE all gave the same answer.

**Conditions:**

| Statement | VB6 runs | Err after |
|---|---|---|
| `If Boom() > 0 Then ... Else ...` | the Then branch | 11 |
| `If False Then ... ElseIf Boom() > 0 Then ... Else ...` | the ElseIf branch | 11 |
| the same, then a later `ElseIf T("e2", True)` | the first ElseIf's branch; `e2` is never evaluated | 11 |
| `If Boom() > 0 Then c = "Then" Else c = "Else"`, one line | the Then part | 11 |
| `If Boom() > 0 Then c = "Then": c = c & "+second"` | both statements of the Then part | 11 |
| `If Boom() > 0 Then GoTo X Else ...` | the jump | 11 |
| `If s > 1 Then`, a comparison that raises | the Then branch | 13 |
| `If 1 \ z > 0 Then`, an operator that raises | the Then branch | 11 |
| `If T("a", 1) = Boom() Then` | the Then branch; trail `a Boom` | 11 |
| `If k Then`, from #174's probe | the Then branch | 438 |

**Select Case.** A test that raises on a Case line:

| Statement | VB6 runs | Trail |
|---|---|---|
| `Select Case 5`, `Case Boom()`, `Case T("next", 5)`, `Case Else` | `Case Boom()`'s body | `Boom`: nothing later is tested |
| `Select Case 5`, `Case T("a", 1), Boom(), T("b", 5)` | that Case's body | `a Boom`: the rest of the list is not tested |
| `Select Case 5`, `Case 1 To Boom()` | that Case's body | |
| `Select Case 5`, `Case Is > Boom()` | that Case's body | |
| `Select Case 5`, `Case k` | that Case's body, 438 | |
| `Select Case s`, `Case 1`, `Case T("cabc", "abc")` | `Case "abc"`, error 0 | `Case 1` does not raise: 1 becomes `"1"` (see *Select Case matching*) |

**Select Case.** The selector itself raises. The compiled forms differ here, and native code also depends on the shape
of the Cases:

| Statement | Native code | P-code and the IDE |
|---|---|---|
| `Select Case Boom()`, `Case 1`, `Case 0`, `Case Else`, constant Cases | nothing runs | nothing runs |
| `Select Case Boom()`, `Case Else` only | nothing runs | nothing runs |
| `Select Case Boom()`, `Case T("c1", 1)`, `Case T("c0", 0)`, `Case Else` | **`Case 0`**, trail `Boom c1 c0` | nothing runs |
| the same with a Variant Function, and with `1 \ z` | **`Case 0`** | nothing runs |
| `Select Case k`, `Case 1` or `Case T("c1", 1)`, `Case Else`; also through a Variant and `CLng(k)` | **`Case Else`** | nothing runs |

Native code with non-constant Cases goes on to test them against a selector it never computed: 0 for a numeric
selector, Empty for an object's. That is uninitialised state, not a rule.

**Do and While:**

| Statement | VB6 runs |
|---|---|
| `Do While Boom() > 0`, `Do Until Boom() > 0`, `While Boom() > 0` | the body, and the condition is asked again each time round: three passes, three calls, until the probe's own `Exit` |
| `Do ... Loop While Boom() > 0`, `Loop Until` | the body once, then the statement after `Loop`: one call |
| `Do While s > n`, a comparison that raises | the body each time round, error 13 |

**For.** First, with nothing raising, the three expressions are evaluated in different orders:

| `For i = T("start", 1) To T("limit", 3) Step T("step", 1)` | Native code | P-code and the IDE |
|---|---|---|
| trail | **`limit step start`** | `start limit step` |

**That is observable without any error at all:** a For whose bounds have side effects behaves differently built native
and built as p-code. HexIDE evaluates start, limit, step, which is p-code's order.

**For.** When the start, limit or step raises, the body runs once with the counter never assigned. Then `Next`
carries on with loop state that was never set. Each case below began with the counter at the stated value, and the
probe's guard ended the loop after 4 passes:

| Header, counter before | Native code | P-code and the IDE |
|---|---|---|
| `1 To Boom()`, i 0 | **for ever**: 0 0 0 0 | 1 pass (0); after, 1 |
| `1 To Boom()`, i -5 | **for ever**: -5 -5 -5 -5 | -5 -4 -3 -2, counting up to 0 |
| `1 To Boom()`, i 7 | 1 pass (7); after, 7 | 1 pass (7); after, **8** |
| `Boom() To 3`, i 7 | 1 pass; after, 8 | 1 pass; after, 8 |
| `Boom() To 3`, i 0 | 0 1 2 3, counting to 3 | 1 pass (0); after, 1 |
| `Boom() To 3`, i 2 | 2 3; after, 4 | 1 pass (2); after, 3 |
| `1 To 3 Step Boom()`, i 7 | 1 pass; after, 7 | 1 pass; after, 7 |
| `1 To 3 Step Boom()`, i 0 | **for ever** at 0 | **for ever** at 0 |
| `Boom() To 1 Step -1`, i 7 | 7 6 5 4, counting down to 1 | 1 pass; after, 7 |
| `Boom() To 1 Step -1`, i 0 | 1 pass; after, -1 | **for ever** at 0 |
| `T("start", 1) To Boom() Step T("step", 2)`, i 7 | 1 pass; after, 7; trail `Boom` | 1 pass; after, 7; trail `start Boom` |

**The model that reproduces every p-code and IDE row:**
1. The three are evaluated in order, and one that raises stops the rest.
2. At `Next`, the counter is read back from the variable and the step added.
3. The result is tested against the limit: to stay at or below it when the step is 0 or more, at or above it otherwise.
4. A limit or step that was not evaluated is the value the statement last had in this call, or 0 if it has not run
   before. So a raised step is a `Step 0`, which loops for ever while the counter is within the limit.
   **Narrowed on 2026-12-24 (#8420):** a limit isn't kept either when the step after it raises, so that limit is the last one too, or 0. With `i` at 3,
   `For i = 1 To 3 Step ""` ends after one turn. The rows above can't show it: 7 is over both limits, and 0 is within both.
   [A Variant counter that is its own limit](a-variant-for-counter-that-is-its-own-limit.md) has them, and a Variant counter after an earlier good run.
5. Without a Step clause the step is 1 for an Integer or Long counter. Any other counter's implied step is kept as an
   evaluated one is, so before the statement has run it is 0 (review round one, below).

Native code fits the same model with two differences. It evaluates the limit and step before the start, and it has no
implied step: an unevaluated step is 0, with or without a Step clause, for every counter type. So `1 To Boom()` with the
counter at 0 loops for ever natively, and runs once in p-code.

"Last had in this call" is measured. In each case below, one For statement ran twice in one procedure; the first run
was normal and the second raised. All three modes agreed:

| Second run | VB6 |
|---|---|
| limit raises, i 3, after a run with limit 5 | 3 4 5; after, 6: the limit was **5** |
| step raises, i 0, after a run with `Step 2` | 0 2; after, 4: the step was **2** |
| start raises, i 3, after a run `To 5` | 3 4 5; after, 6 |
| a For in a Sub called twice, limit raising on the second call, i 3 | native: after, 3; p-code and the IDE: after, 4. Each call starts from 0 |

**A Variant counter** does not carry on. `Next` raises **92**, "For loop not initialized", and the loop ends. The
counter is left as it was, in all builds: `For vi = 1 To Boom()` with `vi` 7 gives one pass, then 7, and error 92.

**Measured with it:** VB6's `Next` reads the counter back, so a body that changes the counter changes the loop. This
matches the model above, and holds in both builds. HexIDE reads an integral numeric counter back at `Next` since #841:
- `For i = 1 To 10` with `i = i + 1` in the body runs 5 passes: 1 3 5 7 9, ending at 11.
  This was measured for both a Long and a Variant counter (#839, fifth probe, counter rows M1–M3; also recorded in #841).
  The other six types were measured on 2026-12-22 and do the same: see [A counter the body
  changes](#a-counter-the-body-changes-for-every-counter-type-and-a-variant-left-holding-something-else-2026-12-22-7845-make-native-and-p-code-sp6).
- `If i = 3 Then i = 0` in `For i = 1 To 3` starts the loop again, for ever.

**For Each.** In each case `x` started as `"pre"`, and the errors were logged in the order raised, under an
`On Error GoTo` handler that did `Resume Next`:

| Collection | Errors | `x` in the body | `x` after |
|---|---|---|---|
| an unallocated `dyn() As Long` | 92, then 92 | `"pre"` | `"pre"` |
| a Collection variable that is Nothing | **424**, then 92 | `"pre"` | Empty |
| a Variant holding Nothing | 424, then 92 | `"pre"` | Empty |
| a Variant that is Empty | 13, then 92 | `"pre"` | Empty |
| a Variant holding 5 | 13, then 92 | `"pre"` | Empty |
| Null | 13, then 92 | `"pre"` | Empty |
| a Variant Function that raises 11 | 11, then 92 | `"pre"` | Empty |
| a Function `As Long()` that raises 11 | 11, then 92 | `"pre"` | `"pre"` |
| control: a two-item Collection | none | `a`, `b` | Empty |

The body runs once with the element as it was, then `Next` raises 92 and the loop ends. Whether `Next` empties the
element depends on whether the collection is an array. A declared array leaves the element alone, and so does a Variant
holding one (`v = dyn`, then `For Each x In v`, measured by #971's review in both modes). A Variant holding anything
else, or an object, empties it. Where the collection itself raised, nothing arrived, and its declared type decides: a
Function `As Long()` keeps the element and a Variant Function empties it.

**Nothing raises 424, "Object required", not 91.** 91 was our expectation.

**With:**

| Statement | VB6 |
|---|---|
| `With BoomObj()`, a Function returning a class that raises 11 | the body runs; `Err.Number` there is 11; `.Tag = 5` raises **91** |
| `With np`, a class variable that is Nothing | the `With` raises nothing; the body runs; `.Tag = 5` raises 91 |

**On Error GoTo, then `Resume Next` in the handler,** gives the same answers as `On Error Resume Next` in every case
tried:
- block If: Then;
- a raising Case test: its body;
- a raising selector: native `Case 0`, p-code and the IDE nothing;
- `Do While Boom()`: three passes;
- `For i = 1 To Boom()`: native after 7, p-code and the IDE after 8.

**What a condition is.** No error handling here: the value was assigned to a Variant `v` and tested by `If v Then` and
`Do While v`.

| `v` | If | Do While |
|---|---|---|
| 5, 0.5, `#1/1/2000#`, -1@ | Then | runs |
| 0 | Else | does not run |
| `"True"`, `"1"` | Then | runs |
| `"abc"`, `""` | error 13 | error 13 |
| Null, Empty | Else | does not run |

So a condition is read as `CBool` reads it, except that Null is False rather than error 94.

### The tests' own programs, run through vb6.exe

`ResumeNextIntoABlockTests` pins these rows, so its programs were also turned into one probe and run as written: 57
programs. **In the IDE, all 57 printed exactly what the tests expect.** As native code, exactly the 9 that the tests
name as p-code's answer differed, each as its name says.

The first such run found three tests wrong. They had declared `s` as a Variant, and so expected an error 13 that VB6
does not raise. HexIDE raised it anyway (#211), so the tests passed while pinning HexIDE's bug.

### What this overturned

- **That a raised condition skips its block.** HexIDE did exactly that, and #174's probe was the first to show
  otherwise.
- **#174's probe said `Select Case k` reaches Case Else.** That is native code's answer only. Its explanation, that
  each Case raised in turn, was wrong: no Case was tested against `k` at all. P-code and the IDE run nothing.
- **This file's first #839 probe said a raised selector runs nothing.** True in p-code and the IDE always, and in
  native code only for a numeric selector with constant Cases: an object selector reaches Case Else there even with
  constant Cases.
- **That one oracle build speaks for VB6.** The For evaluation order differs between the compiled forms with no error
  anywhere. The harness's default, native code, is the one that differs from the IDE.
- **For Each over Nothing raises 424, not 91.**

### Resisted explanation

Nothing in the p-code columns. The native columns follow from the model above with the native order and a kept step,
but that was checked row by row, not proved.

### Review round one (2026-10-13)

#971's review measured four more axes, and each was then measured here with `/make`, one project built twice, as native
code and as p-code (each with the tells above); the p-code projects were then run in the IDE too, which matched p-code on
every line. The counter ran from 7, or 0, with the trail and a guard of four passes as above. Unless a column says
otherwise, native code and p-code agree.

**The counter's type decides the implied step.** `For c = 1 To Boom()`, no Step clause:

| Counter | from 7 | from 0 |
|---|---|---|
| Integer, Long | p-code `1: 7:8`; native `1: 7:7` | p-code `1: 0:1`; native for ever at 0 |
| Byte, Single, Double, Date | `1: 7:7` | for ever at 0 |
| Currency | p-code `1: 7:7`; native **for ever at 7** | for ever at 0 |

`For c = Boom() To 3` gives the same split: Integer and Long step by 1 in p-code, and the other types by 0, so a Byte
from 0 loops for ever in p-code where native code counts 0 to 3. After a normal run of the same statement in the same
call, every type keeps that run's limit and step, the implied 1 included: `For c = 1 To Lim(k)`, raising on the second
run with `c` at 0, counts 0 1 2 3 for a Byte as for a Long, and `For c = 1 To 5 Step St(k)` counts 0 2 4.

**A typed parameter is a typed counter.** `Function P(ByVal i As Long)` with `For i = 1 To Boom()`: `P(7)` is p-code
`1: 7:8`, native `1: 7:7`; `P(-5)` counts -5 -4 -3 -2 up in p-code and stays at -5 natively. The same for a ByRef `i As
Long` given a literal and for `Optional i As Long = 7`; a `ByVal b As Byte` is a Byte (`P(0)` loops for ever). The
parameter keeps its type for a store too: `Optional i As Long = 7` is `Long 7`, `i = 2.5` into `ByVal i As Long` is
`Long 2`, and `b = 300` into a `ByVal b As Byte` raises 6 and keeps 7.

**The bounds convert into the counter's type, in the header.** Through variables, so nothing is folded:

| Counter, header | VB6 |
|---|---|
| Byte, `s0 To l0` with 300 To 400; `1 To l0` with 300; `1 To 3 Step st` with 300 | 6, then the raised header: `1: 7:7`, and from 0 for ever |
| Byte, `3 To 1 Step st` with -1; `0 To 0 Step st` with -1; `3 To 1 Step -1`, a literal | 6, the same |
| Integer, `s0 To l0` with 40000; `1 To l0` with 40000 | 6; p-code `1: 7:8` and `1: 0:1`, native `1: 7:7` and for ever |
| Integer, `1 To 3 Step st` with 40000 | 6; `1: 7:7`, and from 0 for ever |
| Integer, `1 To 3 Step st` with 0.5 | 1 for ever: 0.5 is 0 |
| Integer, `Step st` with 1.5; with 2.5 | 1 3 5; 1 3 5 7: 1.5 is 2, and 2.5 is 2 too |
| Integer, `s0 To 4` with 1.5; with 2.5 | 2 3 4, both |
| Integer, `1 To l0` with 2.5; with 3.5 | 1 2; 1 2 3 4 |
| Long, `Step st` with 1.5 | 1 3 5 |
| Single and Currency, `1 To 2 Step st` with 0.5 | 1 1.5 2, then 2.5 |
| Integer, `1 To l0` with `"3"`; with `"x"` | 1 2 3; 13, then the raised header |

So each of start, limit and step is converted as a store into the counter would convert it (banker's rounding, 6 on
overflow, 13 for text that is not a number) as it is evaluated, and a conversion that raises is a raised header. A
Byte counter cannot step down at all.

**A Case Is or To value converts into the selector's type**, as an equality Case's does (see *Select Case matching*).
**Corrected in review round two:** into a TYPED selector's type. Each selector below is a literal or a declared variable
except the Variant in the third row, whose answer the two rules share; a Variant selector converts nothing, and the
section *A typed selector and a Variant one* has its rules.

| Selector | Case | VB6 |
|---|---|---|
| 5 | `Is > "abc"`; `"a" To "z"`; `1 To "x"`; `Is = "abc"`; `Is > v`, `v` a Variant holding `"abc"` | that Case, Err 13 |
| 5 | `Is > "3"` | that Case |
| `"abc"`, a String variable or a Variant holding it | `Is > 5` | that Case: 5 becomes `"5"` against the two typed ones, and the Variant is above any number (round two) |
| `"10"`; a String `"9"` | `Is > 9`; `Is < 10` | Case Else: text against text |
| 2 | `Is < 2.4`; `Is < 2.6`; `1.6 To 1.9`; `2.6 To 3` | Else; that Case; that Case; Else |
| a Currency 2 | `Is < 2.00004` | Case Else |
| 2 | `Is > 40000` | that Case, Err 6 |
| Null | `Is > "abc"` | Case Else |
| Empty | `Is > "abc"`; `Is < 1` | Case Else; that Case |

**An empty branch.** `If Boom() > 0 Then` with an empty Then and an Else, and the same for an empty ElseIf after
`If False`: neither branch runs, Err 11.

**Resisted explanation.** Natively, a Currency counter's `1 To Boom()` from 7 loops for ever at 7, where every other type
stops after one pass. An unevaluated limit of 0 explains the others; this one behaves as if the limit were at least 7.
P-code does not do it, and HexIDE follows p-code.

### HexIDE, after #839

**Conditions.** If, ElseIf, one-line If, Do and While read a condition through `ConditionMet`, which wraps main's
`ConditionHolds` (#847, #840) and adds only what Resume Next needs.
- A condition that raises under Resume Next is recorded in `Err` and enters its block: the branch, or a pre-tested
  loop's body, asked again next time round. A post-tested loop ends. An empty branch runs nothing (review round one);
  it crashed, visiting a block the grammar does not give it.
- The reading is `ConditionHolds`'s: `CBool`'s rule, Null and Empty False, an object read as an operand is. This branch
  first wrote the same reading itself, and #847 landed it on main first, so the merge kept main's. An untrappable
  refusal, such as a class's default member (#174), still stops the run under Resume Next, because it is not a run-time
  error.

**Select Case.**
- A Case test that raises runs its own Case's body.
- A selector that raises skips the statement, which is the IDE's and p-code's answer, and native code's for a numeric
  selector with constant Cases.
- How a Case value is compared is main's, unchanged. Review round one converted a `Case Is` or `To` value into the
  selector's type, round two limited that to a typed selector and compared a Variant one as VB6 compares Variants, and
  round three took both out of #839, because each round's version regressed programs it did not measure. The
  measurements are in *A typed selector and a Variant one*, and the work is #987.

**For.**
- A header that raises runs the body once, then carries on by the p-code model above. A Variant counter raises 92 at
  `Next` instead.
- Each call keeps the limit and step each For statement last evaluated, a missing Step clause's 1 included.
- The infinite loops are reproduced: a raised step is a `Step 0`.
- Review round one: without a Step clause a raised header steps by 1 only for an Integer or Long counter, and by the
  kept step for a Byte, Single, Double, Currency or Date one. A String or Boolean counter is refused, since none was
  measured.
- Review round one: each bound converts into a numeric counter's type as it is evaluated, through the conversion a
  store uses, so an overflow or a text that is not a number is a raised header, and a fractional bound rounds into an
  Integer or Long counter. A typed parameter's slot now records its numeric type, as a Dim's does, so it is a typed
  counter and a store into it converts. It is also a ceiling in arithmetic, as a
  declared variable is (#122), where it widened; review round four measured that, below.
- A start, limit or step still fractional after its conversion into the counter's type is refused as not implemented,
  and untrappably. That is any counter that keeps a fraction: a Single, Double, Currency or Date one, and a Variant or
  undeclared one, which is the common `For x = 0 To 1 Step 0.25`. Main raised a trappable 13 for every fractional For,
  which Resume Next stepped over, skipping the loop without a word. Neither is VB6's answer, and this one says so (#983). **Since #983 a fractional For runs.**
- A raised header with a String or Boolean counter is refused, since VB6 was not measured there (#984). **Since #984 it is VB6's compile error, "Type mismatch":** see the String and Boolean section below.

**For Each.**
- An unallocated array raises 92, Nothing 424, and any other non-object value 13, each at the statement. The first used
  to run no passes and say nothing. The others used to raise 13 with a note that Collections were not implemented.
- Under Resume Next, the body runs once and `Next` raises 92, emptying the element unless the collection is an array.
- Where the collection itself raised, #969 reads its declaration from existing runtime slots and member tables:
  parentheses unwrap, an array element is not declared as an array, and direct class methods/Property Gets and
  module-qualified Functions use their return declarations. A variable shadows a same-named Function.
  This applies the measured declared-array rule above; it adds no new VB6 measurement.
  Unavailable declarations still refuse, naming the expression and #969; the remaining shapes are recorded in
  interpreter-gaps.md under Resume granularity.
- For Each over an object is refused as not implemented, where it used to raise a trappable 13.

**With.** A target that raises leaves the body with no object, so each leading-dot member raises 91.

**Not changed: On Error GoTo, then `Resume Next` in the handler.** HexIDE resumes after the whole statement at the
procedure's top level. That is the tree-walk limit for nested-granular `Resume`, recorded in `interpreter-gaps.md`. **Followed since #5972 (2026-11-30):** the handler's `Resume Next` now enters the guarded body too, as the rows above show.

### `For Each` collections that vb6.exe refuses to compile (2026-11-06, #3213)

**The question.** #969 made HexIDE run some `For Each` collections under Resume Next by applying the declared-array
rule above, as "HexIDE, after #839" says, without a new measurement. Those were a parenthesised call, and an element of
a typed array. Do these forms compile in vb6.exe at all? Asked before a report to RDCore, which refuses them.

**Our own guess, in #969: parentheses unwrap, and an element of a typed array is not an array, so `Next` empties the
loop variable. It was wrong on all three of those rows.** vb6.exe compiles none of them, and it refuses a literal too.

**The probe.** Each program ran `On Error Resume Next`, then `x = "pre"`, then the loop. Its body counts passes and
collects `x`, and a line after it logs the passes, the trail, `x` and `Err.Number`. The module declared
`Dim Items(1) As Long`. `BoomV()` is a Variant Function that raises 11, and `BoomArr()` is a Function `As Long()` that
raises 11. The `42` program has no handler. Each was built with `/make` as native code and
as p-code, and the two agreed. Three of the refusals, `(BoomV())`, the typed element and `42`, and the `BoomV()` control
were also run in the IDE with `/run`, which agreed.

| `For Each x In ...` | vb6.exe |
|---|---|
| `(BoomV())` | **Compile error: Syntax error**, on the `For Each` line |
| `((BoomArr()))` | **Compile error: Syntax error** |
| `42` | **Compile error: Syntax error**, not run-time 13 |
| `Items(Boom())`, with `Items(1) As Long` | **Compile error: "For Each may only iterate over a collection object or an array"** |
| the same, with `x As Long` too | the same message |
| control: `BoomV()` | builds; `1: [pre]:\|92`, as in the table above |
| control: `BoomArr()` | builds; `1: [pre]:pre\|92` |
| control: `Items(Boom())`, with untyped `Items(1)` | builds; `1: [pre]:\|92` |
| control: `Items(5)`, with untyped `Items(1)` | builds; `1: [pre]:\|92` |

In the IDE, each of those refusals came at Run, as a "Compile error" box.

**Round two: more forms, and the ones #969 extended the rule to.** The program, the logged line and both builds were the
same. Native code and p-code agreed on every case. Where the collection needed somewhere to live, it was a second
module, `Module2`, or a class, `Source`.

The forms of the collection:

| `For Each x In ...` | vb6.exe |
|---|---|
| `arr`, an untyped `Dim arr(1)` | builds; `2: [] []:\|0` |
| `(arr)` | **Syntax error** |
| `BoomV() + 0` | **Syntax error** |
| `BoomV() & ""` | **Syntax error** |
| `-BoomV()` | **Syntax error** |
| `"abc"` | **Syntax error** |
| `Nothing` | **Syntax error** |
| `New Collection` | **Syntax error** |
| `Array(1, 2)` | builds; `2: [1] [2]:\|0` |
| `Split("a b")` | builds; `2: [a] [b]:\|0` |
| `MakeArr(2)`, a Function returning `Array(k, k + 1)` | builds; `2: [2] [3]:\|0` |
| `c!k`, where Collection `c` holds `Array(5, 6)` under the key `k` | builds; `2: [5] [6]:\|0` |
| `.Item("k")`, inside `With c` | builds; `2: [5] [6]:\|0` |
| `Module2.Items()`, returning `Array(7, 8)` | builds; `2: [7] [8]:\|0` |
| `o.Items`, where the class has `Public Items As New Collection` holding `a` and `b` | builds; `2: [a] [b]:\|0` |
| `Me`, in a method of a class with no enumerator | builds; `1: [pre]:\|92` |
| `Me.Items`, in the same class with its Collection | builds; `2: [a] [b]:\|0` |

The collection's declared type:

| `For Each x In ...` | vb6.exe |
|---|---|
| `s`, declared `As String` | **"For Each may only iterate over a collection object or an array"** |
| `k`, declared `As Long` | the same |
| `Boom()`, a `Function ... As Long` | the same |
| `o.Items()`, with `o` declared `As Source`, early-bound, and `Function Items() As Long` | the same |
| `o.Items()`, with `o` untyped, late-bound, and the same Function | builds; `1: [pre]:\|92` |
| `v`, untyped and Empty | builds; `1: [pre]:\|92` |
| `ob`, declared `As Object` and Nothing | builds; `1: [pre]:\|92` |
| `al`, declared `Dim al(1) As Long` | builds; `2: [0] [0]:\|0` |

#969's forms, each a collection that raises 11 under Resume Next:

| `For Each x In ...` | vb6.exe |
|---|---|
| `Module2.Items()`, a Variant Function | `1: [pre]:\|92` |
| `Module2.Items()`, a Function `As Long()` | `1: [pre]:pre\|92` |
| `o.Items()`, late-bound, a Variant Function | `1: [pre]:\|92` |
| `o.Items()`, late-bound, a Function `As Long()` | **`1: [pre]:\|92`**, so the element is emptied, unlike the module's Function |
| `o.Items`, late-bound, a Variant `Property Get` | `1: [pre]:\|92` |
| `o.Items`, late-bound, a `Property Get ... As Long()` | **`1: [pre]:\|92`** |
| `o.Items()`, early-bound, a Function `As Long()` | `1: [pre]:pre\|92` |
| `o.Items(Boom())`, a class field `Public Items(1)` or `Public Items() As Long` | **the class doesn't compile**: "Constants, fixed-length strings, arrays, user-defined types and Declare statements not allowed as Public members of object modules" |

**Round three: the literal keywords.** HexIDE's grammars read some literal keywords as names, so these were measured
on their own. The program and both builds were the same, and native code and p-code agreed.

| `For Each x In ...` | vb6.exe |
|---|---|
| `True` | **Syntax error** |
| `False` | **Syntax error** |
| `Null` | **Syntax error** |
| `Empty` | **Syntax error** |
| control: `vbNullString`, a named String constant | "For Each may only iterate over a collection object or an array" |

`vbNullString` is a name, so it passes the syntax rule and is then refused on its type.

**The rule, from all three rounds.** It holds for every case measured:
- **What can stand as the collection, syntactically, is a reference.** That is a name; `Me`; a member access, such as
  `o.Items` or `Module2.Items`; a call or an index, with or without arguments, such as `BoomV()`, `Items(5)` or
  `Array(1, 2)`; a `!` access; or a `With` member access. The combinations measured are a member call, a module-qualified
  call and a `With` member call.
- **Anything else is a Syntax error.** That covers a parenthesised expression, a literal (a number, a string,
  `Nothing`, `True`, `False`, `Null` or `Empty`), a `New` expression, and any expression with a unary or binary
  operator.
- **The declared type is checked when the module compiles.** Where the collection's type is known then, it must be an
  array, an object or a Variant. Otherwise the error is "For Each may only iterate over a collection object or an
  array". A late-bound member has no type to know, so it compiles.
- **Where the collection raises, whether `Next` keeps the element follows that same compile-time type.** A late-bound
  member counts as a Variant, so the element is emptied, even when the class declares `As Long()`. Early-bound, it is
  kept.

**Not measured:**
- deeper chains such as `a.b.c`;
- a call on a call, such as `F()(0)`;
- `Me` in a class that has an enumerator.

**In HexIDE,** at the time of measuring:
- **First round:** the interpreter ran `(BoomV())`, `((BoomArr()))` and the typed element, and raised run-time 13 for
  `42`. The bundled server reported nothing for any of them.
- **Round two, from HexIDE's tests:** `ResumeNextIntoABlockTests` pins two things this round contradicts.
  - It expects a late-bound class `Function` or `Property Get ... As Long()` to keep the element. VB6 empties it.
  - It runs field elements of classes with `Public Items(1)` and `Public Items() As Long`. VB6 doesn't compile those
    classes at all.

All of this, and the tests, is #3213.

### What `For Each` leaves in its variable (2026-11-09)

**The probe.** RDCore's #607 made `For Each` empty its variable when the loop runs out. A run of HexIDE's parity corpus then
showed six programs moving away from HexIDE's expected output, so the forms were measured directly. One Standard EXE per
row, built with `vb6.exe /make`, as native code (`CompilationType=0`) and as p-code (`CompilationType=-1`), on the Win10
guest: `VB6.EXE` 6.00.9782 and `MSVBVM60.DLL` 6.00.9848. Not run in the IDE. Native code and p-code agreed on every row
except the one-line loops in the last table.

**The collection raises 11, under `On Error Resume Next`.** `x` starts as `"pre"`. Every row prints `1: [pre]:...|92`: the
body runs once with `x` as it was, then `Next` raises 92. The table says what `x` holds afterwards.

| `For Each x In ...` | Declared | `x` afterwards |
|---|---|---|
| `o.Items()`, `Dim o`, late-bound, a Function | `As Long()`, `As String()`, `As Variant`, `As Collection`, `As Object`, or untyped | Empty |
| `o.Items`, `Dim o`, late-bound, a `Property Get` | `As Long()`, or untyped | Empty |
| `o.Items()`, `Dim o As Source`, early-bound, a Function | `As Long()` | `"pre"` |
| `o.Items`, `Dim o As Source`, early-bound, a `Property Get` | `As Long()`, `As String()` | `"pre"` |
| `o.Items()`, `Dim o As Source`, early-bound, a Function | `As Collection`, or untyped | Empty |
| `Boom()`, a Function in the same module | `As Long()` | `"pre"` |
| `Boom()`, a Function in the same module | untyped | Empty |
| `Module2.Items()`, a Function | `As Long()` | `"pre"` |
| `Module2.Items()`, a Function | untyped | Empty |

So **an array type the compiler can see keeps the variable**, and everything else empties it. Late binding hides the
array type, as round two of #3213 found for `As Long()`; this adds `As String()`, `As Collection` and `As Object`.

**Nothing raises.** `v` starts as `"unchanged"` and `Err.Number` is 0 afterwards.

| Loop | Written | `v` afterwards |
|---|---|---|
| over a Collection of two items | on one line, or on two | Empty |
| over `Dim a(1) As Long` | on one line, or on two | Empty |
| over a Variant holding `Array(1, 2)` | on one line, or on two | Empty |
| over an empty Collection, so the body never runs | on one line, or on two | Empty |
| over a Collection of two items, with `Exit For` in the body | on three lines | String, `"a"` |
| over `Dim a(1) As Long`, `a(0) = 7`, with `Exit For` in the body | on three lines | Long, 7 |

So the variable is Empty whenever the loop runs out, **even when it ran no times**, and `Exit For` leaves the element it
was on.

**Over Nothing.** The six rows of #1486's table in [the Collection page](collection.md) were rebuilt on SP6, through
`w As Collection` and `w As Object`, and gave the same answers. The one-line empty loop is still the one place the two
builds differ:

| Loop, `w` is Nothing, under `On Error Resume Next` | Native | P-code |
|---|---|---|
| `For Each v In w: Next` | 92, `v` Empty | 424, `v` String |
| `For Each v In w: Next: L "after"` | `after` runs; 92, `v` Empty | `after` runs; 424, `v` String |

**In RDCore.** `950a394d` printed what vb6.exe printed on all 39 programs, compiled and interpreted, apart from those four
(the two rows above, through each declaration), where it gives native code's answer.

### A String or Boolean counter, and a Variant one, with the header raising (2026-11-21, #984, SP6)

**The question.** Review round one above measured a raised header for the numeric and Date counters. #984 asked what a String or a Boolean counter does there.

**The probe.** One project per counter type, so that a compile error in one couldn't hide another. Each project held two functions under `On Error Resume Next`, with the counter set to `"7"` (or `True`) first:
- `For c = 1 To Boom()`, where `Boom` raises 5;
- `For c = 1 To 3`.

Each body logged `c` and was guarded to six passes. Built with `/make` on vb6.exe SP6 as native code and as p-code.

| Counter | vb6.exe |
|---|---|
| `Dim c As String` | **compile error "Type mismatch"**, on the `For` line, native and p-code |
| `Dim c As Boolean` | **compile error "Type mismatch"**, the same |
| `Dim c As Variant`, holding `"7"` | raised: the body ran once with `c` `"7"`, a String, then `Next` raised **92** "For loop not initialized", and `c` stayed `"7"`. Plain: 1 2 3, then `c` is Integer 4 |
| `Dim c As Integer`, from 7 | raised: the body ran once with 7; `c` ended 7 natively and 8 in p-code, which is review round one's row. Plain: 1 2 3, then 4 |

**So #984's question doesn't arise.** VB6 refuses a String or Boolean `For` counter when it compiles the program, so a raised header never meets one. #984's refusal, "measured for numeric and Date counters only", can become the compile error VB6 gives. Following *An error VB6 reports before running*, that's the same error number at run time.

**Not measured:**
- whether that run-time number is 13 (the compile error's message is "Type mismatch");
- a Variant counter holding a number, or `Empty`, with the header raising;
- a `Step` that raises with a Variant counter.

The Variant row is one probe from one start value.

### For Each over an object with no enumerator, and Exit For in a loop whose For Each raised (2026-12-14, #7006, `/make`, native and p-code, SP6)

**The question.** #7006 found a program that walks a form's controls recursively, calling itself on each control under
`On Error Resume Next`, so that `For Each` meets a TextBox and a Frame. hexide-res's rows on its own guest gave 438 at
the `For Each`, one pass of the body with the variable Nothing, then 92 at `Next`, but didn't record the build mode.
What do native code and p-code do, and for which objects? And the program guards the loop with
`If x Is Nothing Then Exit For` straight after `For Each`: what does `Exit For` do in a loop whose `For Each` raised?

**The probe.** A form with a TextBox, a Frame holding a CheckBox, and in a second project one of each other intrinsic
control, a Toolbar and an ImageList. Each object was passed `ByVal o As Object` to a procedure that walked it. The
body counted its passes and logged `Err`, then cleared it. Rows under `On Error GoTo` logged what the handler saw. Built
with `/make` on vb6.exe 6.00.9782 with MSVBVM60 6.00.9848, en-GB, as native code and as p-code, and run from `Sub Main`
with the form shown.

**Which objects.** Native code and p-code logged the same for every row in this table.

| `For Each x In o`, where `o` is | Under `On Error Resume Next` | Under `On Error GoTo` |
|---|---|---|
| the form | 3 passes, no error | not run |
| a TextBox, a Frame, a CheckBox | **one pass**: `Err` 438 in the body, `x` Nothing; then `Next` raises **92**, and the loop ends | **438**, no pass |
| a Label, CommandButton, PictureBox, ListBox, ComboBox, OptionButton, HScrollBar, Timer, Shape, Line or Image | the same | **438** |
| a Toolbar or an ImageList (MSCOMCTL.OCX) | the same | **438** |
| `Screen`, `App`, a `New StdFont` | the same | **438** |
| `Form1.Controls` | 13 passes, no error | no error |
| `Toolbar1.Buttons`, with no buttons | no pass, no error | no error |

The TextBox also gave this through a Variant, `ByVal v As Variant` with `x As Variant`, where `x` stayed Empty
(`VarType` 0), and as `ByVal c As Control` with `x As Control`. The 438's description was "Object doesn't support this
property or method".

**`Exit For` in that one pass.** P-code:

| Row | The loop | The body's `Err` | After `Exit For` | After `Next` |
|---|---|---|---|---|
| X1 | over the TextBox | 438 | **92**: the next line ran | **92** |
| Y1 | over a `Dim a() As Long` never ReDimmed, `v` a Variant | 92 | **92** | **92** |
| Y2 | over an `Object` holding Nothing, written over several lines | 424 | **92** | **92** |
| Y3 | over `F()`, a Function that raises 5 | 5 | **92** | **92** |

So in p-code `Exit For` doesn't leave a loop whose `For Each` raised. It raises 92 itself, `Resume Next` goes on to the
statement after it, and the rest of the body runs before `Next` raises 92 again. The corpus's guard therefore doesn't
skip the body: with `If x Is Nothing Then Exit For`, the next statement ran (row E11, p-code).

**Native code didn't finish these rows.** The Y1 project and the guard row E11 ran for 120 seconds without returning
and were killed. In X1, native code's `Exit For` left the loop and skipped the statement after `Next` as well, logging
neither the line after `Exit For` nor the one after `Next`. Nothing native here is a row to match.

| Row | P-code | Native code |
|---|---|---|
| X2: `GoTo` out of the one pass | leaves, and `Err` is 0 at the label | the same |
| X3: the same `For Each` run a second time | 438 in the body, 92 at `Next`, both times | the same |

**The recursive walk, p-code only.** `Nested(o)` walked `o`, guarding with `If x Is Nothing Then Exit For`, then
appended `x.Name` and `Err` to a log, cleared `Err` and called `Nested x`. From the form it logged
`Frame1(Err=0) Check1(Err=92) Text1(Err=92)`. So the walk reached every control, and each call into a control
returned with `Err` 92 from its own `Next`: `End Sub` didn't clear it under `On Error Resume Next`. Native code never
reached this row, having stopped in E11.

**That walk recursed until VB6 ran out of stack.** The guard's `Exit For` raised 92 and didn't leave the loop, so the
body went on to `Nested x` with `x` Nothing. That call's `For Each` over Nothing ran its body once (Y2), and called
`Nested` with Nothing again. A second run, the same walk counting its depth, logged (p-code):

| | |
|---|---|
| calls to `Nested` | 9,574 |
| the deepest | 3,192 |
| `Err` 28, "Out of stack space", right after a call | **3 times**, first at depth 3,192 |
| time | 0.55 seconds |
| visits, and `Err` at the end | as above; 92 |

So each of the three controls started a chain that ended in 28 at the call, which `Resume Next` stepped over, and the
chain then unwound through each frame's `Next`. The depth is what this procedure's frames fit in VB6's stack, not a
count VB6 enforces. Native code didn't return within 120 seconds.

**In HexIDE** the same walk ends the same way by error, at another depth. HexIDE raises a trappable 28 at its own cap,
`BasicInterpreter.MaxCallDepth` (5,000 frames), or sooner if the host's stack runs short. `Resume Next` steps over it
as above, and the visits and the final 92 are the same. The cap is a recorded divergence in `interpreter-gaps.md`
(#3250).

**What it shows:**
- **Every single control measured, intrinsic or OCX, and `Screen`, `App` and a StdFont, raise 438 at `For Each`.**
  A form and a collection walk.
- **Under `Resume Next` the body runs once with the variable Nothing or Empty, and `Next` raises 92,** as for the
  other failed `For Each` forms above. This agrees with hexide-res's rows, now in both builds.
- **In p-code `Exit For` raises 92 in such a loop, and doesn't leave it,** whatever made the `For Each` fail.

**Not measured:** a UserControl, a class or form with its own `NewEnum`, and an `Exit For` inside a loop nested in the
one pass.

### A counter the body changes, for every counter type, and a Variant left holding something else (2026-12-22, #7845, `/make`, native and p-code, SP6)

**The question.** "Measured with it", above, found that `Next` reads a Long or a Variant counter back (#841). Do the other
types do the same? And what does `Next` add its step to when the body has left a Variant counter holding text, Null or an
object?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). 53 loops, each in its own Sub under `On Error GoTo`. Each pass counted itself in `p`, logged the
counter's `TypeName` and value, and then ran the body statement. A Date is shown as its serial number. **The two builds
logged the same lines but for one row, marked below.**

| Loop | Body | The counter at each pass | After | Counter types |
|---|---|---|---|---|
| `For x = 1 To 10` | `x = x + 1` | 1, 3, 5, 7, 9 | 11 | all eight |
| `For x = 1 To 4` | `If p = 3 Then x = 1` | 1, 2, 3, 2, 3, 4 | 5 | all eight |
| `For x = 1 To 10` | `If p = 2 Then x = 50` | 1, 2 | 51 | all eight |
| `For x = 1 To 3 Step 0.5` | `x = x + 0.25` | 1, 1.75, 2.5 | 3.25 | Single, Double, Currency, Variant |
| `For x = 10 To 1 Step -1` | `x = x - 1` | 10, 8, 6, 4, 2 | 0 | Single, Double, Currency, Variant |
| `For x = 0 To 1 Step 0.1` | `x = x + 0.1` | 0, 0.2, 0.4, 0.6, 0.8, 1 | 1.2 | Double |

"All eight" is Integer, Long, Single, Double, Currency, Date, Byte and Variant, as a local. The first loop was run with a
module-level counter of each type too, and gave the same. The Variant counted in Integers, and with `Step 0.5` in Doubles.

**The one row where the builds part.** `Dim x As Single`, `For x = 0 To 0.5 Step 0.1`, with `If p = 1 Then x = 0.1` in the
body:

| Build | The counter at each pass | After |
|---|---|---|
| native code | 0, 0.2, 0.3, 0.4, 0.5 | 0.6 |
| p-code | 0, 0.2, 0.3, 0.4 | 0.5 |

That is the difference [#983 found for a Single counter](a-for-loop-with-a-fraction.md#a-for-loop-with-a-fraction-2026-10-24-983)
the body leaves alone: p-code tests the sum before it is rounded into the Single.

**A Variant counter left holding something else.** Each is `For x = 1 To 6`, with the body's `If p = 2 Then` running the
statement below. Passes 1 and 2 were Integer 1 and 2 in every row.

| The body's statement at pass 2 | Pass 3 on | `Err` | After |
|---|---|---|---|
| `x = 2.5` | Double 3.5, then 4.5, 5.5 | 0 | Double 6.5 |
| `x = "3"` | Double 4, then 5, 6 | 0 | Double 7 |
| `x = #1/2/1900#` | Date 4, then 5, 6 | 0 | Date 7 |
| `x = CDec(4)` | Decimal 5, then 6 | 0 | Decimal 7 |
| `x = True` | Integer 0, then 1, 2, 3, 4, 5, 6 | 0 | Integer 7 |
| `x = Empty` | Integer 1, then 2, 3, 4, 5, 6 | 0 | Integer 7 |
| `x = "a"` | the loop stops | **13** | as the body left it |
| `x = Null` | the loop stops | **94** | as the body left it |
| `Set x = Nothing` | the loop stops | **13** | as the body left it |
| `x = Array(1)` | the loop stops | **13** | as the body left it |
| `x = CVErr(5)` | the loop stops | **13** | as the body left it |

**What the rows show:**
- **`Next` adds the step to whatever the counter holds, for all eight types.** A counter put back repeats passes, and one
  put past the limit ends the loop.
- **A Variant counter then goes on in the type of the sum:** a Double, a Date or a Decimal stays one. The String `"3"`
  is read as a Double. True counts as -1 and Empty as 0, both as Integers.
- **Null is 94. Nothing, any other object, an array, an Error value and text that isn't a number are 13.** Nothing might have been
  expected to be 91. Each is raised at `Next`, after the body has run, and the counter keeps what the body gave it.

**What these rows can't tell:** whether the limit and step are still in the type the loop started with after the counter
changes type, since 6 and 1 are exact in every type here.

**Five more loops,** from a second run the same day, with the same lines from both builds:

| Loop | What happened |
|---|---|
| a Variant, `For x = 1 To 6`, the body setting it to a class object at pass 2, whose default property is 3 | **13** at `Next`, after 2 passes. The default property isn't read, and `x` still holds the object |
| `With q`, `For .D = 1 To 10`, `.D` a Type's Double, the body adding 1 | 1, 3, 5, 7, 9, then 11 |
| the same with `.E(1)`, an element of a Type's Double array | the same |
| `With q`, `For .V = 1 To 6`, `.V` a Type's Variant, the body leaving `"3"` in it at pass 2 | Integer 1, 2, then Double 4, 5, 6, then 7: as a plain Variant |
| a Variant, `For x = 1 To 6` under `On Error Resume Next`, the body leaving `"a"` in it at pass 2 | `Next` raised 13, and the program went on after the loop: 2 passes, `x` still `"a"` |

[A With-relative For counter](a-with-relative-for-counter.md) has more of those fields.

**Not measured:** a String with a number too big for a Double; a sum that overflows; `Resume Next` with a counter that isn't a
Variant.

### A `For Each` that raises under `Resume Next`: member chains, `With`, calls, late binding and intrinsics (2026-12-25, #7558, `/make`, native and p-code, SP6)

**The question.** When a `For Each`'s collection raises, the body runs once, and the loop variable is emptied afterwards unless the collection is declared as an array. That was measured for
names and simple calls. Is it the declaration that decides in longer expressions too, and what counts as one in a late-bound call or an intrinsic?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB. One program a row: `On Error Resume Next`, `x = "pre"`, the loop over
the expression, and a body that logs `x` and `Err.Number`. `BoomV()` is a Function returning a Variant and `BoomA()` one `As Long()`; both raise 11, as do the Property Gets `PropV`,
`PropA`, `IdxV(i)` and `IdxA(i)`. `k` is `As K1`, `k.Son` and `k.Kid` are `As K2`, `ks` is an array of K1, and `o`, `c(1)`, `fso` and `dic` are late-bound. The first two rows repeat ones above, and gave the same. Native and p-code logged the same lines.

**In all 42 rows the body ran once with `x` still "pre", and `Next` raised 92.** What differs is `x` after the loop.

**Early-bound expressions:**

| `For Each x In` | Error | `x` after |
|---|---|---|
| `k.Son.BoomV` | 11 | Empty |
| `k.Son.BoomA` | 11 | **kept** |
| `k.Kid.PropV` | 11 | Empty |
| `k.Kid.PropA` | 11 | **kept** |
| `With k: .BoomV` | 11 | Empty |
| `With k: .BoomA` | 11 | **kept** |
| `With k: .Son.BoomV` | 11 | Empty |
| `With k: .Son.BoomA` | 11 | **kept** |
| `With k.Kid: .PropA` | 11 | **kept** |
| `BoomV()` | 11 | Empty |
| `BoomA()` | 11 | **kept** |
| `GetK().BoomV` | 11 | Empty |
| `GetK().BoomA` | 11 | **kept** |
| `ks(0).BoomV` | 11 | Empty |
| `ks(0).BoomA` | 11 | **kept** |
| `Module1.BoomV` | 11 | Empty |
| `Module1.BoomA` | 11 | **kept** |
| `project.Module1.BoomV` | 11 | Empty |
| `project.Module1.BoomA` | 11 | **kept** |
| `k.IdxV(1)` | 11 | Empty |
| `k.IdxA(1)` | 11 | **kept** |
| `k.VArr(9)` | 9 | Empty |
| `k!nokey` | 11 | Empty |

**Late-bound calls, a Collection's items, and intrinsics:**

| `For Each x In` | Error | `x` after |
|---|---|---|
| `o.BoomV` | 11 | Empty |
| `o.BoomA` | 11 | Empty |
| `c(1).BoomA` | 11 | Empty |
| `GetKV().BoomA` | 11 | Empty |
| `fso.GetFolder(missing)` | 76 | Empty |
| `fso.GetFolder(missing).Files` | 76 | Empty |
| `dic.Items(9)` | 451 | Empty |
| `c!nokey` | 5 | Empty |
| `c(9)` | 9 | Empty |
| `c.Item(9)` | 9 | Empty |
| `Split("a", Null)` | 94 | Empty |
| `VBA.Split("a", Null)` | 94 | Empty |
| `Array(Boom())` | 11 | Empty |
| `Filter(5, "a")` | 13 | Empty |
| `CallByName(k, "BoomA", VbMethod)` | 11 | Empty |
| `Choose(1, Boom())` | 11 | Empty |
| `GetAllSettings(Null, "x")` | 94 | Empty |
| `Switch(True, Boom())` | 11 | Empty |
| `IIf(True, Boom(), 0)` | 11 | Empty |

- **`x` is kept only where the last member in the expression is declared to return an array, and VB6 can see that when it compiles.** How it's reached doesn't matter: a chain, a leading dot in a `With`, a call
  before the dot, an array's element, or the module's or the project's name in front. (discriminating: `k.Son.BoomA`; rules out emptying it for anything but a plain name or call)
- **The same function called late-bound empties it** (discriminating: `o.BoomA`; rules out deciding by what the function really returns).
- **No intrinsic counts as an array,** though `Split`, `Array` and `Filter` return one.
- **`CVar(Boom())` doesn't compile** after `In`: "Syntax error".

**Not measured:** a member of a type library's class, early-bound; a parenthesised one, which doesn't compile for a plain call.

**In HexIDE,** by #7558, read on main `a4c94acf9`: each of these shapes but the first two rows' is refused, because the lookup finds no declaration for it.

### A `With` whose header fails, with a handler (2026-12-26, native and p-code, SP6)

Eleven headers, each with five bodies and four ways to handle the error, 220 programs, the same in both builds. Ten of the headers fail: a missing key of a Collection, by its own type and late-bound; an index out of range in an array of objects, an array of Types and a Variant's array; a method that raises, by an object and as a function; `Nothing.F`; `o.F.F` with `F` Nothing; a function that sets its object to a 5. The eleventh, `col(1)`, holds the number 5 and raises nothing: the block runs.

| Handling | With `L "in"` in the block, `col("nope")` |
|---|---|
| `On Error Resume Next` | in, after |
| `On Error GoTo h`, and `Resume Next` there | h5, **in**, after |
| the same with `Resume lb`, a label behind `End With` | h5, after |
| no `Resume` in the handler | h5 |

**So a handler's `Resume Next` goes into the block, as `On Error Resume Next` does.** There's no object for the block then: `.V = 3` raises 91, the handler sees it, and the statement after it runs. A `With` inside the block has its own object and works.

**More of these, from 2026-12-29,** 18 programs, the same in both builds, with a handler that ends in `Resume Next`:

| Program | VB6 |
|---|---|
| the inner one of two `With`s fails, and `.V` is read after its `End With` | the outer object's `.V` |
| both fail | h5, h5, the inner block, the rest of the outer one, after |
| in a `For`, second of three rounds | the block runs in all three |
| `Exit For` in the block; `GoTo lb` in it, `lb` behind `End With` | leaves the loop; goes to `lb` |
| in an `If`, a `Case` or a `Do`, with a line behind `End With` | the block, then that line |
| all on one line, `With col("nope"): L "in": End With` | h5, in |
| `With New K`, and `K`'s `Class_Initialize` raises 5 | h5, in, after |
| `With Form1.cmd(9)`, an element that the control array hasn't got | **the header runs.** `.Tag` in the block is 340 |
| `ReDim u(20)` in the block of a failed `With u(9)` | 10: the array is still held |
| `Resume` in the handler, which has mended the header | the block, with the object |
| a Variant with a 5 in it, `With x` | no error in the header, 424 at `.V` |
