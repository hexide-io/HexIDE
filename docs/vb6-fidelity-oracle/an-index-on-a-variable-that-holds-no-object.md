## An index on a variable that holds no object (2026-12-23, #8052, `/make`, native and p-code, SP6)

**The question.** `rs("Name")` where `rs As Object` is Nothing is an everyday line after an open that failed. What does VB6 raise? A class
variable and a Type's fields were measured already: 91 for Nothing and 13 for Empty. A plain `As Object` or `As Variant` variable wasn't.

**The probe.** One module, built native and as p-code, which logged the same in every row. Each row is a `Sub` of its own with fresh locals,
under `On Error Resume Next`, and logs `Err.Number`, `x`, and how often a Function used as the index or the value ran.

Each variable had the same eleven uses: `x = q(2)`, `Set y = q(2)`, `x = q(2).Key`, `q(2).Key = 5`, `q(2).Go`, `If q(2) Then`, `q(2) = 5`,
`Set q(2) = New Collection`, `Take q(2)`, `x = q("Name")` and `q("Name") = 5`.

| `q` | All eleven uses |
|---|---|
| `As Object`, Nothing | **91** |
| `As Collection`, Nothing | **91** |
| `As Variant`, holding Nothing | **91** |
| `As Variant`, Empty | **13** |
| `As Variant`, Null | **13** |
| `As Variant`, 5 | **13** |
| `As Variant`, `"abc"` | **13** |

After the error in `If q(2) Then x = 1`, the next statement to run is `x = 1`.

| Row | VB6 |
|---|---|
| A module's `Public mO As Object`, Nothing: `x = mO(2)`, `mO(2) = 5` | 91 each |
| A module's `Public mV As Variant`, holding Nothing: the same two | 91 each |
| A parameter `ByVal p As Object` given Nothing: `p(2)` | 91 |
| A parameter `p As Variant` given Nothing, and given Empty: `p(2)` | 91, and 13 |
| `x = q(1, 2)` and `q(1, 2) = 5` on Nothing; `x = q(1, 2)` on Empty | 91 each; 13 |
| `x = q(1)(2)` on Nothing, and on Empty | 91, and 13 |
| `x = q(Bump())` and `q(Bump()) = 5`, on Nothing and on Empty | 91 and 13, and `Bump` **ran once** each time |
| `q(2) = Bump()`, on Nothing and on Empty | 91 and 13, and `Bump` **ran once** each time |
| `Dim Twice As Object`, where the project has a Function `Twice`: `x = Twice(2)` | **91**: the local wins |
| `Dim Twice As Variant`, the same | **13** |
| `Dim Hex As Object`, and `As Variant`: `x = Hex(255)` | **91**, and **13**: the local wins over VBA's own `Hex` |
| Inside `Function FV(Optional n) As Variant`: `FV = FV(1) + 1` | no error, 42: **the Function is called** |
| Inside `Function FO(Optional n) As Object`: `x = FO(1)` | the Function is called, and what it returns, Nothing, makes the plain `x =` 91 |

**What the rows show:**
- **91 for Nothing, and 13 for a Variant holding anything that isn't an object or an array.** What the variable is declared doesn't matter.
- **It's an ordinary run-time error,** which `On Error` traps. None of these is refused when the program is compiled.
- **The index and the value are worked out first.** A Function in either place runs before the error.
- **A local name comes before a procedure's or a built-in's,** even where it holds nothing that can be indexed.
  `(discriminating: `Dim Twice As Object`; rules out looking for a procedure when the variable is no object)`
- **A Function's own name is the exception.** With arguments, it calls the Function.

### Missing arguments, other values, and names never declared (2026-12-23, #8052, `/make`, native and p-code, SP6)

Run the same way, a few hours later.

| Row | VB6 |
|---|---|
| An omitted `Optional p As Variant`: `x = p(2)`, `p(2) = 5` | 13 each |
| An omitted `Optional p As Object`: `x = p(2)` | 91 |
| A Variant holding `CVErr(5)`, `CDec(5)`, a Date, True, `CCur(5)`, `CDbl(5)` or `CByte(5)`: `y = x(2)` | 13 each |
| A Variant holding `CVErr(5)` or `CDec(5)`: `x(2) = 1` | 13 each |
| With no `Option Explicit` and no `Dim`: `zz = 5: x = zz(2)` | 13 |
| The same: `Set zz = Nothing: zz(2) = 5` | 91 |
| The same, with nothing assigned to it anywhere: `x = zz(2)` | the compile error **"Sub or Function not defined"** |

So a name that's assigned somewhere is a variable, declared or not.

**In more places,** each with an index that counts its calls. It ran once in every row, before the error:

| Variable | Read, Let and `Set` |
|---|---|
| `Dim c As Collection`, Nothing | 91 each |
| `p As Variant`, or `p` with no type, ByRef, given the caller's `Dim n As Long`, `As Integer` or `As String` | 13 each |
| A Public Variant in another module, named `Other.v(1)`, holding 5 or nothing yet | 13 each, and for `.Key` and `.Go` after it |
| A Public `As Object`, `As Collection` or Variant holding Nothing, named the same way | 91 each, and for `.Key` and `.Go` after it |

An error in the index itself comes first: `c(1 / 0)` on an unset Object or Collection is 11, read or stored.

### Not measured here

- **A variable declared with a scalar type,** such as `As Long`. A local `Left As String` gives the compile error
  "Expected array" (TL_05 in [A type character on a name the program also declares](a-type-character-on-a-name-the-program-also-declares-left-beside-a-user-left.md)).
