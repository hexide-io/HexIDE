## A UDT copied whole, and arrays of a UDT (2026-10-26, #178)

**The question.** HexIDE stored `arr(i) = u` without copying `u`, so once arrays of a UDT work, the element and the
variable would share one value. What does VB6 copy when a whole UDT is assigned to an array element, from one, or
between two, and what happens to an array of a UDT under `ReDim Preserve`, `Erase` and a ByRef call?

**The probe.** One Sub Main in a standard module, built with `/make` as native code and as p-code. The two builds logged
the same lines. The Type is:

```vb
Private Type Inner
    t As String
End Type

Private Type T
    s As String
    fx(1 To 3) As Long
    dy() As Long
    n As Long
    sub1 As Inner
End Type

Dim arr() As T              ' ReDim arr(0 To 3) at the start
Dim fixedArr(1 To 3) As T
```

`Fill x, tag, k` sets `s` to the tag, `fx` to k, k+1, k+2, `dy` to `ReDim (0 To 1)` holding k×10 and k×10+1, `n` to k
and `sub1.t` to the tag plus `-in`. Each row below logs every field.

### A whole-UDT assignment is a deep copy, every way round

| Program | Logged |
|---|---|
| `Fill u, "u", 1`, `arr(1) = u`, then change `u.s`, `u.fx(1)`, `u.dy(0)`, `u.n` and `u.sub1.t` | `arr(1)` keeps `u`, 1,2,3, 10,11, 1, `u-in` |
| then `ReDim u.dy(0 To 4)`, and then `Erase u.dy` | `arr(1).dy` is still `(0 To 1)` holding 10,11 |
| `w = arr(1)`, then change every field of `arr(1)` | `w` keeps the old values |
| `ReDim Preserve arr(1).dy(0 To 2)` and `arr(1).dy(2) = 2002` | `arr(1).dy` is 10,2001,2002; `w.dy` still 10,11 |
| `arr(2) = arr(1)`, then `arr(1).s = "a3"` and `arr(1).dy(0) = 3000` | `arr(2)` keeps `a2` and 10 |
| `arr(0) = MakeT("made")`, a Function returning T | `arr(0)` holds the function's value |
| `arr(1) = w`, `ReDim Preserve arr(0 To 3)`, then `w.s = "w-changed"` | `arr(1).s` is still `w` |
| A module-level `gU = u`, then `u.dy(1) = 11111` | `gU.dy(1)` is still 111 |

The String, the fixed array, the dynamic array and the nested Type are all copied. No field is shared between the two
sides afterwards, the dynamic array included.

### A new element, ReDim Preserve, ReDim and Erase

| Program | Logged |
|---|---|
| `arr(3)`, never assigned | `s` empty with `StrPtr` 0, `fx` 0,0,0, `dy` unallocated (`UBound` raises 9), `n` 0, `sub1.t` empty |
| `ReDim Preserve arr(0 To 5)` | `arr(0)` to `arr(2)` keep every field, `dy` included; `arr(3)` to `arr(5)` are new elements as above |
| `ReDim Preserve arr(0 To 1)`, shrinking | `arr(0)` and `arr(1)` keep every field; `UBound(arr)` 1 |
| `Fill arr(1), …`, then `ReDim arr(0 To 2)` with no Preserve | `arr(1)` is a new element |
| `Erase arr` on the dynamic array | `UBound(arr)` raises 9 |
| `fixedArr(2) = u`, then change `u` | `fixedArr(2)` keeps its copy; `fixedArr(1)` is a new element |
| `Erase fixedArr` on the fixed array | every element is a new element again; the bounds stay 1 To 3 |

### An element passed ByRef

`ModByRef x As T` sets each field of `x` and logs `arr(1)` from inside.

| Program | Logged |
|---|---|
| `arr(1) = u`, then `ModByRef arr(1)` | inside, `arr(1)` already shows the new values; after, `arr(1)` keeps them; `u` is unchanged |
| `ReDimField arr(1)`, which does `ReDim x.dy(0 To 3)` and `x.dy(3) = 333` | `arr(1).dy` is `(0 To 3)` holding 0,0,0,333 |
| Inside a call given `arr(1)` ByRef: `ReDim arr(0 To 1)`, `ReDim Preserve arr(0 To 9)`, `Erase arr` | each is error 10, "This array is fixed or temporarily locked", and `arr` is left as it was |
| `ModByRef u`, a plain variable | `u` takes the new values; `arr(1)` is unchanged |

So an element passed ByRef is the element itself, as for any other element type ([An array element passed
ByRef](an-array-element-passed-byref.md)), and the array is locked for the call.

### A record stored over another goes into the storage that's there (2026-12-24, #8031, `/make`, native and p-code, SP6)

**The question.** A `With` block or a ByRef parameter stands for part of a record, and the whole record is then stored over. Does it still
stand for the same part?

**The probe.** Four projects, each built both ways, native and p-code agreeing on every line. The record holds 7 everywhere and the one
stored over it 40. After the store the `With` or the parameter is read, then set to 50, and the variable itself is read last.

| What stands for part of it | The store | Reads | Afterwards |
|---|---|---|---|
| ByRef `R.X`, `R.In1.X`, `R.A(1).X`, `R.N(1)` | `R = Other` | 40 | 50 |
| ByRef `R.In1.X` | `R.In1 = Fresh`, `R = MakeRec()` | 40 | 50 |
| ByRef `R.A(1).X` | `R.A(1) = Fresh` | 40 | 50 |
| ByRef `U(1).X`, `U(1).In1.X`, `U(1).A(1).X`, `U` a fixed array | `U(1) = Other` | 40 | 50 |
| ByRef `U(1).X` | `U(1) = U(2)` | 40 | 50 |
| ByRef `D(1).X`, `D(1).In1.X`, `D` a dynamic array | `D(1) = Other` | 40 | 50 |
| ByRef `D(1).In1.X` | `D(1).In1 = Fresh` | 40 | 50 |
| a record ByRef: `R.In1`, `R.A(1)`, `U(1).In1`, `D(1).In1` | the whole record, or itself | 40 | 50 |
| an array ByRef: `R.A()`, `U(1).A()` | the whole record | 40 | 50 |
| `With` on `R`, `U(1)`, `D(1)`, `R.In1`, `R.A(1)`, `U(1).In1`, `D(1).In1`, `D(1).A(2)` | the whole record, or itself | 40 | 50 |
| `With R`, `With R.In1` | `R = MakeRec()` | 40 | 50 |
| `With` on a class's own `M.In1` | `M = Other` | 40 | 50 |
| `With Result`, in the Function `Result` | `Result = Other` | 40 | 50 |
| `With Fl`, and ByRef `Fl.X` | `LSet Fl = Fl2` | 40 | 50 |
| `With Fl` | `Get #9, 1, Fl` | 40 | 50 |
| **`R.D(1).X` or `R.D(1)` ByRef, or `With R.D(1)`, `D()` a dynamic array in the record** | `R = Other` | **7** | **40** |

**So the storage never moves.** VB6 copies the new record into it. The last row is the one exception: a dynamic array is replaced by a new
one, and what stood for its element is left with the old.

**`Erase` of a fixed array empties its records where they are.** With `With U(1)`, `With U(1).In1` or `With R.A(1)`, or `U(1).X` or
`R.A(1).X` ByRef, `Erase U` or `Erase R.A` raises nothing, reads 0, and leaves the 50.

**`With` locks a dynamic array too.** Inside `With D(1)`, each of `Erase D`, `ReDim D(1 To 2)`, `ReDim Preserve D(1 To 3)` and `D = E`
is 10.

**A Variant field's array that a call holds keeps the whole record from being replaced**, however deep it is. The procedure has the element
ByRef. After the 10 it still reads 7, and its 50 arrives.

| ByRef | The store | Err |
|---|---|---|
| `R.V(0)` | `R = Other` | 10 |
| `U(1).V(0)` | `U(1) = Other`, or `Erase U` | 10 |
| `D(1).V(0)` | `D(1) = Other` | 10 |
| `H.In1.V(0)` | `H.In1 = Other`, or `H = H2` | 10 |
| `H.A(1).V(0)` | `H = H2` | 10 |
| `U(1).V(0)` | `U(2) = Other` | 0 |

**A dynamic array of records on the way makes no difference** (2026-12-25, the same builds). `C` is a record whose `List()` is a dynamic
array of records with a Variant field `Payload`, and `DI()` is such an array itself. Each store is 10, the element still reads 7, and the
50 the procedure then writes arrives.

| ByRef | Each of these is 10 |
|---|---|
| `C.List(1).Payload(0)` | `C = B`, `Erase C.List`, `ReDim C.List(1 To 3)`, `C.List(1) = B.List(1)`, `C.List = B.List`, `C.List(1).Payload = 5` |
| `DI(1).Payload(0)` | `DI = EI`, `DI(1) = EI(1)`, `Erase DI` |
| `F.List(1).Payload(0)`, `List` a fixed array | `F = G` |

**A whole record ByRef locks a dynamic array and not a fixed one.**

| ByRef | The store | Err | Reads | Afterwards |
|---|---|---|---|---|
| `P(1)`, `P` a fixed array | `Erase P` | 0 | 0 | 50 |
| `Items(1)`, a fixed array whose records have a Variant field with an array | `Erase Items` | 0 | 0 | 50 |
| `F.List(1)`, a fixed array in a record | `Erase F.List` | 0 | 0 | 50 |
| `P(1)` | `P(1) = P(2)` | 0 | 40 | 50 |
| `D(1)`, `D` a dynamic array | `Erase D`, or `D = E` | 10 | 7 | 50 |

**An object in the old record goes at the store,** before the next statement, and the `With` then reads the new one: `storing`, `old ends`,
`stored, With holds new`. `Set .O = Nothing` empties `R.O` and leaves the other record's.

HexIDE put a new record in the variable instead ([#8031](https://github.com/hexide-io/HexIDE/issues/8031)). So a `With` went on reading and
writing the old one, and what it wrote was lost.

### What doesn't compile

Each is a compile error from `/make`, the same in both builds:

| Code | VB6 |
|---|---|
| `Private Sub BV(ByVal x As T)` | "User-defined type may not be passed ByVal" |
| `For Each v In a`, with `Dim a(1) As T` and `v As Variant` | "For Each may not be used on array of user-defined type or fixed-length strings" |
| `v = u`, with `v As Variant` and `T` a Private Type in a standard module | "Only user-defined types defined in public object modules can be coerced to or from a variant or passed to late-bound functions" |

So passing an element ByVal can't arise: a UDT parameter is always ByRef.

### What HexIDE did before #178

`Dim arr(3) As T` was accepted and the array held the wrong thing, failing at the first element access. The
whole-element store, `arr(1) = u`, puts the value into the array without copying it, so once arrays of a UDT work,
`arr(1)` and `u` would be one value, where VB6 keeps two. Fixing both is #178.

### What HexIDE does now

`UdtArrayTests` exercises the measured allocation, copy, resize, reset, ByRef and For Each results.
Array fields use [the measured array-variable store rule](a-let-into-an-array-variable.md), including
String-to-Byte() conversion. Fixed-length strings, nonliteral or inverted Type-field bounds, and array
fields declared As New retain their refusal. [#4673](https://github.com/hexide-io/HexIDE/issues/4673) now refuses
ByVal UDT parameters when a call binds them; vb6.exe refuses the build, so a procedure never called is not caught. UDT-to-Variant assignments
remain a divergence from the measured compile-time restriction.

Get/Put of UDT arrays and of Types containing array fields remain explicitly refused: their record-file
layout is not established by these copy probes. Four Linux-runnable guard cases in `UdtArrayTests` keep
that serialization boundary from disappearing as runtime allocation is enabled.

### Get and Put of Type arrays and array fields, As New and object array fields, and arguments on a field (2026-11-19, #4925)

vb6.exe SP6, `/make`, every row built as native code and as p-code, which logged the same lines in every row. **The
setup:** a Sub Main with a form holding two TextBoxes, every row under `On Error Resume Next`, logging the error number
and description, the file's bytes read back, and the values a `Get` left. Each file row wrote at position 1 of a fresh
file. The compile-time rows were each a project of their own. This settles what the section above left open: the
record-file layout of arrays of a Type and of Types holding arrays.

- **The probe's Types**, all `Private` in one module:
  - `T1` is `i As Integer`, `s As String * 2`.
  - `T2` is `i As Integer`, `s As String`.
  - `T3` is `v As Variant`.
  - `U1` is `i As Integer`, `a(1) As Integer`, and `U2` is `i As Integer`, `a() As Integer`.
  - `U3` is `a(1) As String`, `U4` is `a(1) As Variant`, `U5` is `a(1) As T1`, and `U6` is `a(1 To 2, 0 To 1) As Byte`.
  - `U7` is `a() As String`, and `U8` is `a(1) As Long`, `s As String`.
- **The values:** in `T1` and `T2` arrays, element 0 is `i = 1`, `s = "ab"`, and element 1 is `i = 2`, `s = "cd"` (`T1`) or `""` (`T2`).
- **Bytes** are hex, and each row writes at position 1.

**Case 1: `Put` of an array of a Type.** The elements are written in order (the first index fastest), each packed as a lone Type is written now:

| Array, file | Bytes |
|---|---|
| `T1` `(1)`, static or dynamic, Binary | `01 00 61 62 02 00 63 64` |
| `T1` `(1)` static, Random `Len = 32` or `Len = 8` | the same 8 bytes |
| `T1` `(1)` **dynamic**, Random `Len = 32` | `01 00`, `02 00 00 00`, `00 00 00 00`, then the same 8 bytes: the descriptor every dynamic array gets in a Random file |
| `T1` static, Random `Len = 4`; `T1` dynamic, `Len = 8`; `T1` dynamic `(0 To 1, 1 To 2)`, `Len = 32` | **59**, and nothing written |
| `T1` `(0 To 1, 1 To 2)` static, Binary, `i` 1, 2, 3, 4 at `(0,1)`, `(1,1)`, `(0,2)`, `(1,2)`, `s` unset | `01 00 00 00 02 00 00 00 03 00 00 00 04 00 00 00` |
| `T2` `(1)` static, Binary or Random 32 | `01 00 02 00 61 62 02 00 00 00`: the String with its 2-byte length |
| `T2` `(1)` dynamic, Random 32 | the descriptor, then those 10 bytes |
| `T3` `(1)`, `v` `CInt(5)` then `"x"`, Binary or Random 32 | `02 00 05 00 08 00 01 00 78`: each Variant as a Variant is written now |
| `T1` dynamic, never allocated | Binary: nothing written. Random 32: `00 00` |

**Case 1, `Get` of an array of a Type**, each reading back what the row above wrote:
- **Binary, into a static `(1)`:** both elements as written.
- **Binary, into a dynamic array allocated `(2)`:** it keeps `(0 To 2)`. Elements 0 and 1 come back, and element 2 reads past the end as zeros (`0`, two NULs). `EOF` is True.
- **Binary, into a dynamic array never allocated:** no error. It reads nothing and stays unallocated (`LBound` is 9), with `EOF` False.
- **Binary, 3 bytes `01 00 61`, into a static `(1)` holding 9 and "zz":** element 0 reads `1`, "a" then NUL, and element 1 `0` and two NULs. Reading past the end gives zeros, not the old values.
- **Random 32, static into static:** both elements.
- **`T2`, `T3`:** round-trip, the Variant field keeping `Integer` 5 and `String` "x".

**Case 3: a Random `Get` into a dynamic array of a Type** takes its bounds from the descriptor, as a dynamic array of anything else does:
- **Never allocated, or allocated `(4)`:** written from a dynamic `(1)`, it becomes `(0 To 1)`, holding both elements.
- **A `T2` array** behaves the same.
- **Two dimensions:** a 2-D dynamic `T1` array can't be written at `Len = 32` (59), so there's no row for reading one.
- **A static target:** given the dynamic record, a static `(1)` reads the descriptor bytes as data. Element 0 reads `i` 1 and `s` = `{2}{0}`; element 1 reads `0` and two NULs.
- **A record written from a static array has no descriptor.** Read into a never-allocated dynamic array, it reads the data as one: dimensions `01 00`, count `61 62 02 00`, lower bound `63 64` then the end. The array is left allocated as `(25699 To 181955)`, and **then 59** is raised, since the elements can't fit.

**Case 2: a Type holding an array field.** The field is written in place, its elements in order (the first index fastest), each as a field of its type is now. **A dynamic array field is preceded by its descriptor, in Binary as well as Random files.**

| Type, Binary and Random `Len = 32` alike | Bytes |
|---|---|
| `U1`, `i = 1`, `a` 2, 3 | `01 00 02 00 03 00` |
| `U2`, `i = 1`, `a` `ReDim (1)` 2, 3 | `01 00`, then `01 00` `02 00 00 00` `00 00 00 00`, then `02 00 03 00` |
| `U2`, `i = 1`, `a` never allocated | `01 00 00 00`: the descriptor is a dimension count of 0 |
| `U3`, `a` "ab", "" | `02 00 61 62 00 00` |
| `U4`, `a` `CInt(5)`, "x" | `02 00 05 00 08 00 01 00 78` |
| `U5`, `a(0)` 1 "ab", `a(1)` 2 "cd" | `01 00 61 62 02 00 63 64` |
| `U6`, `a(1,0)` 1, `a(2,0)` 2, `a(1,1)` 3, `a(2,1)` 4 | `01 02 03 04` |
| `U7`, `a` `ReDim (1)` "ab", "c" | `01 00 02 00 00 00 00 00 00 00`, then `02 00 61 62 01 00 63` |
| `U7`, `a` never allocated | `00 00` |
| `U8`, `a` 1, 2, `s` "z" | `01 00 00 00 02 00 00 00 01 00 7A` |
| An array `(1)` of `U1`: `a(0).i` 1, `a(0).a(1)` 2, `a(1).i` 3, `a(1).a(0)` 4, Binary | `01 00 00 00 02 00 03 00 04 00 00 00` |
| An array `(1)` of `U2`: `a(0).i` 1 with `a` `ReDim (0)` 2, `a(1).i` 3 with `a` never allocated, Binary | `01 00 01 00 01 00 00 00 00 00 00 00 02 00`, `03 00 00 00` |
| `U1` at Random `Len = 4`; `U2` at `Len = 8` | **59** |

#179's measured row, `Type` `i As Integer`, `a(1) As String * 3`, with `i = 1`, `a(0) = "ab"`, is `01 00 61 62 20 00 00 00` in Binary.

**Case 2, `Get`:** every Type above round-trips in Binary and Random 32. For a dynamic field, **the descriptor sets the bounds.**
- `U2`'s `a`, never allocated or allocated `(3)` holding 7s, reads back `(0 To 1)` holding 2, 3.
- A record with `00 00` there leaves `a` unallocated, even if it was `ReDim (2)` before the `Get`.
- `U7` reads back `(0 To 1)` "ab", "c".

Binary, 3 bytes `01 00 02` into `U1` holding 9s, gives `1`, `2`, `0`: zeros past the end.

**Case 4: an inverted bound on a Type's array field** is VB6's compile error **"Range has no values"**. That holds for a literal bound (`a(5 To 1) As Integer`) and for one resolved from Consts (`a(L To H)`, with `L = 5` and `H = 1`), the same as for a plain `Dim x(5 To 1)`. `a(3 To 3)` is fine.

**Case 5: an array field `As New` compiles and runs as `As New` does.** The rows are for `a(1) As New Collection` and `a() As New Collection`. A scalar `c As New Collection` field was checked for two of them: it isn't Nothing, and a copy after use shares it.
- `u.a(0) Is Nothing` is False. `u.a(0).Add 7` works and gives `Count` 1, and `TypeName` is `Collection`. `u.a(1).Count` is 0.
- After `Set u.a(0) = Nothing`, `u.a(0) Is Nothing` is still False, and `Count` is 0: a new instance.
- **Copying the record shares instances already created.** `w = u` after `u.a(0).Add 7` gives `w.a(0) Is u.a(0)` True, and an `Add` on `w`'s shows in `u`'s.
- **An instance not yet created isn't shared.** `w = u` before any use gives `w.a(0) Is u.a(0)` False. A later `u.a(0).Add 1` leaves `w.a(0).Count` 0.
- **Dynamic:**
  - `ReDim u.a(1)` makes elements that aren't Nothing.
  - `ReDim Preserve u.a(2)` keeps element 1's contents, with element 2 new.
  - `Erase u.a` leaves it unallocated, so `LBound` is 9.

**Case 6: array fields of other object types.** `a(1) As StdFont`, `a() As StdFont`, `a(1) As TextBox` and `a(1) As Control` all compile in a `Private Type`:
- Each element starts as Nothing. `LBound` and `UBound` read `(0 To 1)`, or for a dynamic field never allocated, 9. **An oddity of the probe, recorded:** passed to a `Variant` parameter, that unallocated object array field reads `(0 To -1)` there, with no error, while an unallocated `Integer` array field passed the same way raises 9.
- **What `Set` takes:**
  - an element of the declared type, so `Set u.a(0) = Form1.Text1` and then `u.a(0).Text = "x"` sets the TextBox's Text;
  - `New StdFont`, and then `u.a(0).Size = 12` reads back 12, with `TypeName` `Font`;
  - for `As Control`, any control, so `TypeName` gives `TextBox`.
- **What `Set` refuses: a mismatched type is 13.** A `Collection` into `As StdFont`, `New StdFont` or `Form1` into `As TextBox`, and `Form1` or `New StdFont` into `As Control`.
- **Copying the record shares the objects:** `w = u` gives `w.a(0) Is u.a(0)` True.
- **Dynamic:** `ReDim` makes elements of Nothing, and after `Erase` the field reads as unallocated.
- **A field of an undeclared type** (`a(1) As Foo`) is the compile error **"User-defined type not defined"**.
- **`Put` of a Type with an object array field** is the compile error **"Can't Get or Put an object reference variable or a variable of user-defined type containing an object reference"**.
- `ADODB` types weren't probed: the probe had no reference to ADO.

**Case 7: a Let or read with arguments on a Type field:**

| Statement | vb6.exe |
|---|---|
| `u.i(1) = 5`, `i As Integer`; `u.s(1) = "x"`, `s As String` | compile error **"Expected array"** |
| `u.v(1) = 9`, `v As Variant` holding `Array(1, 2, 3)` | sets the element: `u.v(1)` reads 9 |
| `u.v(1) = 9`, and `x = u.v(1)`, `v` holding Empty | **13** |
| `u.v(1) = 9`, `v` holding "abc" | **13** |
| `u.v(1) = 9`, `v` holding a `Collection` holding 5 | **438**; the item stays 5 |
| `u.o(1) = 9`, and `x = u.o(1)`, `o As Object` holding Nothing | **91** |
| `u.o(1) = 9`, `o` holding a `Collection`, or a `StdFont` | **451** |
| `u.o(1) = 9`, `o` holding `Form1.Text1` | **344**, "Must specify index for object array"; Text unchanged |
| `u.a(0)(1) = 9`, `a(1) As Variant` with `u.a(0) = Array(1, 2)`; and `u.v(0)(1) = 9` with `v = Array(Array(1, 2), 3)` | **runs:** the inner element becomes 9. Reading `u.a(0)(1)` gives 2 before |

**What was overturned, ours:** writing the probe, we expected an array field `As New` might not compile, as an inverted
bound doesn't, so it went in the compile-time set. It compiles, and every element is auto-created like any `As New` variable. And `u.o(1) = 9` on a field
holding a TextBox wasn't expected to say anything about arrays: it's 344, "Must specify index for object array".

### In HexIDE (#4925)

On `upstream/main` `5a2b04635`, all seven cases refused, citing #4925, except that a Type with an object field already
gave the "Can't Get or Put an object reference…" compile error. The work is briefed on #4925.

### Locked arrays in Get, arrays held in a Variant field, stdole alias fields, and arguments on other fields (2026-12-14, #4925, #7008)

vb6.exe 6.00.9782 with MSVBVM60 6.00.9848 (SP6), `/make` as native code and as p-code, run in the oracle guest on an
en-GB machine. **The two builds logged the same lines in every row.** These are the combinations the section above left
unmeasured.

**The setup.** A Sub Main with every row under `On Error Resume Next`, logging the error number, the file's bytes read
back (hex), and the values a `Get` left. Rows that might not compile were each a project of their own. The Types, all
`Private` in one module:
- `T1` is `i As Integer`, `s As String * 2`.
- `U2` is `i As Integer`, `a() As Integer`.
- `T3` is `v As Variant`, and `U4` is `a(1) As Variant`.

**"Locked"** means an element of the array is passed ByRef to the Sub that runs the `Get`, as in "An element passed
ByRef" above. `g()` is a dynamic array of `T1` holding `g(0).i = 9` and `g(1).i = 8` before the `Get`.

#### Get into a locked array

| Row | File | Array, statement | vb6.exe |
|---|---|---|---|
| L1 | Random `Len = 32`, its record written by `Put` of a dynamic `T1` array of 2 | `g(0 To 3)`, `Get #1, 1, g` | **10**, "This array is fixed or temporarily locked"; `g` unchanged; position 2 |
| L2 | Binary, 8 bytes | `g(0 To 3)`, `Get #1, 1, g` | **10**; `g` unchanged; position 9 |
| L5 | Binary, 16 bytes | `g(0 To 1)`, `Get #1, 1, g` | **10**; `g` unchanged; position 17 |
| L10 | Binary, 22 bytes, starting `01 00 01 00 00 00 00 00 00 00` | `g(0 To 1)`, `Get #1, 1, g` | **10**; `g` unchanged; position 23 |
| L11 | Binary, 22 bytes, starting `01 00 02 00 00 00 00 00 00 00` | `g(0 To 1)`, `Get #1, 1, g` | **10**; `g` unchanged; position 23 |
| L13 | Binary, 4,000 bytes | `g(0 To 1)`, `Get #1, 101, g` | **10**; `g` unchanged; position 4001 |
| L12 | Binary, 4,000 bytes | `g(0 To 1)`, `Seek #1, 101`, then `Get #1, , g` | **10**; `g` unchanged; position 101 |
| L14 | Binary, 20 bytes | `g(0 To 1)`, `Seek #1, 1`, then `Get #1, , g` | **10**; `g` unchanged; position 1 |
| L6 | Binary, 16 bytes | a dynamic `Integer` array `(0 To 1)`, locked, `Get #1, 1, gi` | no error; 1 and 25185 (`61 62`) read in; position 5 |
| L7 | Binary, 16 bytes | a fixed `T1` array `(0 To 3)`, locked, `Get #1, 1, gf` | no error; read in (`gf(0).i` 1, `gf(1).i` 2); position 17 |
| L8 | Random `Len = 32` | the same fixed array, locked | no error; read in (`gf(0).i` 1); position 2 |
| L9 | Binary, 16 bytes | `g(0 To 1)`, **not** locked | no error; `g` 1, 2; position 9 |
| L3 | Random `Len = 32`, holding `U2` with `a(0 To 1)` = 11, 12 | a `U2` whose `a(0 To 4)` is locked by passing `a(0)`; `Get #2, 1, w` | no error; `w.a` becomes `(0 To 1)`, 11, 12; position 2 |
| L4 | Binary, the same record | as L3 | no error; the same; position 17 |

#### Put and Get of an array held in a Variant field

Each row writes at position 1 of a fresh file.

| Row | `u.v` (`T3`), file | vb6.exe |
|---|---|---|
| V1 | `Array(1, 2, 3)`, Binary | `0C 20 01 00 03 00 00 00 00 00 00 00 02 00 01 00 02 00 02 00 02 00 03 00` |
| V2 | the same, Random `Len = 64` | the same 24 bytes |
| V3 | a `Long` array `(1 To 2)` holding 5 and 6, Binary | `03 20 01 00 02 00 00 00 01 00 00 00 05 00 00 00 06 00 00 00` |
| V4 | `Array()`, Binary | `0C 20 01 00 00 00 00 00 00 00 00 00` |
| V5, V6 | V1's file, Binary or Random 64, read back with `Get` into a `T3` holding Empty | `v` is a `Variant()`, `0 To 2`, its first element `Integer` 1 |
| V7, V8 | a file holding `Integer` 5 (`02 00 05 00`), Binary or Random 64, read with `Get` into a `T3` whose `v` holds `Array(7, 8)` | `v` becomes `Integer` 5 |
| V9 | `U4` with `a(0) = Array(1, 2)`, Binary | `0C 20 01 00 02 00 00 00 00 00 00 00 02 00 01 00 02 00 02 00 00 00` |

#### A Let and a read with arguments on a Variant field holding other kinds

Each row sets `u.v` (`T3`), then `u.v(1) = 9`, then `x = u.v(1)`. `C1` is a class with no default member. `C2`'s
default member is `Property Get Item(ByVal i As Long) As Variant` with a matching `Property Let`.

| Row | `u.v` holding | `u.v(1) = 9` | `x = u.v(1)` |
|---|---|---|---|
| K1 to K8 | `CLng(5)`, `2.5`, `True`, `#1/2/2000#`, `Null`, `CVErr(5)`, `CCur(5)`, `CDec(5)` | **13** | **13** |
| K9 | Nothing | **91** | **91** |
| K10 | a `C1` | **438** | **438** |
| K11 | a `C2` | runs: `Item(1)` is 9 afterwards | runs: 9 |
| K12 | a `StdFont` | **450** | runs: `x` is "MS Sans Serif" |
| K13 | a `Collection` holding 5 | **438** (as above) | runs: 5 |

In every row the field keeps the kind it held.

#### Arguments, and empty parentheses, on other fields

Each a project of its own. The Type is `a(1) As Integer`, `v As Variant`, `i As Integer`, and one field of each kind below.

| Statement | vb6.exe, native and p-code |
|---|---|
| `u.l(1) = 5`, and `x = u.l(1)`, `l As Long` | compile error **"Expected array"** |
| `u.f(1) = 5` with `f` a `Double`, `Byte`, `Boolean`, `Currency`, `Date`, `Single`, `String * 5`, a Private Enum's type, a nested Type, or `OLE_COLOR` | compile error **"Expected array"**, for each |
| `u.a() = 5` | compile error **"Can't assign to array"** |
| `u.i() = 5` | compile error **"Expected array"** |
| `u.v() = 5`, `v` holding `Array(1, 2)` | **runs: 9** |
| `x = u.a()` | runs, with no error |

#### Fields of a stdole alias type

Each alias has a Type `a(1) As <alias>`, `s As <alias>`, and a Type `a() As <alias>`. The rows:
- `u.a(1) = 2.5` (`"xy"` for `FONTNAME`);
- reading it back;
- `u.a(0) = "7"`;
- `ReDim w.a(0 To 2)`, then storing the same value.

| Alias | Element | 2.5 reads back | `"7"` reads back | `Len(u)` | `LenB(u)` |
|---|---|---|---|---|---|
| `OLE_COLOR`, `stdole.OLE_COLOR` | `Long` | 2 | 7 | 12 | 12 |
| `OLE_HANDLE` | `Long` | 2 | 7 | 12 | 12 |
| `OLE_XPOS_CONTAINER` | `Single` | 2.5 | 7 | 12 | 12 |
| `OLE_OPTEXCLUSIVE` | `Boolean` | True | True | 12 | 6 |
| `FONTNAME` | `String` | "xy" | "7" | 12 | 12 |
| `FONTSIZE` | `Currency` | 2.5 | 7 | 12 | 24 |

- Every assignment ran with no error, and the dynamic field behaved the same.
- **`Put` of any Type holding a stdole alias field is a compile error**: "Can't Get or Put an object reference variable or a variable of user-defined type containing an object reference". That's measured for a scalar `OLE_COLOR` field alone, a fixed or dynamic `OLE_COLOR` array field, and a scalar `FONTNAME` field.

#### What the rows suggest, and what resisted

- **A `Get` refuses a locked dynamic array of a Type, and only that.**
  - In a Random file the record is read first, and the position moves on, as the non-Type rows above it found.
  - In a Binary file the array is left alone too, but the position doesn't follow the array's size.
  - A locked `Integer` array (L6) and a locked fixed array of a Type (L7, L8) are read into with no error.
  - So is a Type's own array field while one of its elements is passed ByRef (L3, L4). The record replaces the locked
    array.
- **Where a locked Binary `Get` leaves the file isn't explained.** Given a position, it went to the end of the file in
  5 of 5 rows, from 1 and from 101. Given none, it stayed where it was in 2 of 2.
  - L10 and L11 begin with a Random-style descriptor for one and two elements. The position still went to the end, so
    vb6.exe isn't reading a descriptor there.
  - No rule here beyond the rows.
- **An array in a Variant field is written as a Variant holding an array**: its VarType, then a descriptor, then the
  elements. The elements are written as Variants for a `Variant()`, and bare for a typed array. `Get` reads it back as
  such.
- **`Len` counts each stdole alias element as 4 bytes, whatever its real size**: 12 for three Booleans and for three
  Currency values. `LenB` gives the real size.
  - This, and the `Put` compile error, are consistent with vb6.exe treating an alias field as something like an object
    reference in a record. That's reasoned, not measured.
- **Reading a `StdFont` with an argument gives its name** (K12): `x = u.v(1)` is "MS Sans Serif". No rule here; the
  argument isn't used for anything we can see.

#### In HexIDE (12-14)

On `upstream/main` `01e6fc9a1`, every row above was run through HexIDE. Those not listed below refused, citing #4925.

**Same answer as vb6.exe:**
- L3, L4, L6, L7, L8 and L9;
- V9, K13, `u.a() = 5`, `x = u.a()`, and `u.s5(1) = 5`'s "Expected array".

**Different answer:**

| Row | vb6.exe | HexIDE |
|---|---|---|
| L2, L5, L10 to L14 | **10**, the array left alone | reads the file into the array, no error. This is #7008 |
| `u.v() = 5` | runs: 9 | compile error "Can't assign to array" |
| `u.i() = 5` | compile error "Expected array" | runs, no error |
| `x = u.l(1)` | compile error "Expected array" | compile error "Type mismatch" |
| `Put` of a Type with a scalar `OLE_COLOR` or `FONTNAME` field | compile error (above) | writes the field: 4 zero bytes, or a String of length 0 |
