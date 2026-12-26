## A With-relative For counter (2026-12-12, #6679, `/make`, native and p-code, SP6)

**The question.** `With p` then `For .X = 1 To 3` runs in VB6 when `.X` is a `Long` field of a user-defined type: #6604
measured it summing to 6. #6679 asks about every other counter reached through `With`:
- the other field types;
- an object's property, or its public field;
- a header that raises under `On Error Resume Next`.

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code, on a clone of the oracle VM. Each EXE ran in
  the guest's session 0, over PowerShell Direct. Each row is a project of its own.
- **`Module1`** declares `Private Type T`, with the fields `X As Long`, `I As Integer`, `D As Double`, `V As Variant`,
  `B As Byte`, `S As Single`, `C As Currency`, `Dt As Date`, `Bo As Boolean` and `St As String`.
- **`Sub Main`** holds `Dim p As T` and `obj As New Class1`, and runs the row's loop inside `With p` or `With obj`.
- **`Class1`** has a `Public F As Long`, and a `Value` property whose Get and Let each add a line to a trace.
- **Each loop body** logs the counter, and leaves the loop after 20 passes. So "never ends" below means the body ran 20
  times with nothing ending it.
- **`CLng("x")`** raises 13 wherever it appears.

**Native code and p-code built or refused the same projects, and agreed on every row that has one column.**

### Counters that run

| Inside `With p` | The body saw | The field afterwards |
|---|---|---|
| `For .I = 1 To 3`, Integer | 1, 2 and 3, each an Integer | 4 |
| `For .D = 0.5 To 2 Step 0.5`, Double | 0.5, 1, 1.5 and 2 | 2.5 |
| `For .V = 1 To 3`, Variant | 1, 2 and 3, each an Integer | 4, an Integer |
| `For .V = 1 To 2 Step 0.5`, Variant | 1, 1.5 and 2, each a Double | 2.5, a Double |
| `For .B = 1 To 3`, Byte | 1, 2 and 3, each a Byte | 4 |
| `For .S = 0.5 To 2 Step 0.5`, Single | 0.5, 1, 1.5 and 2, each a Single | 2.5 |
| `For .C = 0.5 To 2 Step 0.5`, Currency | 0.5, 1, 1.5 and 2, each a Currency | 2.5 |
| `For .Dt = 1 To 3`, Date | the Dates 1, 2 and 3 | the Date 4 |
| `For .Bo = 0 To 1`, Boolean | Compile error: "Type mismatch" | |
| `For .St = 1 To 3`, String | Compile error: "Type mismatch" | |

The Dates printed in the guest's day-first locale, as 31/12/1899, 01/01/1900 and 02/01/1900, then 03/01/1900.

### An object's member

| The loop | `/make` |
|---|---|
| `With obj`, `For .Value = 1 To 3`, a property | Compile error: "Variable required - can't assign to this expression" |
| `With obj`, `For .Value = 1 To 5 Step 2`, with the body reading `.Value` | the same |
| `With obj`, `For .F = 1 To 3`, a public field | the same |

None of the three built, so no Get or Let ran.

### A header that raises, under `On Error Resume Next`

| Inside `With p` | `Err.Number` | Native code | P-code |
|---|---|---|---|
| `For .X = 1 To CLng("x")`, Long | 13 | never ends, with `.X` at 0 | one pass with `.X` at 0, which ends at 1 |
| `For .I = 1 To CLng("x")`, Integer | 13 | never ends, at 0 | one pass at 0, ending at 1 |
| `For .I = 40000 To 40002`, Integer, which overflows | 6 | never ends, at 0 | one pass at 0, ending at 1 |
| `For .X = CLng("x") To 3`, with `.X` 7 before | 13 | one pass with `.X` at 7, which ends at 8 | the same |
| `For .X = 1 To 3 Step CLng("x")` | 13 | never ends, at 0 | the same |
| `For .D = 1 To CLng("x")`, Double | 13 | never ends, at 0 | the same |
| `For .B = 1 To CLng("x")`, Byte | 13 | never ends, at 0 | the same |
| `For .S = 0.5 To CLng("x")`, Single | 13 | never ends, at 0 | the same |
| `For .C = 0.5 To CLng("x")`, Currency | 13 | never ends, at 0 | the same |
| `For .Dt = 1 To CLng("x")`, Date | 13 | never ends, at the Date 0 | the same |
| `For .V = 1 To CLng("x")`, Variant | 92, from `Next` | one pass with `.V` Empty, which stays Empty | the same |
| `For .X = 1 To CLng("x")`, under `On Error GoTo` a handler that runs `Resume Next` | the handler saw 13 | never ends, at 0 | one pass at 0, ending at 1 |
| Control: `For i = 1 To CLng("x")`, `i` a local Long, outside any `With` | 13 | never ends, at 0 | one pass at 0, ending at 1 |

### What the rows show

- **A counter reached through `With` behaves as a plain counter of its type.** Every row above matches the rules
  [Resume Next into a block](resume-next-into-a-block.md#review-round-one-2026-10-13) measured for plain counters:
  - after a header fault, the body runs once with the counter unassigned;
  - in p-code an Integer or Long counter then steps by an implied 1, and the other types by the step last evaluated,
    which is 0 here, so they never end;
  - a Variant counter's `Next` raises 92, "For loop not initialized";
  - native code differs where the limit raised.
- **The control row,** a plain local counter, gave the same split as the With-relative Long beside it.
- **Boolean and String fields are "Type mismatch" at compile time,** in both builds.
- **An object's property or public field can't be a `For` counter.** VB6 refuses it at compile time as "Variable
  required - can't assign to this expression", whether or not the body reads it.

### Not measured

- An element of an array field as the counter, such as `For .Items(0) = 1 To 3`.
- A field of a nested `Type`, such as `For .Inner.X = 1 To 3`.
- A With-relative counter inside a nested `With`.

All three were measured on 2026-12-12, in the next section.

### The other With-relative targets (2026-12-12, #6804, `/make`, native and p-code, SP6)

**The question.** #6804 asks about the counters reached through `With` that the rows above left out:
- an element of an array field, and a field of a nested `Type`;
- a counter inside a nested `With`;
- a field whose type is a fixed-length String, a class, `Object` or another `Type`;
- a form's or a control's property.

**The probe.** The same build and run as above, with these changes:
- **One form, `Form1`,** holds a TextBox, `Text1`. Its `Form_Load` runs the row's loop and ends. Each row is a project of
  its own.
- **`Form1` declares two types:**
  - `Private Type Inner`, with `X As Long`, `I As Integer`, `D As Double` and `V As Variant`;
  - `Private Type T`, with `X As Long`, `A(1 To 3) As Long`, `In1 As Inner`, `FS As String * 4`, `O As Class1` and
    `Ob As Object`.
  `p` is a local `T`.
- **"A nested `With`"** below is `With p`, then `With .In1`.
- **Each loop body** leaves the loop after 20 passes, as above, so "never ends" means 20 passes with nothing ending it.
- **Each pass** logs `Err.Number` and the counter's `TypeName` and value. A helper the log line calls runs `On Error
  Resume Next`, which clears `Err`. So `Err.Number` below is the one the first pass saw, except where `Next` raised
  after it.
- **The rig was checked first** against two rows above, `With p` and a Long `.X`:
  - `For .X = 1 To 3` gave 1, 2 and 3, ending at 4;
  - `For .X = 1 To CLng("x")` never ended at 0 in native code, and ran one pass at 0, ending at 1, in p-code.

**Native code and p-code built or refused the same projects, and agreed on every row that has one column.**

#### Counters that run

| The loop | The body saw | The counter afterwards |
|---|---|---|
| `With p`, `For .A(1) = 1 To 3`, an element of a Long array field | 1, 2 and 3, each a Long | 4 |
| `With p`, `For .In1.X = 1 To 3`, a Long field of a nested `Type` | 1, 2 and 3, each a Long | 4 |
| A nested `With`, `For .X = 1 To 3`, Long | 1, 2 and 3, each a Long | 4 |
| A nested `With`, `For .I = 1 To 3`, Integer | 1, 2 and 3, each an Integer | 4 |
| A nested `With`, `For .D = 0.5 To 2 Step 0.5`, Double | 0.5, 1, 1.5 and 2 | 2.5 |
| A nested `With`, `For .V = 1 To 3`, Variant, Empty before | 1, 2 and 3, each an Integer | 4, an Integer |

#### Refused at compile time

Each error was on the `For` line.

| The loop | `/make` |
|---|---|
| `With p`, `For .FS = 1 To 3`, a `String * 4` field | Compile error: "Type mismatch" |
| `With p`, `For .O = 1 To 3`, a `Class1` field holding a `New Class1` | Compile error: "Type mismatch" |
| `With p`, `For .Ob = 1 To 3`, an `Object` field holding a `New Class1` | Compile error: "Type mismatch" |
| `With p`, `For .In1 = 1 To 3`, a field of the `Type` `Inner` | Compile error: "Type mismatch" |
| `With Form1`, `For .Left = 0 To 100 Step 50`, the form's own property | Compile error: "Variable required - can't assign to this expression" |
| `With Text1`, `For .Left = 0 To 100 Step 50`, a control's property | the same |

None of these built, so none of them has a header-fault row.

#### A header that raises, under `On Error Resume Next`

| The loop | `Err.Number` | Native code | P-code |
|---|---|---|---|
| `With p`, `For .A(1) = 1 To CLng("x")` | 13 | never ends, with `.A(1)` at 0 | one pass at 0, ending at 1 |
| `With p`, `For .In1.X = 1 To CLng("x")` | 13 | never ends, at 0 | one pass at 0, ending at 1 |
| A nested `With`, `For .X = 1 To CLng("x")`, Long | 13 | never ends, at 0 | one pass at 0, ending at 1 |
| A nested `With`, `For .I = 1 To CLng("x")`, Integer | 13 | never ends, at 0 | one pass at 0, ending at 1 |
| A nested `With`, `For .D = 1 To CLng("x")`, Double | 13 | never ends, at 0 | the same |
| A nested `With`, `For .V = 1 To CLng("x")`, Variant | 13 in the pass, then 92 from `Next` | one pass with `.V` Empty, which stays Empty | the same |

#### What the rows show

- **Every counter that built behaves as a plain counter of its type.** That holds for an array element, a nested
  `Type`'s field and a nested `With` alike. After a header fault, the body ran once with the counter at 0, its value
  before the loop, and then it split as the rows above did:
  - in p-code, an Integer or Long counter steps by an implied 1 and the loop ends, while a Double never ends;
  - in native code, Long, Integer and Double counters never end;
  - in both, a Variant's `Next` raises 92.
- **Fixed-length String, object and `Type` fields are "Type mismatch" at compile time,** as Boolean and String fields
  are above.
- **A form's or a control's property is "Variable required - can't assign to this expression",** as an object's
  property and public field are above.

**Not measured:**
- a dynamic array field, `A() As Long` after `ReDim`, and an element whose index raises (both measured in round two, below);
- a nested `With` whose inner target is an object or an element of an array of a `Type` (an object as the inner target,
  and an array element of a `Type` as a single `With`'s target, were measured in round two, below);
- the IDE's own run.

### Round two: the rest of what HexIDE refused (2026-12-12, #6804, `/make`, native and p-code, SP6)

The same rig, with `T` given two more fields, `Dy() As Long` and `Arr(1 To 2) As Inner`, and `Class1`'s `Public F As
Long`. These are the shapes HexIDE still refused after #6679's fix, plus the two items listed above as not measured.
Native code and p-code built or refused the same projects and logged the same rows.

| The loop | `/make`, or what the body saw |
|---|---|
| `With p`, `For .A = 1 To 3`, the whole array field | Compile error: "Type mismatch" |
| `With c`, a `New Collection`, `For .Count = 1 To 3` | Compile error: "Variable required - can't assign to this expression" |
| `With p`, then `With .O`, a `Class1` field holding a `New Class1`, `For .F = 1 To 3`, its public field | Compile error: "Variable required - can't assign to this expression" |
| `With p.Arr(2)`, an element of an array of a `Type`, `For .X = 1 To 3` | 1, 2 and 3, each a Long, ending at 4 |
| `With p`, after `ReDim p.Dy(1 To 3)`, `For .Dy(2) = 1 To 3` | 1, 2 and 3, each a Long, ending at 4 |
| `With p`, `For .A(CLng("x")) = 1 To 3`, under `On Error Resume Next` | one pass with `Err` 13 and `.A(1)` at 0, then `Err` 13 again after `Next`, and the loop ended. `.A(1)` stayed 0 |

**What these rows show.**
- **A whole array is "Type mismatch",** as fixed-length String, object and `Type` fields are.
- **A property or public field of any object measured is "Variable required",** reached through one `With` or a nested
  one. That covers a project class, a form, a control, and an in-box `Collection`.
- **An element of a dynamic array, and a field of an element of an array of a `Type`, count as a plain Long does.**
- **An element whose index raises** ran its body once and then left the loop. The `Err` after the loop suggests that
  `Next` evaluated the index again and raised again, but the probe didn't log `Next` on its own, so that's a reading,
  not a measurement.

### Round three: an element counter's index is evaluated again at every `Next` (2026-12-12, #6804, `/make`, native and p-code, SP6)

**The question.** When the counter is an element of an array, as in `For .A(i) = 1 To 3`, is its index evaluated once,
in the header, or again each time round? Round two's row for an index that raises suggested "again": `Err` was 13 after
the loop as well as in the body.

**The probe.** Round two's rig, with two rows:
- **`For .A(Ix()) = 1 To 3`,** where `Ix` adds one to a module-level count, `nIx`, and returns 1. Each pass logs `nIx`.
- **`For .A(i) = 1 To 3: i = i + 1`,** with `i` 1 before the loop, so the body moves the index on. Each pass logs `.A(1)`,
  `.A(2)`, `.A(3)` and `i`.

| The loop | P-code | Native code |
|---|---|---|
| `For .A(Ix()) = 1 To 3`: `nIx` in passes 1, 2 and 3, then after the loop | 1, 2, 3, then 4 | 2, 5, 8, then 11 |
| `For .A(Ix()) = 1 To 3`: `.A(1)` in each pass, then after | 1, 2, 3, then 4 | the same |
| `For .A(i) = 1 To 3: i = i + 1`: `.A(1)`, `.A(2)`, `.A(3)` in each pass | 1,0,0, then 1,1,0, then 1,1,1 | the same |
| the same loop, after it | `Err` 9, "Subscript out of range". `.A` was 1,1,1 and `i` 4 | the same |

**What the rows show.**
- **The index is evaluated again at every `Next`, in both builds.** P-code evaluates it once in the header and once at
  each `Next`. Native code evaluates it twice in the header and three times at each `Next`. That's a difference in how
  often, which a side effect can see, as `Ix`'s count did. **HexIDE follows p-code** (CLAUDE.md, *Fidelity Principle*).
- **A counter whose index moves follows it.** Each `Next` read the element the index named then, added 1 and stored it
  there:
  - with `.A(1)` at 1 and `i` 2, the first `Next` read `.A(2)`, which was 0, and stored 1 there;
  - the third `Next` named `.A(4)` and raised 9, which ended the loop under `On Error Resume Next`.
- **Round two's index-fault row fits this:** the header's index raised 13, the body ran once, and `Next` evaluated the
  index again, raised 13 again, and the loop ended.

**Not measured:** a nested `Type`'s field reached through an array element, such as `For .Arr(i).X`, whose index could
move the same way.

### Round four: other element types, a Variant holding an array, and typed and `!` selectors (2026-12-13, #6920, `/make`, native and p-code, SP6)

**The question.** #6804's fix makes HexIDE run every counter the rows above measured. It still refuses the shapes they
didn't measure (#6920):
- an element of an array of another type;
- a Variant field holding an array;
- a selector with a type character or a `!`.

**The probe.** The rig above, with these fields added to `T`:
- `Dd(1 To 3) As Double`, `Ii(1 To 3) As Integer`, `Bb(1 To 3) As Byte`, `Vv(1 To 3) As Variant` and `Ss(1 To 3) As String`;
- `Vh As Variant`, set to `Array(0, 0, 0)` before the loop;
- `Col As Collection`, holding `0` under the key `"k"`.

Every loop is inside `With p`. Native code and p-code built or refused the same projects. Where a row has one column,
they logged the same.

| The loop | `/make`, or what the body saw | Native code | P-code |
|---|---|---|---|
| `For .Dd(1) = 0.5 To 2 Step 0.5`, a Double element | 0.5, 1, 1.5 and 2, each a Double, ending at 2.5 | | |
| `For .Dd(1) = 1 To CLng("x")` | `Err` 13 in the first pass | never ends, at 0 | the same |
| `For .Ii(1) = 1 To 3`, an Integer element | 1, 2 and 3, each an Integer, ending at 4 | | |
| `For .Ii(1) = 1 To CLng("x")` | `Err` 13 in the first pass | never ends, at 0 | one pass at 0, ending at 1 |
| `For .Ii(Ix()) = 1 To 3`: `Ix`'s count in passes 1 to 3, then after | `.Ii(1)` 1, 2, 3, then 4 | 2, 5, 8, then 11 | 1, 2, 3, then 4 |
| `For .Bb(1) = 1 To 3`, a Byte element | 1, 2 and 3, each a Byte, ending at 4 | | |
| `For .Vv(1) = 1 To 3`, a Variant element, Empty before | 1, 2 and 3, each an Integer, ending at 4, an Integer | | |
| `For .Vv(1) = 1 To CLng("x")` | one pass with `.Vv(1)` Empty, which stays Empty, then 92 from `Next` | | |
| `For .Ss(1) = 1 To 3`, a String element | Compile error: "Type mismatch" | | |
| `For .Vh(1) = 1 To 3`, an element of the array a Variant field holds | Compile error: "Variable required - can't assign to this expression" | | |
| `For .X& = 1 To 3`, the Long field with `&` | 1, 2 and 3, each a Long, ending at 4 | | |
| `For .A&(1) = 1 To 3`, the Long array's element with `&` | 1, 2 and 3, each a Long, ending at 4 | | |
| `For .Col!k = 1 To 3`, a Collection's item by `!` | Compile error: "Variable required - can't assign to this expression" | | |

Each compile error was on the `For` line.

**What the rows show.**
- **An array element of any numeric type, or a Variant one, counts as a plain counter of its element's type,** with that
  type's header-fault split:
  - p-code ends an Integer after one pass, and never ends a Double;
  - native code never ends either;
  - a Variant's `Next` raises 92.
- **An element counter's index is evaluated again at every `Next`,** for an Integer element as for a Long one, with the
  same counts as round three.
- **A String element is "Type mismatch",** as a String field is.
- **Neither an element of the array a Variant field holds, nor a `!` member, can be a counter.** Both are "Variable
  required", as an object's member is.
- **A type character that matches the field's type is accepted,** on a field and on an element.

**Not measured:**
- a type character that doesn't match the field's type, such as `.X%` on a Long;
- a String or Variant element's index evaluation count;
- the IDE's own run.

### Round five: the remaining element types, two more index counts, and a type character that doesn't match (2026-12-13, #6920, `/make`, native and p-code, SP6)

**The question.** Round four left some shapes unmeasured:
- elements of the other scalar types;
- a Double or Variant element's index count;
- a type character that doesn't match the field's type.

**The probe.** Round four's rig, with these fields added to `T`: `Sgl(1 To 3) As Single`, `Cur(1 To 3) As Currency`,
`Dat(1 To 3) As Date` and `Bol(1 To 3) As Boolean`. `Ix()` counts its calls in `nIx` and returns 1, as in round three.
Every loop is inside `With p`. Native code and p-code built or refused the same projects. Where a row has one column,
they logged the same.

| The loop | `/make`, or what the body saw | Native code | P-code |
|---|---|---|---|
| `For .Sgl(1) = 1 To 3`, a Single element | 1, 2 and 3, each a Single, ending at 4 | | |
| `For .Cur(1) = 1 To 3`, a Currency element | 1, 2 and 3, each a Currency, ending at 4 | | |
| `For .Dat(1) = 1 To 3`, a Date element | the Dates 1, 2 and 3 (31/12/1899, 01/01/1900 and 02/01/1900 in the guest's locale), ending at 4 | | |
| `For .Bol(1) = 1 To 3`, a Boolean element | Compile error: "Type mismatch" | | |
| `For .Dd(Ix()) = 1 To 3`: `Ix`'s count in passes 1 to 3, then after | `.Dd(1)` 1, 2, 3, then 4 | 2, 5, 8, then 11 | 1, 2, 3, then 4 |
| `For .Vv(Ix()) = 1 To 3`: `Ix`'s count in passes 1 to 3, then after | `.Vv(1)` 1, 2, 3, then 4 | 1, 2, 3, then 4 | 1, 2, 3, then 4 |
| `For .X% = 1 To 3`, `%` on the Long field | Compile error: "Type-declaration character does not match declared data type" | | |
| `For .A%(1) = 1 To 3`, `%` on the Long array's element | Compile error: "Type-declaration character does not match declared data type" | | |

Each compile error was on the `For` line.

**What the rows show.**
- **A Single, Currency or Date element counts as a plain counter of its type,** as a field of that type does in the first
  round. **A Boolean element is "Type mismatch",** as a Boolean field is.
- **A Double element's index is counted as a Long's and an Integer's are:** once more per `Next` in p-code, and three
  times natively.
- **A Variant element's index isn't.** Native code evaluates it once in the header and once per `Next`, as p-code does.
  That's the one element type measured where the two builds agree. It's measured, with no rule here that explains it.
- **A type character that doesn't match the field's type is VB6's own compile error,** on a field and on an element.

**Not measured:** a String element's index count, which can't be asked, since a String element is a compile error.

### Round six: a whole `Type` element, a field through an indexed element, and type characters on Variants (2026-12-13, #6920, `/make`, native and p-code, SP6)

**The question.** Four shapes were still open after round five:
- a whole `Type` element as the counter;
- a field reached through an indexed element, and how often its index is evaluated;
- a type character on a Variant field or element;
- a matching type character on an element that isn't a Long.

**The probe.** Round five's rig, unchanged. `Arr(1 To 2) As Inner` is the second round's field, and `Inner` has
`X As Long`. Every loop is inside `With p`. Native code and p-code built or refused the same projects. Where a row has
one column, they logged the same.

| The loop | `/make`, or what the body saw | Native code | P-code |
|---|---|---|---|
| `For .Arr(1) = 1 To 3`, a whole `Type` element | Compile error: "Type mismatch" | | |
| `For .Arr(Ix()).X = 1 To 3`: `Ix`'s count in passes 1 to 3, then after | `.Arr(1).X` 1, 2, 3, then 4 | 2, 5, 8, then 11 | 1, 2, 3, then 4 |
| `For .Vh& = 1 To 3`, `&` on a Variant field | Compile error: "Type-declaration character does not match declared data type" | | |
| `For .Vv&(1) = 1 To 3`, `&` on a Variant element | Compile error: "Type-declaration character does not match declared data type" | | |
| `For .Ii%(1) = 1 To 3`, `%` on an Integer element | 1, 2 and 3, each an Integer, ending at 4 | | |

Each compile error was on the `For` line.

**What the rows show.**
- **A whole `Type` element is "Type mismatch",** as a whole `Type` field is.
- **A field reached through an indexed element has its index evaluated as an element counter's is:** once more per
  `Next` in p-code, and three times natively.
- **A Variant field or element takes no type character.** Any character on one is VB6's mismatch error.
- **A character that matches an element's type is accepted,** for an Integer element as for a Long one.

### Round seven: fixed-length String and object elements (2026-12-13, #6920, `/make`, native and p-code, SP6)

**The question.** After round six, two array element types were the only ones not yet asked about.

**The probe.** Round six's rig, with `FSa(1 To 3) As String * 4` and `Oa(1 To 3) As Class1` added to `T`. Before the
object row's loop, `Set p.Oa(1) = New Class1`. Every loop is inside `With p`.

| The loop | `/make`, native code and p-code |
|---|---|
| `For .FSa(1) = 1 To 3`, a fixed-length String element | Compile error: "Type mismatch" |
| `For .Oa(1) = 1 To 3`, an element of an array of a class | Compile error: "Type mismatch" |

Each compile error was on the `For` line.

**What the rows show.** These are "Type mismatch", as a fixed-length String field and an object field are in round
two. So every element type a `Type` can declare has now been asked about, in rounds four to seven.

### Round eight: a With-relative counter named on `Next` (2026-12-14, #6920, `/make`, native and p-code, SP6)

**The question.** Can a With-relative counter be named on its `Next`, as in `For .a = 1 To n … Next .a`, and what does
VB6 check about the name? The shape turned up in a real project, inside two nested `With` blocks on `Type` variables.

**The probe.** Round seven's rig, with `D As Double` added at the end of `T`. `Inner` is
`X As Long, I As Integer, D As Double, V As Variant`, and `p.In1` is one. `q As T` and `r As Inner` are locals where a
row names them. The body and the loop are as in the other rounds, with the name below on the `Next` in place of a bare
`Next`. Every loop is inside `With p`, and the nested row inside `With p` and then `With .In1`. Native code and p-code
built or refused the same projects and logged the same.

| The loop | The `Next` | `/make`, or what the loop did |
|---|---|---|
| `For .X = 1 To 3` | `Next .X` | runs as with a bare `Next`: 1, 2 and 3, ending at 4 |
| `For .X = 1 To 3`, inside `With .In1` | `Next .X` | the same |
| `For .In1.X = 1 To 3` | `Next .In1.X` | the same |
| `For .A(1) = 1 To 3` | `Next .A(1)` | the same |
| `For .X = 1 To 3` | `Next p.X` | the same |
| `For .X = 1 To 3` | `Next q.X`, another variable of the same `Type` | the same: `p.X` is stepped |
| `For .A(1) = 1 To 3` | `Next .A(2)` | the same: `.A(1)` is stepped, and `.A(2)` stays 0 |
| `For .A(1) = 1 To 3` | `Next .A(Ix())` | the same, and `Ix` is never called |
| `For .In1.X = 1 To 3` | `Next r.X`, `r As Inner` | the same: `p.In1.X` is stepped |
| `For .X = 1 To 3` | `Next .Vh`, another field | Compile error: "Invalid Next control variable reference" |
| `For .In1.X = 1 To 3` | `Next .X`, `T`'s `X` | the same compile error |
| `For .In1.X = 1 To 3` | `Next .In1` | the same compile error |
| `For .X = 1 To 3` | `Next r.X`, `r As Inner` | the same compile error |
| `For .D = 1 To 3` | `Next r.D`, `r As Inner` | the same compile error |

Each compile error was on the `Next` line.

**What the rows show.**
- **A With-relative counter can be named on its `Next`,** through any of these spellings.
- **VB6 never evaluates the name.** It steps the counter it started with, whatever index or variable the `Next` names,
  and an index there is never evaluated.
- **What it checks is the field.** One rule fits all fourteen rows: the `Next` is accepted when its last member is the
  same member of the same `Type` as the counter's, whatever the root variable, the path to it, or any index.
- **Four rows decide between the rules that fit the rest:**
  - `Next q.X` is accepted, so the root variable isn't compared;
  - `For .In1.X … Next .X` is refused, so the last name alone isn't enough;
  - `For .X … Next r.X` is refused, so the `Type` is compared, not only the name or the path;
  - `For .In1.X … Next r.X` is accepted, so the `Type` compared is the one that owns the member, not the root's.

**Not measured:** a name on `Next` after a counter whose `With` target is an object, or one that names a Variant.

### A bang member with an index (2026-12-14, #6965, `/make`, native and p-code, SP6)

**The question.** VB6 builds `!Text1.Top` inside `With` (#6604). A program in the corpus also writes `!Text1(0).Top`
inside `With p`, with `p As Form` and `Text1` a control array, and HexIDE refused the module as a syntax error.

**The probe.** `Form1` holds `Text1`, a control array of one TextBox, Index 0, with Top 120 and Text `t`. `Sub Main`
loads `Form1`, passes it to `Probe(p As <type>)`, which runs the row under `On Error GoTo` and logs, then unloads it.
`x` is a Variant. One project per row.

**Every row built, and gave the same answer in native code and p-code.**

| `p` declared | Row | Logged | vb6.exe |
|---|---|---|---|
| `As Form` | `TypeName(p!Text1)` | it | `Object` |
| `As Form` | `TypeName(p!Text1(0))` | it | `TextBox` |
| `As Form` | `With p` / `!Text1(0).Top = 300` / `End With` | `Form1.Text1(0).Top` | 300 |
| `As Form` | `With p` / `x = !Text1(0).Top` / `End With` | `x` and its type | 120, Single |
| `As Form` | `p!Text1(0).Top = 300` | `Form1.Text1(0).Top` | 300 |
| `As Form` | `x = p!Text1(0).Top` | `x` and its type | 120, Single |
| `As Form` | `With p` / `!Text1(0) = "a"` / `End With` | `Form1.Text1(0).Text` | `a` |
| `As Form1` | `With p` / `!Text1(0).Top = 300` / `End With` | `Form1.Text1(0).Top` | 300 |
| `As Form1` | `With p` / `x = !Text1(0).Top` / `End With` | `x` and its type | 120, Single |
| `As Form1` | `With p` / `!Text1(0) = "a"` / `End With` | `Form1.Text1(0).Text` | `a` |
| `As Object` | `With p` / `!Text1(0).Top = 300` / `End With` | `Form1.Text1(0).Top` | 300 |

**So `!Text1(0)` is the control array's element, inside `With` or after the object.** A member after it, or the
element's default member, reaches the TextBox. `!Text1` alone is the control array, whose `TypeName` is `Object`. The
parameter's type makes no difference: `Form`, the form's own class and `Object` alike.

### An array element as the counter, outside `With` (2026-12-22, #7884, `/make`, native and p-code, SP6)

**The question.** The rows above are all inside `With`. HexIDE has no rule for `For k(1) = 1 To 3` outside one. Does VB6
take it, what may `Next` name, and does the index behave as it does inside `With`?

**The probe.** Thirty projects, one shape each, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on
the Win10 guest's console on 2026-12-22 (hexide-int). `k` is `Dim k(2) As Integer` unless a row says otherwise. Each pass
logs the counter, and a loop would have been left after 20 passes. **The builds agreed on every row that has one column.**

| The loop | Passes | After it |
|---|---|---|
| `For k(1) = 1 To 3`, `Next k(1)` or a bare `Next` | 1, 2, 3 | `k` is 0 4 0 |
| the same with a module's `Long` array, a `ReDim`med array, a `ByRef` array parameter, a Variant array's element, `k%(1)`, or `k(1, 2)` of two dimensions | 1, 2, 3 | 4 |
| `Dim k(2) As Double`, `For k(1) = 1 To 2 Step 0.5` | 1, 1.5, 2 | 2.5 |
| `For k(1) = 1 To 3`, and the body adds 1 to `k(1)` | 1, 3 | `k` is 0 5 0 |
| `For k(i) = 1 To 3` with `i` 1, and the first pass sets `i` to 2. `Next k(i)` or bare | `k(i)` at the top of each: 1, 1, 2, 3 | `k` is 0 1 4 |
| `For k(1)`, closed by `Next k(2)`, by `Next k(j)` with `j` 1, or by `Next k(0 + 1)` | 1, 2, 3 | `k` is 0 4 0 |
| inside `With h`, `For k(1) = 1 To .N`, `h.N` 3 | 1, 2, 3 | `k` is 0 4 0 |
| a `Type`'s array field, `For c.K(1)`; an element's field, `For a(1).N`; an element's array field, `For a(1).K(2)`. The first two closed both ways | 1, 2, 3 | 4 |
| `For k(5) = 1 To 3` under `On Error GoTo` | none: error 9 | |
| the same under `On Error Resume Next` | one, with `Err` 9 | `Err` 9 |
| `For Each k(1) In c`, `k` an array of Variant and `c` a Collection of 7 and 8 | 7, 8 | |

| The loop | Native code | P-code |
|---|---|---|
| `For k(ZqF()) = 1 To 3`, `ZqF` counting its calls and returning 1. `Next k(ZqF())` or bare | 3 passes, 11 calls | 3 passes, 4 calls |

| The loop | Compile error |
|---|---|
| `For k(1)` closed by `Next m(1)`, another array | Invalid Next control variable reference, on the `Next` |
| `For k(0)` around `For k(1)` | For control variable already in use, on the inner `For` |
| `v = Array(0, 0, 0)`, `For v(1)` | Variable required - can't assign to this expression |
| `Dim k(2) As String` | Type mismatch |

**What the rows show.**
- **An element is a counter like any other,** and the index is evaluated as it is inside `With`: again at every `Next`,
  so a counter whose index moves follows it. P-code's 4 calls are one in the header and one at each `Next`.
- **`Next` checks only the array's name.** The index written after `Next` isn't compared with the header's, and it isn't
  evaluated either: p-code makes 4 calls whether `Next` repeats `ZqF()` or not (discriminating: evaluating it as well
  would make 7).
- **Two loops can't nest on one array,** even with different elements, though `Next k(1), k(0)` names both.

**Not measured:** a jagged array; a `Next` that names an element with too many or too few dimensions; a counter element
whose array the body `ReDim`s or erases.

### An array element in a `Next` list, and `Resume` at `Next` after the header failed (2026-12-23, #7884, `/make`, native and p-code, SP6)

**The question.** Does `Next k(1), i` close two loops, as `Next j, i` does? And when a `For k(i)` header has failed, what does `Resume` run after a fault at its `Next`?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-23 (hexide-int), one small program for each row. `k` and `m` are `Dim k(2) As Integer`.

| Loops, outer first, 1 to 2 each | Closed by | Passes, both builds |
|---|---|---|
| `i`, `k(1)` | `Next k(1), i` | 11 12 21 22 |
| `k(1)`, `i` | `Next i, k(1)` | 11 12 21 22 |
| `m(0)`, `k(1)` | `Next k(1), m(0)` | 11 12 21 22 |
| `i`, `k(1)` | `Next k(2), i` | 11 12 21 22 |

**The header fails** with `i = 5`, `On Error Resume Next` and `For k(i) = 1 To 3`, error 9. The body then sets `On Error GoTo fixit`:

| The rest | p-code | Native code |
|---|---|---|
| the handler sets `i = 1` and `k(1) = 10`, and `Resume` | body once, handler once, `k(1)` 11 | the same |
| the handler only sets `i = 1`, and `Resume` | body once, handler once, `k(1)` 1 | body 4 times, handler once, `k(1)` 4 |
| no handler, and the body sets `i = 1` | body once, `k(1)` 1, `Err` still 9 | body 4 times, `k(1)` 4, `Err` 9 |

- **`Resume` runs `Next` again, not the header:** the 10 was stepped to 11.
- **In p-code the failed loop's limit is 0,** so one step past it ends the loop. Native code had kept the 3.
- **`Dim z(2) As String` and `For z(5) = 1 To 3`** is the compile error "Type mismatch", bad index or not.

**A one-line `If` can end the list with its `Else`** (four programs, the same day). Native and p-code gave the same.

| Line | VB6 |
|---|---|
| `If True Then For i = 1 To 2: For k(1) = 1 To 2: Lg i & k(1): Next k(1), i Else: Lg "else"` | 11, 12, 21, 22 |
| the same with a plain `j` for `k(1)` | 11, 12, 21, 22 |
| the first with `If False`, and no colon after its `Else` | else |
| `If True Then For k(1) = 1 To 2: Lg k(1): Next k(1) Else: Lg "else"` | 1, 2 |

### Fixed-length Strings, objects, a Type, a call's array and a ParamArray as the counter (2026-12-25, #8374, `/make`, native and p-code, and IDE, SP6)

**The question.** #8374 lists the counters that are array elements and weren't measured above. Which does VB6 compile, and what do those do?

**The probe.** One project for each row: VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB. Each has
`For x = 1 To 3` over the counter given, and logs it on each pass. Three rows repeat ones above, and gave the same: an Integer element, a String element, and an element of a
Variant holding an array.

| The counter | VB6 |
|---|---|
| `Dim a(2) As String * 5`, `a(0)` | compile error, "Type mismatch" |
| a Type's `F As String * 5`, `a(0).F` | compile error, "Type mismatch" |
| `Dim a(2) As Object`, `a(0)` | compile error, "Type mismatch" |
| `Dim a(2) As K1`, a class, `a(0)` | compile error, "Type mismatch" |
| `Dim a(2) As T`, a Type, `a(0)` | compile error, "Type mismatch" |
| a Type's Integer field, `a(0).F`, and a Variant one | 1, 2, 3, then 4 |
| a Type's field with no `As`, written `F` with and without `DefInt A-Z`, `F(2)` with it, or `F%` | the Type itself doesn't compile: "Statement invalid inside Type block" |
| a class's `Public F` with no `As`, with and without `DefInt A-Z` in the class | compile error, "Variable required - can't assign to this expression" |
| `Dim a(2)` with no `As`, with and without `DefInt A-Z` | 1, 2, 3, then 4 |
| a class's public Integer, `a(0).N` with `a(2) As K1` | compile error, "Variable required - can't assign to this expression" |
| a class's public Variant holding an array, `k.V(0)` | the same |
| a Function that returns an Integer array, `G()(0)` | the same |
| a Function that returns a Variant holding an array, `G()(0)` | the same |
| an indexed Property Get and Let, `P(0)` | the same |
| `For a(0)`, closed by `Next b.x`, a Type's field | compile error on the `Next`, "Invalid Next control variable reference" |
| `For a(0)`, closed by `Next i`, a plain variable | the same |
| `For a(0)`, closed by `Next a`, the array's name alone | compiles: 1, 2, 3 |

- **What can't be a counter without an index can't be one with it.** (scope: the rows above)

**A ParamArray's element crashes p-code.** The program ends with no error to trap, and in VB6's IDE it takes the IDE with it:

| | Native code | p-code, and the IDE |
|---|---|---|
| `Sub Q(ParamArray p())`, `For p(0) = 1 To 3`, called `Q 7, 8` | 1, 2, 3, then 4, an Integer | the line before the `For` ran, then the program crashed |
| `For p(i)`, and `For p(1) = 1 To 1` | run | the same crash |
| called with an Integer variable, `Q i, 8` | 1, 2, 3, and the caller's `i` is 4 | the same crash |
| called with a String variable holding "x", under `On Error Resume Next` | one pass with "x", then error 92 at the `Next`. The String is still "x" | the same crash |
| `p(0) = 5`, with no loop | works | works |
| `Sub Q(p())`, an ordinary Variant array, `For p(0)` | 1, 2, 3 | 1, 2, 3 |

- **It's the ParamArray and not the Variant element** (discriminating: `Sub Q(p())`, an ordinary Variant array, `For p(0)`; rules out every Variant element passed in).
- **Windows recorded an application crash for each p-code EXE.** The IDE, given `/runexit`, ended with 0xC000041D, and the program's log stops at the same line.
- **This is a defect of VB6's, so the native column is what's meant.** Nothing can depend on the crash.

- **A field with no declared type can't be reached.** A Type's needs an `As`, and a class's can't be a counter at all. (scope: the rows above)

**Not measured:** a ParamArray element in `For Each`.

**In HexIDE,** by #8374, read on main on 2026-12-24: each of these stops the program as not implemented.
