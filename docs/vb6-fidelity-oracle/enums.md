## Enums (2026-09-03)

Thirty-odd probes. Enums are everywhere in VB6's object model, and almost nothing about them was written
down.

### A member's value is a constant EXPRESSION, not a literal

| probe | value |
|---|---|
| `&HFF` | 255 |
| **`&H80000005`** | **−2147483643** — the high bit makes it a negative Long |
| the member after it, with no value | −2147483642 |
| `&O17` | 15 |
| `-3`, then the member after it | −3, then −2 |
| `0` explicitly, then the member after it | 0, then 1 |
| `xFirst + 1` where `xFirst = 5` | 6 |
| `KBase` where `Public Const KBase As Long = 100` | 100 |
| `2 ^ 3` | 8 |
| first member with no value | 0 |

So hex, octal, negatives, references to earlier members, references to a `Const`, and arbitrary arithmetic
are all ordinary. Every member is a **`Long`** — `TypeName` says `Long` and `VarType` says 3, never the
enum's own name.

**Issue #176 understates its own bug.** It says members "must be decimal literals"; that is the symptom.
The rule is that a member takes a constant expression, and a wider literal parser would not have been the
fix.

### Evaluation is a single forward walk — measured, not assumed

| probe | verdict |
|---|---|
| a member referencing a **later** member | **illegal** — *Constant expression required* |
| a member referencing a **later** `Const` | **illegal** — same |
| a member referencing an **earlier** enum, qualified | legal |
| a member referencing an earlier member of its **own** enum, qualified | legal |

This matters more than it looks. CLAUDE.md prescribes lazy-memoised evaluation for `Const` on the premise
that `Const` is order-independent, and the obvious move was to reach for the same pattern here. VB6 says
no: source order **is** the rule, so a plain forward walk is not a shortcut, it is the specification. **The premise
is wrong for `Const` too, within a module** (measured later, #873): `Const A = B + 1` above `Const B = 2` is refused
at every scope probed, as "Constant expression required", except in a procedure under `Option Explicit`, where it is
"Variable not defined". Only across modules is the order free, and there VB6 refuses a
cycle (the section "Subscripts, bounds, and a method called from Class_Initialize"). The
pre-pass stays pure collection and a forward reference simply is not found — the right answer for the right
reason.

### `/` is real division, then rounding half to EVEN

The one that bites, and the one that caught this session's own implementation.

| probe | value |
|---|---|
| `10 / 5` | 2 |
| `7 / 2` | **4** |
| `5 / 2` | **2** |
| `-7 / 2` | **−4** |
| `10 / 3` | 3 |
| `10 \ 4` | 2 |
| `-7 \ 2` | −3 |

A member is a Long, so the expression is evaluated and then **coerced**, and VB6 coerces by rounding half
to even. Folding in integers instead gives 3 for `7 / 2` and −3 for `-7 / 2` — both plausible, both wrong,
and neither announces itself. HexIDE shipped exactly that for two hours; it was caught because one lexer
token covers `/` and `\` and the runtime tells them apart by the token's text, which the constant folder
did not.

### An Enum and its member may share a name (2026-10-24, #1637)

Provenance: #1637's comment "Measured: the rows this issue owed", vb6.exe SP6
(VB6.EXE 6.00.9782), `/make`, en-GB guest; native and p-code agreed. Each compile
error used a separate project. Unless stated otherwise, `Enum E` contains `E` and `F = 5`.

| Probe | Measured result |
|---|---|
| `E.E`, `E.F` | Long 0, Long 5 |
| bare `E` in an expression | Compile error: "Expected variable or procedure, not enum type" |
| `Dim x As E`, read before storing | Long 0 |
| `x As E`: store `E.E`, then `E.F + 1` | Long 0, then Long 6 |
| `x As E`: `x = E` | "Expected variable or procedure, not enum type" |
| `Twice(E.F)`, with `Function Twice(ByVal v As E) As Long` doubling v | 10 |
| Class with `Private Enum E`: read `E.E`, `E.F`, then x As E given `E.F` | 0, 5, 5 |
| Same class, bare `E` | "Expected variable or procedure, not enum type" |
| Module2's Public Enum, read from Module1: `E.E`, `Module2.E.E`, x As E given `E.F` | Long 0, Long 0, Long 5 |
| Same project: bare `E` or `Module2.E` as a value | "Expected variable or procedure, not enum type" |
| Control: Enum G contains `E = 7`; bare `E`, `G.E` | Long 7, Long 7 |
| `E.E = 1` in an uncalled Sub | "Assignment to constant not permitted" |
| Module2 exports Enum E with E = 3; Module3 exports Enum G with E = 4; Module1 reads bare E | "Ambiguous name detected: E" |

The issue body's earlier probe also measured `E.E` as 0 with VB6.EXE 6.00.8176
and MSVBVM60 6.00.9848, native and p-code. **The SP6 comment overturned the issue's
own guess that bare E would select the member:** the Enum wins that shared name;
qualification reaches its member. A differently named Enum's member remains readable bare.

`EnumOwnNameTests` pins these rows. HexIDE looks up names as the walk reaches them
and raises `VBCompileErrorException` with the compile diagnostic's text. This existing
exception has no error number; these are compile diagnostics, not numbered runtime errors.
VB6 rejects the constant assignment even if its Sub is never called; HexIDE only sees
executed statements, so the test calls that Sub (the CST boundary's second-order consequence).

### Addressing: `[[Lib.][Enum.]]Value`, both qualifiers independently optional

| probe | verdict |
|---|---|
| `vbAlignBottom` | legal |
| `AlignConstants.vbAlignBottom` | legal |
| `VBRUN.AlignConstants.vbAlignBottom` | legal |
| **`VBRUN.vbAlignBottom`** — skipping the enum level | **legal** |
| `VBA.VbMsgBoxStyle.vbOKOnly` | legal — holds for the VBA library too |
| `Module1.pTwo` — a module qualifying a bare member | legal |
| `Module1.EPlain.pTwo` — module, enum, member | legal |
| `EPlain.EPlain.pTwo` | **illegal** — *Method or data member not found* |
| `VBRUN.EPlain.pTwo` — a user enum via a library qualifier | **illegal** — same |

All the legal forms resolve to the same value. The first slot takes a **module or a type library**, and the
middle slot is optional in both cases — so the notation is really `[[Lib.][Enum.]]Value`. It is not a
free-form namespace: a fourth level, and a user enum reached through a library, are both refused.

### A member is a CONSTANT, and an enum-typed variable is an open Long

| probe | verdict |
|---|---|
| `pTwo = 5` | **illegal** — *Assignment to constant not permitted* |
| `Dim x As EPlain` then `TypeName(x)` | `Long` — the enum name is not retained |
| `Dim x As EPlain` then `x = 999` | legal, prints 999 |
| `TypeName(EPlain)` | **illegal** — *Expected variable or procedure, not enum type* |
| an `Enum` declared inside a procedure | **illegal** — *Invalid inside procedure* |

So enums are named Longs, not closed sets: a value no member declares is accepted without complaint.
HexIDE was hoisting members as ordinary variables, so `pTwo = 5` **succeeded** — a program could overwrite
`vbRed` and nothing anywhere would say so. That row belonged in the *silently wrong* tier that
`MISSING_LANGUAGE.md` reports as "0 names", and which the file itself flags as a floor rather than a
ceiling.

### Two enums may share a member name — until you use it

| probe | verdict |
|---|---|
| two enums both declaring `shared_` | legal to DECLARE |
| `EOne.shared_` / `ETwo.shared_` | 11 / 22 |
| bare `shared_` | **illegal** — *Ambiguous name detected* |

The declaration is fine and the *use* is the error, which is a shape worth remembering: the collision is
diagnosed where it is unresolvable, not where it is created. HexIDE returned the last one loaded then, and raises
the same error now.

### Which keywords may name a label — measured word by word, because it is not derivable

210 words in fourteen uses, labels among them, are in [Which words can be names](which-words-can-be-names.md).

Thirty-three probes, prompted by a line-label defect and by a maintainer's recollection about `New`.

**Usable as a name:** `Beep` `Reset` `Error` `Name` `Width` `Load` `Kill` `Time` `Mid`
**Reserved:** `End` `Close` `Randomize` `Resume` `Loop` `Next` `Wend` `Case` `Print` `Get` `Put` `Write`
`Input` `Open` `Seek` `Lock` `Unlock` `Set` `Let` `Call` `Date` `Stop` `Return` `Else` `New` `Nothing`

`Reset:` is a label and `Randomize:` is the Randomize statement. `Beep:` is a label and `Stop:` is a syntax
error. Each pair is a keyword whose statement form is complete on its own, so **no structural property
separates them** — which is why the grammar now carries a list and not a rule.

**All the words were asked later (2026-12-28, #9121).** Any name is a label unless it's a reserved word, and `DoEvents` is one:
[a name and a colon at the start of a line](a-name-and-a-colon-at-the-start-of-a-line-label-or-statement.md).

`New` and `Nothing` came from a recollection that `New` is illegal as a `Sub` name, recorded as a
hypothesis and then measured: both refused with *Expected: identifier*. Worth pinning rather than filing as
incidental, because the illegality is load-bearing for anyone extending the language — a dialect that wants
`New` to name a constructor can only do so cleanly because VB6 leaves the name unavailable.


## An Enum member whose bracketed name holds a dot (2026-11-28, #5833, SP6)

**The obvious guess, overturned:** that a construct HexIDE's grammars refuse is one VB6 refuses too. A dot inside
brackets is part of one member's name, `[Ver1.5]`, and VB6 builds it in the declaration and in a use. HexIDE at
`603e079ce` refused both lines in both of its grammars. That is the corpus pilot's measurement, recorded on #5833, and
it is not repeated here.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-28. The probe is #5833's second example, verbatim,
as a Standard EXE with `Startup="Sub Main"` and a reference to OLE Automation. It was written to the VM with CRLF line
endings and built with `/make` twice: as native code (`CompilationType=0`) and as p-code (`CompilationType=-1`). It was
built, not run.

| Probe | Native | P-code |
|---|---|---|
| `[Ver1.5] = 15` declared, and read as `v = [Ver1.5]` | builds | builds |
| control: `Ver1.5 = 15` unbracketed, with `v = Ver2` | **refused**: "Line 3 : Invalid inside Enum" | **refused**, the same |

The builds that succeeded wrote "Build of 'p.exe' succeeded." to the `/out` log. The control's `Line 3` is the 0-based
code-view count described in
[What `/make` writes to `/out`](what-make-writes-to-out-and-what-line-n-counts.md#what-make-writes-to-out-and-what-line-n-counts-2026-09-19):
the file's fifth line, `Ver1.5 = 15`, with the one `Attribute` line left out.

```vb
Attribute VB_Name = "Module9"
Option Explicit

Private Enum E6
    [Ver1.5] = 15
    Ver2 = 20
End Enum

Sub Main()
    Dim v As E6
    v = [Ver1.5]
    Debug.Print v
End Sub
```

**Not measured** (the read was measured on 2026-11-30, in the next section): what `[Ver1.5]` reads as when the program runs, and whether a dotted bracketed name is accepted
anywhere other than as an Enum member.

## What a bracketed Enum member holds, and what reading it gives (2026-11-30, #5833, SP6)

**The question.** The section above shows that VB6 builds `[Ver1.5]` as an Enum member and in a read, but not what the
read gives, nor which other characters a bracketed member name may hold. #5833's first shape, `[_]`, is the same
question. The obvious guess, that brackets admit only what an identifier could hold, is wrong: they admit a lone
underscore, a dot, a bang, a space, and nothing at all.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-30. Each row is a project of its own: a module
declaring `Private Enum E` with the members shown, and a `Sub Main` that runs the reads shown and logs each value. Each
was built with `/make` as native code (`CompilationType=0`) and as p-code (`-1`) and run. Both builds gave the same
answer on every row.

| Members of `E` | Reads in `Sub Main` (`Dim v As E`) | vb6.exe |
|---|---|---|
| `Bar = 1`, `[_] = 5` | `v = [_]`, then `v = E.[_]` | builds; 5, then 5 |
| `[_]`, `Baz`, with no values | `v = [_]`, then `v = Baz` | builds; 0, then 1 |
| `[Ver1.5] = 15`, `Ver2 = 20` | `v = [Ver1.5]`, then `v = E.[Ver1.5]` | builds; 15, then 15 |
| `[Ver1.5] = 15` | `v = [Ver1.5] + 1` | builds; 16 |
| `[a!b] = 4` | `v = [a!b]`, then `v = E.[a!b]` | builds; 4, then 4 |
| `[a b] = 3`, a space inside | `v = [a b]` | builds; 3 |
| `[] = 7`, an empty name | none | **builds** |
| `X = 1` | `Dim [Ver1.5] As Long`, a local | **"Syntax error"**, at the `Dim` line |

So inside brackets an Enum member's name is the text between them, whatever it holds, and a read with the same text,
bare or qualified by the Enum's name, finds it. As with
[a bracketed name that starts with an underscore](a-bracketed-name-that-starts-with-an-underscore.md), a local
variable can't take such a name.

**Not measured:** a read of the empty name `[]`; a bracketed name holding `]`, a quote or a line continuation; and
these names anywhere other than as an Enum member and its reads.

## An enum and Long passed ByRef: one type to the compiler (2026-12-07, #6378, `/make`, native and p-code, SP6)

**Asked because** an enum-typed variable is a Long at run time (above), but VB6's compile-time ByRef check might still
see the declared enum type. If VB6 shares the caller's variable where HexIDE copies it, the callee's stores are lost
(#6378).

**The probe.** One Standard EXE per row, each a `Module1` with `Sub Main`, built with `/make` as native code and as
p-code on a clone of the oracle guest (VB6.EXE 6.00.9782). Each build that succeeded was run, and wrote its line to a
file. The module declared:
- `Public Enum MyEnum` with `meA = 1` and `meB = 2`, `Public Enum EOne` with `e1A = 1`, `Public Enum ETwo` with `e2A = 1`;
- `Public Type TRec` with one field, `f As MyEnum`;
- `Sub P(e As MyEnum)`, `Sub Q(n As Long)`, `Sub R(e As EOne)` and `Sub S(n As Integer)`, each storing 42 into its
  parameter.

Each caller set its variable to 1 and printed it after the call: 42 if the variable was passed shared, 1 if copied.

| Row | The call | Native | P-code |
|---|---|---|---|
| 0, the control | `Dim v As Long`, `Q v` | builds; `42` | builds; `42` |
| 1 | `Dim v As Long`, `P v` | builds; `42` | builds; `42` |
| 2 | `Dim v As MyEnum`, `Q v` | builds; `42` | builds; `42` |
| 3 | `Dim v As ETwo`, `R v`, whose parameter is `EOne` | builds; `42` | builds; `42` |
| 4 | `Dim v As MyEnum`, `S v`, whose parameter is `Integer` | "Compile Error ... ByRef argument type mismatch" | the same |
| 5 | `P meA`, then print `meA` | builds; `1` | builds; `1` |
| 6a | `Dim t As TRec`, `Q t.f` | builds; `42` | builds; `42` |
| 6b | `Dim a(2) As MyEnum`, `Q a(1)` | builds; `42` | builds; `42` |
| 7 | `Dim v As VbMsgBoxStyle`, `Q v` | builds; `42` | builds; `42` |
| 8 | `Class1`'s `Public Enum CE`, its `Public Sub M(e As CE)`, called from `Module1` as `o.M v` with `Dim v As Long` | builds; `42` | builds; `42` |

**What the rows settle:**
- **To VB6's ByRef check, every enum type is Long.** A Long passed to an enum parameter, an enum to a Long parameter,
  one enum to another, an in-box enum, a class's public enum, a Type field and an array element were all accepted,
  and each was passed shared: the callee's store reached the caller.
- **An enum to an Integer parameter is the same mismatch as a Long to an Integer** (row 4, as in
  [a-declaration-written-with-a-type-character.md](a-declaration-written-with-a-type-character.md)).
- **A member passed ByRef is a constant, so it's passed by a copy,** and keeps its value (row 5).
- **Native and p-code agreed on every row.**

**Not measured:** the IDE's own run, with F5; a `Variant` or `Object` parameter; an enum passed to a `Declare`d
procedure.

**In HexIDE.** #6378.

## An array declared with an enum type is a Long array (2026-12-07, #6400, `/make`, native and p-code, SP6)

**Asked because** HexIDE declared `Dim a(2) As MyEnum` as a Variant array, while row 6b above found that VB6 shares
such an element with a `Long` parameter. A Variant element passed there would be "ByRef argument type mismatch", so
VB6's element can't be a Variant. Its type, and what a store does, hadn't been read (#6400).

**The probe.** As in the section above: one Standard EXE per row, each a `Module1` with `Sub Main` and the same
declarations, built with `/make` as native code and as p-code on a clone of the oracle guest (VB6.EXE 6.00.9782). Each
build was run and wrote its line to a file. `Sub P(e As MyEnum)` and `Sub Q(n As Long)` each store 42 into their
parameter.

| Row | The code | Native | P-code |
|---|---|---|---|
| X1 | `Dim a(2) As MyEnum`, then print `TypeName(a(1))`, `TypeName(a)` and `VarType(a(1))` | `Long Long() 3` | `Long Long() 3` |
| X2 | `Dim a(2) As MyEnum`, `a(1) = 2.6`, then print `a(1)` and `TypeName(a(1))` | `3 Long` | `3 Long` |
| X3 | `Dim a() As MyEnum`, `ReDim a(2)`, `a(1) = 1`, `Q a(1)`, then print `a(1)` and `TypeName(a)` | `42 Long()` | `42 Long()` |
| X4 | `Dim a(2) As MyEnum`, `a(1) = 1`, `P a(1)`, then print `a(1)` | `42` | `42` |
| X5 | `Dim a(2) As MyEnum`, `On Error Resume Next`, `a(1) = 3000000000#`, then print `Err.Number` and `a(1)` | `6 0` | `6 0` |

Every row built, and native and p-code agreed on each.

**What the rows settle:**
- **An array declared with an enum type is a Long array.** Its elements' `TypeName` is `Long` and `VarType` 3, and the
  array's `TypeName` is `Long()`. A dynamic array redimensioned with `ReDim` is the same.
- **A store into an element converts as a store into a Long does:** 2.6 is rounded to 3, and 3000000000 raises error 6,
  "Overflow", leaving the element at 0.
- **An element is passed shared** to a `Long` parameter and to a parameter of its own enum type, so the callee's store
  reaches it.

**Not measured here:** a module-level or `Public` array, a `Static` one, and an array field of a `Type`. `ReDim` with
`As MyEnum` is on [its own page](redim-with-an-enum-type.md).

**In HexIDE.** #6400.

### Two modules' Private Enums, library Enums as parameters, and what a bare name reads (2026-12-23, #7981, #7994, #8011, `/make`, native and p-code, SP6)

**Two modules each have `Private Enum State`,** with `Idle = 1` in Module1 and `Idle = 2` in Module2, and Module2 has its own
`Private Enum VbMsgBoxResult` with `vbCancel = 42`. Both builds logged the same.

| Read | In Module1 | In Module2 |
|---|---|---|
| `State.Idle`, and bare `Idle` | 1 | 2 |
| `VbMsgBoxResult.vbCancel` | 2, the library's | 42 |

**A parameter or a result declared as a library's Enum, or as `OLE_COLOR`, is a Long,** as one of the project's own is:

| Declaration | Given | Holds |
|---|---|---|
| `Optional ByVal c As VbCompareMethod` | nothing | the Long 0. `IsMissing(c)` is False |
| the same | 2.6 | the Long 3 |
| `Optional ByVal c As VbCompareMethod = vbTextCompare` | nothing | the Long 1 |
| `ByVal c As OLE_COLOR` | 2.6 | the Long 3 |
| `Optional ByVal c As OLE_COLOR` | nothing | the Long 0. `IsMissing(c)` is False |
| `Function F() As VbMsgBoxResult`, never assigned | | the Long 0 |
| the same, `As OLE_COLOR` too, assigned 2.6 | | the Long 3 |

**`Probe.Mode`, the project's own Enum behind the project's name, is that Enum.** A `Dim`, a ByVal parameter and a Function's result declared
as it each turn 2.6 into the Long 3, whether the Enum is in the same module or another.

**What was overturned, ours:** the first probe said VB6 refuses it, with "User-defined type not defined". Its Enum was below a procedure,
where VB6 allows only comments, and there plain `As Mode` gets the same error. A module with an Enum there and no such parameter is
"Only comments may appear after End Sub, End Function, or End Property".

**What a bare name reads:**

| The program | It reads |
|---|---|
| a class with `Property Get Mode`, read inside it, beside a module's `Public Enum Mode` | the property |
| a procedure's `Dim None As Long`, where two Enums of the module have a member `None` | the local |

**A member's value may use these operators too:** `Not 0` is -1, `5 Xor 1` is 4, `5 Eqv 5` is -1, `5 Imp 1` is -5, `1 < 2` is -1 and
`(3 = 3)` is -1.

HexIDE gave Module1 the values 2 and 42 in the first table ([#7981](https://github.com/hexide-io/HexIDE/issues/7981)), left the parameters and results untyped
([#7994](https://github.com/hexide-io/HexIDE/issues/7994)), and stopped for both bare names and for every operator here but `Xor` ([#8011](https://github.com/hexide-io/HexIDE/issues/8011)).

### The member after the largest Long, and a few programs VB6 won't compile (2026-12-23, #8033, `/make`, native and p-code, SP6)

**The question.** Reading HexIDE's code against these pages turned up programs it runs that VB6 was thought to refuse. Does VB6?

**The probe.** One project for each, `/make`, native and p-code, SP6. Both builds logged the same.

| Program | VB6 |
|---|---|
| an Enum member with no value after one that is `&H7FFFFFFF` | compiles: **-2147483648** |
| an Enum value naming a member two other Enums share, `C = Same` | "Ambiguous name detected: Same" |
| `Private WithEvents W As Src` in a standard module | "Only valid in object module" |
| `Public WithEvents B As Long` in a class | "Expected: identifier" |
| a `Dim` or a `DefInt` line after a procedure | "Only comments may appear after End Sub, End Function, or End Property" |
| a Variant passed to `Sub Bump(n As Long)` | "ByRef argument type mismatch" |
| `x = Date(1)` | "Syntax error" |
| `x = Timer(1)`, `x = DoEvents(1)` | "Wrong number of arguments or invalid property assignment" |
| `x = Now(1)`, `x = Time(1)` | compiles, and raises **13** as it runs |

- **`Now(1)` and `Time(1)` weren't expected to compile.** Their result is a Variant, so the `(1)` looks to be an index into
  what the function returned, which isn't an array (reasoned). `Date` and `Timer` don't allow it.
- **The value after the largest Long goes round to the smallest,** with no overflow.

HexIDE ran all of them ([#8033](https://github.com/hexide-io/HexIDE/issues/8033)).

### A Function's result declared as an Enum, and names a procedure shares with one (2026-12-23, #7927, #8011, `/make`, native and p-code, SP6)

**The question.** A variable declared as an Enum is a Long. Is a Function's result, and when is what the body assigned converted?
And which wins when a procedure or a variable has an Enum's name?

**The probe.** `Colour` is a Public Enum in a standard module, and each body below is the whole Function. Both builds logged the same.

| Body | Result |
|---|---|
| nothing assigned, or an Empty Variant | the Long 0 |
| `= 2.6`, `= 2.5`, `= -2.6` | the Long 3, 2, -3 |
| `= 5`, `= "7"`, `= Green` | the Long 5, 7, 2 |
| `= Null` | error 94 |
| `= "abc"` | error 13 |
| `= 40000`, read as `F() * 70000` | error 6, as two Longs overflow |

- **The value is converted as it's assigned, inside the body.** Under `On Error Resume Next` there, `= "abc"` leaves `Err.Number` 13
  for the next line to read, and `= 3000000000#` leaves 6.
- **A class's `Property Get P() As Colour` and its Functions are the same,** read as `c.P` or through an Object.

**A name shared with a `Public Enum Mode` of another module:**

| In the reading module | `Mode * 2` reads |
|---|---|
| `Function Mode()`, or `Property Get Mode` | the procedure |
| `Private Mode As Long`, or a local | the variable |
| a class's Property Get, or its Public variable | the class's own |
| nothing of that name | "Expected variable or procedure, not enum type" |

- **A Function in the Enum's own module wins too.**
- **It takes the name whole:** beside a `Function Mode`, `Mode.One` is "Invalid qualifier".

**A member that two Enums of the module share,** `None`: a local, a Static and a parameter of that name are each read, and `A1.None` and
`A2.None` still work beside them. With no such variable, or with one in another procedure only, a bare `None` is "Ambiguous name
detected: None".

**More of what a member's value may use.** Each is a Long:

| Value | Is | Value | Is |
|---|---|---|---|
| `Not 5`, `Not -1`, `Not 2.6` | -6, 0, -4 | `(1 < 2) + 5`, `-(1 < 2)` | 4, 1 |
| `5 Eqv 3` | -7 | `Not (1 = 1)`, `Not True` | 0 |
| `7 And Not 2` | 5 | `1 Xor True` | -2 |
| `2 ^ 3`, `7 \ 2`, `7 Mod 4`, `7 / 2` | 8, 3, 3, 4 | `"a" = "a"`, `"a" < "b"`, `"a" Like "a*"` | -1 |
| `"5"` | 5 | `Nothing Is Nothing` | -1 |

`"a" & "b"` is "Type mismatch", and `Null` is "Invalid use of Null".

### An Enum behind the project's name, and another module's Private one (2026-12-23, #7927, #7981, `/make`, native and p-code, SP6)

**The probe.** `Colour` is a Public Enum of the module, in a project named `Probe`. Module2 has a `Private Enum State` with `Idle`, and a
`Private Enum VbMsgBoxResult` with `vbCancel = 42`. Both builds logged the same.

| In Module1 | VB6 |
|---|---|
| `Function F() As Probe.Colour`, never assigned; `F = 2.6`; `F = "abc"` | the Long 0; the Long 3; error 13 |
| `Property Get G() As Probe.Colour`, `G = 2.6` | the Long 3 |
| `Function F() As Colour()`, an element assigned 2.6 | the Long 3 |
| `Const C1 = VbMsgBoxResult.vbCancel` | 2, the library's |
| `Enum Mine`, with `M = VbMsgBoxResult.vbCancel` | 2 |
| `Module2.State.Idle`, and `Probe.Module2.State.Idle` | compile error, "Method or data member not found" |

Module2 itself reads `VbMsgBoxResult.vbCancel` as 42. The order of the modules in the project makes no difference.

### A class or a form with the name of a library's Enum (2026-12-24, #7994, #8266, `/make`, native and p-code, SP6)

**The question.** A project has a class `VbMsgBoxResult`, a form `VbCompareMethod` and a class `OLE_COLOR`. What is something declared
`As VbMsgBoxResult`?

**The probe.** `IsObject` and `TypeName` of each, as a Function's result, a left-out Optional parameter, a variable, an array's element and
a Type's field. The project is `Probe`, and `Colours` is its own Enum. Both builds logged the same, and the five places always agree.

| Declared as | What it is |
|---|---|
| `VbMsgBoxResult`, `Probe.VbMsgBoxResult`, `VbCompareMethod`, `Probe.VbCompareMethod`, `OLE_COLOR`, `Probe.OLE_COLOR` | an object, Nothing |
| `VBA.VbMsgBoxResult`, `VBA.VbCompareMethod`, `stdole.OLE_COLOR`, `Colours`, `Probe.Colours`, `VbDayOfWeek` | a Long, 0 |

So the project's own name comes first, and the library's is still there behind `VBA.` or `stdole.`. HexIDE made the variable a Long
([#8266](https://github.com/hexide-io/HexIDE/issues/8266)).
