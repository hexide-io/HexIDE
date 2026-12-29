## ObjPtr, StrPtr and VarPtr, by their relations (2026-10-28, #2622)

**The question.** HexIDE has none of the three. A program uses them for identity rather than memory: an object's `ObjPtr`
as a Collection key, `StrPtr(s) = 0` to tell `vbNullString` from `""`, `VarPtr` to see that two names are one variable.
Each value is an address, so what can be measured is the relations between values, not the values.

**The probe.** A Standard EXE `Sub Main` logging each relation as a Boolean or a difference. The two `Collection`s are
`New`, `o` is an `Object`, and the arrays are `(3)` of each type. A second project passes a `Long` and a `String` to a Sub
`ByRef` and `ByVal` and compares inside it. The literal arguments are each a project of their own, since a compile error
stops the build.

| Probe line | vb6.exe |
|---|---|
| objptr Nothing | 0 |
| objptr unset Object | 0 |
| objptr object nonzero | True |
| objptr same object, two variables | True |
| objptr two objects differ | True |
| objptr type | Long |
| objptr after Set Nothing | 0 |
| strptr vbNullString | 0 |
| strptr unassigned String | 0 |
| strptr empty string nonzero | True |
| strptr copy differs | True |
| strptr same variable twice | True |
| strptr type | Long |
| varptr nonzero | True |
| varptr same variable twice | True |
| varptr two variables differ | True |
| varptr Long array step | 4 |
| varptr Integer array step | 2 |
| varptr Currency array step | 8 |
| varptr Variant array step | 16 |
| varptr type | Long |
| varptr of a String variable is not its StrPtr | True |
| varptr ByRef param is the caller's | True |
| varptr ByVal param is not | True |
| strptr ByRef String param is the caller's | True |
| strptr ByVal String param is not | True |
| `ObjPtr(5)` | native: compile error "Type mismatch"; p-code: compile error "Type mismatch" |
| `ObjPtr("a")` | native: compile error "Type mismatch"; p-code: compile error "Type mismatch" |
| `StrPtr(5)` | native: [6363804] Long/3 err 0; p-code: [5511596] Long/3 err 0 |
| `VarPtr(5)` | native: [1703144] Long/3 err 0; p-code: [1703066] Long/3 err 0 |

So `ObjPtr` is 0 for Nothing and the same for one object through two variables; `StrPtr` is 0 for a String never
assigned and for `vbNullString`, non-zero for `""`, and different after an assignment copies the string; `VarPtr` names
the variable, so a `ByRef` parameter has its caller's and a `ByVal` one doesn't, and an array's elements step by their
size. All three are Longs. `ObjPtr` of a non-object is a compile-time Type mismatch, while `StrPtr` and `VarPtr` of a
literal compile and point at a temporary, at an address that differs between builds.

### The operand shapes and argument counts left (2026-12-22, #7577, SP6)

**The question.** The section above measured `ObjPtr` on objects, `StrPtr` on Strings, and `VarPtr` on variables and
one-dimensional Long, Integer, Currency and Variant elements. What do the three do with every other operand, and with
the wrong number of arguments?

**The probe.** hexide-docs wrote one main project, plus one project for each row that might not compile. hexide-frm
built each with `/make` as native code and as p-code and ran it on the Win10 guest. Only the relations were logged: zero
or not, equal or not, and the distance between two addresses. **The two builds agreed on every row but one,** `t.s`,
below.

**Compile errors:**

| Expression | Compile error |
|---|---|
| `ObjPtr()`, `StrPtr()`, `VarPtr()` | "Argument not optional" |
| `ObjPtr(c, c)`, `StrPtr(s, s)`, `VarPtr(x, x)` | "Wrong number of arguments or invalid property assignment" |
| `ObjPtr(v)`, where `v` is a Byte, Long, Double, Currency, Boolean or Date variable | "Type mismatch", as for `ObjPtr(5)` above |
| `VarPtr(a)` and `StrPtr(a)`, where `a()` is a dynamic Long array | "Type mismatch" |

**`ObjPtr` of a Variant:**

| The Variant holds | Result |
|---|---|
| Empty, a Long 5, or Null | 424 |
| Nothing | 0, no error |
| a Collection | nonzero, equal to `ObjPtr` of the Collection itself |

`ObjPtr(Form1)` is nonzero and the same twice, and so is `ObjPtr(Form1.Text1)`.

**`StrPtr`:**
- **of `5&`, `5.5`, `True`, and of Long, Date and Currency variables:** each compiles, runs, and is nonzero. The value
  is converted to a String first, as the measured Integer temporary was.
- **of a Variant holding a copy of a String:** nonzero, the same on each call, and different from the original String's.
- **of a Variant holding Empty, and of `""`:** nonzero. **Of a Variant holding Null:** 94.
- **of a `String * 5` variable:** nonzero, and the same on two calls.

**`VarPtr`, the distance between neighbours:**

| Shape | Distance in bytes |
|---|---|
| one-dimensional Byte, Boolean, Single, Double, Date array | 1, 2, 4, 8, 8 |
| one-dimensional String, Object, Collection array | 4 each |
| one-dimensional `String * 3` array, local | 4 |
| one-dimensional array of `Type U` (an Integer, then a Long) | 8 |
| `m(1, 2) As Long`: `m(1, 0)` from `m(0, 0)`, `m(0, 1)` from `m(0, 0)` | 4, 8: the first subscript varies fastest |
| `m3(1, 1, 1) As Integer`: `m3(0, 0, 1)` from `m3(0, 0, 0)` | 8 |
| a ParamArray's `a(1)` from `a(0)` | 16, and `a(0)` is not the caller's variable |
| `VarPtr(lg + 1)` twice; `VarPtr(5)` twice | nonzero, and the same both times. `VarPtr(lg + 1)` isn't `VarPtr(lg)` |

**`VarPtr` into a Type.** The probe used `Type T`: `a As Integer`, `b As Long`, `c As Byte`, `d As Double`,
`s As String * 3`, `g As Integer`. The offsets from `t.a` were:
- `t.b` 4, `t.c` 8, `t.d` 12, `t.g` 26;
- `VarPtr(t)` is `VarPtr(t.a)`;
- `Len(t)` is 20 and `LenB(t)` is 28.

**`t.s`, the `String * 3` field,** was -148 natively and 452 as p-code. Its address isn't a fixed offset.

**What it shows.**
- **A Type's members align to 4 bytes at most,** so a Double sits at 12, not 16. A fixed string field holds 2 bytes a
  character: 26 is 20 plus 6.
- **`VarPtr` of a fixed-string field isn't the field.** Reasoned, not checked: it's passed through a temporary String,
  as the differing builds suggest.
- **`ObjPtr` refuses a typed non-object at compile time.** Through a Variant it's 424 at run time, except for Nothing,
  which is 0.

### Temporaries, wider elements, other Types, and whole arrays (2026-12-22, #7708, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The builds logged the same lines except where a row says so. A statement that doesn't compile has
a project of its own.

**`VarPtr`, the distance from the first element of a two-dimensional array:**

| Elements | `(1, 0)` | `(0, 1)`, the first subscript having two values |
|---|---|---|
| Byte | 1 | 2 |
| Integer | 2 | 4 |
| String, Object | 4 | 8 |
| Double, Currency | 8 | 16 |
| `Type TB`, 12 bytes | 12 | 24 |
| Variant | 16 | 32 |

`ml(1, 2, 3) As Long` stepped 4, 8 and 24 by its three subscripts. A dynamic `dl(1, 2) As Long` stepped 4 and 8.

**`VarPtr` into a Type,** as offsets from the variable:

| Type | Offsets | `LenB` |
|---|---|---|
| Byte, Variant, Byte, Currency, Byte, Date, Boolean, Object, String | 0, 4, 20, 24, 32, 36, 44, 48, 52 | 56, with `Len` 45 |
| `TB`: Byte, Byte, Integer, Byte, Single | 0, 1, 2, 4, 8 | 12 |
| Byte, then a nested `TB`, then a Long: the nested one, its Single, and the Long | 4, 12, 16 | not read |
| Byte, `x(2) As Integer`, Byte, `y() As Long`, Long: `x(0)`, `x(1)`, the second Byte, the last Long | 2, 4, 8, 16 | 20 |

The same offsets came through `With`, through an element of an array of the Type, and through a ByRef parameter.

**A fixed-length String is passed as a copy.** `VarPtr(t.s)` wasn't at a fixed distance from `t`, wasn't the same on two
calls in one expression, and differed between the builds: -224 natively and -588 as p-code. **A `String * 3` array
stepped 4 natively and 8 as p-code,** so the 4 in the table above isn't a size either.

**Temporaries.** Each was called twice in one expression, `StrPtr(x) = StrPtr(x)`:

| Function | Operands | Result |
|---|---|---|
| `StrPtr` | `CDate(5)`, `ObjPtr(Nothing)`, a Long element, `1 + 1`, `CCur`, `CByte`, `CDec`, `CSng`, `lg + 1`, `"a" & "b"`, `Left$`, `Empty`, `LenB(s)`, a Variant | nonzero, and different each time |
| `StrPtr` | `vbNullString`, and a String never assigned | 0 |
| `StrPtr` | `Null`; `CVErr(5)` | 94; 13 |
| `VarPtr` | `CDate(5)`, `"a"`, `True`, `Null`, `Empty`, `CCur`, `CDec`, `s & "x"`, `lg + 1`, `ObjPtr(Nothing)`, `Left$`, `CVErr(5)`, `(lg)`, and `Nothing` once | nonzero, different each time, and never `lg`'s own |

The section above has `VarPtr(lg + 1)` the same twice. Its two calls were read apart, and these two were alive at once.

**Refused, or not:**

| Expression | Result |
|---|---|
| `VarPtr(a)` of a whole Integer, String, Variant, Byte, Object or Type array, or a fixed Long array | compile error, "Type mismatch" |
| `VarPtr(v)`, a Variant holding an array | nonzero |
| `ObjPtr` of an Integer, Single, String, `String * n`, Type, array or literal | compile error, "Type mismatch" |
| `ObjPtr` of a Variant holding a String, Date, Boolean, Double, Decimal, Error, array or Byte; `ObjPtr(Empty)`, `ObjPtr(Null)` | 424 |
| `StrPtr(Nothing)` | compile error, "Invalid use of object" |
| `StrPtr` of a Collection variable; of a Type | compile errors, "Argument not optional"; "Type mismatch" |
| three arguments | compile error, "Wrong number of arguments or invalid property assignment" |

### A whole dynamic array, and a ByRef field while its record is assigned over (2026-12-25, #7708, `/make`, native and p-code, SP6)

**The questions.** `VarPtr(a)` of a whole array is a compile error above. Is it so for a dynamic one? And a field passed ByRef keeps its place when the whole record is assigned over, but what does the parameter read then?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row. Native and p-code logged the same lines.

| Expression | Result |
|---|---|
| `VarPtr(a)`, `a()` a dynamic array of Integer, Long, Double, Byte, String or Variant, after `ReDim a(3)` | compile error, "Type mismatch" |

`P r.b, r.s, r, o` calls `Private Sub P(x As Long, t As String, r As R, o As R)`, with `r` holding 2 and "one", and `o` 12 and "two":

| In `P` | `x`, `t` | `r.b`, `r.s` | `VarPtr(x) = VarPtr(r.b)` |
|---|---|---|---|
| at the start | 2, "one" | 2, "one" | True |
| after `r = o` | **12, "two"** | 12, "two" | True |
| after `x = 99`, `t = "set"` | 99, "set" | 99, "set" | not read |

**A ByRef field is the record's own storage,** so assigning the whole record changes what the parameter reads, for a Long and for a String. (discriminating: the second row; rules out the parameter keeping the value it was called with)

**Not measured:** a field of a record in an array; an object field.
