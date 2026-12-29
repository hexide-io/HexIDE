## LSet and RSet into a String (2026-10-28, #2517)

Measured on vb6.exe SP6, every row built native and as p-code, which logged the same lines. The oracle VM is an en-GB machine: `Format(1234.5, "Currency")` is `£1,234.50` and a date reads `28/10/2026`.

**The rule the rows give:**
- The target keeps its current length, `Len` of what it holds. `LSet` puts the value at the left and pads with spaces;
  `RSet` puts it at the right.
- **A value longer than the target is cut to its leftmost characters by both** (`RSet` too: `abc` given `123456` is `123`).
- The value is converted to a String first (12, 1.5 and True read `12`, `1.5` and `True`). Empty is `""`. **Null is 94,
  and the target is unchanged.**
- A Variant target's length is that of its String form: a Variant holding 12345 has length 5, and afterwards it holds
  a String.

| Expression | Result | Type | Err |
|---|---|---|---|
| `LSet s, abcde = "xy"` | `[xy   ] Len 5` | | 0 |
| `LSet s, abc = "123456"` | `[123] Len 3` | | 0 |
| `LSet s, abc = ""` | `[   ] Len 3` | | 0 |
| `LSet s, "" = "xy"` | `[] Len 0` | | 0 |
| `LSet s, abcde = 12` | `[12   ] Len 5` | | 0 |
| `LSet s, abcde = 1.5` | `[1.5  ] Len 5` | | 0 |
| `LSet s, abcde = True` | `[True ] Len 5` | | 0 |
| `LSet s, abcde = Null` | `[abcde] Len 5` | | 94 |
| `LSet s, abcde = Empty` | `[     ] Len 5` | | 0 |
| `LSet s, abcde = "xyz" & "w"` | `[xyzw ] Len 5` | | 0 |
| `LSet f5 (String * 5), = "ab"` | `[ab   ] Len 5` | | 0 |
| `LSet f5 (String * 5), = "1234567"` | `[12345] Len 5` | | 0 |
| `LSet f5 (String * 5), = ""` | `[     ] Len 5` | | 0 |
| `LSet v (Variant holding "abcde") = "x"` | `[x    ] String Len 5` | | 0 |
| `LSet v (Variant holding 12345) = "x"` | `[x    ] String Len 5` | | 0 |
| `RSet s, abcde = "xy"` | `[   xy] Len 5` | | 0 |
| `RSet s, abc = "123456"` | `[123] Len 3` | | 0 |
| `RSet s, abc = ""` | `[   ] Len 3` | | 0 |
| `RSet s, "" = "xy"` | `[] Len 0` | | 0 |
| `RSet s, abcde = 12` | `[   12] Len 5` | | 0 |
| `RSet s, abcde = 1.5` | `[  1.5] Len 5` | | 0 |
| `RSet s, abcde = True` | `[ True] Len 5` | | 0 |
| `RSet s, abcde = Null` | `[abcde] Len 5` | | 94 |
| `RSet s, abcde = Empty` | `[     ] Len 5` | | 0 |
| `RSet s, abcde = "xyz" & "w"` | `[ xyzw] Len 5` | | 0 |
| `RSet f5 (String * 5), = "ab"` | `[   ab] Len 5` | | 0 |
| `RSet f5 (String * 5), = "1234567"` | `[12345] Len 5` | | 0 |
| `RSet f5 (String * 5), = ""` | `[     ] Len 5` | | 0 |
| `RSet v (Variant holding "abcde") = "x"` | `[    x] String Len 5` | | 0 |
| `RSet v (Variant holding 12345) = "x"` | `[    x] String Len 5` | | 0 |

## Other targets and sources for `LSet` and `RSet`, and what doesn't compile (2026-12-25, #7579, `/make`, native and p-code, SP6)

**The question.** Can the target be a Type's member, an array's element, a Variant or a property? Can the source be something other than a String? And do `RSet` between Types, and a copy between a Type and a String, compile?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row. Native and p-code logged the same lines.
A target "holding abcd" is four characters long before the statement. The guest's short date is dd/mm/yyyy.

**What runs:**

| Statement | The target afterwards |
|---|---|
| `LSet p.s = "xy"`; `RSet p.s = "xy"`, a Type's String member holding abcd | `"xy  "`; `"  xy"` |
| `RSet p.f = "xy"`, a `String * 4` member | `"  xy"` |
| `LSet a(1) = "xy"`, a String array's element holding abcd | `"xy  "` |
| `RSet a(1) = "xy"`, a dynamic array's | `"  xy"` |
| `LSet v(1) = "xy"`, a Variant array's element holding abcd | `"xy  "` |
| `LSet v = "xy"`, a Variant holding abcd; one that is Empty | `"xy  "`; `""` |
| `RSet v = "ab"`, a Variant holding the number 1234 | `"  ab"`, now a String |
| `LSet v = "ab"`, a Variant holding 5 | `"a"`, now a String |
| `RSet v = "ab"`, a Variant holding Null | error 94 |
| `LSet s = 5`, s holding abcd | `"5   "` |
| `RSet s = 1.5`, the same | `" 1.5"` |
| `LSet s = True`, s 6 long | `"True  "` |
| `LSet s = #1/2/2003#`, s 12 long | `"02/01/2003  "` |
| `LSet s = v`, v Empty; v Null | `"    "`; error 94 |
| `LSet q(1) = p`, two Integers 1 and 2 into an array element of a Type with a Long | 131073 |
| `LSet e1.q = b1`, the Long 131073 into a member that is a Type of two Integers | 1 and 2 |

**What doesn't compile:**

| Statement | Compile error |
|---|---|
| `RSet q = p` between two Types, and between two variables of one Type | "RSet allowed only on strings" |
| `LSet s = p` and `LSet p = s`, a Type and a String, or a `String * 4` | "Type mismatch" |
| `LSet p = v`, a Variant into a Type | "Type mismatch" |
| `LSet i = 5`, an Integer; `LSet p.n = 5`, an Integer member | "LSet allowed only on strings and user-defined types" |
| `LSet k.P = "xy"`, a class's Public String, or a Property Get and Let | "Variable required - can't assign to this expression" |
| `LSet s = c`, a Collection | "Argument not optional" |

- **The target is any String or Variant variable, member or element.** It keeps its length as text and the source is converted to a String. (scope: the rows above)
- **A Variant target is measured by its value as text:** 1234 gives four characters. (discriminating: `RSet v = "ab"` on 1234; rules out the 2 bytes an Integer takes, which `"ab"` would fill)
- **A Type is copied only to a Type, and only by `LSet`.**

**Not measured:** an object with a default property that needs no argument, as the source; a control's property as the target.

**In HexIDE,** by #7579, read on main `66f87bf26`: `RSet` between Types and copies between a String and a Type are refused, which VB6 never compiles. So are the other targets and sources above, which VB6 runs.
