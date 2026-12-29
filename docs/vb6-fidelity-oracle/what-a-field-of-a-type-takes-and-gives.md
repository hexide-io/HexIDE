## What a field of a Type takes and gives, in 33 statements (2026-12-28, #4925, #3924, #4906, `/make`, native and p-code, SP6)

**The question.** `t.x(1) = 5` where `x` isn't an array, `For .x = 1 To 3` in a `With`, an object field of any class: what does each kind of field do in each kind of statement?

**The probe.** One Type with 19 fields, 38 kinds of content, 33 statements: 1,254 rows. Where VB6 wouldn't compile a row, that one was taken out and the rest built. **The native build gave the same in every row.**

**How to read the tables:** *in italics* is a compile error. `Get`, `Let`, `NumGet`, `NumLet` are the calls into a class, and `L5`, `V…` is what a parameter `ByVal … As Long` or `As Variant` got.

### The rules that the tables show

- **An index on a field that holds one value** doesn't compile: "Expected array". On a Variant field it's decided at run time: 13 for a value, 91 for Nothing, the element for an array, and for an object its default member.
- **Two groups, `t.x(1)(2)`,** work only where the first gives an array: 6 for an array of arrays. Else 13.
- **An object field takes any class:** `As Object`, `As Collection`, `As Num`, `As StdFont`. A Type with such a field is copied whole, and the copy refers to the same object.
- **Early-bound and late-bound differ in errors.** Writing `co(1) = 5` on a Collection is 424 through `As Collection`, 451 through `As Object`, and 438 in a Variant.
- **`t.co = 5` doesn't compile** ("Argument not optional"); the same through `As Object` is 438.
- **`For t.x = …` and `For .x = …` count in the field itself,** in its own type: a Date field ends on 03/01/1900, a Byte on 4. **It has to be a number, a Date or a Variant:** Boolean, String, object and array fields are "Type mismatch" when compiling. A Variant field takes the counter whatever it held.
- **`LSet t.x`** takes only String and Variant fields. `Mid$(t.x, 1, 1) =` also takes a Variant that holds a number or a Date, which becomes a String.
- **`Set t.co = New Num`** with the wrong class is 13.
- **`ReDim t.x(4)` on a Variant field** makes an array of whatever was in it, an object and Null too. `Erase` and `UBound` there are 13 unless it holds an array.

### Fields that hold a value

`i` As Integer, `l` Long, `b` Byte, `bo` Boolean, `si` Single, `d` Double, `c` Currency, `dt` Date, `s` String, `f` String * 5. All untouched.

| Statement | `i` | `l` | `b` | `bo` | `si` | `d` | `c` | `dt` | `s` | `f` |
|---|---|---|---|---|---|---|---|---|---|---|
| `t.x(1) = 5` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `r = t.x(1)` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `t.x(1, 2) = 5` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `r = t.x(1, 2)` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `t.x(1)(2) = 5` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `r = t.x(1)(2)` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `Set t.x(1) = New Num` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `t.x = 5` | 5 | Long 5 | Byte 5 | Boolean True | Single 5 | Double 5 | Currency 5 | Date 04/01/1900 | "5" | "5" |
| `t.x = "7"` | 7 | Long 7 | Byte 7 | Boolean True | Single 7 | Double 7 | Currency 7 | Date 06/01/1900 | "7" | "7" |
| `t.x = Null` | error 94 | error 94 | error 94 | error 94 | error 94 | error 94 | error 94 | error 94 | error 94 | error 94 |
| `Set t.x = New Num` | *object required* | *object required* | *object required* | *object required* | *object required* | *object required* | *object required* | *object required* | *object required* | *object required* |
| `Set t.x = Nothing` | *object required* | *object required* | *object required* | *object required* | *object required* | *object required* | *object required* | *object required* | *object required* | *object required* |
| `r = t.x` | 0 | Long 0 | Byte 0 | Boolean False | Single 0 | Double 0 | Currency 0 | Date 00:00:00 | "" | "five Chr$(0)" |
| `ReDim t.x(4): r = UBound(t.x)` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `Erase t.x` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `r = UBound(t.x)` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `For Each e In t.x: r = r & e & ",": Next` | *For Each: no* | *For Each: no* | *For Each: no* | *For Each: no* | *For Each: no* | *For Each: no* | *For Each: no* | *For Each: no* | *For Each: no* | *For Each: no* |
| `r = t.x & ""` | "0" | "0" | "0" | "False" | "0" | "0" | "0" | "00:00:00" | "" | "five Chr$(0)" |
| `TakeV t.x(1)` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `TakeL t.x` | `L0` | `L0` | `L0` | `L0` | `L0` | `L0` | `L0` | `L0` | error 13 | error 13 |
| `TakeV t.x` | `VInteger 0` | `VLong 0` | `VByte 0` | `VBoolean False` | `VSingle 0` | `VDouble 0` | `VCurrency 0` | `VDate 00:00:00` | `VString` | `VString five Chr$(0)` |
| `With t: .x(1) = 5` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `With t: r = .x(1)` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `For t.x = 1 To 3: Next` | 4 | Long 4 | Byte 4 | *type mismatch* | Single 4 | Double 4 | Currency 4 | Date 03/01/1900 | *type mismatch* | *type mismatch* |
| `With t: For .x = 1 To 3: Next: r = .x` | 4 | Long 4 | Byte 4 | *type mismatch* | Single 4 | Double 4 | Currency 4 | Date 03/01/1900 | *type mismatch* | *type mismatch* |
| `With t: For .x = 1 To 2: j = j + 1: For j = j To j: Next: Next: r = .x & j` | "34" | "34" | "34" | *type mismatch* | "34" | "34" | "34" | "02/01/19004" | *type mismatch* | *type mismatch* |
| `Dim u As TT: u = t: r = u.x` | 0 | Long 0 | Byte 0 | Boolean False | Single 0 | Double 0 | Currency 0 | Date 00:00:00 | "" | "five Chr$(0)" |
| `Dim a(1) As TT: a(1) = t: r = a(1).x` | 0 | Long 0 | Byte 0 | Boolean False | Single 0 | Double 0 | Currency 0 | Date 00:00:00 | "" | "five Chr$(0)" |
| `Dim a(1) As TT: a(1) = t: With a(1): For .x = 1 To 3: Next: r = .x` | 4 | Long 4 | Byte 4 | *type mismatch* | Single 4 | Double 4 | Currency 4 | Date 03/01/1900 | *type mismatch* | *type mismatch* |
| `Dim y() As Long: y = t.x: r = UBound(y)` | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* |
| `r = IsArray(t.x)` | Boolean False | Boolean False | Boolean False | Boolean False | Boolean False | Boolean False | Boolean False | Boolean False | Boolean False | Boolean False |
| `Mid$(t.x, 1, 1) = "z"` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | error 5 | "z and four Chr$(0)" |
| `LSet t.x = "q"` | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* | "" | "q" |

### A Variant field, by what it holds

`v` As Variant. The array is `Array(1, 2, 3)`, the Collection holds 4 and 6, `Num` is a class whose default is 5, and `Idx` one whose default takes an index and gives it back.

| Statement | Empty | 5 | a text | Null | array | Collection | Num | Idx | Nothing | CVErr | Date | Long array | array of arrays |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `t.x(1) = 5` | error 13 | error 13 | error 13 | error 13 | 1 | error 438 | error 451 `NumGet` | 1 `Let` | error 91 | error 13 | error 13 | 1 | 1 |
| `r = t.x(1)` | error 13 | error 13 | error 13 | error 13 | 2 | 4 | error 451 `NumGet` | 1 `Get` | error 91 | error 13 | error 13 | Long 0 | Variant()[0..2] |
| `t.x(1, 2) = 5` | error 13 | error 13 | error 13 | error 13 | error 9 | error 438 | error 451 `NumGet` | error 450 | error 91 | error 13 | error 13 | error 9 | error 9 |
| `r = t.x(1, 2)` | error 13 | error 13 | error 13 | error 13 | error 9 | error 450 | error 451 `NumGet` | error 450 | error 91 | error 13 | error 13 | error 9 | error 9 |
| `t.x(1)(2) = 5` | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 451 `NumGet` | error 13 `Get` | error 91 | error 13 | error 13 | error 13 | 1 |
| `r = t.x(1)(2)` | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 451 `NumGet` | error 13 `Get` | error 91 | error 13 | error 13 | error 13 | 6 |
| `Set t.x(1) = New Num` | error 13 | error 13 | error 13 | error 13 | 1 | error 438 | error 450 | error 450 | error 91 | error 13 | error 13 | error 13 | 1 |
| `t.x = 5` | 5 | 5 | 5 | 5 | 5 | 5 | 5 | 5 | 5 | 5 | 5 | 5 | 5 |
| `t.x = "7"` | "7" | "7" | "7" | "7" | "7" | "7" | "7" | "7" | "7" | "7" | "7" | "7" | "7" |
| `t.x = Null` | Null | Null | Null | Null | Null | Null | Null | Null | Null | Null | Null | Null | Null |
| `Set t.x = New Num` | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 |
| `Set t.x = Nothing` | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 |
| `r = t.x` | Empty | 5 | "ab" | Null | Variant()[0..2] | error 450 | 5 `NumGet` | error 449 | error 91 | Error 5 | Date 02/01/2000 | Long()[0..3] | Variant()[0..1] |
| `ReDim t.x(4): r = UBound(t.x)` | Long 4 | Long 4 | Long 4 | Long 4 | Long 4 | Long 4 | Long 4 | Long 4 | Long 4 | Long 4 | Long 4 | Long 4 | Long 4 |
| `Erase t.x` | error 13 | error 13 | error 13 | error 13 | 1 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | 1 | 1 |
| `r = UBound(t.x)` | error 13 | error 13 | error 13 | error 13 | Long 2 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | Long 3 | Long 1 |
| `For Each e In t.x: r = r & e & ",": Next` | error 13 | error 13 | error 13 | error 13 | "1,2,3," | "4,6," | error 438 | error 438 | error 424 | error 13 | error 13 | "0,0,0,0," | error 13 |
| `r = t.x & ""` | "" | "5" | "ab" | "" | error 13 | error 438 | "5" `NumGet` | error 449 | error 13 | error 13 | "02/01/2000" | error 13 | error 13 |
| `TakeV t.x(1)` | error 13 | error 13 | error 13 | error 13 | `VInteger 2` | `VInteger 4` | error 451 `NumGet` | `Get VInteger 1` | error 91 | error 13 | error 13 | `VLong 0` | `VVariant()[0..2]` |
| `TakeL t.x` | `L0` | `L5` | error 13 | error 94 | error 13 | error 450 | `NumGet L5` | error 449 | error 91 | error 13 | `L36527` | error 13 | error 13 |
| `TakeV t.x` | `VEmpty` | `VInteger 5` | `VString ab` | `VNull` | `VVariant()[0..2]` | `V{Collection}` | `V{Num}` | `V{Idx}` | `VNothing` | `VError 5` | `VDate 02/01/2000` | `VLong()[0..3]` | `VVariant()[0..1]` |
| `With t: .x(1) = 5` | error 13 | error 13 | error 13 | error 13 | 1 | error 438 | error 451 `NumGet` | 1 `Let` | error 91 | error 13 | error 13 | 1 | 1 |
| `With t: r = .x(1)` | error 13 | error 13 | error 13 | error 13 | 2 | 4 | error 451 `NumGet` | 1 `Get` | error 91 | error 13 | error 13 | Long 0 | Variant()[0..2] |
| `For t.x = 1 To 3: Next` | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 |
| `With t: For .x = 1 To 3: Next: r = .x` | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 |
| `With t: For .x = 1 To 2: j = j + 1: For j = j To j: Next: Next: r = .x & j` | "34" | "34" | "34" | "34" | "34" | "34" | "34" | "34" | "34" | "34" | "34" | "34" | "34" |
| `Dim u As TT: u = t: r = u.x` | Empty | 5 | "ab" | Null | Variant()[0..2] | error 450 | 5 `NumGet` | error 449 | error 91 | Error 5 | Date 02/01/2000 | Long()[0..3] | Variant()[0..1] |
| `Dim a(1) As TT: a(1) = t: r = a(1).x` | Empty | 5 | "ab" | Null | Variant()[0..2] | error 450 | 5 `NumGet` | error 449 | error 91 | Error 5 | Date 02/01/2000 | Long()[0..3] | Variant()[0..1] |
| `Dim a(1) As TT: a(1) = t: With a(1): For .x = 1 To 3: Next: r = .x` | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 | 4 |
| `Dim y() As Long: y = t.x: r = UBound(y)` | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | Long 3 | error 13 |
| `r = IsArray(t.x)` | Boolean False | Boolean False | Boolean False | Boolean False | Boolean True | Boolean False | Boolean False `NumGet` | Boolean False | Boolean False | Boolean False | Boolean False | Boolean True | Boolean True |
| `Mid$(t.x, 1, 1) = "z"` | error 5 | "z" | "zb" | error 94 | error 13 | error 450 | "z" `NumGet` | error 449 | error 91 | error 13 | "z2/01/2000" | error 13 | error 13 |
| `LSet t.x = "q"` | "" | "q" | "q" | error 94 | error 13 | error 450 | "q" `NumGet` | error 449 | error 91 | error 13 | "q" | error 13 | error 13 |

### Fields that hold an object

`o` As Object, `co` As Collection, `k` As Num.

| Statement | `o` Nothing | `o` Collection | `o` Num | `o` Idx | `co` Nothing | `co` | `k` Nothing |
|---|---|---|---|---|---|---|---|
| `t.x(1) = 5` | error 91 | error 451 | error 451 `NumGet` | 1 `Let` | error 91 | error 424 | error 91 |
| `r = t.x(1)` | error 91 | 4 | error 451 `NumGet` | 1 `Get` | error 91 | 4 | error 91 |
| `t.x(1, 2) = 5` | error 91 | error 450 | error 451 `NumGet` | error 450 | *wrong number of arguments* | *wrong number of arguments* | error 91 |
| `r = t.x(1, 2)` | error 91 | error 450 | error 451 `NumGet` | error 450 | *wrong number of arguments* | *wrong number of arguments* | error 91 |
| `t.x(1)(2) = 5` | error 91 | error 13 | error 451 `NumGet` | error 13 `Get` | error 91 | error 13 | error 91 |
| `r = t.x(1)(2)` | error 91 | error 13 | error 451 `NumGet` | error 13 `Get` | error 91 | error 13 | error 91 |
| `Set t.x(1) = New Num` | error 91 | error 438 | error 450 | error 450 | error 91 | error 424 | error 91 |
| `t.x = 5` | error 91 | error 438 | 5 `NumLet NumGet` | error 449 | *argument not optional* | *argument not optional* | error 91 |
| `t.x = "7"` | error 91 | error 438 | "7" `NumLet NumGet` | error 449 | *argument not optional* | *argument not optional* | error 91 |
| `t.x = Null` | error 91 | error 438 | Null `NumLet NumGet` | error 449 | *argument not optional* | *argument not optional* | error 91 |
| `Set t.x = New Num` | 1 | 1 | 1 | 1 | error 13 | error 13 | 1 |
| `Set t.x = Nothing` | 1 | 1 | 1 | 1 | 1 | 1 | 1 |
| `r = t.x` | error 91 | error 450 | 5 `NumGet` | error 449 | error 91 | error 450 | error 91 |
| `ReDim t.x(4): r = UBound(t.x)` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `Erase t.x` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `r = UBound(t.x)` | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* | *expected array* |
| `For Each e In t.x: r = r & e & ",": Next` | error 424 | "4,6," | error 438 | error 438 | error 424 | "4,6," | error 424 |
| `r = t.x & ""` | error 91 | error 450 | "5" `NumGet` | error 449 | *argument not optional* | *argument not optional* | error 91 |
| `TakeV t.x(1)` | error 91 | `VInteger 4` | error 451 `NumGet` | `Get VInteger 1` | error 91 | `VInteger 4` | error 91 |
| `TakeL t.x` | error 91 | error 450 | `NumGet L5` | error 449 | *argument not optional* | *argument not optional* | error 91 |
| `TakeV t.x` | `VNothing` | `V{Collection}` | `V{Num}` | `V{Idx}` | `VNothing` | `V{Collection}` | `VNothing` |
| `With t: .x(1) = 5` | error 91 | error 451 | error 451 `NumGet` | 1 `Let` | error 91 | error 424 | error 91 |
| `With t: r = .x(1)` | error 91 | 4 | error 451 `NumGet` | 1 `Get` | error 91 | 4 | error 91 |
| `For t.x = 1 To 3: Next` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* |
| `With t: For .x = 1 To 3: Next: r = .x` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* |
| `With t: For .x = 1 To 2: j = j + 1: For j = j To j: Next: Next: r = .x & j` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* |
| `Dim u As TT: u = t: r = u.x` | error 91 | error 450 | 5 `NumGet` | error 449 | error 91 | error 450 | error 91 |
| `Dim a(1) As TT: a(1) = t: r = a(1).x` | error 91 | error 450 | 5 `NumGet` | error 449 | error 91 | error 450 | error 91 |
| `Dim a(1) As TT: a(1) = t: With a(1): For .x = 1 To 3: Next: r = .x` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* |
| `Dim y() As Long: y = t.x: r = UBound(y)` | error 91 | error 450 | error 13 `NumGet` | error 449 | *argument not optional* | *argument not optional* | error 91 |
| `r = IsArray(t.x)` | Boolean False | Boolean False | Boolean False `NumGet` | Boolean False | Boolean False | Boolean False | Boolean False |
| `Mid$(t.x, 1, 1) = "z"` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* |
| `LSet t.x = "q"` | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* |

### Fields that are arrays, and a font

`ar(1 To 3)` As Long, `dy()` As Long, `av()` As Variant, `sr()` As String, `sf` As StdFont.

| Statement | `k` | `ar` | `dy` | `dy` unset | `av` | `sr` | `sf` Nothing | `sf` |
|---|---|---|---|---|---|---|---|---|
| `t.x(1) = 5` | error 13 `NumGet` | 1 | 1 | error 9 | 1 | 1 | error 91 | error 451 |
| `r = t.x(1)` | error 13 `NumGet` | Long 0 | Long 0 | error 9 | Empty | "" | error 91 | "MS Sans Serif" |
| `t.x(1, 2) = 5` | error 13 `NumGet` | *wrong number of dimensions* | error 9 | error 9 | error 9 | error 9 | error 91 | error 451 |
| `r = t.x(1, 2)` | error 13 `NumGet` | *wrong number of dimensions* | error 9 | error 9 | error 9 | error 9 | error 91 | "MS Sans Serif" |
| `t.x(1)(2) = 5` | error 13 `NumGet` | *type mismatch* | *type mismatch* | *type mismatch* | error 13 | *type mismatch* | *type mismatch* | *type mismatch* |
| `r = t.x(1)(2)` | error 13 `NumGet` | *type mismatch* | *type mismatch* | *type mismatch* | error 13 | *type mismatch* | *type mismatch* | *type mismatch* |
| `Set t.x(1) = New Num` | error 13 `NumGet` | *object required* | *object required* | *object required* | 1 | *object required* | error 91 | error 438 |
| `t.x = 5` | 5 `NumLet NumGet` | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | error 91 | "MS Sans Serif" |
| `t.x = "7"` | "7" `NumLet NumGet` | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | error 91 | "MS Sans Serif" |
| `t.x = Null` | Null `NumLet NumGet` | *can't assign to array* | error 13 | error 13 | error 13 | error 13 | error 91 | error 13 |
| `Set t.x = New Num` | 1 | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | error 13 | error 13 |
| `Set t.x = Nothing` | 1 | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* | 1 | 1 |
| `r = t.x` | 5 `NumGet` | Long()[1..3] | Long()[0..3] |  | Variant()[0..3] | String()[0..3] | error 91 | "MS Sans Serif" |
| `ReDim t.x(4): r = UBound(t.x)` | *expected array* | *already dimensioned* | Long 4 | Long 4 | Long 4 | Long 4 | *expected array* | *expected array* |
| `Erase t.x` | *expected array* | 1 | 1 | 1 | 1 | 1 | *expected array* | *expected array* |
| `r = UBound(t.x)` | *expected array* | Long 3 | Long 3 | error 9 | Long 3 | Long 3 | *expected array* | *expected array* |
| `For Each e In t.x: r = r & e & ",": Next` | error 438 | "0,0,0," | "0,0,0,0," | error 92 | ",,,," | ",,,," | error 424 | error 438 |
| `r = t.x & ""` | "5" `NumGet` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | error 91 | "MS Sans Serif" |
| `TakeV t.x(1)` | error 13 `NumGet` | `VLong 0` | `VLong 0` | error 9 | `VEmpty` | `VString` | error 91 | `VString MS Sans Serif` |
| `TakeL t.x` | `NumGet L5` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | error 91 | error 13 |
| `TakeV t.x` | `V{Num}` | `VLong()[1..3]` | `VLong()[0..3]` | `V` | `VVariant()[0..3]` | `VString()[0..3]` | `VNothing` | `V{Font}` |
| `With t: .x(1) = 5` | error 13 `NumGet` | 1 | 1 | error 9 | 1 | 1 | error 91 | error 451 |
| `With t: r = .x(1)` | error 13 `NumGet` | Long 0 | Long 0 | error 9 | Empty | "" | error 91 | "MS Sans Serif" |
| `For t.x = 1 To 3: Next` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* |
| `With t: For .x = 1 To 3: Next: r = .x` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* |
| `With t: For .x = 1 To 2: j = j + 1: For j = j To j: Next: Next: r = .x & j` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* |
| `Dim u As TT: u = t: r = u.x` | 5 `NumGet` | Long()[1..3] | Long()[0..3] |  | Variant()[0..3] | String()[0..3] | error 91 | "MS Sans Serif" |
| `Dim a(1) As TT: a(1) = t: r = a(1).x` | 5 `NumGet` | Long()[1..3] | Long()[0..3] |  | Variant()[0..3] | String()[0..3] | error 91 | "MS Sans Serif" |
| `Dim a(1) As TT: a(1) = t: With a(1): For .x = 1 To 3: Next: r = .x` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* |
| `Dim y() As Long: y = t.x: r = UBound(y)` | error 13 `NumGet` | Long 3 | Long 3 | error 9 | *can't assign to array* | *can't assign to array* | *can't assign to array* | *can't assign to array* |
| `r = IsArray(t.x)` | Boolean False `NumGet` | Boolean True | Boolean True | Boolean True | Boolean True | Boolean True | Boolean False | Boolean False |
| `Mid$(t.x, 1, 1) = "z"` | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* | *type mismatch* |
| `LSet t.x = "q"` | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* | *LSet: no* |
