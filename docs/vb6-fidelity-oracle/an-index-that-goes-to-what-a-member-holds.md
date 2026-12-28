## An index that goes to what a member holds (2026-12-24, #8369, #8052, `/make`, native and p-code, SP6)

**The question.** `Public Children As Collection` in a class, and `Parent.Children(1)` in the program that uses it, is everyday VB6. The index
isn't the variable's own, since a class can't have a Public array. Where does it go, and what about `=` and `Set`?

**The probe.** 842 statements in three programs, each alone in its procedure under `On Error Resume Next`, logging `Err.Number` and then the value or what the object
holds. **Native code and p-code gave the same answers in every one.** A number in bold is the error. *Italics* are what VB6 says instead of
compiling: *wrong arguments* is "Wrong number of arguments or invalid property assignment", *read-only* is "Can't assign to read-only property".

### The rule

1. **Through a variable declared as the class,** or a form's name, the member is read and the index goes to what it holds:
   - an object: to its default member. A Collection gives its item.
   - an array: its element.
   - Nothing: **91**. Anything else: **13**.
   - A member declared with a scalar type, or a typed array, doesn't compile.
2. **Through `As Object`, a Variant or `As Form`,** only an object can take it. An array is **451** too, and so is any other value. Nothing is **438**.
   An array can still be reached with empty parentheses first, `ob.PA()(1)`, since those call the property.
3. **A store changes the object, never the array.** `h.V(1) = 5` on an array raises nothing and changes nothing: VB6 wrote into the copy that
   reading `h.V` gives. The bounds are checked, so `h.V(9) = 5` is **9**. The same for `Set`, for `Erase h.V`, and for `Mid(h.V(1), 1) = "9"`.
   Inside the class, `V(1) = 5` does change it, and `Me.V(1) = 5` doesn't.
4. **`Set q(k) = x` runs the default member's Property Set.** With no default member it's **438**. Where the default member has no Set, it's **450** late-bound,
   and *type mismatch* early-bound.
5. **One oddity:** `h.B(1) = 5`, with `B` declared as a class whose default member has a Let, doesn't compile. `Set h.B(1) = x` does, and so does the same
   Let through a Property Get, through `As Object`, and with `B` in a Type.

### Reading

`Class1` has the variables `V As Variant` (an array of 10, 20 and an array), `C As Collection`, `O As Object` (the same Collection), `K As Class1` and `N As Integer`; the properties
`PV As Variant`, `PA() As Long`, `PS() As String`, `PC As Collection` and `Item(i)`; and the functions `FV As Variant`, `FA() As Long` and `FO(i) As Variant`.
`k` and `ks(1)` are declared `As Class1`, `ob` is `As Object`, and `vv` is a Variant.

| `r =` | `k` | `ks(1)` | `ob` | `vv` |
|---|---|---|---|---|
| `.V(1)` | `20` | `20` | **451** | **451** |
| `.V(i)` | `20` | `20` | **451** | **451** |
| `.V(2)(1)` | `2` | `2` | **451** | **451** |
| `.V(9)` | **9** | **9** | **451** | **451** |
| `.V(0, 1)` | **9** | **9** | **451** | **451** |
| `.V("1")` | `20` | `20` | **451** | **451** |
| `.PV(1)` | `y` | `y` | **451** | **451** |
| `.PV(9)` | **9** | **9** | **451** | **451** |
| `.PA(1)` | *wrong arguments* | *wrong arguments* | **451** | **451** |
| `.PA()(1)` | `6` | `6` | `6` | `6` |
| `.PS(1)` | *wrong arguments* | *wrong arguments* | **451** | **451** |
| `.PS()(1)` | `d` | `d` | `d` | `d` |
| `.Item(1)` | `6` | `6` | `6` | `6` |
| `.Item(9)` | **9** | **9** | **9** | **9** |
| `.PC(1)` | `first` | `first` | `first` | `first` |
| `.PC("key")` | `second` | `second` | `second` | `second` |
| `.PC.Item(1)` | `first` | `first` | `first` | `first` |
| `.C(1)` | `first` | `first` | `first` | `first` |
| `.C("key")` | `second` | `second` | `second` | `second` |
| `.C(9)` | **9** | **9** | **9** | **9** |
| `.O(1)` | `first` | `first` | `first` | `first` |
| `.O("key")` | `second` | `second` | `second` | `second` |
| `.FV(1)` | `y` | `y` | **451** | **451** |
| `.FV()(1)` | `y` | `y` | `y` | `y` |
| `.FA(1)` | *wrong arguments* | *wrong arguments* | **451** | **451** |
| `.FA()(1)` | `6` | `6` | `6` | `6` |
| `.FO(4)(1)` | `5` | `5` | `5` | `5` |
| `.K.V(1)` | `8` | `8` | **451** | **451** |
| `.K.V(9)` | **9** | **9** | **451** | **451** |
| `.N(1)` | *wrong arguments* | *wrong arguments* | **451** | **451** |

| Statement | VB6 |
|---|---|
| `r = k.V(1) + k.V(0)` | `30` |
| `r = ob.V(1) + ob.V(0)` | **451** |
| `r = vv.V(1) + vv.V(0)` | **451** |
| `r = ks(1).V(1) + ks(1).V(0)` | `30` |
| `Set k.V(1) = k` | `Integer`, shown by `TypeName(k.V(1))` |
| `k.V(1) = k.V(1) + 1` | `Variant() 0 to 2: Integer [10] Integer [20] Variant() 0 to 2: Integer [1] Integer [2] Integer [3]`, shown by `k.V` |
| `Set ob.V(1) = k` | **451** |
| `ob.V(1) = ob.V(1) + 1` | **451** |
| `With k: r = .V(1): End With` | `20` |
| `With k: .V(1) = 5: End With` | `Variant() 0 to 2: Integer [10] Integer [20] Variant() 0 to 2: Integer [1] Integer [2] Integer [3]`, shown by `k.V` |
| `With k.K: r = .V(1): .V(1) = r + 1: End With` | `Variant() 0 to 1: Integer [7] Integer [8]`, shown by `k.K.V` |
| `For Each it In k.V: s = s & TypeName(it) & ",": Next` | `Integer,Integer,Variant(),`, shown by `s` |
| `For Each it In k.PA: s = s & it & ",": Next` | `5,6,7,0,`, shown by `s` |
| `For Each it In k.C: s = s & it & ",": Next` | `first,second,`, shown by `s` |
| `For Each it In k.V(2): s = s & it & ",": Next` | `1,2,3,`, shown by `s` |
| `For Each it In ob.V: s = s & TypeName(it) & ",": Next` | `Integer,Integer,Variant(),`, shown by `s` |
| `r = UBound(k.V)` | `2` |
| `r = UBound(k.V(2))` | `2` |
| `r = UBound(k.PA)` | `3` |
| `r = UBound(ob.V)` | `2` |
| `r = UBound(k.PA())` | `3` |
| `r = IsArray(k.V)` | `True` |
| `k.V = 5: r = k.V(1)` | **13** |
| `k.V = Empty: r = k.V(1)` | **13** |
| `k.V = "abc": r = k.V(1)` | **13** |
| `k.V = Null: r = k.V(0)` | **13** |
| `Set k.V = Nothing: r = k.V(1)` | **91** |
| `Set k.V = k.C: r = k.V(1)` | `first` |
| `Set k.V = k.C: r = k.V("key")` | `second` |
| `Set k.V = k.C: r = ob.V("key")` | `second` |
| `k.V = 5: k.V(1) = 6` | **13** |
| `k.V = Empty: k.V(1) = 6` | **13** |
| `Set k.V = k.C: k.V(1) = 6` | **438** |
| `Set k.C = Nothing: r = k.C(1)` | **91** |
| `k.V = two: r = k.V(1, 0)` | `9` |
| `k.V = two: k.V(1, 0) = 4: r = k.V(1, 0)` | `9` |
| `k.V = two: r = ob.V(1, 0)` | **451** |
| `Set k.V = k: r = k.V.N` | `0` |
| `k.V = Array(k): r = k.V(0).N` | `0` |
| `k.V = Array(k): k.V(0).N = 6` | `6`, shown by `k.N` |
| `k.V = Array(k): r = ob.V(0).V(0).N` | **451** |
| `k.V = Array(k): Set r = k.V(0)` | `?` |
| `ReDim k.V(5)` | *no such member* |
| `Erase k.V` | `-` |
| `Mid(k.V(1), 1) = "9"` | `20`, shown by `k.V(1)` |
| `r = Join(k.PS, "-")` | `-d-` |
| `r = k.PS(1) & k.PS()(1)` | *wrong arguments* |
| `r = Len(k.V(1))` | `2` |
| `i = k.V(1)` | `20`, shown by `i` |
| `s = k.V(1) & "x"` | `20x`, shown by `s` |
| `If k.V(1) = 20 Then r = "yes"` | `yes` |
| `r = -k.V(1)` | `-20` |
| `r = CallByName(k, "V", vbGet, 1)` | **451** |
| `CallByName k, "V", vbLet, 1, 5` | **451** |
| `r = CallByName(k, "Item", vbGet, 1)` | `6` |
| `r = h.B("1")` | `x1` |
| `r = h.B(9)` | **9** |
| `h.B(9) = 1` | *wrong arguments* |
| `oh.B(9) = 1` | **9** |
| `r = h.B(1, 2)` | *wrong arguments* |
| `r = oh.B(1, 2)` | **450** |
| `r = h.B()` | **449** |
| `oh.B(1, 2) = 5` | **450** |
| `Set b(1) = 5` | *object required* |
| `Set h.B(1) = 5` | *object required* |
| `Set oh.B(1) = 5` | **424** |
| `Set b.Item(1) = x` | `s\|Bag`, shown by `b.Tr & "\|" & TypeName(b.Item(1))` |
| `Set ob.Item(1) = x` | `s\|Bag`, shown by `b.Tr & "\|" & TypeName(b.Item(1))` |
| `Set h.B.Item(1) = x` | `s\|Bag`, shown by `b.Tr & "\|" & TypeName(b.Item(1))` |
| `r = h.B.Item(1)` | `x1` |
| `r = Len(h.B(1)) & UCase(h.B(1))` | `2X1` |
| `r = TypeName(h.B(2)) & (h.B(2) Is x)` | `BagTrue` |
| `If h.B(1) = "x1" Then r = "y"` | `y` |
| `Mid(h.B(1), 1) = "9"` | *Variable required - can't assign to this expression* |

### Storing through a property or a function

`GV`, `GN` and `GS` are Gets with no Let: a Variant, a Long and a String. `LV` has a Let that takes only the value. `FV`, `FN` and `F1(a)` are functions. `h` is
declared as the class, and `oh` stands for `As Object` and for a Variant, which agreed. "done" raised nothing, and nothing had changed.

| Member | `r = h.…` | `h.… = 5` | `Set h.… = x` | `r = oh.…` | `oh.… = 5` | `Set oh.… = x` |
|---|---|---|---|---|---|---|
| `.GV(1)` | `20` | done | done | **451** | **451** | **450** |
| `.GV(9)` | **9** | **9** | **9** | **451** | **451** | **450** |
| `.GN(1)` | *wrong arguments* | *read-only* | *wrong arguments* | **451** | **451** | **450** |
| `.GS(1)` | *wrong arguments* | *read-only* | *wrong arguments* | **451** | **451** | **450** |
| `.FV(1)` | `20` | done | done | **451** | **451** | **450** |
| `.FV(9)` | **9** | **9** | **9** | **451** | **451** | **450** |
| `.FN(1)` | *wrong arguments* | *must return Variant* | *wrong arguments* | **451** | **451** | **450** |
| `.F1(1)` | the array | **424** | **424** | the array | **451** | **450** |
| `.F1(1)(1)` | `20` | done | done | `20` | done | done |
| `.LV(1)` | `20` | done | done | **451** | **451** | **450** |
| `.LV(9)` | **9** | **9** | **9** | **451** | **451** | **450** |
| `.V(2)(1)` | `2` | done | done | **451** | **451** | **451** |
| `.V(2)(9)` | **9** | **9** | **9** | **451** | **451** | **451** |

### An object whose default member takes an index

`Bag`'s default member is `Item(x)`, with a Get, a Let and a Set. Through **each of these** all six uses run it: `h.O`, `h.V`, `h.PB`, `h.PO`, `h.PV`, `h.FB`, `h.Give(1)`, `oh.B`, `oh.BN`, `oh.O`, `oh.V`, `oh.Give(1)`, `oh.H.B`, `vh.B`, `vh.V`, `b`, `ob`, `vb`, `t.b`, `t.o`, `t.v`, `bs(0)`, `obs(0)`, `vs(0)`, `MakeBag()`, `MakeO()`, `mb`.
There, `B`, `O` and `V` are `h`'s variables, declared `As Bag`, `As Object` and `As Variant`, and `BN` is `As New Bag`; `PB`, `PO` and `PV` are Gets of those types; `FB` and `Give(k)` are functions
`As Bag`. `oh` and `vh` are `h` held `As Object` and in a Variant; `t` is a Type; `bs`, `obs` and `vs` are arrays of the three.

The rest:

| Holder | `r = q(i)` | `q(i) = 5` | `Set q(i) = x` | `Set r = q(2)` | `r = q(2)(3)` | `q(2)(3) = 6` |
|---|---|---|---|---|---|---|
| `h.B` | runs | *wrong arguments* | runs | runs | runs | runs |
| `h.BN` | runs | *wrong arguments* | runs | runs | runs | runs |
| `h.H.B` | runs | *wrong arguments* | runs | runs | runs | runs |
| `oh.PB` | runs | runs | **450** | runs | runs | runs |
| `oh.PO` | runs | runs | **450** | runs | runs | runs |
| `oh.PV` | runs | runs | **450** | runs | runs | runs |
| `oh.FB` | runs | **451** | **450** | runs | runs | runs |
| `vh.PB` | runs | runs | **450** | runs | runs | runs |
| `t.h.B` | runs | *wrong arguments* | runs | runs | runs | runs |

`oh.FB(i) = 5` runs `Item`'s Get before the error. Through a Get, `Set oh.PB(i) = x` runs nothing.

### Holding something else

| Named | Holding | read | `= 5` | `Set … = x` |
|---|---|---|---|---|
| `h.B` | Nothing | **91** | *wrong arguments* | **91** |
| `oh.B` | Nothing | **438** | **438** | **438** |
| `vh.B` | Nothing | **438** | **438** | **438** |
| `h.O` | Nothing | **91** | **91** | **91** |
| `oh.O` | Nothing | **438** | **438** | **438** |
| `vh.O` | Nothing | **438** | **438** | **438** |
| `h.C` | Nothing | **91** | *wrong arguments* | **91** |
| `oh.C` | Nothing | **438** | **438** | **438** |
| `vh.C` | Nothing | **438** | **438** | **438** |
| `h.V` | Nothing | **91** | **91** | **91** |
| `oh.V` | Nothing | **438** | **438** | **438** |
| `vh.V` | Nothing | **438** | **438** | **438** |
| `h.V` | 5 | **13** | **13** | **13** |
| `oh.V` | 5 | **451** | **451** | **451** |
| `vh.V` | 5 | **451** | **451** | **451** |
| `h.V` | Empty | **13** | **13** | **13** |
| `oh.V` | Empty | **451** | **451** | **451** |
| `vh.V` | Empty | **451** | **451** | **451** |
| `h.V` | Null | **13** | **13** | **13** |
| `oh.V` | Null | **451** | **451** | **451** |
| `vh.V` | Null | **451** | **451** | **451** |
| `h.V` | `"abc"` | **13** | **13** | **13** |
| `oh.V` | `"abc"` | **451** | **451** | **451** |
| `vh.V` | `"abc"` | **451** | **451** | **451** |

### A form's members

| Member | `Form1`, and `f1 As Form1` | `ff As Form`, and `fo As Object` |
|---|---|---|
| `r = .V(1)` | `20` | **451** |
| `r = .V(2)(1)` | `2` | **451** |
| `r = .C(1)` | `one` | `one` |
| `r = .O(1)` | `x1` | `x1` |
| `r = .B(1)` | `x1` | `x1` |
| `r = .GV(1)` | `20` | **451** |
| `r = .GN(1)` | *wrong arguments* | **451** |
| `r = .FV(1)` | `20` | **451** |
| `r = .S(1)` | *wrong arguments* | **451** |
| `r = .LV(1)` | `20` | **451** |
| `.V(1) = 5` | done | **451** |
| `Set .V(1) = x` | done | **451** |
| `.O(1) = 5` | done | done |
| `Set .O(1) = x` | done | done |
| `.B(1) = 5` | *wrong arguments* | done |
| `Set .B(1) = x` | done | done |
| `.C(1) = 5` | *wrong arguments* | **451** |
| `Set .C(1) = x` | **424** | **438** |
| `.GV(1) = 5` | done | **451** |
| `Set .GV(1) = x` | done | **450** |
| `.LV(1) = 5` | done | **451** |
| `Set .LV(1) = x` | done | **450** |

### Bare names, arrays, functions and Types

`n` is `Array(1, Array(5, 6), b)`, `ax(1)` is an array in a Variant array, `ib As IBag` is an interface with a default member and `im` the class that implements it, `nb`, `nob` and `nvb` are Nothing, and `e` is Empty.

| Statement | VB6 |
|---|---|
| `Set c(1) = x` | **424** |
| `Set ob(1) = x` | **438** |
| `Set vb(1) = x` | **438** |
| `c(1) = 5` | **424** |
| `ob(1) = 5` | **451** |
| `vb(1) = 5` | **438** |
| `Set oh(1) = x` | **438** |
| `Set vh(1) = x` | **438** |
| `Set h(1) = x` | **438** |
| `oh(1) = 5` | **438** |
| `h(1) = 5` | **438** |
| `r = h(1)` | **438** |
| `r = oh(1)` | **438** |
| `Set nb(1) = x` | **91** |
| `Set nob(1) = x` | **91** |
| `Set nvb(1) = x` | **91** |
| `Set e(1) = x` | **13** |
| `Set i(1) = x` | *Expected array* |
| `nb(1) = 5` | **91** |
| `nob(1) = 5` | **91** |
| `nvb(1) = 5` | **91** |
| `Set n(1) = x` | `Bag`, shown by `TypeName(n(1))` |
| `Set n(1)(0) = x` | `Bag`, shown by `TypeName(n(1)(0))` |
| `Set n(1)(9) = x` | **9** |
| `Set n(2)(1) = x` | `Bag`, shown by `TypeName(b(1))` |
| `Set n(0)(1) = x` | **13** |
| `n(1)(0) = 9` | `9`, shown by `n(1)(0)` |
| `Set ax(1)(0) = x` | `Bag`, shown by `TypeName(ax(1)(0))` |
| `Set ax(2)(1) = x` | `Bag`, shown by `TypeName(b(1))` |
| `Set ax(0)(1) = x` | **13** |
| `Set ab(0)(1) = x` | `Bag`, shown by `TypeName(b(1))` |
| `Set MakeV()(1) = x` | done |
| `MakeV()(1) = 5` | done |
| `Set MakeV(1) = x` | done |
| `Set b(1)(1) = x` | **13** |
| `Set b(2) = x: Set b(2)(1) = x` | `Bag`, shown by `TypeName(x(1))` |
| `Set ib(1) = x` | `Bag`, shown by `TypeName(ib(1))` |
| `ib(1) = 5` | `5`, shown by `ib(1)` |
| `Set im(1) = x` | **438** |
| `PV b, x` | `Bag`, shown by `TypeName(b(1))` |
| `PR b, x` | `Bag`, shown by `TypeName(b(1))` |
| `PB b, x` | `Bag`, shown by `TypeName(b(1))` |
| `PV c, x` | **438** |
| `PV n, x` | `Variant()`, shown by `TypeName(n(1))` |
| `PR n, x` | `Bag`, shown by `TypeName(n(1))` |
| `PV 5, x` | **13** |
| `Set t.b(1) = x` | **91** |
| `Set t.o(1) = x` | **91** |
| `Set t.v(1) = x` | `Bag`, shown by `TypeName(t.v(1))` |
| `Set t.v(9) = x` | **9** |
| `Set t.b = b: Set t.b(1) = x` | `Bag`, shown by `TypeName(b(1))` |
| `Set t.v = b: Set t.v(1) = x` | `Bag`, shown by `TypeName(b(1))` |
| `Set t.v = c: Set t.v(1) = x` | **438** |
| `Set t.o = c: Set t.o(1) = x` | **438** |
| `t.v = 5: Set t.v(1) = x` | **13** |
| `t.b(1) = 5` | done |
| `t.v = Array(1, Array(2, 3)): t.v(1)(0) = 5` | `5`, shown by `t.v(1)(0)` |
| `t.v = Array(1, Array(2, 3)): Set t.v(1)(0) = x` | `Bag`, shown by `TypeName(t.v(1)(0))` |
| `With b: Set .Item(1) = x: End With` | `Bag`, shown by `TypeName(b(1))` |
| `Set b(1) = Nothing` | `Nothing`, shown by `TypeName(b(1))` |
| `Set b("1") = x` | `Bag`, shown by `TypeName(b(1))` |
| `Set b(9) = x` | **9** |
| `Set b(1, 2) = x` | *wrong arguments* |
| `Set b() = x` | *not optional* |
| `Set b(i) = b(i)` | **424** |
| `Set b(2) = b: Set b(1) = b(2)` | `Bag`, shown by `TypeName(b(1))` |

`t.b(1) = 5` raises nothing where `t.b As Bag` is Nothing, though `Set t.b(1) = x` is 91. I have no rule for that one.

**In HexIDE** (#8369): everything VB6 runs early-bound, and every `Set`, is the same, but for `t.b(1) = 5` on Nothing, which is 91, `r = h.B()`, which isn't implemented, and `Set r = k.C(1)` on a
String, which is 424. The late-bound reads and Lets are #8230's.
