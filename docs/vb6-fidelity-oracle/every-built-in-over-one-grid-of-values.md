### Every built-in over one grid of values (2026-12-23, /make, native and p-code, SP6)

**The question.** What does each operator and built-in function give for every kind of value, and of what type?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run on the Win10 guest under en-GB on 2026-12-23 (hexide-int). Every function was called through Variants with every combination of the values below, 55 in the last position and 18 or 55 in the others,
and each result was logged with its type. That's 195,679 cells. The builds agreed in all but the 403 `PV` cells named on the financial page.

| Part | Rows |
|---|---|
| [Functions of one argument](every-function-of-one-argument.md#functions-of-one-argument-over-the-grid-2026-12-23-make-native-and-p-code-sp6) | 4,876 cells |
| [String functions, Partition, RGB, Choose, IIf and Switch](every-string-function-over-the-grid.md#string-functions-partition-rgb-choose-iif-and-switch-over-the-grid-2026-12-23-make-native-and-p-code-sp6) | 51,814 cells |
| [Date functions](every-date-function-over-the-grid.md#date-functions-over-the-grid-2026-12-23-make-native-and-p-code-sp6) | 25,781 cells |
| [Operators](every-operator-over-the-grid.md#operators-over-the-grid-2026-12-23-make-native-and-p-code-sp6) | 51,425 cells |
| [Financial functions](every-financial-function-over-the-grid.md#financial-functions-over-the-grid-2026-12-23-make-native-and-p-code-sp6) | 52,488 cells |
| [Format, FormatNumber, FormatCurrency and FormatPercent](every-format-mask-over-the-grid.md#format-formatnumber-formatcurrency-and-formatpercent-over-the-grid-2026-12-23-make-native-and-p-code-sp6) | 8,250 cells |
| [Round](round-over-the-grid.md#round-over-the-grid-2026-12-23-make-native-and-p-code-sp6) | 1,045 cells |
| [Number masks](number-masks-over-twenty-numbers.md#number-masks-over-twenty-numbers-2026-12-23-make-native-and-p-code-sp6) | 206 masks over 20 numbers |
| [Typed variables](typed-variables-over-the-built-ins.md#typed-variables-over-the-built-ins-2026-12-23-make-native-and-p-code-sp6) | 4,532 rows |

**Reading a cell.** A letter for the type, then the value as `Str$` writes it. `E13` is run-time error 13.

| Letter | Type | Letter | Type |
|---|---|---|---|
| `I` | Integer | `M` | Decimal |
| `L` | Long | `Y` | Byte |
| `S` | Single | `T` | Date, as its serial number |
| `D` | Double | `'…'` | String, where `{32}` is character 32 |
| `C` | Currency | `Err` | an Error value |

`True`, `False`, `Null` and `Empty` are themselves. `×5` is the same result five times running. An array is its elements in brackets, then its bounds.

**The 55 values:** `Empty`, `Null`, `True`, `False`, `CByte(0)`, `CByte(200)`, `0`, `1`, `-1`, `2`, `3`, `7`, `255`, `256`, `32767`, `CInt(-32768)`, `32768`, `2147483647`, `CLng(-2147483647 - 1)`, `0.5`, `1.5`, `2.5`, `-0.5`, `-1.5`, `-2.5`, `10000000000#`, `1E+300`, `1E-300`, `CSng(1.1)`, `CSng(16777216)`, `CCur(1.2345)`, `CCur("922337203685477.5807")`, `CDec(1.5)`, `CDec("79228162514264337593543950335")`, `DateSerial(2026, 12, 22)`, `DateSerial(100, 1, 1)`, `DateSerial(9999, 12, 31)`, `CDate(0.75)`, `CDate(-1.25)`, `""`, `"abc"`, `"ABC"`, `"12"`, `" 12 "`, `"-1.5"`, `"1,234"`, `"&H10"`, `"1e3"`, `"True"`, `"1/31/2000"`, `"10:30"`, `"a,b,,c"`, `"ßé"`, `CVErr(13)`, `Array(1, 2, 3)`.

**The 18 values:** `Empty`, `Null`, `True`, `0`, `1`, `-1`, `2`, `3`, `2.5`, `3.5`, `40000`, `CDec(2)`, `"2"`, `""`, `"b"`, `"abcabc"`, `CDate(2)`, `CVErr(5)`.

### What the rows show

**Arguments**

- **An argument VB6 declares with a type converts before the function looks at anything.** `Left(Null, "b")` is 13 and not Null.
- **Typed arguments convert last to first.** `DateSerial(Null, 1, "")` is 13, for the `""`, and not 94, for the Null.
- **A number past the type is 6, but past a Date it depends.** It's 6 from a typed number or an argument declared As Date, and 13 from a Variant.
- **An Error value or an array is 13,** beside Null too.
- **A Variant argument converts when its turn comes.** `Mid(Null, 1, "b")` is Null, and `Mid(Null, "b")` is 13.

**Operators**

- **Null doesn't hide the other operand's error.** VB6 converts that one first, so an Error value or an array beside Null is 13.
- **A String of "True" or "False" is a number to `\`, `Mod` and the bitwise operators,** where either operand is a Variant. With both typed it's 13, and it's 13 for `+`, `-`, `*`, `/` and `^` always.
- **A typed Boolean over a typed String gives a Boolean.** `True \ "6"` is True and `True Mod "6"` False.
- **`\` converts its left operand, range and all, before it reads the right one.** `10000000000# \ "abc"` is 6 and not 13.
- **A Date result past the Date range** is a Double where an operand is a Variant, and 6 with both typed: `dt + d` is 6, and `vd + vt` the Double 10000046378.
- **A Date compares by its serial** with a number, a Boolean or Empty.

**Types**

- **`Round` keeps its argument's type,** and gives an Integer for a Boolean or Empty.
- **`Len` of a variable is an Integer unless it's a String or a Variant,** when it's a Long.
- **`CByte(True)` is 255,** and `ChrB(True)` is that character.
- **`DateDiff` past a Long** is a Double.

**Dates**

- **`DateSerial` carries the months before it reads a two-digit year.** `DateSerial(100, 0, 1)` is December 1999, and `DateSerial(49, 13, 1)` January 1950. A year below 0 counts back from 2000.
- **`TimeSerial` below zero is a fraction of a day before the zero date.** `TimeSerial(0, 0, -1)` reads as 00:00:01 on 30 December 1899.
- **`DateValue` and `TimeValue` read text only.** `DateValue(32768)` is 13, and `TimeValue(1.5)` is 01:05.

**Format**

- **A mask is a date's or a number's by its first character that means anything.**
- **A number that rounds to zero in its section is a zero,** has no sign, and goes to the zero section.
- **The digits fill a mask from the point outwards,** and the first place takes all that are left. A Date with the serial 46378 under `0-00-00` is 4-63-78.
- **An exponent's mantissa fills every place before its point.** That Date under `##0.0E+0` is 463.8E+2.
- **Nothing is too large to show.** A Double has 15 significant digits, a Single 7, and a Currency and a Decimal all of theirs.
- **`Format` turns an Empty variable passed to it into Null.** This one looks like a defect.

### What the grid doesn't cover

One locale, en-GB, where 1.5 is a time to `TimeValue` and `1/31/2000` is read as the 31st of January. No object, no Variant holding a user-defined type, and no String with an odd number of bytes.
