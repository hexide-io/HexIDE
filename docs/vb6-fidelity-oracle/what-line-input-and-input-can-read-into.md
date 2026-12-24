## What `Line Input #` and `Input #` can read into (2026-12-23, #7977, `/make`, native and p-code, SP6)

**The question.** HexIDE took only a plain variable. What else does VB6 take, what does it store there, and when does it work out
which element is meant?

**The probes.** 193 projects of one statement each, built with `/make` as native code and as p-code, and run on Windows 10 under
en-GB. The two agreed on every row. Each wrote a small text file, opened it as `#1` For Input, and ran its statement under
`On Error GoTo`. It then logged `Err.Number`, the target's type and value, and the next line left in the file. The projects shared:
- `a(2)` and `dy()` As String, `l(2)` As Long, `v(2)` of Variants, `f(2)` As String * 3, `m(1, 2)` As String;
- `u` of a Type and `au(2)` of the same Type, with fields of each kind and a Variant field `V`;
- `x`, a Variant holding `Array(0, 1, 2)`, and `k`, an object of a class.

### `Line Input #`

| Target | VB6 |
|---|---|
| `s`, `x`, a module's `G`, `Module1.G` | the line, a String |
| `a(1)`, `dy(1)`, `m(1, 2)`, `v(1)`, `x(1)`, `Module1.GA(1)` | the line |
| `f(1)`, `u.F`, both `String * 3` | the line cut to three characters, or padded: `x` leaves `"x  "` |
| `u.S`, `u.V`, `u.A(1)`, `u.T.S`, `au(1).S`, `au(1).A(2)`, `Module1.GU.S` | the line |
| `.S` and `.A(1)` inside `With` | the line |
| `x(1)(0)`, with `x = Array(1, Array(2, 3))`, and `u.V(1)`, with `u.V = Array(1, 2)` | the line |
| the name of the Function it's in, As String or a Variant | the line |
| `i`, `l(1)`, `u.N`: a variable, element or field of any type but String and Variant | **won't build:** Type mismatch |
| `a`, the whole array; `u`, the whole record; `o`, an object variable | **won't build:** Type mismatch |
| `k.S`, a class's Public variable; `k.P`, its property; `Form1.Pub`; `Form1.Text1.Text`; `Form1.Text1`; `o.S`; `x.S` | **won't build:** Variable required - can't assign to this expression |
| `KC`, a Const; `One()`, a Function; `co(1)` and `co!a` of a Collection; `k.Q(1)`, a property with an argument | **won't build:** the same |
| `(s)`, `"x"` | **won't build:** Syntax error |
| `k.AV(1)`, with `AV` a class's Public Variant holding an array | no error, a line is read, and **nothing is stored** |

- **A Variant takes the line whatever it held:** Null, a number, an array or an object.
- **An array inside a Variant keeps its own type.** With `x = l`, a Long array, `Line Input #1, x(1)` raises 13 and reads nothing,
  whether the line holds `3` or `abc`.
- **A ByRef parameter is what it was given.** Through `PV(x)`, with no type, `PV a(1)` stores the line in `a(1)`. `PV l(1)` and
  `PV i` build, raise 13, and read nothing.

### `Input #`

It takes the same places, and refuses the same ones with the same words. Unlike `Line Input #`, it reads into every scalar type:

| Statement | File | VB6 |
|---|---|---|
| `Input #1, l(1)` | `3,4` | Long 3 |
| the same | `abc,4` | Long 0 |
| `Input #1, n(1)`, an Integer | `40000,4` | 6, and the field is gone: `4` is next |
| `Input #1, v(1)` | `3,4`; `1.5,4`; `abc,4`; `#TRUE#,4`; `#NULL#,4` | Integer 3; Currency 1.5; String; Boolean True; Null |
| `Input #1, f(1)`, a `String * 3` | `abcdef,4` | `"abc"` |
| `With u`, `Input #1, .S, .N` | `x,4` | `"x"` and 4 |
| `Input #1, x(1)`, with `x = l`, a Long array | `3,4`; `abc,4`; `1.5,4` | Long 3; Long 0; Long 2 |
| `IV l(1)`, with `IV(x)` running `Input #1, x` | `3,4`; `abc,4`; `1.5,4` | Long 3; Long 0; Long 2 |
| `Input #1, a`, the whole String array | `3,4` | 6, with nothing stored |

### When the place is worked out

| Statement | File | VB6 |
|---|---|---|
| `Line Input #1, a(9)`; `a(-1)`; `au(9).S`; `x(9)` | `one`, `two`, `three` | 9, and `one` is still next |
| the same at the end of the file, or with the file closed | | 9, where `a(1)` is 62 or 52 |
| `Line Input #1, a(Nx())`, with `Nx` reading a line of its own | `1`, `2`, `three` | `Nx` reads `1`, and `a(1)` gets `2` |
| `Input #1, i, a(i)`, with `i` 0 | `2,b,c` | `i` is 2, and **`a(0)`** is `b` |
| `Input #1, a(0), a(9), a(1)` | `p,q,r` | 9, with `a(0)` empty and nothing read |
| `Input #1, a(0), a(1), a(2)` | two fields | 62, with the first two stored and `a(2)` as it was |

- **Every target is worked out before anything is read,** left to right, its subscripts once. That's the reverse of what the statement
  looks like: in `Input #1, i, a(i)`, the subscript is the old `i`.
- **At the end of the file** a String, a number and a Type's typed field keep what they had. For `Input #`, a Variant element or field
  is left Empty, as a Variant variable is. For `Line Input #` it's kept.

**Overturned while measuring.** The first run put `Line Input #1, x` into a helper with `x As Long`, and no project built: we expected
a conversion, or 13 at run time.

### In HexIDE (#7977)

`StatementExecutor.InputTargetOf` finds where each value goes before anything is read, by the same route as a ByRef argument.
What VB6 won't build stops the run as the statement is reached, with VB6's words. Two things are refused by name:
- **`k.AV(1)`**, where VB6 reads a line and drops it. A property that takes the argument itself, which VB6 won't build, looks the same
  to HexIDE.
- **`Input #` into a whole array.**
