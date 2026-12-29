## What a class's default member gives, in 41 places (2026-12-28, #174, #4906, `/make`, native and p-code, SP6)

**The question.** Where an object stands for a value, VB6 asks its default member. What if that gives an object again, or Nothing, or an array, or if it's a Sub, a field, or a property that can only be written?

**The probe.** 14 classes, each held in a variable of its own class, `As Object` and in a Variant, in 41 statements: 1,722 rows. Each getter wrote down that it ran. Where VB6 wouldn't compile a row, that one was taken out and the rest built. The native build gave the same in every row it had (four of its twelve programs didn't build).

**How to read the tables:** `Get`, `Let`, `Sub`, `Fn` are the class's own calls, and `NumGet`, `NumLet` those of the object that it gives. `L5`, `S5` and `V…` is what a parameter `ByVal … As Long`, `As String` and `As Variant` got. `{Num}` is an object of class `Num`. *In italics* is a compile error.

### The rules that the tables show

- **An object that the default member gives is asked for its own default member, wherever a value is needed:** an operator, a condition, `Select Case`, a conversion, an index, a `For` limit, a typed variable or parameter, `Str$`, `Val`, `Left$`, `Len`. `o.V` alone does it as well.
- **A Variant takes the first object as it is.** `r = o`, `IIf(True, o, 1)` and `r = q` give the `Num`, not 5. `VarType` is 9, and `IsNumeric` and `IsNull` are False.
- **Held in a Variant, an operator asks only once.** `r = o + 1`, `o & ""`, `-o`, `Not o` and `Abs(o)` are error 13 there, and 6, "5", -5, -6 and 5 for the same object `As Object`. A comparison, a conversion, `Select Case` and `If` ask on in both.
- **`Format$(o)` is error 13** for an object that gives an object, however it's held.
- **In a variable of its own class** most of these don't compile: "Type mismatch". Three that do are odd: **`Not o` is -1** without the second call, `Abs(o)` is error 51, "Internal error", and **`-o` ends the program**.
- **If it gives Nothing,** it's error 91 or 13, **if the object has no default member,** 438 or 13. Which one depends on the place, and on whether a Variant holds it: `CLng(o)` is 91 and 438 in both, `l = o` with `l As Long` is 91 and 438 `As Object`, and 13 in a Variant.
- **`o = 3` with `As Object`** goes to the object's own Let. With a Variant it just replaces the object.
- **An index goes to the object that was given:** `r = o(1)` is error 451 where its default takes none. **An array that was given is indexed only through a variable of the class itself:** `r = o(1)` is 2 for `Array(1, 2, 3)` there, and error 451 `As Object` and in a Variant.
- **A Sub as the default member is called, and its value is Empty:** 0, "" or False. Operators on a Variant that holds it are error 450.
- **A default property without a Get** is error 450, and `VarType` 9, `IsNumeric` False and `IsNull` False don't ask it.

### The tables

#### `Nest`: `Get V() As Num`, a class with a default `Value`, 5

| | `As Nest` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | `Get` {Num} | `Get` {Num} | `Get` {Num} |
| `r = o + 1` | *type mismatch* | `Get NumGet` Integer 6 | `Get` error 13 |
| `r = o & ""` | *type mismatch* | `Get NumGet` String 5 | `Get` error 13 |
| `r = (o)` | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 | `Get` {Num} |
| `r = Format$(o)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = Abs(o)` | `Get` error 51 | `Get NumGet` Integer 5 | `Get` error 13 |
| `If o Then r = 1 Else r = 2` | `Get NumGet` Integer 1 | `Get NumGet` Integer 1 | `Get NumGet` Integer 1 |
| `Select Case o: Case 5: Case 7` | *type mismatch* | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 |
| `o = 3` | *invalid use of property* | `Get NumLet` Empty | Empty |
| `r = o(1)` | `Get NumGet` error 13 | `Get NumGet` error 451 | `Get NumGet` error 451 |
| `o(1) = 3` | `Get NumGet` error 13 | `Get NumGet` error 451 | `Get NumGet` error 451 |
| `r = o(1, 2)` | `Get NumGet` error 13 | `Get NumGet` error 451 | `Get NumGet` error 451 |
| `r = CLng(o)` | *type mismatch* | `Get NumGet` Long 5 | `Get NumGet` Long 5 |
| `r = CStr(o)` | *type mismatch* | `Get NumGet` String 5 | `Get NumGet` String 5 |
| `r = Not o` | `Get` Long -1 | `Get NumGet` Integer -6 | `Get` error 13 |
| `r = -o` | **the program ends** | `Get NumGet` Integer -5 | `Get` error 13 |
| `For i = 1 To o: r = i: Next` | *type mismatch* | `Get NumGet` Long 5 | `Get NumGet` Long 5 |
| `r = a(o)` | *type mismatch* | `Get NumGet` Long 0 | `Get NumGet` Long 0 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | *type mismatch* | `Get NumGet L5`  | `Get NumGet L5`  |
| `TakeV o` | `V{Nest}`  | `V{Nest}`  | `V{Nest}`  |
| `TakeS o` | *type mismatch* | `Get NumGet S5`  | `Get NumGet S5`  |
| `r = Len(o)` | *variable required* | `Get NumGet` Long 1 | `Get NumGet` Long 1 |
| `r = IsNumeric(o)` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `r = VarType(o)` | `Get` Long 9 | `Get` Long 9 | `Get` Long 9 |
| `r = o = 5` | *type mismatch* | `Get NumGet` Boolean True | `Get NumGet` Boolean True |
| `r = IsNull(o)` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `Dim l As Long: l = o: r = l` | *type mismatch* | `Get NumGet` Long 5 | `Get NumGet` Long 5 |
| `Dim s As String: s = o: r = s` | *type mismatch* | `Get NumGet` String 5 | `Get NumGet` String 5 |
| `Dim v As Variant: v = o: r = v` | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 |
| `Set q = o` | `Get` {Num} | `Get` {Num} | `Get` {Num} |
| `r = o.V` | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 |
| `r = IIf(True, o, 1)` | `Get` {Num} | `Get` {Num} | `Get` {Num} |
| `r = Str$(o)` | `Get NumGet` String  5 | `Get NumGet` String  5 | `Get NumGet` String  5 |
| `r = Val(o)` | *type mismatch* | `Get NumGet` Double 5 | `Get NumGet` Double 5 |
| `r = Left$(o, 1)` | *type mismatch* | `Get NumGet` String 5 | `Get NumGet` String 5 |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 |
| `With o: .V` | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 |
| `Dim b As Boolean: b = o: r = b` | *type mismatch* | `Get NumGet` Boolean True | `Get NumGet` Boolean True |

#### `NestO`: `Get V() As Object`, the same object

| | `As NestO` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | `Get` {Num} | `Get` {Num} | `Get` {Num} |
| `r = o + 1` | *type mismatch* | `Get NumGet` Integer 6 | `Get` error 13 |
| `r = o & ""` | *type mismatch* | `Get NumGet` String 5 | `Get` error 13 |
| `r = (o)` | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 | `Get` {Num} |
| `r = Format$(o)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = Abs(o)` | `Get` error 51 | `Get NumGet` Integer 5 | `Get` error 13 |
| `If o Then r = 1 Else r = 2` | `Get NumGet` Integer 1 | `Get NumGet` Integer 1 | `Get NumGet` Integer 1 |
| `Select Case o: Case 5: Case 7` | *type mismatch* | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 |
| `o = 3` | *invalid use of property* | `Get NumLet` Empty | Empty |
| `r = o(1)` | `Get NumGet` error 451 | `Get NumGet` error 451 | `Get NumGet` error 451 |
| `o(1) = 3` | `Get NumGet` error 451 | `Get NumGet` error 451 | `Get NumGet` error 451 |
| `r = o(1, 2)` | `Get NumGet` error 451 | `Get NumGet` error 451 | `Get NumGet` error 451 |
| `r = CLng(o)` | *type mismatch* | `Get NumGet` Long 5 | `Get NumGet` Long 5 |
| `r = CStr(o)` | *type mismatch* | `Get NumGet` String 5 | `Get NumGet` String 5 |
| `r = Not o` | `Get` Long -1 | `Get NumGet` Integer -6 | `Get` error 13 |
| `r = -o` | **the program ends** | `Get NumGet` Integer -5 | `Get` error 13 |
| `For i = 1 To o: r = i: Next` | *type mismatch* | `Get NumGet` Long 5 | `Get NumGet` Long 5 |
| `r = a(o)` | *type mismatch* | `Get NumGet` Long 0 | `Get NumGet` Long 0 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | *type mismatch* | `Get NumGet L5`  | `Get NumGet L5`  |
| `TakeV o` | `V{NestO}`  | `V{NestO}`  | `V{NestO}`  |
| `TakeS o` | *type mismatch* | `Get NumGet S5`  | `Get NumGet S5`  |
| `r = Len(o)` | *variable required* | `Get NumGet` Long 1 | `Get NumGet` Long 1 |
| `r = IsNumeric(o)` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `r = VarType(o)` | `Get` Long 9 | `Get` Long 9 | `Get` Long 9 |
| `r = o = 5` | *type mismatch* | `Get NumGet` Boolean True | `Get NumGet` Boolean True |
| `r = IsNull(o)` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `Dim l As Long: l = o: r = l` | *type mismatch* | `Get NumGet` Long 5 | `Get NumGet` Long 5 |
| `Dim s As String: s = o: r = s` | *type mismatch* | `Get NumGet` String 5 | `Get NumGet` String 5 |
| `Dim v As Variant: v = o: r = v` | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 |
| `Set q = o` | `Get` {Num} | `Get` {Num} | `Get` {Num} |
| `r = o.V` | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 |
| `r = IIf(True, o, 1)` | `Get` {Num} | `Get` {Num} | `Get` {Num} |
| `r = Str$(o)` | `Get NumGet` String  5 | `Get NumGet` String  5 | `Get NumGet` String  5 |
| `r = Val(o)` | *type mismatch* | `Get NumGet` Double 5 | `Get NumGet` Double 5 |
| `r = Left$(o, 1)` | *type mismatch* | `Get NumGet` String 5 | `Get NumGet` String 5 |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 |
| `With o: .V` | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 | `Get NumGet` Integer 5 |
| `Dim b As Boolean: b = o: r = b` | *type mismatch* | `Get NumGet` Boolean True | `Get NumGet` Boolean True |

#### `NestPlain`: `Get V() As Object`, an object without a default member

| | `As NestPlain` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | `Get` {Plain} | `Get` {Plain} | `Get` {Plain} |
| `r = o + 1` | *type mismatch* | `Get` error 438 | `Get` error 13 |
| `r = o & ""` | *type mismatch* | `Get` error 438 | `Get` error 13 |
| `r = (o)` | `Get` error 438 | `Get` error 438 | `Get` {Plain} |
| `r = Format$(o)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = Abs(o)` | `Get` error 51 | `Get` error 438 | `Get` error 13 |
| `If o Then r = 1 Else r = 2` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `Select Case o: Case 5: Case 7` | *type mismatch* | `Get` error 438 | `Get` error 438 |
| `o = 3` | *invalid use of property* | `Get` error 438 | Empty |
| `r = o(1)` | `Get` error 438 | `Get` error 438 | `Get` error 438 |
| `o(1) = 3` | `Get` error 438 | `Get Get` error 438 | `Get` error 438 |
| `r = o(1, 2)` | `Get` error 438 | `Get` error 438 | `Get` error 438 |
| `r = CLng(o)` | *type mismatch* | `Get` error 438 | `Get` error 438 |
| `r = CStr(o)` | *type mismatch* | `Get` error 438 | `Get` error 438 |
| `r = Not o` | `Get` Long -1 | `Get` error 438 | `Get` error 13 |
| `r = -o` | **the program ends** | `Get` error 438 | `Get` error 13 |
| `For i = 1 To o: r = i: Next` | *type mismatch* | `Get` error 438 | `Get` error 13 |
| `r = a(o)` | *type mismatch* | `Get` error 438 | `Get` error 13 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | *type mismatch* | `Get` error 438 | `Get` error 13 |
| `TakeV o` | `V{NestPlain}`  | `V{NestPlain}`  | `V{NestPlain}`  |
| `TakeS o` | *type mismatch* | `Get` error 438 | `Get` error 13 |
| `r = Len(o)` | *variable required* | `Get` error 438 | `Get` error 13 |
| `r = IsNumeric(o)` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `r = VarType(o)` | `Get` Long 9 | `Get` Long 9 | `Get` Long 9 |
| `r = o = 5` | *type mismatch* | `Get` error 438 | `Get` error 438 |
| `r = IsNull(o)` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `Dim l As Long: l = o: r = l` | *type mismatch* | `Get` error 438 | `Get` error 13 |
| `Dim s As String: s = o: r = s` | *type mismatch* | `Get` error 438 | `Get` error 13 |
| `Dim v As Variant: v = o: r = v` | `Get` error 438 | `Get` error 438 | `Get` error 438 |
| `Set q = o` | `Get` {Plain} | `Get` {Plain} | `Get` {Plain} |
| `r = o.V` | `Get` error 438 | `Get` error 438 | `Get` error 438 |
| `r = IIf(True, o, 1)` | `Get` {Plain} | `Get` {Plain} | `Get` {Plain} |
| `r = Str$(o)` | `Get` error 438 | `Get` error 438 | `Get` error 438 |
| `r = Val(o)` | *type mismatch* | `Get` error 438 | `Get` error 13 |
| `r = Left$(o, 1)` | *type mismatch* | `Get` error 438 | `Get` error 13 |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | `Get` error 438 | `Get` error 438 | `Get` error 438 |
| `With o: .V` | `Get` error 438 | `Get` error 438 | `Get` error 438 |
| `Dim b As Boolean: b = o: r = b` | *type mismatch* | `Get` error 438 | `Get` error 13 |

#### `GivesNothing`: `Get V() As Object` that gives Nothing

| | `As GivesNothing` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | `Get` Nothing | `Get` Nothing | `Get` Nothing |
| `r = o + 1` | *type mismatch* | `Get` error 13 | `Get` error 13 |
| `r = o & ""` | *type mismatch* | `Get` error 13 | `Get` error 13 |
| `r = (o)` | `Get` error 91 | `Get` error 91 | `Get` Nothing |
| `r = Format$(o)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = Abs(o)` | `Get` error 51 | `Get` error 13 | `Get` error 13 |
| `If o Then r = 1 Else r = 2` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `Select Case o: Case 5: Case 7` | *type mismatch* | `Get` error 91 | `Get` error 91 |
| `o = 3` | *invalid use of property* | `Get` error 438 | Empty |
| `r = o(1)` | `Get` error 91 | `Get` error 438 | `Get` error 438 |
| `o(1) = 3` | `Get` error 91 | `Get Get` error 438 | `Get` error 438 |
| `r = o(1, 2)` | `Get` error 91 | `Get` error 438 | `Get` error 438 |
| `r = CLng(o)` | *type mismatch* | `Get` error 91 | `Get` error 91 |
| `r = CStr(o)` | *type mismatch* | `Get` error 91 | `Get` error 91 |
| `r = Not o` | `Get` Long -1 | `Get` error 13 | `Get` error 13 |
| `r = -o` | **the program ends** | `Get` error 13 | `Get` error 13 |
| `For i = 1 To o: r = i: Next` | *type mismatch* | `Get` error 91 | `Get` error 13 |
| `r = a(o)` | *type mismatch* | `Get` error 91 | `Get` error 13 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | *type mismatch* | `Get` error 91 | `Get` error 13 |
| `TakeV o` | `V{GivesNothing}`  | `V{GivesNothing}`  | `V{GivesNothing}`  |
| `TakeS o` | *type mismatch* | `Get` error 91 | `Get` error 13 |
| `r = Len(o)` | *variable required* | `Get` error 91 | `Get` error 13 |
| `r = IsNumeric(o)` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `r = VarType(o)` | `Get` Long 9 | `Get` Long 9 | `Get` Long 9 |
| `r = o = 5` | *type mismatch* | `Get` error 91 | `Get` error 91 |
| `r = IsNull(o)` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `Dim l As Long: l = o: r = l` | *type mismatch* | `Get` error 91 | `Get` error 13 |
| `Dim s As String: s = o: r = s` | *type mismatch* | `Get` error 91 | `Get` error 13 |
| `Dim v As Variant: v = o: r = v` | `Get` error 91 | `Get` error 91 | `Get` error 91 |
| `Set q = o` | `Get` Nothing | `Get` Nothing | `Get` Nothing |
| `r = o.V` | `Get` error 91 | `Get` error 91 | `Get` error 91 |
| `r = IIf(True, o, 1)` | `Get` Nothing | `Get` Nothing | `Get` Nothing |
| `r = Str$(o)` | `Get` error 91 | `Get` error 91 | `Get` error 91 |
| `r = Val(o)` | *type mismatch* | `Get` error 91 | `Get` error 13 |
| `r = Left$(o, 1)` | *type mismatch* | `Get` error 91 | `Get` error 13 |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | `Get` error 91 | `Get` error 91 | `Get` error 91 |
| `With o: .V` | `Get` error 91 | `Get` error 91 | `Get` error 91 |
| `Dim b As Boolean: b = o: r = b` | *type mismatch* | `Get` error 91 | `Get` error 13 |

#### `FldO`: `Public V As Object`, a field that holds a `Num`

| | `As FldO` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | {Num} | {Num} | {Num} |
| `r = o + 1` | *type mismatch* | `NumGet` Integer 6 | error 13 |
| `r = o & ""` | *type mismatch* | `NumGet` String 5 | error 13 |
| `r = (o)` | `NumGet` Integer 5 | `NumGet` Integer 5 | {Num} |
| `r = Format$(o)` | error 13 | error 13 | error 13 |
| `r = Abs(o)` | error 51 | `NumGet` Integer 5 | error 13 |
| `If o Then r = 1 Else r = 2` | `NumGet` Integer 1 | `NumGet` Integer 1 | `NumGet` Integer 1 |
| `Select Case o: Case 5: Case 7` | *type mismatch* | `NumGet` Integer 5 | `NumGet` Integer 5 |
| `o = 3` | `NumLet` Empty | `NumLet` Empty | Empty |
| `r = o(1)` | `NumGet` error 451 | `NumGet` error 451 | `NumGet` error 451 |
| `o(1) = 3` | `NumGet` error 451 | `NumGet` error 451 | `NumGet` error 451 |
| `r = o(1, 2)` | `NumGet` error 451 | `NumGet` error 451 | `NumGet` error 451 |
| `r = CLng(o)` | *type mismatch* | `NumGet` Long 5 | `NumGet` Long 5 |
| `r = CStr(o)` | *type mismatch* | `NumGet` String 5 | `NumGet` String 5 |
| `r = Not o` | Long -1 | `NumGet` Integer -6 | error 13 |
| `r = -o` | **the program ends** | `NumGet` Integer -5 | error 13 |
| `For i = 1 To o: r = i: Next` | *type mismatch* | `NumGet` Long 5 | `NumGet` Long 5 |
| `r = a(o)` | *type mismatch* | `NumGet` Long 0 | `NumGet` Long 0 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | *type mismatch* | `NumGet L5`  | `NumGet L5`  |
| `TakeV o` | `V{FldO}`  | `V{FldO}`  | `V{FldO}`  |
| `TakeS o` | *type mismatch* | `NumGet S5`  | `NumGet S5`  |
| `r = Len(o)` | *variable required* | `NumGet` Long 1 | `NumGet` Long 1 |
| `r = IsNumeric(o)` | Boolean False | Boolean False | Boolean False |
| `r = VarType(o)` | Long 9 | Long 9 | Long 9 |
| `r = o = 5` | *type mismatch* | `NumGet` Boolean True | `NumGet` Boolean True |
| `r = IsNull(o)` | Boolean False | Boolean False | Boolean False |
| `Dim l As Long: l = o: r = l` | *type mismatch* | `NumGet` Long 5 | `NumGet` Long 5 |
| `Dim s As String: s = o: r = s` | *type mismatch* | `NumGet` String 5 | `NumGet` String 5 |
| `Dim v As Variant: v = o: r = v` | `NumGet` Integer 5 | `NumGet` Integer 5 | `NumGet` Integer 5 |
| `Set q = o` | {Num} | {Num} | {Num} |
| `r = o.V` | `NumGet` Integer 5 | `NumGet` Integer 5 | `NumGet` Integer 5 |
| `r = IIf(True, o, 1)` | {Num} | {Num} | {Num} |
| `r = Str$(o)` | `NumGet` String  5 | `NumGet` String  5 | `NumGet` String  5 |
| `r = Val(o)` | *type mismatch* | `NumGet` Double 5 | `NumGet` Double 5 |
| `r = Left$(o, 1)` | *type mismatch* | `NumGet` String 5 | `NumGet` String 5 |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | `NumGet` Integer 5 | `NumGet` Integer 5 | `NumGet` Integer 5 |
| `With o: .V` | `NumGet` Integer 5 | `NumGet` Integer 5 | `NumGet` Integer 5 |
| `Dim b As Boolean: b = o: r = b` | *type mismatch* | `NumGet` Boolean True | `NumGet` Boolean True |

#### `SubDef`: a `Sub`

| | `As SubDef` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | `Sub` Empty | `Sub` Empty | `Sub` Empty |
| `r = o + 1` | *expected Function or variable* | `Sub` Integer 1 | error 450 |
| `r = o & ""` | *expected Function or variable* | `Sub` String | error 450 |
| `r = (o)` | *expected Function or variable* | `Sub` Empty | `Sub` Empty |
| `r = Format$(o)` | error 450 | error 450 | error 450 |
| `r = Abs(o)` | *expected Function or variable* | `Sub` Integer 0 | error 450 |
| `If o Then r = 1 Else r = 2` | `Sub` Integer 2 | `Sub` Integer 2 | `Sub` Integer 2 |
| `Select Case o: Case 5: Case 7` | *expected Function or variable* | `Sub` Integer 0 | `Sub` Integer 0 |
| `o = 3` | *expected Function or variable* | error 450 | Empty |
| `r = o(1)` | *expected Function or variable* | `Sub` Empty | `Sub` Empty |
| `o(1) = 3` | *expected Function or variable* | `Sub` error 451 | error 450 |
| `r = o(1, 2)` | *Wrong number of arguments or invalid property assignment* | error 450 | error 450 |
| `r = CLng(o)` | *expected Function or variable* | `Sub` Long 0 | `Sub` Long 0 |
| `r = CStr(o)` | *expected Function or variable* | `Sub` String | `Sub` String |
| `r = Not o` | *expected Function or variable* | `Sub` Integer -1 | error 450 |
| `r = -o` | *expected Function or variable* | `Sub` Integer 0 | error 450 |
| `For i = 1 To o: r = i: Next` | *expected Function or variable* | `Sub` Empty | `Sub` Empty |
| `r = a(o)` | *expected Function or variable* | `Sub` Long 0 | `Sub` Long 0 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | *expected Function or variable* | `Sub L0`  | `Sub L0`  |
| `TakeV o` | `V{SubDef}`  | `V{SubDef}`  | `V{SubDef}`  |
| `TakeS o` | *expected Function or variable* | `Sub S`  | `Sub S`  |
| `r = Len(o)` | *expected Function or variable* | `Sub` Long 0 | `Sub` Long 0 |
| `r = IsNumeric(o)` | `Sub` Boolean True | `Sub` Boolean True | `Sub` Boolean True |
| `r = VarType(o)` | `Sub` Long 0 | `Sub` Long 0 | `Sub` Long 0 |
| `r = o = 5` | *expected Function or variable* | `Sub` Boolean False | `Sub` Boolean False |
| `r = IsNull(o)` | `Sub` Boolean False | `Sub` Boolean False | `Sub` Boolean False |
| `Dim l As Long: l = o: r = l` | *expected Function or variable* | `Sub` Long 0 | `Sub` Long 0 |
| `Dim s As String: s = o: r = s` | *expected Function or variable* | `Sub` String | `Sub` String |
| `Dim v As Variant: v = o: r = v` | `Sub` Empty | `Sub` Empty | `Sub` Empty |
| `Set q = o` | `Sub` Empty | `Sub` Empty | `Sub` Empty |
| `r = o.V` | *no such member* | error 438 | error 438 |
| `r = IIf(True, o, 1)` | `Sub` Empty | `Sub` Empty | `Sub` Empty |
| `r = Str$(o)` | `Sub` String  0 | `Sub` String  0 | `Sub` String  0 |
| `r = Val(o)` | *expected Function or variable* | `Sub` Double 0 | `Sub` Double 0 |
| `r = Left$(o, 1)` | *expected Function or variable* | `Sub` String | `Sub` String |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | error 438 | error 438 | error 438 |
| `With o: .V` | *no such member* | error 438 | error 438 |
| `Dim b As Boolean: b = o: r = b` | *expected Function or variable* | `Sub` Boolean False | `Sub` Boolean False |

#### `FnDef`: a `Function` with an Optional argument, 7

| | `As FnDef` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `r = o + 1` | `Fn` Long 8 | `Fn` Long 8 | error 450 |
| `r = o & ""` | `Fn` String 7 | `Fn` String 7 | error 450 |
| `r = (o)` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `r = Format$(o)` | error 450 | error 450 | error 450 |
| `r = Abs(o)` | `Fn` Long 7 | `Fn` Long 7 | error 450 |
| `If o Then r = 1 Else r = 2` | `Fn` Integer 1 | `Fn` Integer 1 | `Fn` Integer 1 |
| `Select Case o: Case 5: Case 7` | `Fn` Integer 7 | `Fn` Integer 7 | `Fn` Integer 7 |
| `o = 3` | *Function call on left-hand side of assignment must return Variant or Object* | error 450 | Empty |
| `r = o(1)` | `Fn` Long 8 | `Fn` Long 8 | `Fn` Long 8 |
| `o(1) = 3` | *Function call on left-hand side of assignment must return Variant or Object* | `Fn` error 451 | error 450 |
| `r = o(1, 2)` | *Wrong number of arguments or invalid property assignment* | error 450 | error 450 |
| `r = CLng(o)` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `r = CStr(o)` | `Fn` String 7 | `Fn` String 7 | `Fn` String 7 |
| `r = Not o` | `Fn` Long -8 | `Fn` Long -8 | error 450 |
| `r = -o` | `Fn` Long -7 | `Fn` Long -7 | error 450 |
| `For i = 1 To o: r = i: Next` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `r = a(o)` | `Fn` Long 0 | `Fn` Long 0 | `Fn` Long 0 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | `Fn L7`  | `Fn L7`  | `Fn L7`  |
| `TakeV o` | `V{FnDef}`  | `V{FnDef}`  | `V{FnDef}`  |
| `TakeS o` | `Fn S7`  | `Fn S7`  | `Fn S7`  |
| `r = Len(o)` | *variable required* | `Fn` Long 1 | `Fn` Long 1 |
| `r = IsNumeric(o)` | `Fn` Boolean True | `Fn` Boolean True | `Fn` Boolean True |
| `r = VarType(o)` | `Fn` Long 3 | `Fn` Long 3 | `Fn` Long 3 |
| `r = o = 5` | `Fn` Boolean False | `Fn` Boolean False | `Fn` Boolean False |
| `r = IsNull(o)` | `Fn` Boolean False | `Fn` Boolean False | `Fn` Boolean False |
| `Dim l As Long: l = o: r = l` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `Dim s As String: s = o: r = s` | `Fn` String 7 | `Fn` String 7 | `Fn` String 7 |
| `Dim v As Variant: v = o: r = v` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `Set q = o` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `r = o.V` | *no such member* | error 438 | error 438 |
| `r = IIf(True, o, 1)` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `r = Str$(o)` | `Fn` String  7 | `Fn` String  7 | `Fn` String  7 |
| `r = Val(o)` | `Fn` Double 7 | `Fn` Double 7 | `Fn` Double 7 |
| `r = Left$(o, 1)` | `Fn` String 7 | `Fn` String 7 | `Fn` String 7 |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | error 438 | error 438 | error 438 |
| `With o: .V` | *no such member* | error 438 | error 438 |
| `Dim b As Boolean: b = o: r = b` | `Fn` Boolean True | `Fn` Boolean True | `Fn` Boolean True |

#### `FnNone`: a `Function` without arguments, 7

| | `As FnNone` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `r = o + 1` | `Fn` Long 8 | `Fn` Long 8 | error 450 |
| `r = o & ""` | `Fn` String 7 | `Fn` String 7 | error 450 |
| `r = (o)` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `r = Format$(o)` | error 450 | error 450 | error 450 |
| `r = Abs(o)` | `Fn` Long 7 | `Fn` Long 7 | error 450 |
| `If o Then r = 1 Else r = 2` | `Fn` Integer 1 | `Fn` Integer 1 | `Fn` Integer 1 |
| `Select Case o: Case 5: Case 7` | `Fn` Integer 7 | `Fn` Integer 7 | `Fn` Integer 7 |
| `o = 3` | *Function call on left-hand side of assignment must return Variant or Object* | error 450 | Empty |
| `r = o(1)` | *Wrong number of arguments or invalid property assignment* | `Fn` error 451 | `Fn` error 451 |
| `o(1) = 3` | *Function call on left-hand side of assignment must return Variant or Object* | `Fn` error 451 | error 450 |
| `r = o(1, 2)` | *Wrong number of arguments or invalid property assignment* | `Fn` error 451 | `Fn` error 451 |
| `r = CLng(o)` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `r = CStr(o)` | `Fn` String 7 | `Fn` String 7 | `Fn` String 7 |
| `r = Not o` | `Fn` Long -8 | `Fn` Long -8 | error 450 |
| `r = -o` | `Fn` Long -7 | `Fn` Long -7 | error 450 |
| `For i = 1 To o: r = i: Next` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `r = a(o)` | `Fn` Long 0 | `Fn` Long 0 | `Fn` Long 0 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | `Fn L7`  | `Fn L7`  | `Fn L7`  |
| `TakeV o` | `V{FnNone}`  | `V{FnNone}`  | `V{FnNone}`  |
| `TakeS o` | `Fn S7`  | `Fn S7`  | `Fn S7`  |
| `r = Len(o)` | *variable required* | `Fn` Long 1 | `Fn` Long 1 |
| `r = IsNumeric(o)` | `Fn` Boolean True | `Fn` Boolean True | `Fn` Boolean True |
| `r = VarType(o)` | `Fn` Long 3 | `Fn` Long 3 | `Fn` Long 3 |
| `r = o = 5` | `Fn` Boolean False | `Fn` Boolean False | `Fn` Boolean False |
| `r = IsNull(o)` | `Fn` Boolean False | `Fn` Boolean False | `Fn` Boolean False |
| `Dim l As Long: l = o: r = l` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `Dim s As String: s = o: r = s` | `Fn` String 7 | `Fn` String 7 | `Fn` String 7 |
| `Dim v As Variant: v = o: r = v` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `Set q = o` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `r = o.V` | *no such member* | error 438 | error 438 |
| `r = IIf(True, o, 1)` | `Fn` Long 7 | `Fn` Long 7 | `Fn` Long 7 |
| `r = Str$(o)` | `Fn` String  7 | `Fn` String  7 | `Fn` String  7 |
| `r = Val(o)` | `Fn` Double 7 | `Fn` Double 7 | `Fn` Double 7 |
| `r = Left$(o, 1)` | `Fn` String 7 | `Fn` String 7 | `Fn` String 7 |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | error 438 | error 438 | error 438 |
| `With o: .V` | *no such member* | error 438 | error 438 |
| `Dim b As Boolean: b = o: r = b` | `Fn` Boolean True | `Fn` Boolean True | `Fn` Boolean True |

#### `GetOnly`: `Get V() As Variant`, 4, and no Let

| | `As GetOnly` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | `Get` Integer 4 | `Get` Integer 4 | `Get` Integer 4 |
| `r = o + 1` | `Get` Integer 5 | `Get` Integer 5 | `Get` Integer 5 |
| `r = o & ""` | `Get` String 4 | `Get` String 4 | `Get` String 4 |
| `r = (o)` | `Get` Integer 4 | `Get` Integer 4 | `Get` Integer 4 |
| `r = Format$(o)` | `Get` String 4 | `Get` String 4 | `Get` String 4 |
| `r = Abs(o)` | `Get` Integer 4 | `Get` Integer 4 | `Get` Integer 4 |
| `If o Then r = 1 Else r = 2` | `Get` Integer 1 | `Get` Integer 1 | `Get` Integer 1 |
| `Select Case o: Case 5: Case 7` | `Get` Integer 0 | `Get` Integer 0 | `Get` Integer 0 |
| `o = 3` | *invalid use of property* | `Get` error 451 | Empty |
| `r = o(1)` | `Get` error 13 | `Get` error 451 | `Get` error 451 |
| `o(1) = 3` | `Get` error 13 | `Get` error 451 | `Get` error 451 |
| `r = o(1, 2)` | `Get` error 13 | `Get` error 451 | `Get` error 451 |
| `r = CLng(o)` | `Get` Long 4 | `Get` Long 4 | `Get` Long 4 |
| `r = CStr(o)` | `Get` String 4 | `Get` String 4 | `Get` String 4 |
| `r = Not o` | `Get` Integer -5 | `Get` Integer -5 | `Get` Integer -5 |
| `r = -o` | `Get` Integer -4 | `Get` Integer -4 | `Get` Integer -4 |
| `For i = 1 To o: r = i: Next` | `Get` Long 4 | `Get` Long 4 | `Get` Long 4 |
| `r = a(o)` | `Get` Long 0 | `Get` Long 0 | `Get` Long 0 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | `Get L4`  | `Get L4`  | `Get L4`  |
| `TakeV o` | `V{GetOnly}`  | `V{GetOnly}`  | `V{GetOnly}`  |
| `TakeS o` | `Get S4`  | `Get S4`  | `Get S4`  |
| `r = Len(o)` | `Get` Long 1 | `Get` Long 1 | `Get` Long 1 |
| `r = IsNumeric(o)` | `Get` Boolean True | `Get` Boolean True | `Get` Boolean True |
| `r = VarType(o)` | `Get` Long 2 | `Get` Long 2 | `Get` Long 2 |
| `r = o = 5` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `r = IsNull(o)` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `Dim l As Long: l = o: r = l` | `Get` Long 4 | `Get` Long 4 | `Get` Long 4 |
| `Dim s As String: s = o: r = s` | `Get` String 4 | `Get` String 4 | `Get` String 4 |
| `Dim v As Variant: v = o: r = v` | `Get` Integer 4 | `Get` Integer 4 | `Get` Integer 4 |
| `Set q = o` | `Get` Integer 4 | `Get` Integer 4 | `Get` Integer 4 |
| `r = o.V` | `Get` Integer 4 | `Get` Integer 4 | `Get` Integer 4 |
| `r = IIf(True, o, 1)` | `Get` Integer 4 | `Get` Integer 4 | `Get` Integer 4 |
| `r = Str$(o)` | `Get` String  4 | `Get` String  4 | `Get` String  4 |
| `r = Val(o)` | `Get` Double 4 | `Get` Double 4 | `Get` Double 4 |
| `r = Left$(o, 1)` | `Get` String 4 | `Get` String 4 | `Get` String 4 |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | `Get` Integer 4 | `Get` Integer 4 | `Get` Integer 4 |
| `With o: .V` | `Get` Integer 4 | `Get` Integer 4 | `Get` Integer 4 |
| `Dim b As Boolean: b = o: r = b` | `Get` Boolean True | `Get` Boolean True | `Get` Boolean True |

#### `Hollow`: `Get V() As Variant` that sets nothing

| | `As Hollow` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | `Get` Empty | `Get` Empty | `Get` Empty |
| `r = o + 1` | `Get` Integer 1 | `Get` Integer 1 | `Get` Integer 1 |
| `r = o & ""` | `Get` String | `Get` String | `Get` String |
| `r = (o)` | `Get` Empty | `Get` Empty | `Get` Empty |
| `r = Format$(o)` | `Get` String | `Get` String | `Get` String |
| `r = Abs(o)` | `Get` Integer 0 | `Get` Integer 0 | `Get` Integer 0 |
| `If o Then r = 1 Else r = 2` | `Get` Integer 2 | `Get` Integer 2 | `Get` Integer 2 |
| `Select Case o: Case 5: Case 7` | `Get` Integer 0 | `Get` Integer 0 | `Get` Integer 0 |
| `o = 3` | *invalid use of property* | `Get` error 451 | Empty |
| `r = o(1)` | `Get` error 13 | `Get` error 451 | `Get` error 451 |
| `o(1) = 3` | `Get` error 13 | `Get` error 451 | `Get` error 451 |
| `r = o(1, 2)` | `Get` error 13 | `Get` error 451 | `Get` error 451 |
| `r = CLng(o)` | `Get` Long 0 | `Get` Long 0 | `Get` Long 0 |
| `r = CStr(o)` | `Get` String | `Get` String | `Get` String |
| `r = Not o` | `Get` Integer -1 | `Get` Integer -1 | `Get` Integer -1 |
| `r = -o` | `Get` Integer 0 | `Get` Integer 0 | `Get` Integer 0 |
| `For i = 1 To o: r = i: Next` | `Get` Empty | `Get` Empty | `Get` Empty |
| `r = a(o)` | `Get` Long 0 | `Get` Long 0 | `Get` Long 0 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | `Get L0`  | `Get L0`  | `Get L0`  |
| `TakeV o` | `V{Hollow}`  | `V{Hollow}`  | `V{Hollow}`  |
| `TakeS o` | `Get S`  | `Get S`  | `Get S`  |
| `r = Len(o)` | `Get` Long 0 | `Get` Long 0 | `Get` Long 0 |
| `r = IsNumeric(o)` | `Get` Boolean True | `Get` Boolean True | `Get` Boolean True |
| `r = VarType(o)` | `Get` Long 0 | `Get` Long 0 | `Get` Long 0 |
| `r = o = 5` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `r = IsNull(o)` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `Dim l As Long: l = o: r = l` | `Get` Long 0 | `Get` Long 0 | `Get` Long 0 |
| `Dim s As String: s = o: r = s` | `Get` String | `Get` String | `Get` String |
| `Dim v As Variant: v = o: r = v` | `Get` Empty | `Get` Empty | `Get` Empty |
| `Set q = o` | `Get` Empty | `Get` Empty | `Get` Empty |
| `r = o.V` | `Get` Empty | `Get` Empty | `Get` Empty |
| `r = IIf(True, o, 1)` | `Get` Empty | `Get` Empty | `Get` Empty |
| `r = Str$(o)` | `Get` String  0 | `Get` String  0 | `Get` String  0 |
| `r = Val(o)` | `Get` Double 0 | `Get` Double 0 | `Get` Double 0 |
| `r = Left$(o, 1)` | `Get` String | `Get` String | `Get` String |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | `Get` Empty | `Get` Empty | `Get` Empty |
| `With o: .V` | `Get` Empty | `Get` Empty | `Get` Empty |
| `Dim b As Boolean: b = o: r = b` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |

#### `Arr`: `Get V() As Variant` that gives `Array(1, 2, 3)`

| | `As Arr` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | `Get` Variant()[0..2] | `Get` Variant()[0..2] | `Get` Variant()[0..2] |
| `r = o + 1` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = o & ""` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = (o)` | `Get` Variant()[0..2] | `Get` Variant()[0..2] | `Get` Variant()[0..2] |
| `r = Format$(o)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = Abs(o)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `If o Then r = 1 Else r = 2` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `Select Case o: Case 5: Case 7` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `o = 3` | *invalid use of property* | `Get` error 451 | Empty |
| `r = o(1)` | `Get` Integer 2 | `Get` error 451 | `Get` error 451 |
| `o(1) = 3` | `Get` Empty | `Get` error 451 | `Get` error 451 |
| `r = o(1, 2)` | `Get` error 9 | `Get` error 451 | `Get` error 451 |
| `r = CLng(o)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = CStr(o)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = Not o` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = -o` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `For i = 1 To o: r = i: Next` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = a(o)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `TakeV o` | `V{Arr}`  | `V{Arr}`  | `V{Arr}`  |
| `TakeS o` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = Len(o)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = IsNumeric(o)` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `r = VarType(o)` | `Get` Long 8204 | `Get` Long 8204 | `Get` Long 8204 |
| `r = o = 5` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = IsNull(o)` | `Get` Boolean False | `Get` Boolean False | `Get` Boolean False |
| `Dim l As Long: l = o: r = l` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `Dim s As String: s = o: r = s` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `Dim v As Variant: v = o: r = v` | `Get` Variant()[0..2] | `Get` Variant()[0..2] | `Get` Variant()[0..2] |
| `Set q = o` | `Get` Variant()[0..2] | `Get` Variant()[0..2] | `Get` Variant()[0..2] |
| `r = o.V` | `Get` Variant()[0..2] | `Get` Variant()[0..2] | `Get` Variant()[0..2] |
| `r = IIf(True, o, 1)` | `Get` Variant()[0..2] | `Get` Variant()[0..2] | `Get` Variant()[0..2] |
| `r = Str$(o)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = Val(o)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = Left$(o, 1)` | `Get` error 13 | `Get` error 13 | `Get` error 13 |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | `Get` Variant()[0..2] | `Get` Variant()[0..2] | `Get` Variant()[0..2] |
| `With o: .V` | `Get` Variant()[0..2] | `Get` Variant()[0..2] | `Get` Variant()[0..2] |
| `Dim b As Boolean: b = o: r = b` | `Get` error 13 | `Get` error 13 | `Get` error 13 |

#### `NoGet`: a `Let` and no Get

| | `As NoGet` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | error 450 | error 450 | error 450 |
| `r = o + 1` | *invalid use of property* | error 450 | error 450 |
| `r = o & ""` | *invalid use of property* | error 450 | error 450 |
| `r = (o)` | *invalid use of property* | error 450 | error 450 |
| `r = Format$(o)` | error 450 | error 450 | error 450 |
| `r = Abs(o)` | *invalid use of property* | error 450 | error 450 |
| `If o Then r = 1 Else r = 2` | error 450 | error 450 | error 450 |
| `Select Case o: Case 5: Case 7` | *invalid use of property* | error 450 | error 450 |
| `o = 3` | `Let` Empty | `Let` Empty | Empty |
| `r = o(1)` | *invalid use of property* | error 450 | error 450 |
| `o(1) = 3` | *invalid use of property* | error 450 | error 450 |
| `r = o(1, 2)` | *invalid use of property* | error 450 | error 450 |
| `r = CLng(o)` | *invalid use of property* | error 450 | error 450 |
| `r = CStr(o)` | *invalid use of property* | error 450 | error 450 |
| `r = Not o` | *invalid use of property* | error 450 | error 450 |
| `r = -o` | *invalid use of property* | error 450 | error 450 |
| `For i = 1 To o: r = i: Next` | *invalid use of property* | error 450 | error 450 |
| `r = a(o)` | *invalid use of property* | error 450 | error 450 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | *invalid use of property* | error 450 | error 450 |
| `TakeV o` | `V{NoGet}`  | `V{NoGet}`  | `V{NoGet}`  |
| `TakeS o` | *invalid use of property* | error 450 | error 450 |
| `r = Len(o)` | *invalid use of property* | error 450 | error 450 |
| `r = IsNumeric(o)` | Boolean False | Boolean False | Boolean False |
| `r = VarType(o)` | Long 9 | Long 9 | Long 9 |
| `r = o = 5` | *invalid use of property* | error 450 | error 450 |
| `r = IsNull(o)` | Boolean False | Boolean False | Boolean False |
| `Dim l As Long: l = o: r = l` | *invalid use of property* | error 450 | error 450 |
| `Dim s As String: s = o: r = s` | *invalid use of property* | error 450 | error 450 |
| `Dim v As Variant: v = o: r = v` | error 450 | error 450 | error 450 |
| `Set q = o` | error 450 | error 450 | error 450 |
| `r = o.V` | *invalid use of property* | error 450 | error 450 |
| `r = IIf(True, o, 1)` | error 450 | error 450 | error 450 |
| `r = Str$(o)` | error 450 | error 450 | error 450 |
| `r = Val(o)` | *invalid use of property* | error 450 | error 450 |
| `r = Left$(o, 1)` | *invalid use of property* | error 450 | error 450 |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | error 450 | error 450 | error 450 |
| `With o: .V` | *invalid use of property* | error 450 | error 450 |
| `Dim b As Boolean: b = o: r = b` | *invalid use of property* | error 450 | error 450 |

#### `Fld`: `Public V As Long`, a field

| | `As Fld` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | Long 0 | Long 0 | Long 0 |
| `r = o + 1` | Long 1 | Long 1 | Long 1 |
| `r = o & ""` | String 0 | String 0 | String 0 |
| `r = (o)` | Long 0 | Long 0 | Long 0 |
| `r = Format$(o)` | String 0 | String 0 | String 0 |
| `r = Abs(o)` | Long 0 | Long 0 | Long 0 |
| `If o Then r = 1 Else r = 2` | Integer 2 | Integer 2 | Integer 2 |
| `Select Case o: Case 5: Case 7` | Integer 0 | Integer 0 | Integer 0 |
| `o = 3` | Empty | Empty | Empty |
| `r = o(1)` | *Wrong number of arguments or invalid property assignment* | error 451 | error 451 |
| `o(1) = 3` | *Can't assign to read-only property* | error 451 | error 451 |
| `r = o(1, 2)` | *Wrong number of arguments or invalid property assignment* | error 451 | error 451 |
| `r = CLng(o)` | Long 0 | Long 0 | Long 0 |
| `r = CStr(o)` | String 0 | String 0 | String 0 |
| `r = Not o` | Long -1 | Long -1 | Long -1 |
| `r = -o` | Long 0 | Long 0 | Long 0 |
| `For i = 1 To o: r = i: Next` | Empty | Empty | Empty |
| `r = a(o)` | Long 0 | Long 0 | Long 0 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | `L0`  | `L0`  | `L0`  |
| `TakeV o` | `V{Fld}`  | `V{Fld}`  | `V{Fld}`  |
| `TakeS o` | `S0`  | `S0`  | `S0`  |
| `r = Len(o)` | *variable required* | Long 1 | Long 1 |
| `r = IsNumeric(o)` | Boolean True | Boolean True | Boolean True |
| `r = VarType(o)` | Long 3 | Long 3 | Long 3 |
| `r = o = 5` | Boolean False | Boolean False | Boolean False |
| `r = IsNull(o)` | Boolean False | Boolean False | Boolean False |
| `Dim l As Long: l = o: r = l` | Long 0 | Long 0 | Long 0 |
| `Dim s As String: s = o: r = s` | String 0 | String 0 | String 0 |
| `Dim v As Variant: v = o: r = v` | Long 0 | Long 0 | Long 0 |
| `Set q = o` | Long 0 | Long 0 | Long 0 |
| `r = o.V` | Long 0 | Long 0 | Long 0 |
| `r = IIf(True, o, 1)` | Long 0 | Long 0 | Long 0 |
| `r = Str$(o)` | String  0 | String  0 | String  0 |
| `r = Val(o)` | Double 0 | Double 0 | Double 0 |
| `r = Left$(o, 1)` | String 0 | String 0 | String 0 |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | Long 0 | Long 0 | Long 0 |
| `With o: .V` | Long 0 | Long 0 | Long 0 |
| `Dim b As Boolean: b = o: r = b` | Boolean False | Boolean False | Boolean False |

#### `Plain`: none at all

| | `As Plain` | `As Object` | in a Variant |
|---|---|---|---|
| `r = o` | error 438 | error 438 | error 438 |
| `r = o + 1` | error 438 | error 438 | error 438 |
| `r = o & ""` | error 438 | error 438 | error 438 |
| `r = (o)` | error 438 | error 438 | error 438 |
| `r = Format$(o)` | error 438 | error 438 | error 438 |
| `r = Abs(o)` | error 438 | error 438 | error 438 |
| `If o Then r = 1 Else r = 2` | error 438 | error 438 | error 438 |
| `Select Case o: Case 5: Case 7` | error 438 | error 438 | error 438 |
| `o = 3` | error 438 | error 438 | Empty |
| `r = o(1)` | error 438 | error 438 | error 438 |
| `o(1) = 3` | error 438 | error 438 | error 438 |
| `r = o(1, 2)` | error 438 | error 438 | error 438 |
| `r = CLng(o)` | error 438 | error 438 | error 438 |
| `r = CStr(o)` | error 438 | error 438 | error 438 |
| `r = Not o` | error 438 | error 438 | error 438 |
| `r = -o` | error 438 | error 438 | error 438 |
| `For i = 1 To o: r = i: Next` | error 438 | error 438 | error 438 |
| `r = a(o)` | error 438 | error 438 | error 438 |
| `r = Array(o)` | Variant()[0..0] | Variant()[0..0] | Variant()[0..0] |
| `TakeL o` | error 438 | error 438 | error 438 |
| `TakeV o` | `V{Plain}`  | `V{Plain}`  | `V{Plain}`  |
| `TakeS o` | error 438 | error 438 | error 438 |
| `r = Len(o)` | error 438 | error 438 | error 438 |
| `r = IsNumeric(o)` | Boolean False | Boolean False | Boolean False |
| `r = VarType(o)` | Long 9 | Long 9 | Long 9 |
| `r = o = 5` | error 438 | error 438 | error 438 |
| `r = IsNull(o)` | Boolean False | Boolean False | Boolean False |
| `Dim l As Long: l = o: r = l` | error 438 | error 438 | error 438 |
| `Dim s As String: s = o: r = s` | error 438 | error 438 | error 438 |
| `Dim v As Variant: v = o: r = v` | error 438 | error 438 | error 438 |
| `Set q = o` | error 438 | error 438 | error 438 |
| `r = o.V` | *no such member* | error 438 | error 438 |
| `r = IIf(True, o, 1)` | error 438 | error 438 | error 438 |
| `r = Str$(o)` | error 438 | error 438 | error 438 |
| `r = Val(o)` | error 438 | error 438 | error 438 |
| `r = Left$(o, 1)` | error 438 | error 438 | error 438 |
| `r = o Is Nothing` | Boolean False | Boolean False | Boolean False |
| `For Each e In o: r = r & e: Next` | error 438 | error 438 | error 438 |
| `r = CallByName(o, "V", 2)` | error 438 | error 438 | error 438 |
| `With o: .V` | *no such member* | error 438 | error 438 |
| `Dim b As Boolean: b = o: r = b` | error 438 | error 438 | error 438 |
