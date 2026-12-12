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
