## For Each with a longer name for its variable (2026-12-26, #9024, `/make`, native and p-code, SP6)

**The question.** `For Each t.V In a`, `For Each w(1) In c` and `For Each Module2.gv In c` were syntax errors in HexIDE. What does VB6 take there, when does it look for the place, and what does it leave in it?

**The probes.** 386 statements in a project `Project1`, all but those with a handler under `On Error Resume Next`. `arr` is a Variant with `Array(7, 8)`, `longs` a Long array, `col` a Collection of two `K` objects. `t` is of a Type with the Variants `V` and `W(3)`, `O As Object`, `C As K` and
`I As T2`, which has a `V` too. `w(3)` holds Variants, `oa(2)` is As Object and `ka(2)` As K. `M2` is another module with `gv`, `gw(3)`, `go`, `goa(2)`, `gc As K`, `r As T1` and `gu(3) As T1`, all Public, and `M.pv` is a Private Variant of the module that runs the statements.

### What it goes through

**Any Variant, wherever it is:** `v`, `t.V`, `t.I.V`, `u(1).V`, `w(1)`, `t.W(1)`, `M2.gv`, `Project1.gv`, `Project1.M2.gv`, `M2.r.V`, `M2.gw(1)`, `Project1.M2.gu(1).V`, `M.pv`.

**And any object:** `o`, `t.O`, `oa(1)`, `M2.go`, `Project1.M2.r.O`, `M2.goa(1)`, `kk`, `t.C`, `ka(1)`, `M2.gc`, `M2.r.C`. Here `kk`, `t.C`, `ka(1)`, `M2.gc` and `M2.r.C` are As K.

**However a Variant is declared,** and though it still holds an object, it takes an array's elements and is Empty afterwards. 27 more loops: `Dim v` and `As Variant`, `Static`, `Public`, `Private` and `Global` in a module, `Public` and `Private` in a class, a name that isn't declared, an element,
an untyped, a `ByVal` and an `Optional` parameter, and a Function's own name.

| Loop, with any of them for `x` | A Variant | An object |
|---|---|---|
| `For Each x In col`, with `Next` and with `Next x` | both items, and Empty afterwards | both, and Nothing afterwards |
| `For Each x In col: Exit For: Next` | keeps the first item | keeps it |
| `For Each x In arr` | 7 and 8, and Empty afterwards | error 424, as `arr` is a Variant |
| `For Each x In longs` | Longs, and Empty afterwards | **Compile error: "For Each control variable on arrays must be Variant"** |
| `For j = 1 To 2: For Each x In arr`, ended by `Next x, j` | 17, 18, 27, 28 | |
| `x = 5` in the body | the next item comes all the same | |

**Nothing else:**

| For Each | VB6 |
|---|---|
| `n` | "For Each control variable must be Variant or Object" |
| `t.N` | "For Each control variable must be Variant or Object" |
| `u(1).N` | "For Each control variable must be Variant or Object" |
| `t.A(1)` | "For Each control variable must be Variant or Object" |
| `M2.g` | "For Each control variable must be Variant or Object" |
| `M2.gs` | "For Each control variable must be Variant or Object" |
| `t.S` | "For Each control variable must be Variant or Object" |
| `t.I` | "For Each control variable must be Variant or Object" |
| `t.W` | "Variable required - can't assign to this expression" |
| `M2.gw` | "For Each control variable must be Variant or Object" |
| `M2.GC5` | "Variable required - can't assign to this expression" |
| `M2.GF` | "Variable required - can't assign to this expression" |
| `M2.GP` | "Variable required - can't assign to this expression" |
| `k.N` | "Variable required - can't assign to this expression" |
| `k.VV` | "Variable required - can't assign to this expression" |
| `M2.gk.VV` | "Variable required - can't assign to this expression" |
| `w` | "For Each control variable must be Variant or Object" |
| `M2` | "For Each control variable must be Variant or Object" |
| `t.Zz` | "Method or data member not found" |
| `zz.V` | "Variable required - can't assign to this expression" |
| `v.V` | "Variable required - can't assign to this expression" |
| `w(1).V` | "Variable required - can't assign to this expression" |
| `v(1)` | "Variable required - can't assign to this expression" |
| `t.V(1)` | "Variable required - can't assign to this expression" |
| `u(1)` | "For Each control variable must be Variant or Object" |
| `ff(1)` | "For Each control variable must be Variant or Object" |
| `n%` | "Type-declaration character does not match declared data type" |
| `s$` | "For Each control variable must be Variant or Object" |
| `qq%` | "For Each control variable must be Variant or Object" |
| `o%` | "Type-declaration character does not match declared data type" |
| `t.O%` | "Type-declaration character does not match declared data type" |
| `w%(1)` | "Type-declaration character does not match declared data type" |
| `oa(1)` | "For Each control variable on arrays must be Variant" |
| `r` | "For Each control variable must be Variant or Object" |
| `oa` | "For Each control variable must be Variant or Object" |

`n` and `M2.g` are Longs, `M2.gs` and `t.S` Strings, `w`, `M2.gw` and `t.W` whole arrays, `u(1)`, `t.I`, `r` and `M2.r` records. `GC5` is a Const, `GF` a Function, `GP` a Property, `k` and `M2.gk` objects of the class, `qq` isn't declared.

### When the place is looked for

**At the header, after the collection, and at every `Next`,** the last one included, where it's emptied. `Ix(n)` logs its number and gives it back.

| Statement | VB6 | Left in it |
|---|---|---|
| `For Each w(Ix(1)) In arr: Log CStr(w(1)): Next` | logs Ix1, 7, Ix1, 8, Ix1 | Empty |
| `For Each w(Ix(1)) In arr: Log CStr(w(1)): Next w(Ix(2))` | logs Ix1, 7, Ix1, 8, Ix1 | Empty |
| `For Each w(9) In arr: Log CStr(1): Next` | logs 1, error 9 | Empty |
| `i = 1: For Each w(i) In arr: i = 9: Log CStr(1): Next` | logs 1, error 9 | Integer 7 |
| `For Each w(Ix(1)) In Arr2(): Next` | logs Arr2, Ix1, Ix1, Ix1 | Empty |
| `i = 9: For Each w(i) In arr: i = 1: Log CStr(w(1)): Next` | logs "", error 92 | Empty |
| `i = 9: For Each w(i) In col: i = 1: Log TypeName(w(1)): Next` | logs Empty, error 92 | Empty |
| `i = 1: For Each w(i) In col: i = 9: Log CStr(1): Next` | logs 1, error 9 | K |
| `For Each w(9) In none: Log CStr(1): Next` | logs 1, error 9 | Empty |
| `For Each w(9) In col: Log CStr(1): Next` | logs 1, error 9 | Empty |
| `For Each oa(9) In col: Log CStr(1): Next` | logs 1, error 9 | Nothing |
| `For Each oa(9) In arr: Log CStr(1): Next` | logs 1, error 9 | Nothing |
| `For Each oa(Ix(1)) In col: Log TypeName(oa(1)): Next` | logs Ix1, K, Ix1, K, Ix1 | Nothing |
| `For Each oa(Ix(1)) In arr: Log CStr(1): Next` | logs 1, Ix1, error 92 | Nothing |
| `For Each w(Ix(1)) In none: Next` | logs Ix1, Ix1 | Empty |
| `For Each w(Ix(1)) In col: Exit For: Next` | logs Ix1 | K |
| `For Each w(Ix(1)) In Nob: Log CStr(1): Next` | logs Ix1, 1, Ix1, error 92 | Empty |
| `For Each w(Ix(1)) In k: Log CStr(1): Next` | logs Ix1, 1, Ix1, error 92 | Empty |
| `For Each w(Ix(1)) In dyn: Log CStr(1): Next` | logs Ix1, 1, Ix1, error 92 | Empty |

`For Each w(i) In arr: i = i + 1: Next` from `i = 0` leaves 7 in `w(0)`, 8 in `w(1)` and Empty in `w(2)`, and `u(i).V` does the same.

**So a place that isn't there at the header means a loop that hasn't started:** the body runs once, `Next` looks for the place again, and then raises 92. One that isn't there at `Next` ends the loop with 9, and the elements behind it are never fetched.

### When the loop can't start

| Statement | VB6 | Left in it |
|---|---|---|
| `Set o = k: For Each o In Nob: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set o = k: For Each o In k: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set o = k: For Each o In five: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set o = k: For Each o In arr: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set t.O = k: For Each t.O In Nob: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set t.O = k: For Each t.O In k: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set t.O = k: For Each t.O In five: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set t.O = k: For Each t.O In arr: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set kk = k: For Each kk In Nob: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set kk = k: For Each kk In k: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set kk = k: For Each kk In five: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set kk = k: For Each kk In arr: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set v = k: For Each v In Nob: Log CStr(1): Next` | logs 1, error 92 | Empty |
| `Set v = k: For Each v In k: Log CStr(1): Next` | logs 1, error 92 | Empty |
| `Set v = k: For Each v In five: Log CStr(1): Next` | logs 1, error 92 | Empty |
| `Set v = k: For Each v In dyn: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set t.V = k: For Each t.V In Nob: Log CStr(1): Next` | logs 1, error 92 | Empty |
| `Set t.V = k: For Each t.V In k: Log CStr(1): Next` | logs 1, error 92 | Empty |
| `Set t.V = k: For Each t.V In five: Log CStr(1): Next` | logs 1, error 92 | Empty |
| `Set t.V = k: For Each t.V In dyn: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set oa(1) = k: For Each oa(1) In Nob: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set oa(1) = k: For Each oa(1) In k: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set oa(1) = k: For Each oa(1) In five: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set oa(1) = k: For Each oa(1) In arr: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set t.C = k: For Each t.C In Nob: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set t.C = k: For Each t.C In k: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set t.C = k: For Each t.C In five: Log CStr(1): Next` | logs 1, error 92 | K |
| `Set t.C = k: For Each t.C In arr: Log CStr(1): Next` | logs 1, error 92 | K |

`Nob` is Nothing, `k` an object that can't be enumerated, `five` a 5 and `dyn` an array without elements. **A Variant is emptied by the `Next` that raises 92,** unless the collection is an array. **An object keeps what it held.**

### An item that is no object

| Statement | VB6 | Left in it |
|---|---|---|
| `For Each o In cmix: Log TypeName(o): Next` | logs K, error 424 | Nothing |
| `For Each o In cnum: Log TypeName(o): Next` | logs Nothing, K, error 424 | Nothing |
| `Set o = k: For Each o In cnum: Log TypeName(o): Exit For: Next` | logs Nothing, error 424 | Nothing |
| `For Each t.O In cmix: Log TypeName(t.O): Next` | logs K, error 424 | Nothing |
| `For Each t.O In cnum: Log TypeName(t.O): Next` | logs Nothing, K, error 424 | Nothing |
| `Set t.O = k: For Each t.O In cnum: Log TypeName(t.O): Exit For: Next` | logs Nothing, error 424 | Nothing |
| `For Each kk In cmix: Log TypeName(kk): Next` | logs K, error 424 | K |
| `For Each kk In cnum: Log TypeName(kk): Next` | logs Nothing, K, error 424 | Nothing |
| `Set kk = k: For Each kk In cnum: Log TypeName(kk): Exit For: Next` | logs K, error 424 | K |
| `For Each v In cmix: Log TypeName(v): Next` | logs K, Integer, K | Empty |
| `For Each v In cnum: Log TypeName(v): Next` | logs Integer, K | Empty |
| `Set v = k: For Each v In cnum: Log TypeName(v): Exit For: Next` | logs Integer | Integer 5 |
| `For Each t.V In cmix: Log TypeName(t.V): Next` | logs K, Integer, K | Empty |
| `For Each t.V In cnum: Log TypeName(t.V): Next` | logs Integer, K | Empty |
| `Set t.V = k: For Each t.V In cnum: Log TypeName(t.V): Exit For: Next` | logs Integer | Integer 5 |
| `For Each oa(1) In cmix: Log TypeName(oa(1)): Next` | logs K, error 424 | Nothing |
| `For Each oa(1) In cnum: Log TypeName(oa(1)): Next` | logs Nothing, K, error 424 | Nothing |
| `Set oa(1) = k: For Each oa(1) In cnum: Log TypeName(oa(1)): Exit For: Next` | logs Nothing, error 424 | Nothing |
| `For Each t.C In cmix: Log TypeName(t.C): Next` | logs K, error 424 | K |
| `For Each t.C In cnum: Log TypeName(t.C): Next` | logs Nothing, K, error 424 | Nothing |
| `Set t.C = k: For Each t.C In cnum: Log TypeName(t.C): Exit For: Next` | logs K, error 424 | K |

`cmix` holds a K, 5 and a K, and `cnum` 5 and a K. The error is 424 each time. **One declared As Object has let go of what it held by then, and one As K hasn't.** At the header the loop goes on, and at `Next` it's over.

### A variable declared As New

**It's read before every store,** so one that holds Nothing makes an object at that moment, only to let go of it. That's so at the header, in a loop with no items too, and at a `Next` after an item that was Nothing.

48 loops over a Collection, the same in native code and p-code: a local, a Type's field, an element of `na(2) As New K` and of a record array, another module's variable and the module's own. Each `K` logs `+K` and its number as it's made and `-K` as it ends. `b1` and `b2` are the body.

| Loop | Logged, the same for all six |
|---|---|
| both objects read in the body | +K3 -K3 b1 K1 b2 K2 done +K4 |
| not read there | +K3 -K3 b1 b2 done +K4 |
| an empty Collection | +K1 -K1 done +K2 |
| K, Nothing, K, read in the body | +K3 -K3 b1 K1 +K4 b2 K4 -K4 b3 K2 done +K5 |
| K, Nothing, K, not read there | +K3 -K3 b1 b2 +K4 -K4 b3 done +K5 |
| both, and it held an object before | -K1 b1 K2 b2 K3 done +K4 |
| `Exit For` at the first | +K3 -K3 b1 K1 done |

`done` stands after the loop. An object made after it is the next line's, which reads the variable.

**Behind a parameter As K the loop makes none.** The call that passes an As New variable, field or element makes its object, and in the Sub an item that is Nothing is just that: `K, Nothing, K` logs `+K -K b b b`.

### An item of another class

`K` and `Pe` are two classes, and the variable is As K: a local, a Type's field, an element, another module's and one in a record array. All five did the same, under `On Error Resume Next`.

| Items | The variable held | Logged | Afterwards |
|---|---|---|---|
| K, Pe, K | Nothing | K, then error 13 | Nothing |
| K, Pe, K | a K | that K ends, K, then error 13 | Nothing |
| Pe, K | Nothing | Nothing and error 13, K | Nothing |
| Pe, K | a K | **that K ends,** Nothing and error 13, K | Nothing |
| K, Nothing, K | Nothing | K, Nothing, K | Nothing |
| K, 5, K | Nothing | K, then error 424 | K |

**So 13 leaves Nothing, and what was there is let go before the item is refused,** while 424, for an item that's no object, leaves a class's variable alone. At the header the body runs, and at `Next` the loop is over.

Arrays and fields As Control, As Form, As CommandButton and As Form1 do the same with forms and controls of another kind (40 loops). HexIDE's arrays As Form and As CommandButton take any object, as they do by `Set` ([#9044](https://github.com/hexide-io/HexIDE/issues/9044)).

### The array holds the variable

| Statement | VB6 | Left in it |
|---|---|---|
| `v = arr: For Each v In v: Log TypeName(v): Next` | logs Variant(), error 10 | Variant() |
| `v = arr: For Each v In v: Next` | logs nothing, error 10 | Variant() |
| `t.V = arr: For Each t.V In t.V: Log TypeName(t.V): Next` | logs Variant(), error 10 | Variant() |
| `t.V = arr: For Each t.V In t.V: Next` | logs nothing, error 10 | Variant() |
| `w(1) = arr: For Each w(1) In w(1): Log TypeName(w(1)): Next` | logs Variant(), error 10 | Variant() |
| `w(1) = arr: For Each w(1) In w(1): Next` | logs nothing, error 10 | Variant() |
| `M2.gv = arr: For Each M2.gv In M2.gv: Log TypeName(M2.gv): Next` | logs Variant(), error 10 | Variant() |
| `M2.gv = arr: For Each M2.gv In M2.gv: Next` | logs nothing, error 10 | Variant() |
| `w(0) = 1: w(1) = 2: w(2) = 3: For Each w(1) In w: Log CStr(w(1)): Next` | logs 1, "", 3, "" | Empty |
| `w(0) = 1: w(1) = 2: w(2) = 3: For Each w(i) In w: Log CStr(w(i)): i = i + 1: Next` | logs "", "", "", "", error 9 | Empty |
| `w(0) = 1: w(1) = 2: For Each w(3) In w: Log CStr(w(0)) & CStr(w(3)): Next` | logs 11, 12, 1, 1 | Empty |

**A Variant that holds the array being walked is locked,** error 10. In `For Each w(1) In w` VB6 empties the element before it looks for the next item, so its turn gives Empty.

### What comes first

34 loops in which an index function, a `Class_Initialize` or a `Class_Terminate` changes what's walked, native code and p-code alike:

| Loop | VB6 |
|---|---|
| `For Each w(Ch(1)) In g`, where `Ch` puts 101, 102, 103 into g's elements, one a call | 101, 102, 103 |
| `For Each w(Cc(1)) In All`, an empty Collection to which `Cc` adds 101, 102, 103, one a call | 101 |
| the same, with 5 in it before | 5, 101, 102, 103 |
| `For Each w(Cr(1)) In All`, 5 6 7, from which `Cr` takes the first at each call | 6, 7 |
| `k As New A`, `For Each k In All`, empty, and A's `Class_Initialize` adds `Me` to it. Also `t.N` and `na(1)` | the new A, once |
| `v` holds an object whose `Class_Terminate` adds a P to All, `For Each v In All`, empty | no item |
| the same, with a P in All before. Also `w(1)` and `t.V` | both P |
| `o As Object` holds that object, with a P in All before. Also a variable As a class | the first P only |
| `v` holds an object whose `Class_Terminate` adds 100 to `g(0)` and `g(1)`, `For Each v In g`. Also `w(1)` | 101, 102, 3 |
| `v` holds the only reference to a Collection with 1 and 2, `For Each v In v` | no item |
| `o As Object` holds the only reference to a Collection of two Collections, `For Each o In o` | the first one only |

**The order that explains all of them:** the place is worked out, and `As New` makes its object; the header then starts the enumeration; a Variant lets go of what it holds; the item is fetched; an object variable lets go of what it held as it takes the item. `Next` does the same without starting. How a Collection finds its next item is in [collection.md](collection.md#for-each).

**An `As New` object that can't be made means a loop that hasn't started.** `Class_Initialize` raises 9 at the header, under Resume Next, over a Collection or an empty one, for `k`, `t.B` and `b(1)` alike: the body runs once, `Next` makes the object again, and raises 9 again or, where it can be made by then, 92. At a later `Next` it ends the loop. `Resume` in a handler tries the same step once more. 38 loops.

600 random loops over a Collection that its body changes, half of them with a second loop inside, were compared as well (p-code; VB6's native code crashes in the 309th). HexIDE does what VB6 does in 597. In two the loop has nothing to do with it: `c.Add Ob()` with `c` Nothing calls `Ob` in VB6 before it raises 91. The third has an error in a one-line If (#9036).

### Which array is walked

`Project1.ga`, `Project1.M2.ga` and `M2.ga` are the same array, and it's walked itself: what the body stores in an element shows when its turn comes, and `ReDim` and `Erase` raise 10.

| Statement | VB6 |
|---|---|
| `Fill: For Each v In M2.ga: Log CStr(v): M2.ga(2) = 9: Next` | logs 0, 0, 9, 0 |
| `Fill: For Each v In Project1.ga: Log CStr(v): Project1.ga(2) = 9: Next` | logs 0, 0, 9, 0 |
| `Fill: For Each v In Project1.M2.ga: Log CStr(v): Project1.M2.ga(2) = 9: Next` | logs 0, 0, 9, 0 |
| `Fill: For Each v In ga: Log CStr(v): ga(2) = 9: Next` | logs 0, 0, 9, 0 |
| `Fill: For Each v In M2.r.A: Log CStr(v): M2.r.A(2) = 9: Next` | logs 0, 0, 9, 0 |
| `Fill: For Each v In Project1.r.A: Log CStr(v): Project1.r.A(2) = 9: Next` | logs 0, 0, 9, 0 |
| `Fill: For Each v In Project1.M2.r.A: Log CStr(v): Project1.M2.r.A(2) = 9: Next` | logs 0, 0, 9, 0 |
| `Fill: For Each v In M2.gu(1).A: Log CStr(v): M2.gu(1).A(2) = 9: Next` | logs 0, 0, 9, 0 |
| `Fill: For Each v In Project1.M2.gu(1).A: Log CStr(v): Project1.M2.gu(1).A(2) = 9: Next` | logs 0, 0, 9, 0 |
| `ReDim M2.gdy(2): For Each v In M2.gdy: ReDim M2.gdy(3): Next` | logs nothing, error 10 |
| `ReDim M2.gdy(2): For Each v In M2.gdy: Erase M2.gdy: Next` | logs nothing, error 10 |
| `ReDim Project1.gdy(2): For Each v In Project1.gdy: ReDim Project1.gdy(3): Next` | logs nothing, error 10 |
| `ReDim Project1.gdy(2): For Each v In Project1.gdy: Erase Project1.gdy: Next` | logs nothing, error 10 |
| `ReDim Project1.M2.gdy(2): For Each v In Project1.M2.gdy: ReDim Project1.M2.gdy(3): Next` | logs nothing, error 10 |
| `ReDim Project1.M2.gdy(2): For Each v In Project1.M2.gdy: Erase Project1.M2.gdy: Next` | logs nothing, error 10 |

### Through a parameter

`Sub PV(v As Variant, c As Variant)` and `Sub PO(v As Object, c As Variant)` run `For Each v In c`, log the item's type, and then the error's number and what `v` is.

| Call | Logged |
|---|---|
| `PV n, arr` | Long, PV 13 Long |
| `PV n, col` | Long, PV 13 Long |
| `PV n, sarr` | Long, PV 13 Long |
| `PV s, arr` | String, PV 13 String |
| `PV t.V, arr` | Integer, Integer, PV 0 Empty |
| `PV t.N, arr` | Long, PV 13 Long |
| `PO o, col` | K, K, PO 0 Nothing |
| `PO t.O, col` | K, K, PO 0 Nothing |
| `PO kk, col` | K, K, PO 0 Nothing |
| `PO kk, cother` | Collection, PO 0 Nothing |
| `PO o, arr` | Nothing, PO 92 Nothing |
| `PV n, larr` | Long0, PV 13 Long |
| `PV i2, arr` | Integer0, PV 13 Integer |
| `PV s, sarr` | String, PV 13 String |
| `PV a(1), larr` | Long0, PV 13 Long |

`n`, `t.N` and `a(1)` are Longs, `i2` an Integer, `s` a String, and `larr` holds Longs. **A Variant parameter that stands for a typed variable takes nothing,** error 13, not even an item of its type, though `v = 7` stores 7 there.

**One that stands for an object variable takes nothing either** (#9006): `Sub WalkV(v As Variant, c)` over two objects, an empty Collection and `Array(7, 8)`, given a variable As Object, As K, As New K or As Form, a field or an element. 24 calls, 13 each time. The body runs once, over the
empty Collection too, and the caller's object stays where it is. Given a Variant, a field or an element that is one, it takes the items and is Empty afterwards.

The same goes for what a `ParamArray`'s element stands for, `WalkV p(0), c`: 13 for a caller's Long and for an object variable. **What is no variable is a Variant of the call's own** and takes the items: `(n)`, `n + 1`, `5`, a Const, `Nothing`, `New K`, a Function's result whatever its type, a Collection's item, an object's Public variable, an argument left out, and any `ByVal` parameter. 79 more calls.

**However many `ParamArray`s it came through,** the caller's variable counts: `Two c, n` with `Through p(0)` in it, and `WalkV p(0)` in that, is 13 for a Long and for an object variable, and takes the items for a Variant and for a literal. **A Function's own name is a variable of its type:** `WalkV First, c` inside `Function First(…) As Variant`, in one without a type and in a Property Get takes the items, and in one As Long or As Object it's 13. In 36 other uses, from `Erase` to `Input #`, a Variant Function's own name does what a local Variant does.

**An object variable over an array behind a Variant parameter** is an error that can be caught, not one that VB6 reports before the run, whatever the array is declared as:

| `For Each o In v`, `v As Variant` stands for | `o As Object` | `o As K` |
|---|---|---|
| `la(1 To 2) As Long`, `va(…) As Variant`, `oa(…) As Object`, `ka(…) As K` | 424, the body runs once, 92 at `Next` | the same |
| a Variant with an array in it, `Array(7, 8)` | the same | the same |

**An index is worked out at the header and at every `Next`,** also at the last one, which finds no more items: `For Each w(Ix(2)) In Array(7, 8)` calls `Ix` three times. `w((2))`, `w(c.Count)`, `w(t(1))`, `w(n + 1)` and `w(CLng(2))` are all accepted. **A name with a bang isn't:** `For Each w.V!k` and `For Each c!k` are "Variable required - can't assign to this expression".

**A parameter As Object is an object of any class,** whatever it stands for. With a caller's variable As K, `K, Pe, K` runs three times, and before a 5 it has let go of what it held.

### With On Error GoTo

| Loop | Handler | Logged |
|---|---|---|
| `i = 9: For Each w(i) In arr`, log `in` | `Resume Next` | h9, in, h9, after |
| the same over `col` | `Resume Next` | h9, in, h9, after |
| `i = 9: For Each w(i) In arr`, log `in` | `i = 1: Resume` | h9, in, in, after |
| `i = 1: For Each w(i) In arr`, log `in`, `i = 9` | `Resume Next` | in, h9, after |
| the same, and log `w(1)` | `i = 1: Resume` | in 7, h9, in 8, h9, after |
| `For Each oa(1) In arr`, log `in` | `Resume Next` | h424, in, h92, after |

`h9` is the handler with error 9, and `after` stands after the loop. **`Resume` at `Next` stores the same item once more,** so none is lost.

### Next, and one loop inside another

The rule is a For's ([for-counters-with-longer-names.md](for-counters-with-longer-names.md)): what counts is the declaration, a variable or a Type's field. For and For Each share it.

| Statement | VB6 |
|---|---|
| `For Each t.V In arr: Next tt.V` | runs |
| `For Each t.V In arr: Next V` | **Compile error: "Invalid Next control variable reference"** |
| `For Each t.V In arr: Next j` | **Compile error: "Invalid Next control variable reference"** |
| `For Each t.V In arr: Next t.I.V` | **Compile error: "Invalid Next control variable reference"** |
| `For Each t.V In arr: Next u(1).V` | runs |
| `For Each w(1) In arr: Next w(2)` | runs |
| `For Each w(1) In arr: Next w` | runs |
| `For Each M2.gv In arr: Next gv` | runs |
| `For Each gv In arr: Next M2.gv` | runs |
| `For Each M2.gv In arr: Next v` | **Compile error: "Invalid Next control variable reference"** |
| `For Each v In arr: Next t.V` | **Compile error: "Invalid Next control variable reference"** |
| `For Each v In arr: Next M2.gv` | **Compile error: "Invalid Next control variable reference"** |
| `For Each t.V In arr: Next t.N` | **Compile error: "Invalid Next control variable reference"** |
| `For Each M2.hv In arr: Next hv` | **Compile error: "Invalid Next control variable reference"** |
| `For Each v In arr: Next o` | **Compile error: "Invalid Next control variable reference"** |
| `For Each v In arr: Next j` | **Compile error: "Invalid Next control variable reference"** |
| `For Each t.V In arr: For Each t.V In arr: Next: Next` | **Compile error: "For control variable already in use"** |
| `For Each t.V In arr: For Each tt.V In arr: Next: Next` | **Compile error: "For control variable already in use"** |
| `For Each t.V In arr: For t.V = 1 To 2: Next: Next` | **Compile error: "For control variable already in use"** |
| `For t.V = 1 To 2: For Each t.V In arr: Next: Next` | **Compile error: "For control variable already in use"** |
| `For Each v In arr: For Each v In arr: Next: Next` | **Compile error: "For control variable already in use"** |
| `For Each w(1) In arr: For Each w(2) In arr: Next: Next` | **Compile error: "For control variable already in use"** |
| `For Each M2.gv In arr: For Each gv In arr: Next: Next` | **Compile error: "For control variable already in use"** |

### Not the same in HexIDE

- `For Each oa(Ix(1)) In arr` calls `Ix` at the header too, as VB6's native code does. P-code only calls it at `Next`. Over an object that can't be enumerated HexIDE calls it once less than VB6.
- In p-code, an error in the last statement before `Next` ends a loop that's written wholly on one line. So `For Each v In M2.gdy: ReDim M2.gdy(3): Next` leaves `v` with its item there. Native code goes on to the end and leaves it Empty, and so does HexIDE.
- An object of another class, stored through a parameter As Object that stands for a caller's variable As K, is error 13 in HexIDE at that store. In VB6 the parameter takes it, and 13 comes up at the call as the procedure returns, if it's still of another class then ([#9049](https://github.com/hexide-io/HexIDE/issues/9049)).
- **Over a control array or `Controls`, VB6 hands over a control that has been unloaded since the loop began,** and every use of it in the body raises 340. HexIDE leaves it out, and raises 340 at `Next` for a control array, and nothing for `Controls`.
- A `Class_Terminate` that puts an object into the loop's own variable crashes VB6. HexIDE goes on, and lets go of that one too.
- Two plain names aren't compared: `For Each v In a: Next j` runs, and so does `For Each v` inside `For Each v`.
