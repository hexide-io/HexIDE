## Module scope for Types and Enums (2026-09-03)

Issue #180 is a cross-module question, and until now the legality harness compiled **one** module — so the
thing the issue is written about was unmeasurable, and the only alternative was to guess. The harness now
takes a list of extra modules, written as `Module2.bas`, `Module3.bas` beside `Module1` and named in a
per-case `.vbp`. A list rather than one extra, because the decisive case needs three: a user and two
exporters, so nothing local can disambiguate.

### The base rule is the one already written for procedures

| probe | verdict |
|---|---|
| two modules, both `Private Type Point` | legal — unrelated types |
| two modules, both `Public Type Point` | legal |
| local `Private` beside a foreign `Public` | legal — local wins |
| a foreign `Private` enum's members, bare | **illegal** — *Variable not defined* |
| a foreign `Private` Type, bare or qualified | **illegal** — *User-defined type not defined* |
| two foreign `Public` Types, nothing local | **illegal** — *Ambiguous name detected* |

Own module first at any visibility, then other modules' `Public` only, 2+ is ambiguous. That is
`TryResolveProcedure` verbatim — so #180's own diagnosis was right: the algorithm was written and two
declaration kinds were not using it. **Two `Private`s in different modules do NOT clash**, which is why a
collision check that ignored visibility would have refused a legal program.

### Then they diverge, and the difference is not guessable

| type position | module-qualified | project-qualified | project + module |
|---|---|---|---|
| **UDT** `Point` | **legal** | legal | legal |
| **Enum** `MyPublicEnum` | **illegal** | legal | **illegal** |

Value position accepts everything, to four levels: `Project1.Module1.MyEnum.Foo` and a bare `Project1.Foo`
both compile.

**The reading that fits all of it: a UDT's type identity is MODULE-scoped, an Enum's is PROJECT-scoped.**
So `Module.Point` names a real thing and `Module.MyEnum` does not — the module is no part of an enum's
identity *as a type*. Its **members** are still hoisted into the module's namespace, which is why the
module qualifies them as *values* though not as a type.

That also explains a result recorded earlier without an account of it: two modules may each own a `Public
Type` of one name (each belongs to its module — ambiguity only at an unqualified use), and may **not** both
export a `Public Enum` of one name (they collide in the single project namespace — refused at the
declaration, reported at line 0 with no use involved). One rule, two consequences. *The mechanism is
inferred; the twelve verdicts it accounts for are not.*

### Disambiguation, and what a prefix does not buy

| probe | verdict |
|---|---|
| `Dim p As Module2.Point`, two exporters | legal — the prefix resolves it |
| `Module2.EKind.kA`, two exporting the same `Public Enum` | **illegal** — the prefix does not help |
| `Module2.kA`, a member colliding across two enums | legal |
| `Dim p As Module2.Point` beside a **local** `Point` | legal, and reads the FOREIGN member |
| a foreign `Private` Type, qualified | **illegal** |

So the module prefix is a genuine **override**, not a tie-break — and it never defeats `Private`.

### Two harness lessons, each of which produced a wrong answer first

- **`Option Explicit` is mandatory in the probing module.** Without it an unresolvable name is an
  implicitly-declared Variant and the module compiles, so *"not found"* and *"found unambiguously"* are
  indistinguishable. The first run reported a `Private` enum's members as visible across modules — a
  confident wrong fact, of the same family as the duplicate `Sub Main` incident recorded above.
- **A probe that calls `TypeName(p)` on a UDT fails on an unrelated rule** — a UDT cannot be passed to a
  late-bound function — and so measures its own mistake. Reading a field keeps the case about scoping.

### Two modules' Private Types and Enums of one name, everywhere they can be used (2026-12-23, #8021, #7981, `/make`, native and p-code, SP6)

**The question.** Two modules may each have a `Private Type Point`. Does each use its own in every place a type can be named, and in
`Enum.Member`?

**The probe.** Two standard modules and two classes, each with a `Private Type Point`, a `Private Enum E`, and a `Private Type Seg` whose fields are
`A As Point`, `B(1) As Point`, `D() As Point` and `K As E`. `X` is an Integer, a Double, a Single and a Long, and `kB` is 2, 11, 21 and 31. Then
the same with two forms, in both orders. Both builds logged the same.

**Each always uses its own:** as a variable, a Static, a parameter, a Type's field, a field of a field, an array of any kind, a Function's
result and a Property Get's, `Len`, `Put`, `Erase` and `ReDim`. `E.kB` too: as a value, a `Case`, a bound, a String's length, an
Optional parameter's default, and in a constant.

| In Module1 | VB6 |
|---|---|
| its own `Private Enum Kind`, and Module2's `Private Type Kind`: a field `As Kind` | its Enum, a Long |
| a class `Kind`, and Module2's `Private Type Kind`: a field `As Kind` | the class |
| a field `As Seg`, Module2's Public Type, whose `A As Point` is Module2's, beside Module1's own `Point` | `A` is Module2's |
| the same, with Module2's `Point` Private | `A` is Module2's all the same |
| a field or a result `As Module2.Point`, or `As Probe.Point`, beside its own `Point` | Module2's |
| a field or a result `As Point`, with a Public one in each of two other modules | "Ambiguous name detected: Point" |
| a field or a result `As Point`, or a field `As E`, where only Module2 has one, as Private | "User-defined type not defined" |
| `E.kA`, where only Module2 has `E`, as Private | "Variable not defined", or error 424 with no `Option Explicit` |

**A fault of VB6's own.** Module2's `Public Function One() As Point` returns its Public `Point`, whose `X As Double` is 2.5. Module1 has a Private
`Point` with `X As Integer`. Then `One().X` in Module1 reads the record with Module1's layout: it's the Double 0 in p-code and 2.5 in native
code, and `Dim q As Module2.Point: q = One()` is the same. With two fields, `Two().X` and `Two().Y` are the Integer 0 in both. With no
`Point` in Module1 it's 2.5. HexIDE gives 2.5, and should.

**What was overturned, ours:** `As Probe.Mode` was first recorded as refused. That probe's Enum was below a procedure, where VB6 allows
only comments ([enums](enums.md)).

HexIDE's differences are [#8021](https://github.com/hexide-io/HexIDE/issues/8021), and [#8131](https://github.com/hexide-io/HexIDE/issues/8131) for the project's name.
