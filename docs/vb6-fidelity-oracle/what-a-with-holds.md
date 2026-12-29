# What a With holds, and what else keeps an array as it is

## What a With holds (2026-12-24, #7944, `/make`, native and p-code, SP6)

**The question.** A call that has an array's element ByRef [locks the array](an-array-element-passed-byref.md). Does `With a(1)` lock it
too, for how long, and does a fixed array count?

**The probe.** Six EXEs, 76 small procedures. Each has `On Error Resume Next`, tries to change an array, and collects `Err.Number`, the
bounds and what the With reads afterwards. `a()` is a dynamic array of a Type, `ReDim a(1 To 3)`, with `a(2).L` 7. The builds agree where
both ran; the exception is below.

| Inside `With a(2)` | Err | Afterwards |
|---|---|---|
| `ReDim a(1 To 5)`, `ReDim Preserve a(1 To 5)`, `Erase a` | 10 | bounds and `.L` as they were |
| `a = b`, or `a = MakeT()` | 10 | the same |
| `b = a` | 0 | |
| `ReDim x(1 To 8)` in a procedure given `a` | 10 | the same |
| `ReDim`, `Erase` or `=` after `End With` | 0 | |

| The With is on | The array | |
|---|---|---|
| `a(2)`, a record, or `d(2, 1)` | held | |
| `c(1).X`, a record in one | held | |
| `qa(1).I(2)`, an array in an array | both held | `qa(2).I` is free |
| `va(1)`, a Variant's element holding an object, and `c(1).W`, a Variant field | held | |
| `ob(1)`, an element declared `As Collection`, and `c(1).K`, such a field | free | the With has the object |
| `gV(1)`, where `gV` is a Variant holding an array | free, when another procedure does it | in the same procedure VB6 won't compile it: "Can't ReDim, Erase or assign to Variant that contains array whose element is With object" |
| `o`, a record that has an array | free | `ReDim o.I(1 To 5)` works, and `.I` is the new one |
| `f(2)`, a fixed array's element, or `g.F(2)` | `Erase` works | `.L` is 0 |

**When it lets go.** At its `End With`, and when the procedure ends, however that happens: `Exit Sub`, `Exit Function` or an error.
**Jumping out of it doesn't.** After `GoTo`, `Exit For`, `Exit Do` or an error caught by a handler in the same procedure, a `ReDim a`
further down still raises 10. Each With statement holds for itself, so another `With a(2)` that ends properly doesn't free it, while going
through the same one again does.

- **A native EXE that enters a With again after jumping out of it doesn't finish** (three procedures, each run by itself: still running
  after 25 to 40 seconds, with nothing in its log. Whether it loops or waits at an error box wasn't looked at). The p-code EXE carries
  on, as above.
- **`With a(9)`, past the end,** raises 9, and the array is held until its `End With` all the same.

**Overturned.** The guess was that a With lets go when control leaves it.

**In HexIDE** (#7944): as measured, but for two cases ([#8455](https://github.com/hexide-io/HexIDE/issues/8455)). `a = b` goes through inside `With a(2)`, and after `With a(9)` nothing is
held.

**The array's module in front changes nothing** (2026-12-26, #8455): `With Module1.a(2)`, `With Project1.a(2)` and `With Project1.Module1.a(2)` hold it as `With a(2)` does, and so does `With Module1.r.A(1)`. `ReDim a` raises 10 in there, in the block itself and in a procedure that's given
`.L`, whose store then reaches the element. `With Module1.r`, on the record around the array, doesn't hold it. 17 lines, native code and p-code alike.

**A `ParamArray p()` is held as well** (2026-12-26, #9065, native and p-code alike). Inside `With p(0)`, `p = v` with an array in `v` raises 10, `p(0) = Empty` and `q = p` go through, and `ReDim p(5)`, `ReDim Preserve p(5)`, `Erase p` and
handing `p` on to a procedure don't compile at all: "Invalid ParamArray use". In HexIDE `p = v` goes through, as `a = b` does.

## A With on a Variant (2026-12-26, #9065, `/make`, native and p-code, SP6)

**The question.** `With v`, and in the block `Set v = other`. Whose is `.X` after that?

**The probe.** 26 small procedures under `On Error Resume Next`. `Mk(n)` makes an object with `Ix` n, whose `Class_Terminate` says `gone` and its `Ix`. `v` and `w` are Variants, `va(1)` an array of them, `o As Object`, `t As K1`, `u.V` and `gv` Variants in a `Type` and in the module, `zz` isn't declared, and
`Both()` gives a Collection of `Mk(1)` and `Mk(2)`. `Swap` sets `gv` to `Mk(2)`. `PA`, `BV`, `OV` and `ByV` take a ParamArray, a ByVal, an Optional and a ByRef Variant `p`, and each does `With p`, `Set p = Mk(2)`, `Say "i" & .Ix`. `l.Own` does that with the class's own `V`. Native code and p-code agreed on every one.

| Lines | What they say |
|---|---|
| `Set v = Mk(1) / With v / Set v = Mk(2) / Say "i" & .Ix / End With` | gone1 i2 gone2 |
| `Set u.V = Mk(1) / With u / With .V / Set u.V = Mk(2) / Say "i" & .Ix / End With / End With` | gone1 i2 gone2 |
| `Set gv = Mk(1) / With M.gv / Swap / Say "i" & .Ix / End With / Set gv = Nothing` | gone1 i2 gone2 |
| `w = Array(Mk(1)) / With w(0) / Set w(0) = Mk(2) / Say "i" & .Ix & " e" & Err.Number / End With` | i1 e0 gone1 gone2 |
| `Set va(1) = Mk(1) / x = 1 / With va(x) / x = 0 / Set va(1) = Mk(2) / Say "i" & .Ix / End With` | gone1 i2 gone2 |
| `Set v = Mk(1) / PA v` | gone1 i2 gone2 |
| `Set l = MkL() / l.Own` | gone3 i2 goneL gone2 gone1 gone2 gone6 |
| `Set v = Mk(1) / With v / Set v = Nothing / x = .Ix / Say "e" & Err.Number / End With` | gone1 e91 |
| `Set v = Mk(1) / With v / v = Empty / x = .Ix / Say "e" & Err.Number / End With` | gone1 e424 |
| `Set v = Mk(1) / With v / .Ix = 7 / Set v = Mk(2) / .Ix = 8 / Say "i" & v.Ix / End With` | gone7 i8 gone8 |
| `Set v = Mk(1) / With v / Set v = Both() / Say "n" & .Count / End With` | gone1 n2 gone1 gone2 |
| `Set v = Mk(1) / Set w = v / With v / Set v = Mk(2) / With w / Say "i" & .Ix / End With / Say "i" & .Ix / End With` | i1 i2 gone1 gone2 |
| `For Each v In Both() / With v / Say "i" & .Ix / End With / Next` | i1 i2 gone1 gone2 |
| `Static sv As Variant / Set sv = Mk(1) / With sv / Set sv = Mk(2) / Say "i" & .Ix / End With / Set sv = Nothing` | gone1 i2 gone2 |
| `Set zz = Mk(1) / With zz / Set zz = Mk(2) / Say "i" & .Ix / End With` | gone1 i2 gone2 |
| `v = 5 / With v / x = .Ix / Say "e" & Err.Number / Set v = Mk(2) / x = .Ix / Say "i" & x / End With` | e424 i2 gone2 |
| `With w / x = .Ix / Say "e" & Err.Number / End With` | e424 |
| `Set v = Mk(1) / BV v` | i2 gone2 gone1 |
| `Set v = Mk(1) / OV v` | gone1 i2 gone2 |
| `Set o = Mk(1) / ByV o` | gone1 i2 gone2 |
| `Set t = Mk(1) / ByV t` | i2 gone1 gone2 |
| `Set l = MkL() / With l.V / Set l.V = Mk(4) / Say "i" & .Ix / End With` | i3 gone3 goneL gone4 gone1 gone2 gone6 |
| `Set v = Mk(1) / With v / Set v = Mk(2) / Say "i" & .Me_.Ix & .Me_.Me_.Ix / x = .Ix + .Ix / Say "x" & x / End With` | gone1 i22 x4 gone2 |
| `Set va(0) = Mk(1) / With va(0) / Erase va / Say "e" & Err.Number / x = .Ix / Say "e" & Err.Number / End With` | gone1 e0 e424 |
| `Set c = Both() / With c(1) / c.Remove 1 / Say "i" & .Ix / End With` | i1 gone1 gone2 |
| `Set v = Mk(1) / With v / Dim q As Variant / Set q = Mk(3) / v = q / Say "e" & Err.Number / End With` | e438 gone3 gone1 |

**What follows from it:**

- **A With on a Variant follows the Variant,** in every form it was asked in: `.X` belongs to what it holds at that moment. A number or Empty in there raises 424, and Nothing 91.
- **A With on anything else stays on the object it began with.** That goes for an object variable, a public Variant of another object, an item of a Collection, and an element of an array that sits in a Variant.
- **The old object ends as the Variant lets go of it,** at the `Set`. One that isn't followed ends at `End With`, or with the procedure where it came as a Variant. HexIDE lets go of that one at the `Set` too ([#8274](https://github.com/hexide-io/HexIDE/issues/8274)).

## Erase of a fixed array that a call or a With is in (2026-12-24, #7944, `/make`, native and p-code, SP6)

| A fixed array | Err | Afterwards |
|---|---|---|
| `Erase x` in a procedure that was given `f(2)` ByRef, a record, a Long or a Variant | 0 | the parameter reads 0, or Empty, and so does the element |
| `Erase x.F` in one given `g.F(2).L` | 0 | the same |
| `Erase f` inside `For Each v In f` | 10 | the loop goes on over the old elements |

**In HexIDE.** The first two raised 10, or left the parameter reading the old record.

## The order Erase lets go of a fixed array's objects in (2026-12-24, #7944, `/make`, native and p-code, SP6)

Each array is `(1, 1)`, filled with objects whose `Class_Terminate` logs their two subscripts, and then erased. All four log
`T00 T10 T01 T11` before the next statement, so the first subscript goes fastest: an array `As K1`, one of a Type with a `K1` field, a
Type's field `A(1, 1) As K1`, and an array `As Variant`.

**What runs in between.** Each array holds the objects 0, 1 and 2, and is erased under `On Error Resume Next`, each case in a program of its own. Both
builds gave the same. "The program ends" means that it stopped with nothing more in its log. How wasn't looked at.

| `Class_Terminate` | `(2) As K1` | `(2)` of a Type with a K1 | `(2) As Variant` |
|---|---|---|---|
| reads all three elements | the program ends | T0 sees 1 and 2, T1 sees 2, T2 sees none | the same |
| of 0, puts a new object in 0 | the program ends | T0 T1 T2. The new one is gone, and by the next statement it hasn't terminated | T0 Tnew T1 T2 |
| of 0, puts a new object in 2 | T0, T2 inside it, T1, Tnew | the same | the same |
| of 1, puts a new object in 0 | T0, T1, Tnew inside it, T2 | T0 T1 T2. The new one is gone, and by the next statement it hasn't terminated | the same as the Type |
| of 0, erases the array again | the program ends | T1 and T2 inside T0. The inner `Erase` gives 0 | the same |
| of 1, raises an error and handles it | T0 T1 T2 | the same | the same |
| of 1, raises an error it doesn't handle | the program ends | the program ends | the program ends |

So VB6 empties and releases one element at a time, in order, and wipes the array at the end. An array of objects doesn't stand its own
element being read while that element goes.

**In HexIDE** ([#8457](https://github.com/hexide-io/HexIDE/issues/8457)), the whole array is emptied first, and then the objects are released in order. So a `Class_Terminate` sees no
other element, what it puts in the array stays there, and an error it doesn't handle reaches the statement after `Erase`, with the
objects after it never released.
