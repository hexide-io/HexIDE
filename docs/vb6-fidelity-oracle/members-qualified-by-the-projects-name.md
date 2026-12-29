## Members qualified by the project's name (2026-12-12, #6866, `/make`, native and p-code, SP6)

**The question.** [Module scope for Types and Enums](module-scope-for-types-and-enums.md) measured that a value can be
qualified by the project's name, as in `Project1.Module1.MyEnum.Foo` and a bare `Project1.Foo`. #6866 found that
`P.Module2.Bar .Objs(0).Value`, a statement call qualified by the project's name, runs in VB6 and stops HexIDE's
interpreter. It asks what VB6 does with each other use of the qualifier: a call outside a `With`, a function, a
variable read and assigned, a constant, a procedure with no module named, a wrong project name, and a class.

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code, on a clone of the oracle VM. Each row is a
  project of its own, and each EXE that built ran in the guest's session 0.
- **The project is named `P`.** `Module2` declares `Public Value As Long`, `Public Const C As Long = 5`,
  `Public Sub Bar(ByVal a As Long)` and `Public Function Fn(ByVal n As Long) As Long`, which returns 100 + n. `Bar`
  and `Fn` log what they were passed. `Class1` declares `Public N As Long`.
- **`Sub Main`,** in `Module1`, sets `Module2.Value` to 9, then runs the row's statement and logs what it saw.

**Every row gave the same answer in native code and p-code.**

| Statement | vb6.exe | It logged |
|---|---|---|
| `P.Module2.Bar 7` | builds | `Bar 7` |
| `Call P.Module2.Bar(7)` | builds | `Bar 7` |
| `x = P.Module2.Fn(2)`, `x` a Variant | builds | `Fn 2`, then `x` is 102, a Long |
| `P.Module2.Fn 3`, a function called as a statement | builds | `Fn 3` |
| `x = P.Module2.Value` | builds | 9, a Long |
| `P.Module2.Value = 11` | builds | `Module2.Value` reads 11 |
| `x = P.Module2.C` | builds | 5, a Long |
| `P.Bar 7`, with no module named | builds | `Bar 7` |
| `x = P.Fn(4)`, with no module named | builds | `Fn 4`, then 104 |
| `Dim o As P.Class1`, then `Set o = New P.Class1` | builds | `TypeName(o)` is `Class1` |
| `Q.Module2.Bar 7`, where no project is named `Q` | **Compile error: "Variable not defined"** | |
| `Dim P As Long`, then `P.Module2.Bar 7` | **Compile error: "Invalid qualifier"** | |

**So the project's name qualifies everything a module's name qualifies,** and stands in front of a module's name or in
place of it: calls, functions, variables in both directions, constants and a class in `Dim` and `New`. A local
variable with the same name hides it.

`Len(P.Module2.Value)` gave 4, the size of a Long, and the next section of
[A typed selector and a Variant one](a-typed-selector-and-a-variant-one.md) takes that up.

### Three more uses of the project's name (2026-12-14, #6952, `/make`, native and p-code, SP6)

**The question.** The rows above measured the project's name before a module, and before a function called with its
arguments. Three shapes were left: a module's public variable with no module named, and a function with no arguments
read without parentheses, with and without its module.

**The probe.** A project named `Project1`. Its `Module2` declares `Public Value As Long`, and
`Public Function Fn0() As Long`, which returns 7. One project per row, with the statement in `Module1`'s `Sub Main`, and
`x As Variant`.

**Every row built, and gave the same answer in native code and p-code.**

| Statement | Logged | vb6.exe |
|---|---|---|
| `Project1.Value = 11` | `Module2.Value` | 11 |
| `Module2.Value = 12` | `Project1.Value` | 12 |
| `x = Project1.Fn0` | `x` and its type | 7, Long |
| none | `Project1.Fn0 + 1` | 8 |
| `x = Project1.Module2.Fn0` | `x` and its type | 7, Long |

**So the project's name reaches a module's public variable with no module named, to assign it and to read it.** A
function with no arguments is called through it without parentheses, with or without the module, as it is called bare.

## A module's or the project's name in front of a name (2026-12-26, #9007, `/make`, native and p-code, SP6)

**The question.** `x = Module2.Table(1)(0)` gave a whole array in HexIDE, `Set Module2.Items(1) = obj` raised 91 and `Module2.v = Array(1, 2)` raised 424, where the bare
names were right. Does VB6 make a difference anywhere between `a`, `Module2.a`, `Project1.a` and `Project1.Module2.a`?

**The probe.** Two standard modules, the statements in the first and everything Public they name in the second, `M2`. Each statement is written in all four
ways, has a procedure of its own, sets everything to the same start and logs `Err.Number` and what it did. 1,258 statements
in all. Native code and p-code gave the same answers, but for the order of the calls in three of the `Set` rows.

**There is no difference,** in any of them. The one exception isn't about the name in front: a bare `Go 5` is a syntax error, probably for `Go To`'s sake, and `M2.Go 5` runs.

**Read,** with `vv = Array(1, Array(2, 3), 4)`, `va(2) = Array(1, Array(1.5))`, `ba()` and `bg` objects with a default property of one index, `Arr(i)` and `Pr(i)` a Function and a
Property Get that give `Array(i, 9)`, and `Arr2` and `Pr2` ones without a parameter that give `Array(1, Array(2, 3))`. `I(n)` logs itself and gives n.

| Written in all four ways | It gave |
|---|---|
| `vv(1)(0)` | 2, Integer |
| `vv(1)` | Variant(), an array |
| `ba(0)(1)` | 5, Integer |
| `va(1)` | Variant(), an array |
| `cc(1)` | 5, Integer |
| `Arr(1)(0)` | 1, Long |
| `Arr(1)` | Variant(), an array |
| `Arr2()(1)(0)` | 2, Integer |
| `Arr2(1)(0)` | 2, Integer |
| `Arr2()(1)` | Variant(), an array |
| `Bk()(1)` | 6, Integer |
| `Bk(1)` | 6, Integer |
| `Pr(1)(0)` | 1, Long |
| `Pr2(1)(0)` | 2, Integer |
| `Pr2()(1)` | Variant(), an array |
| `va(1)(0)` | x, String |
| `va(2)(1)(0)` | 1.5, Double |
| `ur(1).V(0)` | 8, Integer |
| `bg(1)` | 6, Integer |
| `bv(1)(1)` | 6, Integer |
| `la(1)` | 7, Long |
| `p2(1, 1)` | 9, Long |
| `vv(9)` | error 9 |
| `vv(1)(9)` | error 9 |
| `Two(I(1), I(2))(I(3))` | I1, I3, I2: 12, String |
| `va(I(2))(I(1))(I(0))` | I0, I1, I2: 1.5, Double |
| `Arr(I(1))(I(0))` | I0, I1: 1, Long |
| `ga.ar(1)(0)` | 11, Integer |
| `ga.ar(I(1))(I(0))` | I0, I1: 11, Integer |

**So a Function or a Property Get without a parameter hands its index on to what it gives,** `M2.Bk(1)` being `M2.Bk()(1)`, and every further index goes to what the one before it gave.

**Set,** with `ka()` declared `As H`, `oa()` `As Object`, `ca()` `As Collection` and `da()` without bounds. `MakeH()` logs `made`.

| Written in all four ways | It logged |
|---|---|
| `Set ka(1) = MakeH()` | made: stored, now H |
| `Set ka(1) = q` | error 13, now H |
| `Set ka(1) = Nothing` | stored, now Nothing |
| `Set ka(I(1)) = MakeH()` | made, I1: stored, now H. Native: I1, made |
| `Set va(I(1)) = MakeH()` | made, I1: stored, now H. Native: I1, made |
| `Set va(I(2))(I(0)) = MakeH()` | I0, made, I2: stored, now Variant() |
| `Set ba(0)(1) = MakeH()` | made: stored, now String |
| `Set ba(I(0))(I(1)) = MakeH()` | made, I1, I0: stored, now String. Native: I0, made, I1 |
| `Set oa(1) = q` | stored, now q |
| `Set da(0) = q` | error 9 |
| `Set ca(1) = q` | error 13 |
| `Set vv(1) = q` | stored, now q |
| `Set vv(1)(0) = q` | stored, now Variant() |
| `Set vq = q` | stored, now q |
| `Set ur(1).V = q` | stored, now q |

`Set la(1) = h` and `Set M2.la(1) = h`, with `la() As Long`, are the compile error "Object required".

**A store at one index, or at two,** with `h` an object whose value is 7, and `q` one without a value. `la()` is `As Long`, `sa()` `As String`, `ka()` `As H`, and `vk` holds an object.
Each cell is what the place holds afterwards, its type first. These were written in three ways: bare, with the module's name, and with both.

| Place | `= 5` | `= "7"` | `= h` | `= q` | `Set … = h` |
|---|---|---|---|---|---|
| `va(1)` | Integer 5 | String 7 | Long 7 | error 438, Integer 1 | h 7 |
| `la(1)` | Long 5 | Long 7 | Long 7 | error 438, Long 1 | doesn't compile: Object required |
| `sa(1)` | String 5 | String 7 | String 7 | error 438, String 1 | doesn't compile: Object required |
| `ka(1)` | h 12 | h 14 | h 14 | error 438, h 7 | h 7 |
| `vv(1)` | Integer 5 | String 7 | Long 7 | error 438, the array Variant() | h 7 |
| `vk(1)` | Integer 5 | String 7 | String let h | String let q | String set h |
| `bg(1)` | Integer 5 | String 7 | String let h | String let q | String set h |
| `cc(1)` | error 424, Integer 1 | error 424, Integer 1 | error 424, Integer 1 | error 424, Integer 1 | error 424, Integer 1 |
| `va(9)` | error 9, Integer 1 | error 9, Integer 1 | error 9, Integer 1 | error 9, Integer 1 | error 9, Integer 1 |
| `vv(1)(0)` | the array Variant() | the array Variant() | the array Variant() | error 438, the array Variant() | the array Variant() |
| `ba(0)(1)` | Integer 5 | String 7 | String let h | String let q | String set h |
| `ur(1).V` | Integer 5 | String 7 | Long 7 | error 438, Integer 1 | h 7 |
| `ur(1).N` | Long 5 | Long 7 | Long 7 | error 438, Long 1 | doesn't compile: Object required |
| `p2(1, 1)` | Long 5 | Long 7 | Long 7 | error 438, Long 1 | doesn't compile: Object required |

An index out of range comes before the value: `va(9) = q` is 9, and not `q`'s 438.

**The other statements that take a name.** Each was the same four ways. What's logged after a store was read by one name, the same for all four:

| Written in all four ways | It logged |
|---|---|
| `For Each x In va: Log TypeName(x): Next` | Integer, String |
| `For Each x In vv(1): Log TypeName(x): Next` | Integer, Integer |
| `For Each x In cc: Log TypeName(x): Next` | Integer, Integer |
| `For Each x In Arr(3): Log TypeName(x): Next` | Long, String |
| `With ur(1): Log TypeName(.V): .N = 4: End With: Log CStr(ur(1).N)` | Variant(), 4 |
| `With ka(1): Log TypeName(.Value): End With` | Long |
| `With bk: Log CStr(.Item(1)): End With` | 6 |
| `Bump la(1): Log CStr(la(1))` | 8 |
| `Bump n: Log CStr(n)` | 3 |
| `Bump ur(1).N: Log CStr(ur(1).N)` | 3 |
| `BumpV va(1): Log TypeName(va(1))` | Integer |
| `BumpV vv(1)(0): Log CStr(vv(1)(0))` | 99 |
| `BumpA la: Log CStr(la(1))` | 77 |
| `ReDim da(3): Log CStr(UBound(da))` | 3 |
| `ReDim Preserve da(3): Log CStr(UBound(da))` | 3 |
| `Erase da: Log "erased"` | erased |
| `Erase la: Log CStr(la(1))` | 0 |
| `Log CStr(UBound(la))` | 2 |
| `Log CStr(LBound(la))` | 0 |
| `Log CStr(UBound(vv(1)))` | 1 |
| `Log CStr(la(1) + n)` | 9 |
| `Log CStr(ka(1) Is Nothing)` | False |
| `Log CStr(TypeOf ka(1) Is H)` | True |
| `Log CStr(TypeOf oa(1) Is H)` | True |
| `If la(1) = 7 Then Log "yes" Else Log "no"` | yes |
| `Select Case la(1): Case 7: Log "seven": Case Else: Log "else": End Select` | seven |
| `Select Case s: Case "ab": Log "ab": Case Else: Log "else": End Select` | ab |
| `la(1) = la(1) + 1: Log CStr(la(1))` | 8 |
| `n = 3: Log CStr(n)` | 3 |
| `s = "xyz": Log s` | xyz |
| `Mid(s, 1, 1) = "Z": Log s` | Zb |
| `LSet s = "q": Log "[" & s & "]"` | [q ] |
| `RSet s = "q": Log "[" & s & "]"` | [ q] |
| `Log CStr(Len(s))` | 2 |
| `Log CStr(Len(n))` | 4 |
| `Log CStr(Len(ur(1)))` | 40 |
| `Log CStr(LenB(s))` | 4 |
| `ur(0) = ur(1): Log CStr(ur(0).N)` | 2 |
| `ur(1).N = 9: Log CStr(ur(1).N)` | 9 |
| `ur(1).V = Array(1, 2): Log TypeName(ur(1).V)` | Variant() |
| `ka(1).Value = 5: Log CStr(ka(1).Value)` | 12 |
| `ka(1) = 5: Log CStr(ka(1).Value)` | 12 |
| `bk.Item(1) = 5: Log CStr(bk.Item(1))` | 5 |
| `bk(1) = 5: Log CStr(bk(1))` | 5 |
| `Set ka(0) = ka(1): Log CStr(ka(0) Is ka(1))` | True |
| `Set x = ka(1): Log TypeName(x)` | H |
| `Set x = bk: Log TypeName(x)` | b |
| `Call Go(5)` | go5 |
| `Call Go(la(1))` | go7 |
| `Log CStr(Fact(4))` | 24 |
| `Log CStr(Pr(2)(0))` | 2 |
| `Pw = 5: Log CStr(Pw)` | 5 |
| `Pi(2) = 5: Log CStr(Pi(2))` | 5 |
| `Set Po = New H: Log TypeName(Po)` | H |
| `Log CStr(C5)` | 5 |
| `Log CStr(EnA)` | 41 |
| `Log CStr(cc.Count)` | 2 |
| `cc.Add 7: Log CStr(cc.Count)` | 3 |
| `cc.Remove 1: Log CStr(cc.Count)` | 1 |
| `Log CStr(cc(1))` | 5 |
| `Log CStr(cc.Item(1))` | 5 |
| `Swap2 la(0), la(1): Log CStr(la(0)) & CStr(la(1))` | 70 |
| `Log Join(sa, "-")` | p-q |
| `Log sa(0) & sa(1)` | pq |
| `sa(0) = sa(1) & "!": Log sa(0)` | q! |
| `Log CStr(-n)` | -2 |
| `Log CStr(Not n)` | -3 |
| `Log CStr(IsArray(la)) & CStr(IsEmpty(va(0))) & CStr(IsObject(ka(1)))` | TrueFalseTrue |
| `Log TypeName(ur(1).V(0))` | Integer |
| `vv(1)(0) = vv(1)(1): Log CStr(vv(1)(0))` | 3 |
| `For n = 1 To 3: Next: Log CStr(n)` | 4 |
| `For i = la(0) To la(1) Step 7: Log CStr(i): Next` | 0, 7 |
| `Do While n < 9: n = n + 1: Loop: Log CStr(n)` | 9 |
| `Log CStr(ar2(1, 2))` | 12 |
| `ar2(1, 2) = 8: Log CStr(ar2(1, 2))` | 8 |
| `Log CStr(la((1)))` | 7 |
| `Log CStr(la(one))` | 7 |
| `Log CStr(Two(1, 2)(3))` | 12 |
| `x = la: Log TypeName(x) & UBound(x)` | Long()2 |
| `x = ur(1).V: Log TypeName(x)` | Variant() |
| `va = Arr(4): Log TypeName(va)` | Variant() |
| `da = la: Log CStr(UBound(da))` | 2 |
| `Log Nm$` | nm |
| `Log Lf("abc")` | a |
| `Open "t.txt" For Output As #2: Print #2, "12": Close #2: Open "t.txt" For Input As #2: Input #2, la(1): Close #2: Log CStr(la(1))` | 12 |
| `Open "t.txt" For Output As #2: Print #2, "12": Close #2: Open "t.txt" For Input As #2: Line Input #2, s: Close #2: Log s` | 12 |
| `Open "t.bin" For Binary As #2: Put #2, 1, la(1): Get #2, 1, n: Close #2: Log CStr(n)` | 7 |
| `GoSubLike ka(1)` | H |
| `Log CStr(VarPtr(n) = VarPtr(n))` | True |
| `Log CallByName(ka(1), "Value", VbGet)` | 7 |
| `CallByName ka(1), "Value", VbLet, 9: Log CStr(ka(1).Value)` | 16 |
| `Log CStr(fs)` | wxyz |
| `fs = "abcdef": Log "[" & fs & "]"` | [abcd] |
| `bn.Value = 3: Log CStr(bn.Value)` | 10 |
| `Log CStr(dt)` | 02/01/2020 |
| `Log CStr(ur(1).F.Value)` | 7 |
| `Set ur(1).F = New H: Log TypeName(ur(1).F)` | H |
| `ur(1).Nest.K = 3: Log CStr(ur(1).Nest.K)` | 3 |
| `ur(1).Ar(1) = 3: Log CStr(ur(1).Ar(1))` | 3 |
| `Log CStr(ur(1).Ar(1))` | 3 |
| `va = Array(1, 2, 3): Log TypeName(va) & UBound(va)` | Variant()2 |
| `va = la: Log TypeName(va)` | Long() |
| `va = vv(1): Log TypeName(va)` | Variant() |
| `va = Split("a b"): Log TypeName(va)` | String() |
| `ur(1).V = la: Log TypeName(ur(1).V)` | Long() |
| `va(0) = la: Log TypeName(va(0))` | Long() |
| `Log CStr(Len(la(1)))` | 4 |
| `Log CStr(Len(dt))` | 8 |
| `Log CStr(Len(va(1)))` | 1 |
| `la = da: Log CStr(UBound(la))` | **Compile error: "Can't assign to array"** |
| `Let va = Array(1): Log TypeName(va)` | Variant() |
| `s = s & Nm: Log s` | abnm |

**Fields of a record, and longer statements,** with `ga` a record like `ur(1)`, `D()` its array without bounds, `S` a String and `F` an object:

| Written in all four ways | It logged |
|---|---|
| `ReDim ga.D(3): Log CStr(UBound(ga.D))` | 3 |
| `ReDim Preserve ga.D(3): Log CStr(UBound(ga.D)) & CStr(ga.D(1))` | 35 |
| `ReDim ur(1).D(3): Log CStr(UBound(ur(1).D))` | 3 |
| `Erase ga.D: Log CStr(ga.N)` | 6 |
| `Erase ur(1).Ar: Log CStr(ur(1).Ar(1))` | 0 |
| `ga.D(1) = 9: Log CStr(ga.D(1))` | 9 |
| `ga.D = la: Log CStr(UBound(ga.D))` | 2 |
| `ga.V = Array(1, 2): Log TypeName(ga.V)` | Variant() |
| `ga.V(0) = 5: Log CStr(ga.V(0))` | 5 |
| `ur(1).V(0) = 5: Log CStr(ur(1).V(0))` | 5 |
| `ga = ur(1): Log CStr(ga.N)` | 2 |
| `ur(0) = ga: Log CStr(ur(0).N)` | 6 |
| `Set ga.F = New H: Log TypeName(ga.F)` | H |
| `Set ga.F = Nothing: Log TypeName(ga.F)` | Nothing |
| `Set ga.V = ka(1): Log TypeName(ga.V)` | H |
| `ga.F.Value = 3: Log CStr(ga.F.Value)` | 10 |
| `ga.F = 3: Log CStr(ga.F.Value)` | 10 |
| `For ga.N = 1 To 3: Next: Log CStr(ga.N)` | 4 |
| `For Each x In ga.V: Log TypeName(x): Next` | Integer |
| `For Each x In ga.D: Log CStr(x): Next` | 0, 5 |
| `Mid(ga.S, 1, 1) = "Z": Log ga.S` | Zield |
| `Mid$(s, 1, 1) = "Z": Log s` | Zb |
| `Mid(sa(0), 1, 1) = "Z": Log sa(0)` | Z |
| `LSet ga.S = "q": Log "[" & ga.S & "]"` | [q    ] |
| `RSet ga.S = "q": Log "[" & ga.S & "]"` | [    q] |
| `LSet sa(0) = "q": Log "[" & sa(0) & "]"` | [q] |
| `LSet ur(0) = ur(1): Log CStr(ur(0).N)` | 2 |
| `Bump ga.D(1): Log CStr(ga.D(1))` | 6 |
| `Bump ga.N: Log CStr(ga.N)` | 7 |
| `BumpV ga.V: Log TypeName(ga.V)` | Integer |
| `BumpV ga.V(0): Log TypeName(ga.V)` | Variant() |
| `BumpA ga.D: Log CStr(ga.D(1))` | 77 |
| `BumpA ga.D(): Log CStr(ga.D(1))` | 77 |
| `BumpA la(): Log CStr(la(1))` | 77 |
| `Swap2 ga.N, ur(1).N: Log CStr(ga.N) & CStr(ur(1).N)` | 26 |
| `Log CStr(Len(ga.S)) & CStr(Len(ga.N)) & CStr(Len(ga.D(1)))` | 544 |
| `Log CStr(LenB(ga.N))` | 4 |
| `Log CStr(UBound(ga.D)) & CStr(UBound(ga.D()))` | 11 |
| `Log CStr(UBound(la()))` | 2 |
| `Log CStr(ga.Nest.K)` | 1 |
| `ga.Nest.K = 4: Log CStr(ga.Nest.K)` | 4 |
| `With ga.Nest: .K = 4: End With: Log CStr(ga.Nest.K)` | 4 |
| `With ga: .N = 4: .D(1) = 3: End With: Log CStr(ga.N) & CStr(ga.D(1))` | 43 |
| `With ga: ReDim .D(5): End With: Log CStr(UBound(ga.D))` | 5 |
| `Open "t.txt" For Output As #2: Print #2, "12": Close #2: Open "t.txt" For Input As #2: Input #2, ga.N: Close #2: Log CStr(ga.N)` | 12 |
| `Open "t.txt" For Output As #2: Print #2, "12": Close #2: Open "t.txt" For Input As #2: Line Input #2, ga.S: Close #2: Log ga.S` | 12 |
| `Open "t.txt" For Output As #2: Print #2, "12": Close #2: Open "t.txt" For Input As #2: Line Input #2, sa(0): Close #2: Log sa(0)` | 12 |
| `Open "t.txt" For Output As #2: Print #2, "12": Close #2: Open "t.txt" For Input As #2: Input #2, va: Close #2: Log TypeName(va)` | Integer |
| `Open "t.bin" For Binary As #2: Put #2, 1, ga.N: Get #2, 1, ga.D(1): Close #2: Log CStr(ga.D(1))` | 6 |
| `Open "t.bin" For Binary As #2: Put #2, 1, la: Get #2, 1, la: Close #2: Log CStr(la(1))` | 7 |
| `Open "t.txt" For Output As #n: Print #n, la(1); s: Write #n, la(1): Close #n: Log CStr(FileLen("t.txt"))` | 10 |
| `n = FreeFile: Log CStr(n)` | 1 |
| `Error n` | error 2 |
| `Err.Raise n + 1000` | error 1002 |
| `cc.Add la(1), s: Log CStr(cc(s))` | 7 |
| `cc.Add Item:=la(1), Key:=s: Log CStr(cc("ab"))` | 7 |
| `Log CStr(ka(1).Value + ga.F.Value)` | 14 |
| `ka(1).Value = ka(1).Value + 1: Log CStr(ka(1).Value)` | 15 |
| `Log CStr(ka(1) Is ka(1)) & CStr(ka(1) Is ga.F)` | TrueFalse |
| `If TypeOf ga.F Is H Then Log "H" Else Log "no"` | H |
| `If la(1) > n And s = "ab" Then Log "both"` | both |
| `Select Case n: Case one: Log "one": Case one + 1: Log "two": End Select` | two |
| `Log Format$(dt, "yyyy") & Left$(s, 1) & UCase(s) & Trim$(fs)` | 2020aABwxyz |
| `Log CStr(IIf(la(1) = 7, n, one))` | 2 |
| `Log CStr(Choose(one, n, s))` | 2 |
| `Log s & Nm & Nm() & Lf(s)` | abnmnma |
| `Log CStr(Fact(Fact(3)))` | 720 |
| `Log CStr(Two(n, one)(Fact(3) - 3))` | 21 |
| `Call Go(Fact(3))` | go6 |
| `Pi(n) = Pi(n) + 1: Log CStr(Pi(2))` | 1 |
| `Pw = Pw + 1: Log CStr(Pw)` | 1 |
| `Log CStr(bk(1)) & CStr(bk.Item(1))` | 66 |
| `bk(1) = bk(1) + 1: Log CStr(bk(1))` | 7 |
| `Log CStr(va(0) + vv(1)(1) + vv(0))` | 5 |
| `x = vv: x(0) = 5: Log CStr(vv(0))` | 1 |
| `vv = vv(1): Log CStr(vv(1))` | 3 |
| `la(1) = la(one) * 2: Log CStr(la(1))` | 14 |
| `la(one) = la(one) * 2: Log CStr(la(1))` | 14 |
| `fs = s: Log "[" & fs & "]"` | [ab  ] |
| `dt = dt + 1: Log CStr(dt)` | 03/01/2020 |
| `s = la(1): Log s` | 7 |
| `la(1) = "12": Log CStr(la(1))` | 12 |
| `va(1) = Empty: Log TypeName(va(1))` | Empty |
| `va = Null: Log TypeName(va)` | Null |
| `va = Empty: Log TypeName(va)` | Empty |
| `va = ka(1): Log TypeName(va)` | Long |
| `Set va = ka(1): Log TypeName(va)` | H |
| `Set bn = Nothing: Log CStr(bn Is Nothing)` | False |
| `Set bn = ka(1): Log CStr(bn Is ka(1))` | True |
| `Set oa(1) = bk: Log TypeName(oa(1))` | b |
| `Set oa(1) = Nothing: Log CStr(oa(1) Is Nothing)` | True |
| `Log CStr(oa(1).Value)` | 7 |
| `oa(1).Value = 4: Log CStr(oa(1).Value)` | 11 |
| `Log CallByName(oa(1), "Value", VbGet)` | 7 |
| `Log TypeName(bk) & TypeName(cc) & TypeName(ka) & TypeName(dt)` | bCollectionObject()Date |
| `Log CStr(VarType(la)) & CStr(VarType(s)) & CStr(VarType(ka(1)))` | 819583 |
| `Log CStr(StrPtr(s) = StrPtr(s)) & CStr(ObjPtr(ka(1)) = ObjPtr(ka(1)))` | TrueTrue |
| `Debug.Print s: Log "printed"` | printed |
| `Debug.Assert n = 2: Log "asserted"` | asserted |
| `While n < 5: n = n + 1: Wend: Log CStr(n)` | 5 |
| `Do: n = n + 1: Loop Until n > 4: Log CStr(n)` | 5 |
| `Log CStr(EnA + C5)` | 46 |
| `Log CStr(En.EnA)` | 41 |

`Pw = Pw + 1` counted on from one way to the next, as nothing sets `Pw` back. `ur(1).Ar(1)` still holds the 3 that the row before it stored.

### Whose name the project's name finds

**The question.** `Project1.n`, where the code that says it has a local `n`, or its module a Private one.

**The probe.** Module `M`, in a project named `Owns`, runs the statements. `pv`, `pa()`, `pd()`, `PF`, `PP`, `PQ`, `PC`, `PE`, `sz` and `Bump` are Private in `M`, where the values are 1, and Public in `M2`, where they're 2.
`lone`, `lonea()`, `LoneF` and `LoneC` are Private in `M` and nowhere else. `two`, `twoa()` and `TwoF` are Public in `M2` and in `M3`, `mixed` is a variable in one and a Function in the other, and
`mine`, `minea()` and `MineF` are Public in `M` itself and in `M2`.

| Statement in `M` | It logged |
|---|---|
| `Dim n As Long: n = 50: Log CStr(Owns.n)` | 2 |
| `Dim n As Long: n = 50: Owns.n = 9: Log CStr(M2.n) & CStr(n)` | 950 |
| `Dim ar(2) As Long: ar(1) = 50: Log CStr(Owns.ar(1))` | 2 |
| `Dim ar(2) As Long: ar(1) = 50: Owns.ar(1) = 9: Log CStr(M2.ar(1)) & CStr(ar(1))` | 950 |
| `Dim Fn As Long: Fn = 50: Log CStr(Owns.Fn(1))` | 2 |
| `Log CStr(Owns.pv)` | 2 |
| `Owns.pv = 9: Log CStr(M2.pv) & CStr(pv)` | 91 |
| `Log CStr(Owns.pa(1))` | 2 |
| `Owns.pa(1) = 9: Log CStr(M2.pa(1)) & CStr(pa(1))` | 91 |
| `Log CStr(Owns.PF(1))` | 2 |
| `Log CStr(Owns.PF)` | 2 |
| `Log CStr(Owns.PP)` | 2 |
| `Log CStr(Owns.PQ(1))` | 2 |
| `Owns.PP = 9: Log CStr(M2.pp0) & CStr(pp1)` | 91 |
| `Log CStr(Owns.PC)` | 2 |
| `Log CStr(Owns.PE)` | 2 |
| `Log CStr(Owns.lone)` | **Compile error: "Method or data member not found"** |
| `Owns.lone = 9: Log CStr(lone)` | **Compile error: "Method or data member not found"** |
| `Log CStr(Owns.lonea(1))` | **Compile error: "Method or data member not found"** |
| `Log CStr(Owns.LoneF(1))` | **Compile error: "Method or data member not found"** |
| `Log CStr(Owns.LoneC)` | **Compile error: "Method or data member not found"** |
| `Log CStr(M.lone)` | 1 |
| `M.lone = 9: Log CStr(lone)` | 9 |
| `Log CStr(M.lonea(1))` | 1 |
| `M.lonea(1) = 9: Log CStr(lonea(1))` | 9 |
| `Log CStr(M.LoneF(1))` | 1 |
| `Log CStr(Owns.two)` | **Compile error: "Ambiguous name detected: two"** |
| `Owns.two = 9: Log CStr(M2.two)` | **Compile error: "Ambiguous name detected: two"** |
| `Log CStr(Owns.twoa(1))` | **Compile error: "Ambiguous name detected: twoa"** |
| `Log CStr(Owns.TwoF(1))` | **Compile error: "Ambiguous name detected: TwoF"** |
| `Log CStr(two)` | **Compile error: "Ambiguous name detected: two"** |
| `Log CStr(Owns.mixed)` | **Compile error: "Ambiguous name detected: mixed"** |
| `Log CStr(Owns.mixed(1))` | **Compile error: "Ambiguous name detected: mixed"** |
| `Log CStr(Owns.mine)` | **Compile error: "Ambiguous name detected: mine"** |
| `Log CStr(Owns.minea(1))` | **Compile error: "Ambiguous name detected: minea"** |
| `Owns.mine = 9: Log CStr(mine) & CStr(M2.mine)` | **Compile error: "Ambiguous name detected: mine"** |
| `Log CStr(Owns.MineF(1))` | **Compile error: "Ambiguous name detected: MineF"** |
| `Log CStr(mine)` | 1 |
| `Dim M2 As Long: M2 = 3: Log CStr(Owns.M2.n)` | 2 |
| `ReDim Owns.pd(3): Log CStr(UBound(M2.pd))` | 3 |
| `ReDim Owns.pd(3): Log CStr(UBound(pd))` | 1 |
| `Owns.Bump 5: Log CStr(M2.n) & CStr(pv)` | 71 |
| `Call Owns.Bump(5): Log CStr(M2.n) & CStr(pv)` | 71 |
| `Log CStr(Len(Owns.sz))` | 2 |
| `For Owns.pv = 1 To 3: Next: Log CStr(M2.pv) & CStr(pv)` | 41 |
| `For M.lone = 1 To 3: Next: Log CStr(lone)` | 4 |
| `ReDim M.pd(4): Log CStr(UBound(pd))` | 4 |
| `Set va = New Collection: Log TypeName(va)` | Collection |
| `Set M2.va = New Collection: Log TypeName(M2.va)` | Collection |
| `Set Owns.va = New Collection: Log TypeName(M2.va)` | Collection |
| `Set pa = New Collection` | **Compile error: "Can't assign to array"** |
| `Set M.pa = New Collection` | **Compile error: "Can't assign to array"** |
| `Set M2.pa = New Collection` | **Compile error: "Can't assign to array"** |
| `Set Owns.pa = New Collection` | **Compile error: "Can't assign to array"** |
| `Swap Owns.pv: Log CStr(M2.pv) & CStr(pv)` | 91 |
| `M.PC = 5` | **Compile error: "Assignment to constant not permitted"** |
| `Owns.PC = 5` | **Compile error: "Assignment to constant not permitted"** |
| `M2.PC = 5` | **Compile error: "Assignment to constant not permitted"** |
| `M.lp = pa: Log CStr(lp(1))` | 1 |
| `Owns.M.lone = 4: Log CStr(lone)` | 4 |
| `Log CStr(Owns.M.lonea(1))` | 1 |
| `Owns.sz = 300: Log CStr(M2.sz)` | 300 |
| `Owns.sz = 99999` | error 6 |
| `M2.sz = 99999` | error 6 |

**So the project's name finds what every module can see, and nothing else:** neither a local, nor a Private of the module that says it. A name that only that module has, as Private, isn't found. Two
Public ones are ambiguous, also where one of the two is the module's own, which the bare name prefers. Behind its own module's name a Private one is found, to read, to store in and to `ReDim`.

### The project's name at module level

**The question.** The same, in a `Const`, an array's bounds, an Enum's member, a Type's field and an Optional parameter's default.

**The probe.** `M1` has `Private Const M = 1`, an Enum of its own with `PE = 1`, and `Private Const L = 1` below its use. `M2` has `Public Const M = 3, L = 3, E = "two"`,
a Public Enum with `PE = 3`, and `Public Const W = Mlev.M3.X + 1`, where `M3` has `Public Const X = 7`. The project is `Mlev`.

| Written in `M1` | It gave |
|---|---|
| `Const C = Mlev.M` | 3 |
| `Const C2 = Mlev.M + 1` | 4 |
| `Const C3 = Mlev.PE` | 3 |
| `Const C4 = Mlev.L` | 3 |
| `Const C5 = Mlev.E & "x"` | twox |
| `Const C6 = Mlev.W` | 8 |
| `Private d(Mlev.M) As Long` | 0 To 3 |
| `Private d2(Mlev.PE To 5) As Long` | 3 To 5 |
| `A = Mlev.M` and `B = Mlev.PE + 10` in an Enum | 3 and 13 |
| `F(Mlev.M) As Long` in a Type | 0 To 3 |
| `Optional ByVal v As Long = Mlev.M` | 3 |
| in a procedure with `Const M = 9`: `Const K = Mlev.M` and `Dim z(Mlev.M) As Long` | 3 and 0 To 3 |
| `Private Const Z = 1`, then `Const C = Mlev.Z` | **Compile error: "Method or data member not found"** |
| `Public Const M = 1`, then `Const C = Mlev.M` | **Compile error: "Ambiguous name detected: M"** |
| `Public Const O = 1`, then `Const C = Mlev.O`, `O` being in `M1` only | **Compile error: "Circular dependencies between modules"** |

**So it's the same rule there.** A module that names a constant of its own through the project is a cycle, as it is through its own name. `String * Mlev.M` is a syntax error.

### Where a default member, an index that's written to or a `!` comes in (2026-12-26, #9007, `/make`, native and p-code, SP6)

**The question.** Whether these still don't care for the name in front: an index that a default member writes to, a Collection's item, a Declare, a `!`, and a store inside a Function that has the variable's name.

**The probe.** In `M2`: `bump`, `bumps()` and `MakeBump()` give an object whose default property is `Item(x As Variant)`. Its Get adds 1 to `x` and its Let 10. `v` is 1. `coins` and `held` are Collections with an object in them, `Nap` and
`Ticks` are Declares for `Sleep` and `GetTickCount`, `wide(2)` holds `Array(1, 2)`. `bags(1)`, a Collection's item, `pair(1)`, `bag` and `MakeBag()` have a default property that logs `Item` and its key. `Ix(n)` logs its number, `Vl()` `Vl`, and `Ob()` `Ob`.

| Statement | VB6, the same with nothing, the module, the project and both in front |
|---|---|
| `bump(v) = 5` then `v` | 11 |
| `bumps(0)(v) = 5` then `v` | 11 |
| `MakeBump()(v) = 5` then `v` | 11 |
| `r = bump(v)` then `v` | 2 |
| `r = bumps(0)(v)` then `v` | 2 |
| `r = MakeBump()(v)` then `v` | 2 |
| `r = bump((v))` then `v` | 1 |
| `coins(1).Rate = 5` then `M2.coins(1).Rate` | 5 |
| `Set held(1).Item = q` then `TypeName(M2.held(1).Item)` | Coin |
| `Nap 1` | 1 |
| `Call Nap(1)` | 1 |
| `r = Ticks() > 0` | True |
| `r = Ticks > 0` | True |
| `deep(1)(0).Rate = 5` then `M2.deep(1)(0).Rate` | 5 |
| `coins(1).Rate = coins(1).Rate + 1` then `M2.coins(1).Rate` | 1 |
| `wide(Ix(2))(Ix(0)) = Vl()` then `M2.wide(2)(0)` | Ix0, Vl, Ix2, 5 |
| `r = wide(Ix(2))(Ix(0))` | Ix0, Ix2, 1 |
| `wide(Ix(2))(Ix(0)) = wide(Ix(2))(Ix(0)) + Vl()` then `M2.wide(2)(0)` | Ix0, Ix0, Ix2, Vl, Ix2, 6 |
| `Set wide(Ix(2))(Ix(0)) = Ob()` then `TypeName(M2.wide(2)(0))` | Ix0, Ob, Ix2, bag |
| `wide(Ix(2))(Ix(9)) = Vl()` then `M2.wide(2)(0)` | Ix9, Vl, Ix2, 1, error 9 |
| `flat(Ix(1)) = Vl()` then `M2.flat(1)` | Vl, Ix1, 5; natively Ix1, Vl, 5 |
| `bags(1)!k.Rate = 5` then `M2.last.Rate` | Item k, 5 |
| `r = bags(1)!k.Rate` | Item k, 3 |
| `pair(1)!k.Rate = 5` then `M2.last.Rate` | Item k, 5 |
| `bag!k.Rate = 5` then `M2.last.Rate` | Item k, 5 |
| `MakeBag()!k.Rate = 5` then `M2.last.Rate` | Item k, 5 |
| `bags(1)!k = 5` then `M2.last.Rate` | 3, error 13 |
| `r = bags(1)!k!m.Rate` | Item k, Item M, 3 |

**In a Function that has the variable's name,** three ways to name the variable of `M2`: `M2.x`, `Mends.x` and `Mends.M2.x`. It's always the variable that's stored in, and never the Function's own result:

| In the Function | Afterwards |
|---|---|
| `rate()`: `M2.rate = 5` | the same object, and its default member is 5 |
| `longs()`: `M2.longs(1) = 5` | 5 |
| `anyv()`: `M2.anyv = Array(1, 2)` | a Variant array |
| `table()`: `M2.table(1)(0) = 5` | 5 |
| `small()`: `M2.small = 5` | 5 |
| `grows()`: `M2.grows = M2.longs` | UBound 2 |

**An Enum with the variable's name.** `Tint` is a `Public Long` of `M2` and a Public Enum of `M3`. `Hue` is one of `M2`, and a Private Enum of the module that runs the statements.

| | Nothing in front | `M2.` | The project | Both |
|---|---|---|---|---|
| `Tint = 5` | **Compile error: "Ambiguous name detected: Tint"** | 5 | **Compile error: "Ambiguous name detected: Tint"** | 5 |
| `r = Tint` | **Compile error: "Ambiguous name detected: Tint"** | 0 | **Compile error: "Ambiguous name detected: Tint"** | 0 |
| `Tint = Tint + 1` | **Compile error: "Ambiguous name detected: Tint"** | 1 | **Compile error: "Ambiguous name detected: Tint"** | 1 |
| `Hue = 5` | **Compile error: "Expected variable or procedure, not enum type"** | 5 | 5 | 5 |
| `r = Hue` | **Compile error: "Expected variable or procedure, not enum type"** | 0 | 0 | 0 |

With the Enum in `M2` itself, beside the variable, `= 5` doesn't compile in any of the four ways.

**HexIDE does the same, but for** a `!` on an object of the program's own, which is refused with a message, the names in the last table that VB6 doesn't compile, which it reads as the variable, and the order of the calls, below.

**HexIDE's own guess was the other way round:** `Project1.n` read a local `n`, and the module's own Private, without a word.

**Not the same in HexIDE yet:** the calls in `M2.va(I(2))(I(0)) = V()`, in `Set va(I(2))(I(0)) = MakeH()` and in `ga.ar(I(1))(I(0))` run in another order
([#8271](https://github.com/hexide-io/HexIDE/issues/8271)).
