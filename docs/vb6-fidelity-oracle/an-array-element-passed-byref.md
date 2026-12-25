## An array element passed ByRef (2026-10-22, #1455)

**The question.** HexIDE copied an array element given to a ByRef parameter, so `PL a(1)`, with `PL(x As Long)` storing 9,
left `a(1)` as it was, and `Swap s(0), s(1)` swapped nothing. Does VB6 pass the element itself, and what may the procedure do
to the array while it holds one?

**The probe.** Three Sub Main programs under `On Error Resume Next`, logging after each call. Made native and p-code under
en-GB; every line was identical. The three programs `ByRefElementTests` runs were then made the same way, and logged exactly
what the tests pin.

| Call | The procedure | VB6 | HexIDE before |
|---|---|---|---|
| `PL a(1)`, `a` a Long array, `a(1)` 7 | `PL(x As Long)`: `x = "9"` | Long 9 | Long 7 |
| `PV w(1)`, `w` a Variant array | `PV(x As Variant)`: `x = "v"` | String "v" | Integer 7 |
| `PV a(1)`, the Long array | the same | 13, and `a(1)` keeps 7 | Long 7, no error |
| `PV v(1)`, `v` a Variant holding `Array(1, 2, 3)` | the same | String "v" | Integer 2 |
| `PLI al(gi)`, `gi` 1 | `PLI(x As Long)`: `gi = 2`, then `x = 9` | `al(1)` 9, `al(2)` 0 | both 0 |
| `PL m(1, 2)`, a two-dimensional Long array | `PL` | 9 | 0 |
| `Swap s(0), s(1)`, holding 2 and 1 | `t = a: a = b: b = t` | 1 2 | 2 1 |
| `PL al(0 + 0)` | `PL` | 9 | 4 |
| `PL (al(0))` | `PL`, the argument in parentheses | 4 | 4 |
| `PL2 al(1)` | `PL2(y As Long)`: `PL y` | 9 | not probed |
| `PG g(1)`, `g` a module's Long array, `g(1)` 7 | `x = 9`, reads `g(1)`; `g(1) = 4`, reads `x` | reads 9, then `x` is 4; `g(1)` 4 | not probed |
| `PL ua(1).l`, `ua` an array of a Type | `PL` | 9 | not reached (#178) |
| `PO oc(1)`, `oc` an array of Collection | `PO(c As Collection)`: `Set c = New Collection` | Collection | not reached |

A parameter reads as the element does, as it reads a field (*A UDT field passed ByRef*): given `a(1)` of an Integer array
holding 5, `x * 7000` is 6 in `PI(x As Integer)` and 35000 in `PV(x As Variant)` and `PU(x)`; given `w(1)` of a Variant
array, 35000 in either.

**While the call runs, the array is locked.** `PRD d(1)`, with `d` a module-level dynamic Long array `ReDim d(2)`:

| Inside the procedure | VB6 |
|---|---|
| `ReDim d(5)` | 10, "This array is fixed or temporarily locked", and `UBound(d)` stays 2 |
| `ReDim Preserve d(5)` | 10, and `UBound(d)` stays 2 |
| `ReDim d("x")` or `ReDim Preserve d("x")` | 13: the bounds are converted first |
| `ReDim d(5 To 2)` or `ReDim Preserve d(5 To 2)` | 10, ahead of the inverted range's 9 |
| `Erase d` | 10 |
| `d = e`, `e` a Long array `ReDim e(3)` | 10, and `UBound(d)` stays 2 |
| `v = 5`, inside `PVV v(1)` with `v` a Variant holding `Array(1, 2, 3)` | 10, and `v` is still `Variant()` |
| a store through the parameter | lands: `d(1)` is 9 after the call |
| `ReDim d(4)` after the call returns | works: `UBound(d)` 4 |

**What it shows:**
- **VB6 passes the element itself,** the same in every shape it was given: one or two dimensions, a typed, Variant or object
  array, an array held in a Variant, a field of an element, and an element passed on through a second ByRef parameter.
- **The subscripts are evaluated once, at the call.** `PLI al(gi)` writes `al(1)` although the procedure has made `gi` 2.
- **A store through the parameter converts into the array's element type,** and one that won't, raises: `PV a(1)` storing
  "v" into the Long array is 13.
- **The array is locked until the call returns.** Anything that would replace or free its storage raises 10, and leaves it
  as it was.
- **Parentheses pass a copy,** as they do for a variable.

### In HexIDE (#1455)

An element argument carries its array and its subscripts, evaluated once at the call, and a ByRef parameter of the element's
type, or an untyped or Variant one, gets a slot that reads and writes the element for as long as the call runs, as #1451's
does for a field. The slot is declared as the element reads. The call locks the array (`VBArray.LockCount`), and ReDim,
ReDim Preserve, Erase, and a store into a variable holding the array (`ModuleExecutionContext.TryUpdateVariable`) raise 10
while it is locked. ReDim Preserve (#1459) checks the lock before it resizes anything, so none can resize an array whose
element a parameter is writing. Every row above that HexIDE reaches is pinned in `ByRefElementTests`. Not reached: an array of a Type
(#178), and an array of Collection, whose declaration HexIDE refuses.

## An element of an array inside a Variant, passed ByRef (2026-12-23, #8197, `/make`, native and p-code, SP6)

**The question.** The rows above are one array deep. HexIDE passed `x(1)(0)`, an element of an array that sits in another array's
element, as a copy, and `u.V(1)`, an element of an array in a Type's Variant field, too: a swap left one value there twice. What
does VB6 pass, and what does it lock?

**The probes.** 40 projects of one statement each, native and p-code, run on Windows 10 under en-GB. The two agreed on every row.
`PutS(p)` stores 7, `PutL(p)` stores 2.6, and `Swp(p, q)` swaps through a local. `GV` is a module's Public Variant, `GU` a module's
variable of a Type whose field `V` is a Variant, `v(2)` an array of Variants and `l(2)` one of Longs.

| Call | VB6 | HexIDE before |
|---|---|---|
| `x = Array(1, Array(2, 3))`, `PutS x(1)(0)` | 7 | 2 |
| the same, `Swp x(0), x(1)(1)` | 3 and 1 | 3 and **3** |
| `x = Array(1, Array(2, Array(3, 4)))`, `PutS x(1)(1)(0)` | 7 | 3 |
| `v(1) = Array(1, 2)`, `PutS v(1)(0)` | 7 | 1 |
| `x = Array(1, l)`, `PutS x(1)(0)` | Long 7 | Long 0 |
| the same, `PutL x(1)(0)` | Long 3 | Long 0 |
| `u.V = Array(1, 2)`, `PutS u.V(1)`, and `PutS .V(1)` inside `With u` | 7 | 2 |
| `au(1).V = Array(1, 2)`, `PutS au(1).V(0)` | 7 | 1 |
| `PutS u.V(1)(0)`, `au(1).V(1)(0)`, `.V(1)(0)`, `Module1.GV(1)(0)`, each two deep | 7 | not probed |
| `PutOn x(1)(0)`, which calls `PutS p` | 7 | not probed |
| `Many GV(1)(0), GV(0)`, storing 7 and 8 into its ParamArray's elements | 7 and 8 | not probed |
| `PutS (GV(1)(0))`, the argument in parentheses | 2, as it was | not probed |
| `PutI GV(1)(0)`, with `PutI(p As Integer)` | **won't build:** ByRef argument type mismatch | not probed |
| `PutS k.AV(1)`, with `AV` a class's Public Variant | 1, as it was | 1 |
| `PutS GV(1)(9)` | 9 | not probed |
| `PutS GV(0)(0)`, where `GV(0)` holds a number | 13 | not probed |
| `PutS GV(Od(1))(Od(0))`, and `PutS GU.V(Od(1))(Od(0))`, with `Od` logging its argument | 0 is logged before 1 | not probed |

**What the call locks.** Inside the procedure given `GV(1)(0)`, before it stores into its parameter:

| Statement | VB6 |
|---|---|
| `GV = 5`; `ReDim Preserve GV(3)`; `Erase GV` | 10, and `GV` is as it was |
| `GV(1) = 5`; `Set GV(1) = New Collection` | 10 |
| `GV(0) = 8`; `GV(1)(1) = 9` | both stored |
| `GV(1)(0) = 8`, then `p = p + 1` | 9: the two are one place |
| `c = GV`, then `c(1)(0) = 9` | allowed, and `GV(1)(0)` isn't touched |
| after the call, `GV(1) = 5` | stored |

Given `GU.V(0)`, `GU.V = 5` is 10, and given `GU.V(1)`, so is `GU = n`, with `n` another record. Given `GU.V(1)(0)`, `GU.V(1) = 5` and
`GU.V = 5` are both 10.

- **VB6 passes the element itself however deep it is,** except inside an array that a property or a class's variable gives, which is a
  copy.
- **It locks every array on the way,** so nothing that holds the element can be replaced or freed until the call returns. Their other
  elements can still be stored into.
- **The last pair of parentheses is worked out first,** as in a read of the same element.

### In HexIDE (#8197)

`ArrayElementRef.Through` holds the arrays on the way to the element's own, and the call locks them together. A store into an element
or a Variant field that holds a locked array raises 10, and so does replacing the record that field is in. `ByRefFieldTests` has the
rows.

## Storing over an array that a Type's Variant field holds (2026-12-23, #8203, `/make`, native and p-code, SP6)

**The question.** Is the field still a Variant once it holds an array? HexIDE took it for an array field, so `u.V = 6` was "Can't
assign to array".

**The probes.** 16 more projects like those above, each storing `Array(1, 2)` first unless the row says otherwise.

| Then | VB6 leaves |
|---|---|
| `u.V = 6`; a module's `GU.V = 6`; `.V = 6` inside `With u`; `au(0).V = 6` | Integer 6 |
| `u.V = Split("a b")`, or `u.V = l`, a Long array, then `u.V = 6` | Integer 6 |
| `u.V = "x"`; `u.V = Empty`; `u.V = Null`; `u.V = CVErr(5)` | what was stored |
| `u.V = l`, a Long array; `u.V = l` and then `u.V = Array("a")` | `Long()`; `Variant()` |
| `u.V = a`, a String array, then `u.V = Array(1, 2)`, then `u.V(1) = 5` | 5, and `a(1)` is still empty |
| `u.V = u.V(1)` | Integer 2 |
| `u.V = k`, an object of a class with no default member | 438 |
| `u.V = co`, a Collection | 450 |

**It's a Variant variable in every way:** it takes any value, whatever it held.
