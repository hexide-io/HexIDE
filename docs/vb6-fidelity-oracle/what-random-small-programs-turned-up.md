## What random small programs turned up (2026-12-25, `/make`, native and p-code, SP6)

**The question.** Where do VB6 and HexIDE give different answers to ordinary little programs that nobody thought to ask about?

**The probe.** A generator wrote 46,200 one-statement tests and 10,000 procedures at random. VB6 ran them as p-code, and HexIDE 0.11.0 and a build of main at `6b3fbd8ec` ran the same ones. About three tests in a hundred differed. Each was
cut down to its smallest part that still did, which left some 45 causes. The rows below were then asked one by one: VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), under en-GB. Each expression was
stored in a Variant under `On Error Resume Next`, and `TypeName` and `CStr` of it are the answer. Native and p-code logged the same, except where a row says so.

### `TimeSerial` with a negative result

Each time alone as a number and as text, and added to 10:00 on 1 January 2000:

| Expression | `CDbl` | `CStr` | Added to 10:00 |
|---|---|---|---|
| `TimeSerial(0, -30, 0)` | -2.08333333333333E-02 | 00:30:00 | 2000-01-01 09:30:00 |
| `TimeSerial(0, 0, -1)` | -1.15740740740741E-05 | 00:00:01 | 2000-01-01 09:59:59 |
| `TimeSerial(-1, 59, -1)` | -7.06018518518518E-04 | 00:01:01 | 2000-01-01 09:58:59 |
| `TimeSerial(-25, 0, 0)` | -1.04166666666667 | 29/12/1899 01:00:00 | 1999-12-31 09:00:00 |
| `TimeSerial(-49, 0, 0)` | -2.04166666666667 | 28/12/1899 01:00:00 | 1999-12-30 09:00:00 |
| `TimeSerial(-24, 0, 0)` | -1 | 29/12/1899 | 1999-12-31 10:00:00 |
| `TimeSerial(2, -30, 0)` | 0.0625 | 01:30:00 | 2000-01-01 11:30:00 |
| `TimeSerial(-2, 150, 0)` | 2.08333333333333E-02 | 00:30:00 | 2000-01-01 10:30:00 |
| `TimeSerial(-32768, 0, 0)` | -1365.33333333333 | 04/04/1896 08:00:00 | 1996-04-06 02:00:00 |
| `TimeSerial(32767, 32767, 32767)` | 1388.42577546296 | 19/10/1903 10:13:07 | 2003-10-20 20:13:07 |

**The result is `(h * 3600 + m * 60 + s) / 86400`, sign included** (scope: the rows above). So a negative time takes that much off the date it's added to. As text it reads as a time of day, since a Date's fraction counts
forward below zero too: `TimeSerial(0, -30, 0)` is written 00:30:00. (discriminating: `TimeSerial(0, -30, 0)`, -0.0208; rules out the moment half an hour before midnight on 30 December 1899, which is -1.979.)

`DateAdd("n", -30, 0)` does give that moment, 29/12/1899 23:30:00 (p-code only).

### `DateSerial` around the year 100

| Expression | VB6 |
|---|---|
| `DateSerial(100, 1, 1)` | the Date 01/01/100 |
| `DateSerial(100, 1, 0)` | error 5 |
| `DateSerial(100, 0, 1)`, `DateSerial(100, -1, 60)` | the Date 01/12/1999; the Date 30/12/1999 |
| `DateSerial(101, -11, 1)`, `DateSerial(101, -12, 1)` | the Date 01/01/2000; the Date 01/12/1999 |
| `DateSerial(150, -600, 1)`, `DateSerial(150, -612, 1)`, `DateSerial(200, -1201, 1)` | the Date 01/12/1999; the Date 01/12/1998; the Date 01/11/1999 |
| `DateSerial(99, 12, 1)`, `DateSerial(99, 12, 32)` | the Date 01/12/1999; the Date 01/01/2000 |
| `DateSerial(99, 13, 1)`, `DateSerial(99, 13, 32)`, `DateSerial(98, 25, 1)` | the Date 01/01/100; the Date 01/02/100; the Date 01/01/100 |
| `DateSerial(0, 0, 1)`, `DateSerial(0, -12, 1)` | the Date 01/12/1999; the Date 01/12/1998 |
| `DateSerial(-1, 1, 1)` | the Date 01/01/1999 |
| `DateSerial(1999, 13, 1)`, `DateSerial(2000, -1200, 1)` | the Date 01/01/2000; the Date 01/12/1899 |
| `DateSerial(9999, 13, 1)` | error 5 |
| `DateSerial(29, 1, 1)`, `DateSerial(30, 1, 1)` | the Date 01/01/2029; the Date 01/01/2030 |

- **The months are carried into the year first, and a year from -99 to 99 is then read as two digits.** So 1 December of the year 99 becomes 1999, while 1999's thirteenth month written as `DateSerial(99, 13, 1)` becomes the year 100. Here 30 is 2030,
  by Windows' setting for two-digit years.
- **A month `m` of 0 or less borrows `(1 - m) \ 12 + 1` years,** so -11 is the thirteenth month of the year before, and not its own first. A model of this and of the line above gives all 22 rows. (discriminating: `DateSerial(101, -11, 1)`, 1 January
  2000; rules out borrowing one year for -11, which gives the year 100.)
- **The days are added last,** to a year already settled: `DateSerial(99, 12, 32)` is 2000, and `DateSerial(100, 1, 0)` leaves the range and is 5.

This looks like a slip of VB6's rather than something it meant. `DateAdd` before the first date, `DateAdd("d", -1, CDate(-657434))` and with "yyyy", is error 5.

### Text added to a Date variable is read as `CDate` reads it

`d` is a Date variable at 1 January 2000, `s` a String variable at "12:30", and `v` a Variant holding the date:

| Expression | VB6 |
|---|---|
| `d + "12:30"`, `"12:30" + d`, `d + s`, `s + d` | the Date 01/01/2000 12:30:00 |
| `"1.5" + d`, `d + "1.5"` | the Date 01/01/2000 01:05:00 |
| `"0.5" + d`, `"5.0" + d`, `"2.13" + d` | the Date 01/01/2000 00:05:00; the Date 01/01/2000 05:00:00; the Date 01/01/2000 02:13:00 |
| `"5" + d`, `".5" + d`, `"25.5" + d`, `"1e1" + d` | the Date 06/01/2000; the Date 01/01/2000 12:00:00; the Date 26/01/2000 12:00:00; the Date 11/01/2000 |
| `"1/2/2003" + d` | the Date 03/02/2103 |
| `"1,234" + d` | the Date 03/01/334 |
| `"abc" + d`, `"" + d` | error 13 |
| `"12:30" - d`, `"12:30" + v` | error 13 |
| `v + "1.5"`, `CVar("1.5") + d` | the Date 02/01/2000 12:00:00 |
| `"1.5" * d`, `"1.5" - d` | Double 54789; the Date 30/12/1799 12:00:00 |

**With `+`, a typed String and a typed Date, in either order, the text goes through `CDate`.** `CDate("1.5")` is 01:05:00, `CDate("25.5")` 25 and a half days, and `CDate("1,234")` 1 January 234 (p-code only), and each row adds that.
(discriminating: `"1.5" + d`; rules out reading the text as a number, and only falling back on a date.) With a Variant on either side, or with another operator, it's read as a number.

### `DateValue` and `TimeValue` of a number read its text

| Expression | VB6 |
|---|---|
| `TimeValue(0.5)` | the Date 00:05:00 |
| `TimeValue(12.3)`, `TimeValue("12.3")` | the Date 12:03:00 |
| `TimeValue(5)`, `DateValue(5)` | error 13 |
| `DateValue(5.5)`, `DateValue("5.5")`, `DateValue(1.25)` | the Date 00:00:00 |
| `DateValue(True)` | error 13 |
| `DateValue(CDate(5))`, `TimeValue(CDate(0.5))` | the Date 04/01/1900; the Date 12:00:00 |

### A number that is no date, and one too large for a Long

| Expression | VB6 |
|---|---|
| `Year(3000000)`, `Year(-700000)`, `Hour(1E+10)`, `Weekday(-700000)`, `DateAdd("d", 1, 3000000)` | error 13 |
| `Format$(3000000, "yyyy")`, `FormatDateTime(3000000)`, `CDate(3000000)` | error 6 |
| `1E+10 And 1`, `1E+10 Or 1`, `Not 1E+10`, `CCur(3000000000#) And 1`, `"3000000000" And 1` | error 6 |
| `3000000000# Mod 7`, `"3000000000" Mod 7`, `3000000000# Mod "abc"`, `3000000000# And "abc"` | error 6 |
| `Sin(9223372036854774784#)`, `Cos(-9223372036854775808#)`, `Tan(1E+19)` | error 5 |
| `Atn(1E+300)` | Double 1.5707963267949 |

- The date functions raise 13 and the formats 6 for the same number.
- **`3000000000# Mod "abc"` is 6 and not 13:** the left side is converted before the right one is looked at.
- `Sin(9.2E+18)` has a value, 0.457433938875249 (p-code only), so the edge is between that and 9223372036854774784, just below 2^63.

### `Hex`, `Oct` and `String$` of a number

| Expression | VB6 |
|---|---|
| `Hex(-1.5)`, `Hex("-1")`, `Hex(CCur(-1))`, `Hex(#1/1/1899#)` | String FFFFFFFE; String FFFFFFFF; String FFFFFFFF; String FFFFFE95 |
| `Hex(2147483647.4)`, `Hex(-2147483648.5)` | String 7FFFFFFF; String 80000000 |
| `Hex(2147483647.5)`, `Hex(-2147483649.5)`, `Oct(4294967295#)`, `Hex("4294967295")` | error 6 |
| `AscW(String$(1, 32767))`, `AscW(String$(1, -1))`, `AscW(String$(1, 256))`, `AscW(String$(1, -32768))` | Integer 255; Integer 255; Integer 0; Integer 0 |
| `AscW(String$(1, 32768))`, `AscW(String$(1, 65535))`, `AscW(String$(1, 70000))`, `AscW(String$(1, -32769))`, `Len(String$(2, 32833))` | error 6 |
| `AscW(String$(1, True))`, `AscW(String$(1, False))` | Integer 255; Integer 0 |
| `AscW(String$(1, 65.5))`, `AscW(String$(1, 66.5))` | Integer 66 |
| `AscW(String$(1, "66"))` | Integer 54 |

- **`Hex` and `Oct` make everything but an Integer, a Byte and a Boolean a Long,** so a negative one has eight digits, and one past a Long is error 6. `Hex(-1)` is FFFF and `Hex(True)` FFFF (p-code only).
- **`String$`'s number is an Integer, and its low byte is the character.**

### Null beside text or a number that can't be used

`s` is a String variable at "abc":

| Expression | VB6 |
|---|---|
| `Null * s`, `s * Null`, `Null - s`, `Null / s`, `s / Null`, `Null \ s`, `Null Mod s`, `Null ^ s`, `s ^ Null`, `Null * ""` | error 13 |
| `Null And s`, `Null Or s`, `Null Eqv s` | error 13 |
| `Null \ 1E+20`, `Null Mod 1E+20`, `1E+20 \ Null`, `Null And 1E+20` | error 6 |
| `Null + s`, `s + Null`, `Null = s` | Null |
| `Null & s` | String abc |
| `Null * "12"`, `Null \ 0`, `Null / 0`, `Null * 1E+300` | Null |

**Null doesn't stop the other side from being converted, and its error comes first.** `+` is the exception among the arithmetic operators. A division by zero isn't looked at: `Null \ 0` is Null.

### The text "True" in a bitwise operator, `\` and `Mod`

`v` and `w` are Variants holding "True" and "False", `s` a String variable at "True", and `l` a Long at 5:

| Expression | VB6 |
|---|---|
| `v Or l`, `v And l`, `v Xor l`, `v Eqv l`, `v Imp l`, `l Or v` | Long -1; Long 5; Long -6; Long 5; Long 5; Long -1 |
| `v Or w`, `v And w`, `Not v`, `Not w` | Boolean True; Boolean False; Boolean False; Boolean True |
| `v \ l`, `v Mod l`, `l \ v` | Long 0; Long -1; Long -5 |
| `s Or w`, `v Or s` | Boolean True |
| `CVar("true") Or 0`, `CVar("#TRUE#") Or 0` | Integer -1 |
| `s Or l`, `v * l`, `v + l`, `-v`, `CVar(" True ") Or 0`, `CVar("yes") Or 0` | error 13 |

**With a Variant on either side, text that says True or False is a Boolean** to `And`, `Or`, `Xor`, `Eqv`, `Imp`, `Not`, `\` and `Mod`, and is 13 to `*`, `+` and `-`. With no Variant it's 13 everywhere (scope: `s Or l`, and as p-code `"True" Or 1` and `Not s`).

### A Boolean `\` or `Mod` text

`t` and `f` are Boolean variables at True and False, `s` a String variable at "7", and `tv` and `v` Variants holding True and "7":

| Expression | VB6 |
|---|---|
| `t \ "7"`, and with "1", "2", "-1", "3", "100", "0.4", "0.6", "1.5", "32768", "1e10", "True", "&H10" | Boolean True |
| `t Mod` the same 13 | Boolean False |
| `f \ "7"`, `f \ "1"`, `f \ "2"`, `f Mod "7"`, `f Mod "1"`, `f Mod "2"` | Boolean False |
| `t \ "0"`, `t Mod "0"`, `f \ "0"`, `f Mod "0"` | error 11 |
| `t \ "abc"`, `t \ ""`, `t Mod "abc"`, `t Mod ""` | error 13 |
| `t \ s`, `t Mod s` | Boolean True; Boolean False |
| `tv \ "7"`, `tv Mod "7"` | Long 0; Long -1 |
| `t \ v`, `t Mod v` | Long 0; Long -1 |
| `s \ t`, `s Mod t`, `"100000" \ t` | Long -7; Long 0; Long -100000 |
| `t * s`, `t + s`, `t / s` | Double -7; Double 6; Double -0.142857142857143 |

**With a typed Boolean on the left and typed text on the right, the text is made a Boolean first, and so is the result.** `t \ "7"` is then -1 \ -1, which is 1 and so True, and `t Mod "7"` is 0. (discriminating: `t \ "7"`; rules out dividing by 7, which
gives 0 and False.) "0" is False and divides by zero, and "0.4" isn't. With a Variant on either side, or the text on the left, it's Long arithmetic.

### The type of `Round`, `Int`, `Fix`, `Len`, `LenB` and `DateDiff`

`i`, `l`, `y` and `b` are an Integer at 20000, a Long, a Byte and a Boolean never assigned, and `z` is a `String * 6`:

| Expression | VB6 |
|---|---|
| `Round(i)`, `Round(l, 1)`, `Round(y)`, `Round(b)`, `Round(#1/1/2000 5:00:00 PM#)`, `Round(CSng(2.5))`, `Round("2.5")` | Integer 20000; Long 0; Byte 0; Integer 0; the Date 02/01/2000; Single 2; Double 2 |
| `Int(b)`, `Fix(b)`, `Int(y)` | Integer 0; Integer 0; Byte 0 |
| `Round(2.567, -1)`, `Round(2.5, 23)`, `Round(Null, -1)` | error 5 |
| `Round(2.5, 22)`, `Round(i, 23)`, `Round(CDec("1.23456789"), 29)` | Double 2.5; Integer 20000; Decimal 1.23456789 |
| `Int(CDec("12345678901234567890.5"))`, `Int(CDec("-12345678901234567890.5"))` | Decimal 12345678901234567890; Decimal -12345678901234567891 |
| `Fix(CDec("-79228162514264337593543950335"))` | Decimal -79228162514264337593543950335 |
| `Round(CCur(922337203685477.58), 1)`, `Int(CCur(-922337203685477.58))` | error 6 |
| `Len(i)`, `Len(l)`, `Len(b)`, `Len(y)`, `Len(a(1))`, `LenB(i)`, `LenB(z)` | Integer 2; Integer 4; Integer 2; Integer 1; Integer 2; Integer 2; Integer 12 |
| `Len(z)`, `Len("abc")`, `Len(CVar(i))` | Long 6; Long 3; Long 5 |
| `Len(i) * i`, `Len(z) * i` | error 6; Long 120000 |
| `DateDiff("s", #1/1/1900#, #1/1/2000#)`, `DateDiff("s", #1/19/2038 3:14:08 AM#, #1/1/1970#)`, `CLng(DateDiff("s", #1/1/1900#, #1/1/2000#))` | Double 3155673600; Long -2147483648; error 6 |

- **`Round` keeps the type it's given,** a Boolean becoming an Integer. The largest number of digits is 22 for a Double, and an Integer or a Decimal doesn't mind more.
- **`Len` and `LenB` of a variable declared as a number, a Date or a Boolean are an Integer,** and of text or a Variant a Long. So `Len(i) * i` overflows.
- **`DateDiff` is a Long while the count fits one, and a Double when it doesn't.**

### `Val`, `Str`, and an Empty beside a Byte

`b` is a Boolean variable at True, `d` a Date variable, `v` a Variant holding the same date, `k(1)` a Collection's item that is Nothing, and `p` an Object variable that is Nothing:

| Expression | VB6 |
|---|---|
| `Val("1d2")`, `Val("1D-2")` | Double 100; Double 0.01 |
| `Str(b)`, `Str$(b)`, `Str(d)` | String, with a space in front, True; String, with a space in front, True; String, with a space in front, 01/01/2000 |
| `Str(v)`, `Str$(v)`, `Str(True)`, `Str(CVar(b))`, `Str(Not b)`, `Str(#1/2/2003#)` | String 01/01/2000; String 01/01/2000; String True; String True; String False; String 02/01/2003 |
| `s & k(1)`, `"" & p` | error 13; error 91 |

`b` is a Variant holding `CByte(5)`, and `e` one that was never assigned:

| Expression | VB6 |
|---|---|
| `b + e`, `e + b`, `b - e`, `b * e` | Byte 5; Byte 5; Byte 5; Byte 0 |
| `e - b`, `-b`, `-CByte(0)`, `-CVar(CByte(0))` | Integer -5; Integer -5; Integer 0; Byte 0 as p-code, Integer 0 as native |
| `b + CByte(255)`, `b - CByte(6)` | Integer 260; Integer -1 |
| `e + e`, `e + True` | Integer 0; Integer -1 |

- **`Val` takes `d` as an exponent,** as it does `e`. As p-code, `Val("1 d 2")` and `Val("1d+2")` are 100, `Val("1.5d-1x")` 0.15 and `Val("1D")` 1.
- **`Str` puts the space for a sign in front of a Boolean or Date variable,** and not in front of a Variant, a literal or an expression.

### Dates and numbers that don't fit each other

`d` and `v` are a Date variable and a Variant at 1 January 2000, and `e10` a Double at 1E+10:

| Expression | VB6 |
|---|---|
| `d + 1E+10`, `d + e10`, `d - e10`, `d + 3000000`, `d + CCur(1E+10)`, `d + #1/1/9999#` | error 6 |
| `e10 + d`, `e10 - d`, `1E+10 - d` | a Date that no text can be made of |
| `v + 1E+10`, `1E+10 - v`, `v + v * 1000`, `d * 1000` | Double 10000036526; Double 9999963474; Double 36562526; Double 36526000 |
| `v + CDec(1)`, `CDec(1) + v`, `v - CDec(1)`, `v * CDec(2)`, `v / CDec(2)` | Decimal 36527; Decimal 36527; Decimal 36525; Decimal 73052; Decimal 18263 |
| `v ^ CDec(2)` | Double 1334148676 |
| `v + CCur(1)`, `v + CByte(1)` | the Date 02/01/2000 |

- **With the Date on the left a sum past the dates is error 6. With it on the right it isn't checked,** and gives a Date whose text is error 5. That one looks like a slip.
- **A Variant falls back to a Double, and beside a Decimal to a Decimal.**

### A Double times 100, and `Int`

Each loop ran `n` from 1 to 9999, and counted how often the answer wasn't `n`:

| `x` is a Double | Wrong for |
|---|---|
| `x = n / 100`, then `Int(x * 100)`, `Fix(x * 100)`, `Int((x * 100))` or `i = Int(x * 100)` | **4,796**: 3, 6, 9, 12, 15, ... |
| `x = n / 10`, `Int(x * 10)` | **3,999**: 3, 6, 7, 12, 14, ... |
| `x = n / 1000`, `Int(x * 1000)` | **4,957** |
| `x = n * 0.01`, `Int(x * 100)` | **3,469** |
| `x` a Single, `x = n / 100`, `Int(x * 100)` | **4,802** |
| `y = x * 100` and then `Int(y)`; `Int(CDbl(x * 100))`; `x` in a Variant | 573: 29, 57, 58, 113, 114, ... |
| `x * 100 <> n` | 1,146 |
| `Int(x * 100 + 0.5)`; `CLng(x * 100)`; `(x * 100) \ 1`; `x` a Currency | 0 |

So `Int(0.03 * 100)`, with 0.03 in a Double, is 2. It's what [the x87's precision](floating-point-intermediates-keep-the-x87s-precision-until-stored.md) does to the prices up to 99.99: the product isn't rounded to a Double until something
stores it, and 0.03 is a little below three hundredths. `CDbl`, a variable and a Variant do round it.

`922337203685477.5807@ / 3` stored in a Currency is 307445734561825.8602, all its digits right.

### `Select Case`, `For Each` and an index, one at a time

| Statement | VB6 |
|---|---|
| `Select Case q`, `q` a Variant holding a Long array, with `Case 3` | error 13 at the Case |
| `q = 5` inside `For Each x In q` | error 10, and the array stays |
| `Select Case g`, `g` a Single at 1.5, with `Case 1E+308`, then `Case Is < 1E+308` | the second Case, no overflow |
| `Select Case n & ""`, `n` a Variant holding Null, with `Case Is > y`, `y` a Byte at 0 | the Case |
| the same with an empty String variable for `n` | Case Else |
| `n.T`, `n.T = 3`, `n` a Variant holding a Long | error 424 |
| `z = n(1)`, `n(1) = 2`, `n(1, 1) = 9`, `n` a Variant with no array | error 13 |
| `a(9) = "x"`, `a(2) As Long`; `u(0) = "x"`, `u() As Long` never given a size | **error 13 as p-code, 9 as native** |
| `a(9) = 5` | error 9 |

- **`&` with a Variant in it gives a Variant,** so the first `n & ""` is text in a Variant, which is above every number, and the second is a String, which is read as one.
- **P-code converts the value before it checks the index.** Native checks the index first.

### Which results are a Variant, beside text that is no number

A typed number beside text that isn't a number is error 13. When either of them is a Variant, they're compared as text and a number, with no error.
So these comparisons show which results VB6 keeps as Variants. `v` is a Variant holding 5, `n` a Long at 5, `b` a Boolean and `z()` a String array.

| Compared with `"abc"` by `<=` | VB6 |
|---|---|
| `v And v`, `v And 7`, `7 And v`, `n And v`, `v Or 1`, `v Xor 1`, `v Eqv 1`, `v Imp 1`, `Not v` | True: a Variant |
| `v + 1`, `-v`, and `Not` or `And` of a Variant Boolean | True: a Variant |
| `n And n`, `n And 1`, `Not n`, `b And b`, `Not b` | error 13: typed |

| `n <=` | VB6 |
|---|---|
| `Split("a b")(0)`, `Filter(Split("a b"), "a")(0)`, `Array("a")(0)`, `Environ("nosuch")`, `CurDir & "a"`, `Command & "a"`, `Error(5) & "a"`, `Input(1, #7) & "a"`, `InputB(2, #7) & "a"`, `Time & "a"`, `Date & "a"`, `Now & "a"`, `Oct(5) & "z"`, `StrConv("a", 1)`, `String(2, "a")`, `k(1) & "abc"` | True: a Variant |
| `z(0)`, `Environ$("nosuch")`, `CurDir$ & "a"`, `Command$ & "a"`, `Error$(5) & "a"`, `Time$ & "a"`, `Date$ & "a"`, `Oct$(5) & "z"`, `Dir("nosuch") & "a"`, `WeekdayName(1)`, `MonthName(1)`, `FormatNumber(5) & "a"`, `StrReverse("ab")`, `App.Title`, `Err.Description & "a"`, `k.Count & "abc"` | error 13: typed |

- **One Variant in it is enough** for `And`, `Or`, `Xor`, `Eqv`, `Imp` and `Not`, as for `+` and `&`. (discriminating: `n And v` beside `n And n`; rules out going by the first operand, or by the result's own type, a Long in both)
- **A library function written without its `$` gives a Variant,** and with it a String. `Dir`, `WeekdayName`, `MonthName`, `FormatNumber` and `StrReverse` have no such pair here, and give a String.
- **An element of `Split(...)` or `Filter(...)` read at once is a Variant.** Put in a String array first, it's a String.
- **It can change the answer without an error:** `(v And v) = "05"` and `(v And v) = " 5"` are False, being compared as text, and `(n And n) = "05"` is True, being compared as numbers. `Split("5 b")(0) = v` is False too, since one Variant is text and the other a number.

### Slips of VB6's own

Recorded so that nobody takes them for a rule:

- **A Boolean can hold 1.** `Public Sub Add1(x As Variant)`, with `x = x + 1`, given a Boolean variable at False, leaves 1 in it and not -1. `CInt` of it is then 1, `= True` is False, `Not` of it is True, and `CStr` says True. A second call makes it 2. From True it goes to 0.
- **A Date put in a Byte isn't checked.** `y = #7/4/1976 1:02:03 PM#` gives 42 and a date of day 256 gives 0, where `CByte` of it is error 6.
- **A Double too large for a Single leaves infinity behind.** `g = 1E+308`, from a variable, raises 6 as p-code and `g` then holds 1.#INF. As native code no error was seen under `On Error Resume Next`, and `g` holds the same. An Integer keeps what it had.

**Not measured:** other regional settings; most of the rows with their operands the other way round.
