## Where Mid, LSet and RSet write (2026-12-24, #8404, `/make`, native and p-code, SP6)

**The question.** `Mid(names(0), 2) = "x"` was error 424 in HexIDE. Which targets do the three statements take, what does each hold
afterwards, and what does VB6 refuse?

**The probe.** 526 rows in three tables, each row alone under `On Error Resume Next`, after every variable was given its value again: `"abcdef"`, or
`"abcde"` in a `String * 5`. Native code and p-code gave the same answers but for the order of calls, below. A row VB6 won't compile
has the compiler's message. An error is in bold, and what the target then holds is between brackets.

**The rule.** Any String or Variant variable, array element or Type's field takes all three, however deep it is. Nothing else does.

| Target | `Mid(t, 2, 2) = "XYZ"` | `Mid$(t, 3) = "WXYZQ"` | `LSet t = "xy"` | `RSet t = "xy"` |
|---|---|---|---|---|
| `s`, a String; `sa(1)`, a String array; `da(1)`, a dynamic one; `va(1)`, a Variant array; `v(1)`, in the `Array(…)` a Variant holds; `vs(1)`, in a String array a Variant holds; `dv(1)`, a dynamic Variant array; `two(1, 1)`, two dimensions; `u.t`, a Type's field; `u.v`, a Variant field; `u.sa(1)`; `u.z.t`; `u.z.sa(1)`; `ua(1).t`; `ua(1).sa(1)`; `ua(1).z.sa(1)`; `G`, a module's Public variable; `Module1.G`; `GA(1)`; `Module1.GA(1)` | `[aXYdef]` | `[abWXYZ]` | `[xy    ]` | `[    xy]` |
| `u.fx`, a `String * 5` field; `u.fa(1)`; `fx`, a `String * 5`; `fa(1)`, an array of them | `[aXYde]` | `[abWXY]` | `[xy   ]` | `[   xy]` |
| `n`, an Integer; `l`, a Long; `d`, a Double; `dt`, a Date; `b`, a Boolean; `by`, a Byte; `cu`, a Currency; `sg`, a Single; `ia(1)`; `u.n`; `k`, an object variable; `sa`, a whole array | Type mismatch | Type mismatch | LSet allowed only on strings and user-defined types | RSet allowed only on strings |
| `e`, a Variant that is Empty | **5**, `[]` | **5**, `[]` | `[]` | `[]` |
| `KC`, a Const; `FS()`, a Function; `FS`; `k.F`, an object's Public variable; `k.VF`; `k.P`, a property; `o.F`, through an Object; `o.P`; `col(1)`, a Collection's item | Variable required - can't assign to this expression | Variable required - can't assign to this expression | Variable required - can't assign to this expression | Variable required - can't assign to this expression |
| `"abcdef"`; `(s)` | Syntax error | Syntax error | Syntax error | Syntax error |
| `u`, a whole Type | Type mismatch | Type mismatch | Type mismatch | RSet allowed only on strings |
| `v`, a Variant holding an array | **13**, Variant() 0 to 1: String [q] String [abcdef] | **13**, Variant() 0 to 1: String [q] String [abcdef] | **13**, Variant() 0 to 1: String [q] String [abcdef] | **13**, Variant() 0 to 1: String [q] String [abcdef] |
| `sa(9)`, past the end; `da(9)`, past the end | **9**, `[-]` | **9**, `[-]` | **9**, `[-]` | **9**, `[-]` |

Inside a class, its own Public and Private variables are targets like any other. `Me.F` isn't, and neither is its own property: both
are "Variable required - can't assign to this expression". A ByRef parameter writes through to what it was given.

**Values and limits,** the same for `sa(1)`, `u.t`, a Variant's element and a field in an array of Types:

| Statement | Left with | In a `String * 5` field |
|---|---|---|
| `Mid(t, 9) = "X"` | **5**, `[abcdef]` | **5**, `[abcde]` |
| `Mid(t, 0) = "X"` | **5**, `[abcdef]` | **5**, `[abcde]` |
| `Mid(t, 2, -1) = "X"` | **5**, `[abcdef]` | **5**, `[abcde]` |
| `Mid(t, 2, 0) = "X"` | `[abcdef]` | `[abcde]` |
| `Mid(t, 2) = Null` | **94**, `[abcdef]` | **94**, `[abcde]` |
| `Mid(t, 2) = ""` | `[abcdef]` | `[abcde]` |
| `MidB(t, 3, 2) = "X"` | `[aXcdef]` | `[aXcde]` |
| `MidB$(t, 3) = "XY"` | `[aXYdef]` | `[aXYde]` |
| `Mid(t, 2.5, "2") = 789` | `[a78def]` | `[a78de]` |
| `LSet t = Null` | **94**, `[abcdef]` | **94**, `[abcde]` |
| `LSet t = 12.5` | `[12.5  ]` | `[12.5 ]` |
| `RSet t = True` | `[  True]` | `[ True]` |
| `LSet t = #1/2/2003#` | `[02/01/]` | `[02/01]` |
| `LSet t = 70000` | `[70000 ]` | `[70000]` |
| `RSet t = Empty` | `[      ]` | `[     ]` |
| `LSet t = "123456789"` | `[123456]` | `[12345]` |
| `RSet t = "123456789"` | `[123456]` | `[12345]` |
| `LSet t = by` | `[123   ]` | `[123  ]` |
| `RSet t = sg` | `[1234.5]` | `[1234.]` |
| `LSet t = CDec("1.50")` | `[1.5   ]` | `[1.5  ]` |

- **The value becomes text as `CStr` has it,** a Currency too: `LSet t = 1.25@` starts with `1.25`.
- An object with no default member is **438**, and an Error value or a Variant holding an array **13**, each with nothing changed.
  A whole array or a Type as the value is the compile error "Type mismatch", and `LSet t = Nothing` "Invalid use of object".

**A Variant that doesn't hold text:**

| Statement | Left with |
|---|---|
| `va(1) = 12345 : Mid(va(1), 2, 1) = "9"` | `[19345]` |
| `va(1) = 12345 : LSet va(1) = "9"` | `[9    ]` |
| `va(1) = Null : Mid(va(1), 1, 1) = "9"` | **94**, Null |
| `va(1) = Null : LSet va(1) = "9"` | **94**, Null |
| `va(1) = Empty : LSet va(1) = "9"` | `[]` |
| `va(1) = Empty : Mid(va(1), 1) = "9"` | **5**, `[]` |
| `v = Null : LSet v = "9"` | **94**, Null |
| `v = Empty : LSet v = "9"` | `[]` |
| `v = 1.5 : LSet v = "9"` | `[9  ]` |
| `v = True : RSet v = "9"` | `[   9]` |
| `v = #1/2/2003# : LSet v = "9"` | `[9         ]` |
| `Set v = k : LSet v = "9"` | **438**, the object |
| `Set v = Nothing : LSet v = "9"` | **91**, Nothing |
| `Set v = k : Mid(v, 1) = "9"` | **438**, the object |
| `v = CVErr(5) : LSet v = "9"` | **13**, `[Error 5]` |
| `v = CDec("1.50") : LSet v = "9"` | `[9  ]` |
| `v = 70000 : LSet v = "9"` | `[9    ]` |
| `v = by : LSet v = "9"` | `[9  ]` |

**`Mid` turns what a Variant holds into text first,** and it stays text where the statement then fails. After `Mid(v, 90) = "x"` (5),
`Mid(v, 1, -1) = "x"` (5), `Mid(v, 1) = Null` (94) or `Mid(v, 1) = CVErr(5)` (13), a Variant that held 12345, 1.5, a Date, True or a
Decimal is a String of the same text, and one that was Empty is `""`. A failed `LSet` leaves the Variant as it was.

**Through a `ByRef v As Variant` parameter:**

| The caller gives it | `Mid(v, 1, 1) = "9"` | `LSet v = "xy"`, `RSet v = "xy"` |
|---|---|---|
| an Integer, Long, Double, Boolean, Date or Currency variable, or an Integer array's element | **13**, unchanged | no error, and unchanged, in the procedure too |
| a String or Variant variable, a String array's element or a String field | written | written |
| `(n)` or `12345`, so nothing of the caller's | written | written |
| a whole String array | **13** | **13** |

**The order.** Each function adds its number to a list as it's called:

| Statement | p-code | Native |
|---|---|---|
| `Mid(sa(I(1)), I(2), I(3)) = T("4")` | 1234 | 1234 |
| `Mid(s, I(2), I(3)) = T("4")` | 234 | 234 |
| `Mid(ua(I(1)).sa(I(2)), I(3)) = T("4")` | 2134, then error 5 | 1234 |
| `LSet sa(I(1)) = T("2")` | 21 | 12 |
| `RSet ua(I(1)).sa(I(2)) = T("3")` | 321 | 123 |
| `Mid(sa(9), I(2), I(3)) = T("4")` | none, then error 9 | none |
| `LSet sa(9) = T("2")` | 2, then error 9 | none |
| `Mid(sa(1), I(0), I(3)) = T("4")` | 034, then error 5 | 034 |
| `LSet two(I(1), I(0)) = T("2")` | 210 | 102 |

**Between Types,** `LSet recs(0) = recs(1)` and `LSet u.z = recs(1).z` copy, as between two variables. `RSet` between two is "RSet
allowed only on strings".

**Between two of one Type that hold objects** (2026-12-25, native and p-code), `LSet a = b` copies the reference and lets go of the one `a` held. With an
object in `a.o` and another in `b.o`, the log runs: the first one's `Class_Terminate`, then the statement after `LSet`, then `b.o = Nothing` with no
`Terminate`, then `Set a.o = Nothing` and the second one's. Where `b.o` is Nothing, so is `a.o` afterwards. A String field is a copy too. Two Types, one of
them with an object in it, are the compile error "Type mismatch".

**A control is no target,** by its own name or by its `Text` (2026-12-25, native and p-code). `LSet Text1 = "xy"`, `RSet Text1 = "xy"`, `Mid(Text1, 1, 1) = "x"`,
`Input #1, Text1` and `Line Input #1, Text1`, and the same with `Text1.Text`, are each the compile error "Variable required - can't assign to this expression".

**Written otherwise:**

| Statement | |
|---|---|
| `Mid s, 2, 2 = "XY"` | Syntax error |
| `Mid(s) = "XY"` | Syntax error |
| `Mid(s, 2, 2, 1) = "XY"` | Syntax error |
| `Mid(s, , 2) = "XY"` | Syntax error |
| `Mid(s, 2, ) = "XY"` | Syntax error |
| `Let Mid(sa(1), 2) = "XY"` | **424**, `[abcdef]` |
| `VBA.Mid(sa(1), 2) = "XY"` | **424**, `[abcdef]` |
| `Mid(sa(1), 2) = sa(1)` | `[aabbdd]` |
| `Mid(sa(1), 1) = Mid(sa(1), 2)` | `[bcdeff]` |
| `LSet sa(1) = Mid$(sa(1), 3)` | `[cdef  ]` |

- **`Let Mid(…)` and `VBA.Mid(…)` are the function,** whose result has nothing to assign to.
- **`Mid(sa(1), 2) = sa(1)` writes a String over itself,** and VB6 garbles it: `abcdef` becomes `aabbdd`, where a copy taken first
  would give `aabcde`. That's a defect of VB6's, and HexIDE gives `aabcde`.

**In HexIDE** (#8404): the same, but for that one, and for the order inside `recs(i).names(j)`, whose subscripts go from left to right.
