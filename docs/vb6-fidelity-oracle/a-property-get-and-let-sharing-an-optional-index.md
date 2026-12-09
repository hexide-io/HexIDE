## A Property Get and Let sharing an Optional index (2026-12-09, #6633, `/make`, native and p-code, SP6)

**The question.** [An Optional index before a Property Let's or Set's value](an-optional-index-before-a-property-lets-value.md)
measured accessors with no `Property Get` of the same name. Does VB6 build a `Property Get` and `Property Let` pair that
share an Optional index? Which index does each receive when a caller leaves it out? Must the two agree on the index's
`Optional` and its default? HexIDE stops `o.Item = 5` on such a pair with "Argument not optional" (#6633).

**The probe.**
- **Build:** VB6 SP6, `/make`.
  - **Late-bound rows:** native code and p-code, which logged the same lines.
  - **Early-bound rows:** p-code, each in a project of its own, so that one that fails to compile stops only itself.
- **Each class** has one pair. The Get logs its index and returns `i * 10`, and the Let logs its index and value.
  `Sub Main` runs each statement under `On Error Resume Next` and logs `Err.Number` after it.
- **The pair, unless a row says otherwise:**

```vb
Public Property Get Item(Optional ByVal i As Long = 7) As Long
Public Property Let Item(Optional ByVal i As Long = 7, ByVal v As Long)
```

- **A Variant pair:** `Item2(Optional i As Variant)`, logging `IsMissing(i)`.
- **The objects:** `o` is `Dim o As New Class3`, and `x` is an `Object` holding it.

### What happened

**VB6 built every pair, and every statement it compiled ran with no error.** A left-out index took the declared default
of the accessor being called, or was missing for a Variant.

| Row | Statement | VB6 |
|---|---|---|
| R1 | `o.Item = 5` | Let got `i` 7, `v` 5 |
| R2 | `o.Item(2) = 5` | Let got `i` 2, `v` 5 |
| R3 | `k = o.Item` | Get got `i` 7, `k` 70 |
| R4 | `k = o.Item(2)` | Get got `i` 2, `k` 20 |
| R5 to R8 | the same four through `x` | the same |
| R9 | `CallByName x, "Item", VbLet, 5` | Let got `i` 7, `v` 5 |
| R10 | `CallByName x, "Item", VbLet, 2, 5` | Let got `i` 2, `v` 5 |
| R11 | `k = CallByName(x, "Item", VbGet)` | Get got `i` 7 |
| R12 | `o.Item2 = 5`, and through `x` | Let: `IsMissing(i)` True, `v` 5 |
| R13 | `o.Item2(3) = 5`, and through `x` | Let: `IsMissing(i)` False |
| R14 | `k = x.Item2` | Get: `IsMissing(i)` True |

**The two needn't agree.** Each row below is a pair VB6 built:

| Row | Get's index | Let's index | Statement | VB6 |
|---|---|---|---|---|
| M1 | `Optional ... = 3` | `Optional ... = 7` | `o.Item = 5` | Let got `i` 7 |
| M8 | `Optional ... = 3` | `Optional ... = 7` | `k = o.Item` | Get got `i` 3 |
| M4 | `Optional ByVal i As Long`, no default | `Optional ... = 7` | `o.Item = 5` | Let got `i` 7 |
| M2 | `Optional ... = 7` | `ByVal i As Long` | `o.Item(2) = 5` | Let got `i` 2 |
| M5 | `Optional ... = 7` | `ByVal i As Long` | `o.Item = 5` | **compile error** "Argument not optional" |
| M3 | `ByVal i As Long` | `Optional ... = 7` | `o.Item(2) = 5` | Let got `i` 2 |
| M6 | `ByVal i As Long` | `Optional ... = 7` | `o.Item = 5` | Let got `i` 7 |
| M7 | `ByVal i As Long` | `Optional ... = 7` | `k = o.Item` | **compile error** "Argument not optional" |

So the accessor being called is the one whose declaration counts. A required index left out is "Argument not optional"
at compile time, early-bound.

**The obvious guess, and what it met.** A Get and Let of one property must agree on their indexes' count and types
([#177](indexed-property-get-let-and-set-on-a-class.md)). They might be expected to have to agree on `Optional` and its
default too. VB6 built pairs whose index differs in `Optional` and in its default. Each call is
bound to its own accessor's declaration.

### Not measured

- M5's and M7's statements late-bound, through an `Object` or `CallByName`.
- A Get with an Optional index and a `Property Set` of the same name.
- Two or more Optional indexes.
- A form's or UserControl's own accessors.
