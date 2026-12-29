## For counters with longer names, and which Next ends which For (2026-12-26, #8943, `/make`, native and p-code, SP6)

**The question.** `For t.I.K = 1 To 3`, `For Module2.r.N` and `Next t.N, j` were syntax errors in HexIDE, and `For Module2.a(1)` was refused as not measured. What can a counter be, and what may `Next` say then?

**The probe.** 257 statements in a project `Project1`. `t`, `tt` and `u(1)` are of a Type `T1` with `N`, `M` and `I As T2`, and `T2` has `K`, `K2` and `J As T3`, whose field is `L`. `A(1)` is a Long array of either, `V` a Variant. `M2` is another module
with `g`, `ga()`, `r As T1`, `gu() As T1` and `gv As Variant`, all Public, and `pv` is a Private one of the module `M` that runs the statements.

**A counter can be any of these,** and each counts in five loops as a plain variable does:

`n`, `t.N`, `t.I.K`, `t.I.J.L`, `u(1).N`, `u(1).I.K`, `t.A(1)`, `t.I.A(1)`, `M2.g`, `Project1.g`, `Project1.M2.g`, `M2.r.N`, `Project1.r.N`, `Project1.M2.r.N`, `M2.r.I.K`, `M2.ga(1)`, `Project1.M2.ga(1)`, `Project1.ga(1)`, `M2.gu(1).N`, `Project1.M2.gu(1).N`, `M2.r.A(1)`, `M.pv`, `Project1.M.pv`, `M2.gv`, `M2.r.V`, `t.V`, `t.I.V`.

| Loop, with any of them for `x` | The body sees | `x` afterwards |
|---|---|---|
| `For x = 1 To 3`, with `Next` and with `Next x` | 1, 2, 3 | 4 |
| `For x = 3 To 1 Step -1` | not logged | 0 |
| `For j = 1 To 2: For x = 1 To 2`, ended by `Next x, j` | 11, 12, 21, 22 | 3 |
| `For x = 1 To 2: For j = 1 To 2`, ended by `Next j, x` | 11, 12, 21, 22 | 3 |

### What Next may name

| For | Next | VB6 |
|---|---|---|
| `M2.g` | `g` | runs, and the For's own counter counts |
| `g` | `M2.g` | runs, and the For's own counter counts |
| `M2.g` | `Project1.g` | runs, and the For's own counter counts |
| `Project1.M2.g` | `M2.g` | runs, and the For's own counter counts |
| `t.N` | `tt.N` | runs, and the For's own counter counts |
| `t.N` | `T.n` | runs, and the For's own counter counts |
| `u(1).N` | `u(2).N` | runs, and the For's own counter counts |
| `M2.r.N` | `r.N` | runs, and the For's own counter counts |
| `r.N` | `M2.r.N` | runs, and the For's own counter counts |
| `M2.ga(1)` | `ga(1)` | runs, and the For's own counter counts |
| `M2.gu(1).N` | `gu(1).N` | runs, and the For's own counter counts |
| `M2.h` | `Project1.h` | runs, and the For's own counter counts |
| `t.I.K` | `i2.K` | runs, and the For's own counter counts |
| `t.I.K` | `u(1).I.K` | runs, and the For's own counter counts |
| `t.A(1)` | `t.A(2)` | runs, and the For's own counter counts |
| `t.A(1)` | `tt.A(1)` | runs, and the For's own counter counts |
| `M2.ga(1)` | `M2.ga(2)` | runs, and the For's own counter counts |
| `M2.ga(1)` | `M2.ga` | runs, and the For's own counter counts |
| `ga(1)` | `Project1.M2.ga(1)` | runs, and the For's own counter counts |
| `u(1).N` | `t.N` | runs, and the For's own counter counts |
| `t.N` | `u(1).N` | runs, and the For's own counter counts |
| `t.N` | `t.M` | **Compile error: "Invalid Next control variable reference"** |
| `t.N` | `N` | **Compile error: "Invalid Next control variable reference"** |
| `t.I.K` | `t.K` | **Compile error: "Method or data member not found"** |
| `t.I.K` | `t.I.K2` | **Compile error: "Invalid Next control variable reference"** |
| `u(1).N` | `u(1).M` | **Compile error: "Invalid Next control variable reference"** |
| `n` | `t.N` | **Compile error: "Invalid Next control variable reference"** |
| `t.N` | `j` | **Compile error: "Invalid Next control variable reference"** |
| `M2.g` | `h` | **Compile error: "Invalid Next control variable reference"** |
| `M2.h` | `h` | **Compile error: "Invalid Next control variable reference"** |
| `h` | `M2.h` | **Compile error: "Invalid Next control variable reference"** |
| `h` | `Project1.h` | **Compile error: "Invalid Next control variable reference"** |
| `Project1.h` | `h` | **Compile error: "Invalid Next control variable reference"** |
| `t.N` | `b.N` | **Compile error: "Invalid Next control variable reference"** |
| `t.I.K` | `b.K` | **Compile error: "Invalid Next control variable reference"** |
| `t.A(1)` | `t.I.A(1)` | **Compile error: "Invalid Next control variable reference"** |
| `t.A(1)` | `t.A` | **Compile error: "Invalid Next control variable reference"** |
| `t.A(1)` | `t.N` | **Compile error: "Invalid Next control variable reference"** |
| `t.N` | `t.A(1)` | **Compile error: "Invalid Next control variable reference"** |
| `t.N` | `t` | **Compile error: "Invalid Next control variable reference"** |
| `n` | `u(1)` | **Compile error: "Invalid Next control variable reference"** |
| `M2.g` | `M2.gi` | **Compile error: "Invalid Next control variable reference"** |
| `t.N` | `t.Zz` | **Compile error: "Method or data member not found"** |
| `t.N` | `zz.N` | **Compile error: "Invalid Next control variable reference"** |
| `t.N` | `M2` | **Compile error: "Expected variable or procedure, not module"** |
| `t.N` | `k.N` | **Compile error: "Invalid Next control variable reference"** |

`h` is a Long of `M2`'s and a local as well, `b` is of another Type with an `N` and a `K`, `i2` is a `T2`, and `k` an object with an `N`.

**So what counts is the declaration,** a variable or a Type's field, and neither what stands in front of it nor its index: `Next tt.N` ends `For t.N`, and it's `t.N` that counts. A field named without its index is refused, `Next t.A`, though `Next M2.ga` for a variable isn't.

**A loop inside another over the same counter** is "For control variable already in use", by the same rule:

| Outer | Inner | VB6 |
|---|---|---|
| `t.N` | `t.N` | **Compile error: "For control variable already in use"** |
| `t.N` | `tt.N` | **Compile error: "For control variable already in use"** |
| `M2.g` | `g` | **Compile error: "For control variable already in use"** |
| `M2.g` | `M2.g` | **Compile error: "For control variable already in use"** |
| `t.N` | `t.M` | runs |
| `u(1).N` | `u(2).N` | **Compile error: "For control variable already in use"** |
| `M2.ga(1)` | `M2.ga(2)` | **Compile error: "For control variable already in use"** |
| `M2.ga(1)` | `ga(2)` | **Compile error: "For control variable already in use"** |
| `t.A(1)` | `t.A(2)` | **Compile error: "For control variable already in use"** |
| `n` | `n` | **Compile error: "For control variable already in use"** |

### Inside a With, and one Next for two loops

| Statements | The body sees |
|---|---|
| `With t: For j = 1 To 2: For .N = 1 To 2: Log CStr(j) & CStr(.N): Next .N, j: End With` | 11, 12, 21, 22 |
| `With t: For .N = 1 To 2: For .M = 1 To 2: Log CStr(.N) & CStr(.M): Next .M, .N: End With` | 11, 12, 21, 22 |
| `With t: For .N = 1 To 2: For j = 1 To 2: Log CStr(.N) & CStr(j): Next j, .N: End With` | 11, 12, 21, 22 |
| `With t: For .I.K = 1 To 2: For .A(1) = 1 To 2: Log CStr(.I.K) & CStr(.A(1)): Next .A(1), .I.K: End With` | 11, 12, 21, 22 |
| `With t: For .N = 1 To 2: Next t.N: End With` | runs |
| `With t: For t.N = 1 To 2: Next .N: End With` | runs |
| `With t: For .N = 1 To 2: Next N: End With` | **Compile error: "Invalid Next control variable reference"** |
| `With t: For n = 1 To 2: Next .N: End With` | **Compile error: "Invalid Next control variable reference"** |
| `For t.N = 1 To 2: For tt.I.K = 1 To 2: Log CStr(t.N) & CStr(tt.I.K): Next tt.I.K, t.N` | 11, 12, 21, 22 |
| `For u(1).N = 1 To 2: For t.A(1) = 1 To 2: Log CStr(u(1).N) & CStr(t.A(1)): Next t.A(1), u(1).N` | 11, 12, 21, 22 |
| `For t.N = 1 To 2: For j = 1 To 2: Next t.N, j` | **Compile error: "Invalid Next control variable reference"** |
| `With t: For .I.K = 1 To 2: Next .I.K: End With` | runs |
| `With M2.r: For .N = 1 To 2: Next: End With` | runs |
| `With M2.r.I: For .K = 1 To 2: Next .K: End With` | runs |
| `For t.N = t.N To t.N + 2: Log CStr(t.N): Next` | 0, 1, 2 |
| `For M2.g = M2.g To M2.g + 2: Log CStr(M2.g): Next` | 3, 4, 5 |
| `For t.I.K = 1 To 6 Step 2: Log CStr(t.I.K): Next` | 1, 3, 5 |

In `For M2.g = M2.g To M2.g + 2`, `M2.g` was 3 before.

### What can't count, and type characters

| Statement | VB6 |
|---|---|
| `For M2.gs = 1 To 2: Next` | **Compile error: "Type mismatch"** |
| `For M2.gb = 1 To 2: Next` | **Compile error: "Type mismatch"** |
| `For M2.go = 1 To 2: Next` | **Compile error: "Type mismatch"** |
| `For M2.gd = 1 To 2: Next` | runs, Double 3 afterwards |
| `For M2.gi = 1 To 2: Next` | runs, Integer 3 afterwards |
| `For M2.gc = 1 To 2: Next` | runs, Currency 3 afterwards |
| `For M2.GC5 = 1 To 2: Next` | **Compile error: "Variable required - can't assign to this expression"** |
| `For M2.GF = 1 To 2: Next` | **Compile error: "Variable required - can't assign to this expression"** |
| `For M2.GP = 1 To 2: Next` | **Compile error: "Variable required - can't assign to this expression"** |
| `For k.N = 1 To 2: Next` | **Compile error: "Variable required - can't assign to this expression"** |
| `For k.P = 1 To 2: Next` | **Compile error: "Variable required - can't assign to this expression"** |
| `For M2.gk.N = 1 To 2: Next` | **Compile error: "Variable required - can't assign to this expression"** |
| `For t.S = 1 To 2: Next` | **Compile error: "Type mismatch"** |
| `For t.D = 1 To 2: Next` | runs, Double 3 afterwards |
| `For t.O = 1 To 2: Next` | **Compile error: "Type mismatch"** |
| `For t.A = 1 To 2: Next` | **Compile error: "Type mismatch"** |
| `For t.I = 1 To 2: Next` | **Compile error: "Type mismatch"** |
| `For M2.r = 1 To 2: Next` | **Compile error: "Type mismatch"** |
| `For M2.r.S = 1 To 2: Next` | **Compile error: "Type mismatch"** |
| `For t.F = 1 To 2: Next` | **Compile error: "Type mismatch"** |
| `For M2.g% = 1 To 2: Next` | **Compile error: "Type-declaration character does not match declared data type"** |
| `For M2.g& = 1 To 2: Log CStr(M2.g): Next M2.g&` | 1, 2 |
| `For t.N& = 1 To 2: Log CStr(t.N): Next` | 1, 2 |
| `For t.N& = 1 To 2: Log CStr(t.N): Next t.N&` | 1, 2 |
| `For t.N% = 1 To 2: Next` | **Compile error: "Type-declaration character does not match declared data type"** |
| `For t.A&(1) = 1 To 2: Log CStr(t.A(1)): Next` | 1, 2 |
| `For t.I.K& = 1 To 2: Log CStr(t.I.K): Next` | 1, 2 |
| `For r3(1).N = 1 To 2: Next` | runs |
| `For M2.ga(9) = 1 To 2: Next` | error 9 |
| `For u(9).N = 1 To 2: Next` | error 9 |
| `For gq = 1 To 2: Next` | runs, Integer 3 afterwards |
| `For M2.gq = 1 To 2: Next M2.gq` | **Compile error: "Method or data member not found"** |
| `For M2.Fx(1) = 1 To 2: Next` | **Compile error: "Variable required - can't assign to this expression"** |
| `For v.N = 1 To 2: Next` | **Compile error: "Variable required - can't assign to this expression"** |
| `For w(1).N = 1 To 2: Next` | **Compile error: "Variable required - can't assign to this expression"** |
| `For t.V(1) = 1 To 2: Next` | **Compile error: "Variable required - can't assign to this expression"** |
| `For M2.gv(1) = 1 To 2: Next` | **Compile error: "Variable required - can't assign to this expression"** |
| `For M2.gb1 = 1 To 2: Next` | runs, Byte 3 afterwards |
| `For t.B = 1 To 2: Next` | runs, Byte 3 afterwards |

`gs`, `gb`, `go`, `gd`, `gi`, `gc` and `gb1` are a String, Boolean, Object, Double, Integer, Currency and Byte, `GC5` a Const, `GF` a Function, `GP` a Property, `gk` and `k` objects with an `N`, `t.S`, `t.D`, `t.O`, `t.F` and `t.B` a String, Double, Object, `String * 3` and Byte.
`v` is a Variant, `w` an array of them, and `gq` isn't declared.

### For Each

`For Each` takes such names too ([for-each-with-longer-names.md](for-each-with-longer-names.md)).

**HexIDE is milder in three places,** all in programs that VB6 doesn't build: it runs `For n` inside `For n`, `For g` inside `For M2.g`, and `For t.A(1)` with `Next t.A`.

### An element of a ParamArray (#8374)

`Sub F(ParamArray p() As Variant)` runs a loop with `p(0)` as the counter, under `On Error Resume Next`. **P-code crashes on the first one,** `For p(0) = 1 To 3`, and native code goes on, so these are native code's answers:

| Loop | Argument | The body sees | Error | The caller's variable afterwards |
|---|---|---|---|---|
| `For p(0) = 1 To 3` | a Long | Long1, Long2, Long3 | 0 | Long 4 |
| `For p(0) = 1 To 3` | an Integer | Integer1, Integer2, Integer3 | 0 | Integer 4 |
| `For p(0) = 1 To 3` | a Byte | Byte1, Byte2, Byte3 | 0 | Byte 4 |
| `For p(0) = 1 To 3` | a Double | Double1, Double2, Double3 | 0 | Double 4 |
| `For p(0) = 1 To 3` | a Type's Long | Long1, Long2, Long3 | 0 | Long 4 |
| `For p(0) = 1 To 3` | a Long array's element | Long1, Long2, Long3 | 0 | Long 4 |
| `For p(0) = 1 To 3` | a module's Long | Long1, Long2, Long3 | 0 | Long 4 |
| `For p(0) = 1 To 3` | `5` | Integer1, Integer2, Integer3 | 0 |  |
| `For p(0) = 1 To 3` | a String | String | 92 | String |
| `For p(0) = 1 To 3` | a Boolean | BooleanFalse | 92 | Boolean False |
| `For p(0) = 1 To 3` | a Variant | Empty | 92 | Empty |
| `For p(0) = 1 To 3` | a Type's Variant | Empty | 92 | Empty |
| `For p(0) = 1 To 3` | an Object, Nothing | nothing | 92 | Nothing |
| `For p(0) = 1 To 3` | an object | nothing | 92 | K |
| `For p(0) = 1 To 3` | a whole Long array | nothing | 92 | Long 0 |
| `For p(0) = 1.5 To 3` | a Long | Long2, Long3 | 0 | Long 4 |
| `For p(0) = 1.5 To 3` | a Double | Double1.5, Double2.5 | 0 | Double 3.5 |
| `For p(0) = 1 To 40000 Step 20000` | a Long | Long1, Long20001 | 0 | Long 40001 |
| `For p(0) = 1 To 40000 Step 20000` | an Integer | Integer1 | 92 | Integer 1 |
| `For p(0) = 1 To 40000 Step 20000` | `5` | Long1, Long20001 | 0 |  |
| `For j = 1 To 2: For p(0) = 1 To 2`, ended by `Next p(0), j` | a Long | 11, 12, 21, 22 | 0 | Long 3 |
| `For p(9) = 1 To 3` | a Long | in | 9 | Long 0 |

**So it counts in the caller's variable, in that one's type.** One that isn't a number can't count: the header fails, the body runs once, and `Next` raises 92. HexIDE does the same, and also counts in a caller's Variant. An Integer keeps what it held when the limit doesn't fit it, where native code has stored the 1. **Handed on through a second and a third `ParamArray`,** `One p(0)` inside `Two(ParamArray p())`, the caller's variable still counts and still says what it is: 42 more loops, alike at every depth. Only a literal, `One 5`, counts at the first one and is 13 behind another. HexIDE counts there too.

**With `For Each p(0) In Array(7, 8)` native code crashes too,** after a few calls, so HexIDE refuses that one as not implemented.
