## An array written with its type character or its empty parentheses (2026-12-25, #8817, #8819)

**The question.** `a$(i) = "x"` stores into an element by the array's name with its type character, and `a() = b()` copies a whole array by
its name with empty parentheses. HexIDE stopped at both. What do they do in vb6.exe, for each character and each way of declaring, and
what doesn't it compile?

**The probe.** 122 programs, each with a `Sub Main` of a few lines that logs what it finds, or its error number. Each was built with SP6's
`/make`, as native code and p-code, and run. The two agree on all but one row, which is marked.

**Result: both are other spellings of the plain name.** The character is only a check, as it is
[on a read](a-name-read-with-a-type-character.md): it has to be the element's declared type.

### Storing into an element

| Written | vb6.exe |
|---|---|
| `Dim a%(0 To 2): a%(1) = 7`, and the same with `&`, `!`, `#`, `@` and `$` | stores it; `TypeName(a(1))` is the character's type |
| the same, with the array declared `a(0 To 2) As Integer` and so on | the same |
| `Let s$(1) = "x"`, `s$ (1) = "x"`, `s$(n%) = "x"`, after a line number, in a single-line `If` | the same |
| two dimensions; `Dim s$()` then `ReDim s$(2)`; `ReDim s$(2)` alone; `Static a%(0 To 2)` | the same |
| a module's own array; another module's, `q$(1)` or `N.q$(1)`; a parameter `a$()`, which the caller's array gets | the same |
| a Type's field, `r.a%(1) = 7`, `r(1).n$(1) = "x"`, and `.n$(1) = "x"` in a `With` | the same |
| `Dim a(0 To 2) As String * 3: a$(1) = "x"` | `"x  "`: `$` fits a fixed-length String |
| `DefInt A` and `Dim a(0 To 2)`, then `a%(1) = 7` | an Integer 7 |
| `a%(1) = "7"`, `= 2.5`, `= 40000`; `s$(1) = Null`; `s$(3) = "x"`; `s$(1) = "x"` before any `ReDim` | 7, 2, error 6; error 94; error 9; error 9 |
| `a%(T%(1)) = T%(2)`, where `T%` logs its argument | p-code `T2`, `T1`: the value first. **Native code `T1`, `T2`** |
| `P%(2) = 7`, a Property Let with an index, with or without its Get; `Pr%(2) = 7` of another module; `P% = 7` without one | calls it |

### Other statements

| Written | vb6.exe |
|---|---|
| `Mid$(s$(1), 2, 1) = "X"`, `LSet s$(1) = "X"` | changes the element |
| `Input #1, s$(1), s$(2)`, `Line Input #1, s$(1)`, `Put #1, 1, a%(1)`, `Get #1, 1, a%(2)` | reads and writes the elements |
| `For a%(1) = 1 To 3` | counts in the element, and leaves 4 |
| `Add a%(1)`, to a ByRef parameter | the element is changed |
| `LBound(a%)`, `UBound(a%())`, `IsArray(a%)`, `For Each v In a%` | the array's own |

### A whole array

| Written, with `Dim a() As Integer, b(0 To 2) As Integer` | vb6.exe |
|---|---|
| `a() = b()`, `a() = b`, `a = b()`, `a% = b`, `a% = b%`, `a%() = b%()` | copies b; a later change to b isn't in a |
| `a%() = a%()` | leaves it as it is |
| `a% = F()`, `a%() = F()`, with `F` declared `As Integer()` | takes the result |
| `s() = Split("x,y", ",")`, `s$() = Split("x,y", ",")` | the parts |
| `Dim b() As Byte: b() = "AB"`, and `b() = StrConv("AB", vbFromUnicode)` | 4 bytes, and 2 |
| `v = b%`, `v = b%()`, into a Variant | a copy |
| `r.b = a%()`, `r.b() = a%()`, `a%() = r.f()`, with the arrays in a Type | copies it |
| `Erase a%`, `Erase a()`, `Erase a%()`, `Erase a%(), s$`, `Erase N.q$()`, `Erase r.f()`, `Erase r.f%`, `Erase r.f%()` | clears each, or frees a dynamic one: `UBound` is error 9 then |
| `Erase v()`, with an array in the Variant v | frees it: `UBound(v)` is error 9 |
| `v() = a%()`, with `Dim v` | **error 9** |
| `Bare() = 7`, a Property Let without an index | calls it |

### What doesn't compile

| Written | The compile error |
|---|---|
| `a%(1) = 7` for a Long, Byte, Date or Variant array, or an array in a Variant; `s$(1)` for a plain Long; `a& = b` for an Integer array; `Erase a%` for a Long one; `r.a&(1) = 7`, `r.s% = 7` and `r.s%` read, for an Integer array and a String in a Type; `P&(2) = 7` and `P& = 7` for Integer properties; `N.q%(1) = 7` for a String array; `H%(1) = 2` for a Sub | Type-declaration character does not match declared data type |
| `s$(1) = "x"` for a plain String, `c%(1) = 2` for `Const c% = 1`, `n() = 7` for a plain Integer | Expected array |
| `z%(1) = 7`, with nothing called z, with or without `Option Explicit` | Sub or Function not defined |
| `G%(1) = 2` for a Function that returns an Integer, from inside it too, and `F() = r%()` inside `F` | Function call on left-hand side of assignment must return Variant or Object |
| `a% = b%` with a fixed `a`; `a() = b%()` with a Long `a` | Can't assign to array |
| `a%(1, 1) = 7` for one dimension | Wrong number of dimensions |

**What was expected, and wrong:** that `z%(1) = 7` without `Option Explicit` makes a variable, as `z% = 7` does. It's taken for a call.
