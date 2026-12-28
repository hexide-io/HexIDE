## The order a procedure's locals let go of their objects (2026-12-24, #8014, #7929, `/make`, native and p-code, SP6)

**The question.** An object held only by a variable that was never declared goes at the end of its procedure (#8014). In what order, beside the
declared ones? Its issue had one row with "no rule I'd defend": undeclared `u1` and `u2` with `Dim d1, d2` went `u2`, `d1`, `d2`, `u1`.

**The probe.** 81 procedures in three programs, and 38 more programs for the details below, each built as native code and as p-code. Each makes objects of a class whose `Class_Terminate`
writes its name to a file, then ends. Between them they use 80 names, in different orders of `Dim` and of `Set`. **Native and p-code gave the
same lines in all 81,** and in 37 of the 38.

**It isn't the order of declaration, and not the order of use. It's set by the names:**

| The procedure | The objects go |
|---|---|
| `Dim d2 As K`, `Dim d1 As K` | `d1`, `d2` |
| `Dim q, zebra, m, apple, x1` | `m`, `zebra`, `q`, `apple`, `x1` |
| `Dim x1, apple, m, zebra, q` | `zebra`, `m`, `q`, `apple`, `x1` |
| the same five, with the `Set`s in another order | the same as for their `Dim`s |
| the same five, none declared | the same again |
| `Dim z(0) As K, a` | the array's, then `a`'s |
| `Dim a(0) As K, z` | `z`'s, then the array's |
| `Takes(ByVal x1, ByVal m, ByVal apple As K)`, with `Dim zebra, q` and undeclared `u1`, `u2` | `u2`, `zebra`, `m`, `q`, `apple`, `x1`, `u1` |

**The rule fits every one:**
- **Each name has one of sixteen places,** and the places are emptied in order. The place is `LHashValOfNameSys(name) mod 16`, the name hash that Windows
  documents for type libraries. It was fitted to 43 names, and then predicted the order of 30 new ones.
- **In one place, the name first mentioned last goes first.** `m` and `zebra` share a place, so they change with the order of their `Dim`s.
- **It's the first mention in the text that counts,** `Dim` or not, whether or not the line runs. With `Set zebra` before `Set m`, `m` goes first. Put `n = IsEmpty(m)`,
  `Set m = Nothing`, `n = TypeName(m)` or `If False Then n = m` above both, and `zebra` does. A member's name, `q.m = 5`, isn't a mention, and nor is a named
  argument's, `P m:=1`.
- **Declared or not makes no difference,** nor does the type, `As New`, a parameter passed ByVal, or being an array.
- An `Exit Sub` or an error on the way out changes nothing.

The hash ignores case, and takes `W` as `V` and `Y` as `U`. Some common names, by their place:

| 0 | 1 | 2 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12 | 15 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `u2` | `i`, `name`, `count` | `rs` | `conn`, `lst` | `o` | `p` | `a`, `q` | `b` | `c`, `d1`, `fso` | `d2`, `t` | `y`, `ts` | `x`, `u1` |

**This overturns two rules on other pages.** [`Class_Terminate` lifecycle](class_terminate-lifecycle.md) had locals going in declaration order, from `Dim a, b, c`.
[Arrays copy wherever VB6 stores one](arrays-copy-wherever-vb6-stores-one.md) had scalars before arrays, from `o` and `p` beside an array `a`. Their rows are right,
and fit this rule. Those names happened to be in order.

**What does go in the order of declaration:** the fields of a class, whatever their kind, and those of a Type. A class's own `Static`s follow its fields. 30 fields
in one order, and the same 30 in the other, each went as they stood.

### When an undeclared variable lets go (#8014)

| The undeclared variable | VB6 |
|---|---|
| any, at the end of its procedure, by `Exit Sub`, or by an error the caller handles | its object goes before the caller's next statement |
| given an object by a procedure it was passed to ByRef | at the end of its own procedure |
| holding a copy of an array, or a Collection | what it holds goes then, first to last |
| a `For Each` variable, after `Exit For` | keeps its item until the procedure ends |
| after a `For Each` that ran to its end | Empty, so nothing is left to go |
| in a `Static Sub` | **keeps its object for the next call** |
| in a `Static Sub` that calls itself, made by the inner call | the outer calls use the same one: `n = n + 1` after the call prints 1, 2, 3 |
| a parameter that was left out, `Optional o As K`, `Optional ByVal o` and either untyped, given an object inside | at the end of the procedure, as a local does |

**A statement's own objects go when it ends, in the order it made them** (#8222): `Two Mk("first"), Mk("second")` prints "two", then "gone first", "gone second". It's the
same with three, with `ByVal` parameters, with one made inside another's argument, and for `Mk("a").Nm & Mk("b").Nm`.

**An error raised in a `Class_Terminate` ends the program there,** whatever `On Error` is in force, and nothing after it goes. That was so at a procedure's end, in
`Set d1 = Nothing`, in `Erase` and as a Collection emptied. HexIDE hands the error to the statement instead, so a program can trap it.

**What a Function's record holds goes at the end of the *caller*,** as if the caller had a variable for the result: after `FR` as a statement, or `Out FR.O.Nm`, the objects
in it go when `Main` ends, and not with the statement.

### Erase of an array of objects (#7929)

`Erase` lets go of what a fixed Variant array holds, first to last, before the next statement: objects, a Collection, and an array in an element. So does `Erase` of an
array of objects.

**The array is still there meanwhile.** What a `Class_Terminate` finds in it, as `Erase` lets go of elements 0, 1 and 2:

| The array | `UBound` | Its elements, at each of the three |
|---|---|---|
| Variants, fixed or dynamic | 2 | Empty, K, K; then Empty, Empty, K; then all Empty |
| `As K` | 2 | none is Nothing, at any of the three |

**A `Class_Terminate` that changes that array is dangerous in VB6.** One that sets another element to Nothing is fine, unless that element has had
its turn: then its object is let go of a second time, so it goes while another variable still holds it, and the program crashes when that one lets go. One that calls `Erase`, or a plain `ReDim`, on the
array its object is going from ended the program without a word, whether `Erase`, `ReDim` or `ReDim Preserve` had started it. One that put a new object in it ended the
program for `Erase` and `ReDim`, and not for `ReDim Preserve`. One that ran `ReDim Preserve` on it differed between native and p-code. So did reading `TypeName` of an
element `As K`, which ended the program in both. No rule for these is worth having.

**HexIDE,** run with the 81: main at db91d0edb gave 12 of them, and with #8014's fix 80. The one left is where VB6 ended without a word, reading `TypeName` as above. HexIDE
goes on.

**Not measured:** names with an accented letter, whose hash Windows takes from the base letter; and what goes first at the end of the program, which
[has a page of its own](end-fires-no-class_terminate.md).
