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
