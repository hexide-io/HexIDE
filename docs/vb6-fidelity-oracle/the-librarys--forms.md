## The library's `$` forms (2026-10-15, #742, #1071)

**The question.** "A type character on a name the program also declares" settled how `Left$` is looked up, and
which library names refuse or ignore a `$`. Two questions remained: which library functions *have* a `$` form, and
what the `$` changes on them. A `Variant` that receives the result reads `String` either way, so the type can't tell
the two forms apart. A Null can.

**The probe.** [The scripted harness](README.md#the-scripted-harness--scriptsvb6-oracleps1), VB6.EXE 6.00.8176 (the original release) in the
oracle guest, one `/make` of 69 expressions under `Option Explicit`. Each function was called three times:
- **the `$` form** with an ordinary argument;
- **the plain form** with a Null;
- **the `$` form** with a Null.

It built first time, so every one of the 23 has a `$` form.

| Function | `F$(ordinary)` | `F(Null)` | `F$(Null)` |
|---|---|---|---|
| `Chr`, `ChrB`, `ChrW` | `Chr$(65)`: `A` | ERR 94 | ERR 94 |
| `Format` | `Format$(1.5)`: `1.5` | `""`, String | `""`, String |
| `Hex`, `Oct` | `Hex$(255)`: `FF`, `Oct$(8)`: `10` | Null | ERR 94 |
| `LCase`, `UCase` | `LCase$("A")`: `a` | Null | ERR 94 |
| `Left`, `LeftB`, `Right`, `RightB` | `Left$("abc", 1)`: `a`, `LeftB$("abc", 2)`: `a` | Null | ERR 94 |
| `Mid`, `MidB` | `Mid$("abc", 2)`: `bc`, `MidB$("abc", 3)`: `bc` | Null | ERR 94 |
| `LTrim`, `RTrim`, `Trim` | `Trim$(" a ")`: `a` | Null | ERR 94 |
| `Str` | `Str$(5)`: ` 5` | Null | ERR 94 |
| `String` | `String$(3, "x")`: `xxx` | `String(3, Null)`: Null | ERR 94 |
| `Space` | `Space$(2)`: two spaces | ERR 94 | ERR 94 |
| `Environ` | `Environ$("OS")`: `Windows_NT` | ERR 94 | ERR 94 |
| `Error` | `Error$(11)`: `Division by zero` | ERR 94 | ERR 94 |
| `CurDir` | `CurDir$("C")`: the current folder | ERR 13 | ERR 13 |

`ChrB$(65)` came back as one byte the harness's text file couldn't render, which is what a single-byte string
there should do.

**The rule, with no exception in these rows.** `F$(...)` answers as `F(...)` does, with the result made a String:
- **Where the plain form passes a Null through,** the `$` form raises 94. That is CStr's error on a Null, and it is
  the only difference the rows show.
- **Where the plain form already raises on a Null** (`Chr`, `Space`, `Environ`, `Error`, `CurDir`), the `$` form
  raises the same error.
- **Where the plain form turns a Null into a String** (`Format`), the `$` form does the same.

`Command$`, `Date$`, `Time$`, `Dir$`, `Input$` and `InputB$` have sections of their own further down. HexIDE refused those then, along with any other
`$` on a library name these rows don't cover, naming #742.

**In HexIDE (#1071).** A call written with a `$` is looked up without it, as the earlier entry measured:
- **a user Function** answers it if it is declared `As String`, and any other type is the compile error (TU_01,
  TV_01);
- **on the library,** the 23 here answer as the rule says, the six of the earlier entry are its compile error, and the
  nine it ignores answer as their plain form;
- **any other `$`** stops the run naming #742: on an unmeasured library name, an array, a control array or a member of
  the form.

### Null, Empty and text for a number, given to the other functions (2026-12-23, #8022, `/make`, native and p-code, SP6)

**The question.** The rows above give a Null to the functions with a `$` form. What do the rest make of one, in each of their
arguments, and what do they make of Empty?

**The probe.** 348 expressions, each alone in a Sub under `On Error Resume Next`, its result shown with its TypeName. Both builds logged the same. The
machine's regional settings are English (United Kingdom).

**Given a Null Variant:**

| Answer | Expressions |
|---|---|
| **error 94** | `Format("a",Null)`, `Format(5,Null)`, `Left("abc",Null)`, `Right("abc",Null)`, `Mid("abc",Null)`, `Mid("abc",1,Null)`, `Mid("abc",Null,1)`, `Left$(Null,1)`, `Right$(Null,1)`, `Mid$(Null,1)`, `Space(Null)`, `Space$(Null)`, `String$(3,Null)`, `String(Null,"a")`, `String$(Null,"a")`, `Chr(Null)`, `Chr$(Null)`, `Asc(Null)`, `Hex$(Null)`, `Oct$(Null)`, `Str$(Null)`, `Val(Null)`, `Sgn(Null)`, `Sqr(Null)`, `Exp(Null)`, `Sin(Null)`, `Cos(Null)`, `Tan(Null)`, `Atn(Null)`, `Log(Null)`, `Round(1.25,Null)`, `Rnd(Null)`, `LCase$(Null)`, `UCase$(Null)`, `Trim$(Null)`, `LTrim$(Null)`, `RTrim$(Null)`, `StrReverse(Null)`, `StrConv("a",Null)`, `InStr(Null,"abc","b")`, `InStrRev(Null,"b")`, `InStrRev("abc",Null)`, `InStrRev("abc","b",Null)`, `StrComp("a","b",Null)`, `Replace(Null,"a","b")`, `Replace("a",Null,"b")`, `Replace("a","a",Null)`, `UBound(Split(Null))`, `UBound(Split("a,b",Null))`, `Join(Array("a",Null),",")`, `Filter(Array("a"),Null)(0)`, `DateAdd("d",Null,#1/2/2003#)`, `DateAdd(Null,1,#1/2/2003#)`, `DateSerial(Null,1,1)`, `DateSerial(2003,Null,1)`, `TimeSerial(Null,1,1)`, `DateValue(Null)`, `TimeValue(Null)`, `MonthName(Null)`, `WeekdayName(Null)`, `FormatNumber(5,Null)`, `CStr(Null)`, `CLng(Null)`, `CInt(Null)`, `CDbl(Null)`, `CSng(Null)`, `CBool(Null)`, `CDate(Null)`, `CByte(Null)`, `CCur(Null)`, `CDec(Null)`, `CVErr(Null)`, `Choose(Null,1,2)`, `RGB(Null,0,0)`, `QBColor(Null)`, `Error(Null)`, `Error$(Null)`, `Environ(Null)`, `VBA.Left$(Null,1)`, `VBA.Hex$(Null)` |
| Null | `Left(Null,1)`, `Right(Null,1)`, `Mid(Null,1)`, `String(3,Null)`, `Hex(Null)`, `Oct(Null)`, `Str(Null)`, `Int(Null)`, `Fix(Null)`, `Abs(Null)`, `Round(Null)`, `LCase(Null)`, `UCase(Null)`, `Trim(Null)`, `LTrim(Null)`, `RTrim(Null)`, `Len(Null)`, `LenB(Null)`, `StrConv(Null,1)`, `InStr(Null,"b")`, `InStr("abc",Null)`, `InStr(1,"abc",Null)`, `InStr(1,Null,"b")`, `StrComp(Null,"b")`, `StrComp("b",Null)`, `Year(Null)`, `Month(Null)`, `Day(Null)`, `Weekday(Null)`, `Hour(Null)`, `Minute(Null)`, `Second(Null)`, `DateAdd("d",1,Null)`, `DateDiff("d",Null,#1/2/2003#)`, `DateDiff("d",#1/2/2003#,Null)`, `DatePart("d",Null)`, `CVar(Null)`, `Switch(Null,1)`, `Partition(Null,0,10,5)`, `Null +1`, `- Null`, `Not(Null)`, `(Null=1)`, `VBA.Left(Null,1)`, `Null And True`, `Null Or False`, `Null & Null`, `Null Like "a"`, `"a" Like Null`, `Null Xor True`, `Null Mod 2`, `2 Mod Null`, `Null ^ 2` |
| `String []` | `Format(Null)`, `Format$(Null)`, `Format(Null,"dd/mm/yyyy")`, `Format(Null,"0.00")`, `Format$(Null,"0.00")`, `Format(Null,"@@@")`, `Format(Null,"Currency")`, `FormatNumber(Null)`, `FormatCurrency(Null)`, `FormatPercent(Null)`, `FormatDateTime(Null)` |
| `Boolean [False]` | `IsNumeric(Null)`, `IsDate(Null)`, `Null And False` |
| **error 13** | `CurDir(Null)`, `Dir(Null)` |
| `Boolean [True]` | `Null Or True`, `IsNull(Null)` |
| `Integer [2]` | `IIf(Null,1,2)` |
| `String [Null]` | `TypeName(Null)` |
| `Long [1]` | `VarType(Null)` |
| `String [x]` | `Null &"x"` |

**Given an Empty one:**

| Answer | Expressions |
|---|---|
| `String []` | `Format(Empty)`, `Format$(Empty)`, `Format(Empty,"dd/mm/yyyy")`, `Format(Empty,"0.00")`, `Format$(Empty,"0.00")`, `Format(Empty,"@@@")`, `Format(Empty,"Currency")`, `Left("abc",Empty)`, `Right("abc",Empty)`, `Mid("abc",1,Empty)`, `Left(Empty,1)`, `Right(Empty,1)`, `Mid(Empty,1)`, `Left$(Empty,1)`, `Right$(Empty,1)`, `Mid$(Empty,1)`, `Space(Empty)`, `Space$(Empty)`, `String(Empty,"a")`, `String$(Empty,"a")`, `LCase(Empty)`, `LCase$(Empty)`, `UCase(Empty)`, `UCase$(Empty)`, `Trim(Empty)`, `Trim$(Empty)`, `LTrim(Empty)`, `LTrim$(Empty)`, `RTrim(Empty)`, `RTrim$(Empty)`, `StrReverse(Empty)`, `StrConv(Empty,1)`, `Replace(Empty,"a","b")`, `Replace("a","a",Empty)`, `FormatNumber(Empty)`, `FormatCurrency(Empty)`, `FormatPercent(Empty)`, `CStr(Empty)`, `Error(Empty)`, `Error$(Empty)`, `Empty & Empty` |
| `Integer [0]` | `Int(Empty)`, `Fix(Empty)`, `Abs(Empty)`, `Sgn(Empty)`, `Round(Empty)`, `Hour(Empty)`, `Minute(Empty)`, `Second(Empty)`, `CInt(Empty)`, `- Empty`, `Empty And True`, `Empty Mod 2` |
| **error 5** | `Mid("abc",Empty)`, `Mid("abc",Empty,1)`, `Asc(Empty)`, `Log(Empty)`, `InStr(Empty,"abc","b")`, `InStrRev("abc","b",Empty)`, `DateAdd(Empty,1,#1/2/2003#)`, `MonthName(Empty)`, `WeekdayName(Empty)`, `Environ(Empty)` |
| `Long [0]` | `Len(Empty)`, `LenB(Empty)`, `InStr(Empty,"b")`, `InStr(1,Empty,"b")`, `InStrRev(Empty,"b")`, `UBound(Split("a,b",Empty))`, `CLng(Empty)`, `RGB(Empty,0,0)`, `QBColor(Empty)`, `VarType(Empty)` |
| `Double [0]` | `Val(Empty)`, `Sqr(Empty)`, `Sin(Empty)`, `Tan(Empty)`, `Atn(Empty)`, `CDbl(Empty)`, `Empty ^ 2` |
| `String [a]` | `Format("a",Empty)`, `StrConv("a",Empty)`, `Replace("a",Empty,"b")`, `Filter(Array("a"),Empty)(0)` |
| `String [0]` | `Hex(Empty)`, `Hex$(Empty)`, `Oct(Empty)`, `Oct$(Empty)` |
| `Integer [-1]` | `StrComp(Empty,"b")`, `StrComp("a","b",Empty)`, `Not(Empty)`, `Empty Or True` |
| **error 13** | `DateValue(Empty)`, `TimeValue(Empty)`, `CurDir(Empty)`, `Dir(Empty)` |
| `Double [1]` | `Exp(Empty)`, `Cos(Empty)`, `Round(1.25,Empty)` |
| `Boolean [False]` | `CBool(Empty)`, `IsDate(Empty)`, `(Empty=1)` |
| `String [5]` | `Format(5,Empty)`, `FormatNumber(5,Empty)` |
| `String [<Chr(0)><Chr(0)><Chr(0)>]` | `String(3,Empty)`, `String$(3,Empty)` |
| `String [<Chr(0)>]` | `Chr(Empty)`, `Chr$(Empty)` |
| `String [ 0]` | `Str(Empty)`, `Str$(Empty)` |
| `Long [1]` | `InStr("abc",Empty)`, `InStr(1,"abc",Empty)` |
| `Integer [1]` | `StrComp("b",Empty)`, `Empty +1` |
| `Integer [30]` | `Day(Empty)`, `DatePart("d",Empty)` |
| Null | `Choose(Empty,1,2)`, `Switch(Empty,1)` |
| `Single [1.953125E-02]` | `Rnd(Empty)` |
| `Long [3]` | `InStrRev("abc",Empty)` |
| `Long [-1]` | `UBound(Split(Empty))` |
| `String [a,]` | `Join(Array("a",Empty),",")` |
| `Integer [1899]` | `Year(Empty)` |
| `Integer [12]` | `Month(Empty)` |
| `Integer [7]` | `Weekday(Empty)` |
| `Date [02/01/2003]` | `DateAdd("d",Empty,#1/2/2003#)` |
| `Date [31/12/1899]` | `DateAdd("d",1,Empty)` |
| `Long [37623]` | `DateDiff("d",Empty,#1/2/2003#)` |
| `Long [-37623]` | `DateDiff("d",#1/2/2003#,Empty)` |
| `Date [01/01/2000]` | `DateSerial(Empty,1,1)` |
| `Date [01/12/2002]` | `DateSerial(2003,Empty,1)` |
| `Date [00:01:01]` | `TimeSerial(Empty,1,1)` |
| `String [00:00:00]` | `FormatDateTime(Empty)` |
| `Single [0]` | `CSng(Empty)` |
| `Date [00:00:00]` | `CDate(Empty)` |
| `Byte [0]` | `CByte(Empty)` |
| `Currency [0]` | `CCur(Empty)` |
| `Decimal [0]` | `CDec(Empty)` |
| `Empty []` | `CVar(Empty)` |
| `Error value` | `CVErr(Empty)` |
| `Integer [2]` | `IIf(Empty,1,2)` |
| `Boolean [True]` | `IsNumeric(Empty)` |
| `String [ 0: 4]` | `Partition(Empty,0,10,5)` |
| `String [Empty]` | `TypeName(Empty)` |
| `String [x]` | `Empty &"x"` |

**Text, and a few others:**

| Expression | Answer |
|---|---|
| `VBA.Time$` | `String [the time]` |
| `VBA.Date$` | `String [the date, as 12-23-2026]` |
| `VBA.Left$("abc",1)` | `String [a]` |
| `VBA.Mid$("abc",2)` | `String [bc]` |
| `VBA.Chr$(65)` | `String [A]` |
| `VBA.Strings.Left$("abc",1)` | `String [a]` |
| `VBA.UCase$("a")` | `String [A]` |
| `VBA.Format$(5,"0.0")` | `String [5.0]` |
| `VBA.Hex$(255)` | `String [FF]` |
| `VBA.Str$(5)` | `String [ 5]` |
| `Format("1.5,2003","0.00")` | `String [1.52]` |
| `Format("1,5","0.00")` | `String [15.00]` |
| `Format("1,234.5","0.00")` | `String [1234.50]` |
| `FormatNumber("1.5,2003")` | `String [1.52]` |
| `FormatNumber("1,5")` | `String [15.00]` |
| `Str("1,5")` | `String [ 15]` |
| `Str("12")` | `String [ 12]` |
| `Str(" 12 ")` | `String [ 12]` |
| `Str("1.50")` | `String [ 1.5]` |
| `Str("-3")` | `String [-3]` |
| `Str("abc")` | **error 13** |
| `Str("&H10")` | `String [ 16]` |
| `Str("1e3")` | `String [ 1000]` |
| `Str(True)` | `String [True]` |
| `Str(#1/2/2003#)` | `String [02/01/2003]` |
| `Str("")` | **error 13** |
| `Hex("255")` | `String [FF]` |
| `Hex("abc")` | **error 13** |
| `Hex("")` | **error 13** |
| `Oct("8")` | `String [10]` |
| `Int("2.7")` | `Double [2]` |
| `Fix("-2.7")` | `Double [-2]` |
| `Abs("-3")` | `Double [3]` |
| `Sgn("-3")` | `Integer [-1]` |
| `Sqr("9")` | `Double [3]` |
| `Round("2.567",1)` | `Double [2.6]` |
| `Int("")` | **error 13** |
| `Abs("")` | **error 13** |
| `Space("2")&"|"` | `String [  |]` |
| `String("3","a")` | `String [aaa]` |
| `String(3,"97")` | `String [999]` |
| `String(3,97)` | `String [aaa]` |
| `String(3,"")` | **error 5** |
| `Chr("65")` | `String [A]` |
| `Left("abc","2")` | `String [ab]` |
| `Left("abc",1.5)` | `String [ab]` |
| `Left("abc",2.5)` | `String [ab]` |
| `Left("abc",True)` | **error 5** |

**What they show.**
- **An argument declared as a number, a String or a Date is converted to it.** Null is 94. Empty is 0, "" or 30 December 1899. So
  `Left("abc", Null)` is 94, and `Mid("abc", Empty)` and `Log(Empty)` are 5, as a 0 there is.
- **A function whose value is a Variant passes a Null through:** `Int`, `Fix`, `Abs`, `Round`, the parts of a date and a time,
  `DateAdd`, `DateDiff` and `String`'s character, beside those in the section above. **`Sgn` is the exception:** 94.
- **`Int`, `Fix`, `Abs`, `Sgn` and `Round` of Empty are an Integer.**
- **`DateValue`, `TimeValue`, `CurDir` and `Dir` raise 13 for Empty,** where the other functions convert it. No rule here explains
  them.
- **`Str` reads a String as a number first,** and writes that number.

Leaving out the `Format` functions, HexIDE raised a wrong error for 98 of these, 13 nearly every time, and gave a wrong value with no error for 21 ([#8022](https://github.com/hexide-io/HexIDE/issues/8022)).

### Null, Empty and True for the arguments the sections above leave out (2026-12-23, #8022, `/make`, native and p-code, SP6)

**The question.** Which functions and arguments did the sections above not give a Null or an Empty? Do they follow the same rule?

**The probe.** 146 more expressions, each alone in a Sub under `On Error Resume Next`. File number 1 is a file of one line, `hello`,
open for Input. Both builds logged the same.

**Given a Null Variant:**

| Answer | Expressions |
|---|---|
| **error 94** | `LeftB("abc", Null)`, `RightB("abc", Null)`, `MidB("abc", Null)`, `MidB("abc", 1, Null)`, `InStrB(Null, "abc", "b")`, `InStr(1, "abc", "b", Null)`, `InStrRev("abcb", "b", Null)`, `InStrRev("abcb", "b", -1, Null)`, `Replace("aaa", "a", "b", Null)`, `Replace("aaa", "a", "b", 1, Null)`, `Replace("aaa", "a", "b", 1, 1, Null)`, `UBound(Split("a,b,c", ",", Null))`, `UBound(Split("a,b,c", ",", -1, Null))`, `MonthName(1, Null)`, `WeekdayName(1, Null)`, `WeekdayName(1, False, Null)`, `Weekday(#1/5/2000#, Null)`, `DatePart("ww", #1/5/2000#, Null)`, `DatePart("ww", #1/5/2000#, 1, Null)`, `DateDiff("ww", #1/5/2000#, #2/5/2000#, Null)`, `DateDiff("ww", #1/5/2000#, #2/5/2000#, 1, Null)`, `StrComp("a", "A", Null)`, `StrConv("abc", Null)`, `FreeFile(Null)`, `EOF(Null)`, `LOF(Null)`, `Loc(Null)`, `Seek(Null)`, `Input(Null, 1)`, `Input(1, Null)`, `InputB(Null, 1)`, `AscB(Null)`, `AscW(Null)`, `ChrW(Null)`, `UBound(Filter(Array("a", "b"), "a", Null))`, `UBound(Filter(Array("a", "b"), "a", True, Null))`, `UBound(Array(1, 2), Null)`, `LBound(Array(1, 2), Null)`, `DateAdd("d", Null, #1/1/2000#)`, `DateSerial(2000, Null, 1)`, `RGB(Null, 1, 1)`, `GetAttr(Null)`, `FileLen(Null)` |
| Null | `CVDate(Null)` |

**Given an Empty one:**

| Answer | Expressions |
|---|---|
| **error 5** | `MidB("abc", Empty)`, `InStrB(Empty, "abc", "b")`, `InStrRev("abcb", "b", Empty)`, `Replace("aaa", "a", "b", Empty)`, `AscB(Empty)`, `AscW(Empty)` |
| `String []` | `LeftB("abc", Empty)`, `RightB("abc", Empty)`, `MidB("abc", 1, Empty)`, `Input(Empty, 1)`, `InputB(Empty, 1)` |
| **error 52** | `EOF(Empty)`, `LOF(Empty)`, `Loc(Empty)`, `Seek(Empty)`, `Input(1, Empty)` |
| `Long [4]` | `InStrRev("abcb", "b", -1, Empty)`, `DateDiff("ww", #1/5/2000#, #2/5/2000#, Empty)`, `DateDiff("ww", #1/5/2000#, #2/5/2000#, 1, Empty)` |
| `Long [2]` | `InStr(1, "abc", "b", Empty)`, `UBound(Split("a,b,c", ",", -1, Empty))` |
| `String [Monday]` | `WeekdayName(1, Empty)`, `WeekdayName(1, False, Empty)` |
| `Integer [2]` | `DatePart("ww", #1/5/2000#, Empty)`, `FreeFile(Empty)` |
| `Integer [1]` | `DatePart("ww", #1/5/2000#, 1, Empty)`, `StrComp("a", "A", Empty)` |
| `Long [0]` | `UBound(Filter(Array("a", "b"), "a", Empty))`, `UBound(Filter(Array("a", "b"), "a", True, Empty))` |
| **error 9** | `UBound(Array(1, 2), Empty)`, `LBound(Array(1, 2), Empty)` |
| **error 53** | `GetAttr(Empty)`, `FileLen(Empty)` |
| `String [aaa]` | `Replace("aaa", "a", "b", 1, Empty)` |
| `String [baa]` | `Replace("aaa", "a", "b", 1, 1, Empty)` |
| `Long [-1]` | `UBound(Split("a,b,c", ",", Empty))` |
| `String [January]` | `MonthName(1, Empty)` |
| `Integer [3]` | `Weekday(#1/5/2000#, Empty)` |
| `String [abc]` | `StrConv("abc", Empty)` |
| `String [<0>]` | `ChrW(Empty)` |
| `Date [01/01/2000]` | `DateAdd("d", Empty, #1/1/2000#)` |
| `Date [01/12/1999]` | `DateSerial(2000, Empty, 1)` |
| `Long [65792]` | `RGB(Empty, 1, 1)` |
| `Date [00:00:00]` | `CVDate(Empty)` |

**Given True:**

| Answer | Expressions |
|---|---|
| **error 5** | `LeftB("abc", True)`, `RightB("abc", True)`, `MidB("abc", True)`, `MidB("abc", 1, True)`, `InStrB(True, "abc", "b")`, `InStr(True, "abc", "b")`, `InStr(1, "abc", "b", True)`, `InStrRev("abcb", "b", -1, True)`, `Replace("aaa", "a", "b", True)`, `Replace("aaa", "a", "b", 1, 1, True)`, `UBound(Split("a,b,c", ",", -1, True))`, `MonthName(True)`, `WeekdayName(1, False, True)`, `WeekdayName(True)`, `Weekday(#1/5/2000#, True)`, `DatePart("ww", #1/5/2000#, True)`, `DatePart("ww", #1/5/2000#, 1, True)`, `DateDiff("ww", #1/5/2000#, #2/5/2000#, True)`, `StrComp("a", "A", True)`, `StrConv("abc", True)`, `Input(True, 1)`, `InputB(True, 1)`, `UBound(Filter(Array("a", "b"), "a", True, True))`, `Mid("abc", True)`, `Space(True)`, `String(True, "a")`, `Round(1.25, True)`, `QBColor(True)`, `RGB(True, 1, 1)`, `Environ(True)` |
| **error 52** | `EOF(True)`, `LOF(True)`, `Loc(True)`, `Seek(True)`, `Input(1, True)` |
| `Long [4]` | `InStrRev("abcb", "b", True)`, `DateDiff("ww", #1/5/2000#, #2/5/2000#, 1, True)` |
| **error 9** | `UBound(Array(1, 2), True)`, `LBound(Array(1, 2), True)` |
| **error 53** | `GetAttr(True)`, `FileLen(True)` |
| `String [bbb]` | `Replace("aaa", "a", "b", 1, True)` |
| `Long [2]` | `UBound(Split("a,b,c", ",", True))` |
| `String [Jan]` | `MonthName(1, True)` |
| `String [Mon]` | `WeekdayName(1, True)` |
| `Integer [256]` | `FreeFile(True)` |
| `Byte [84]` | `AscB(True)` |
| `Integer [84]` | `AscW(True)` |
| `String [<-1>]` | `ChrW(True)` |
| `Long [0]` | `UBound(Filter(Array("a", "b"), "a", True))` |
| Null | `Choose(True, 1, 2)` |
| `Date [31/12/1999]` | `DateAdd("d", True, #1/1/2000#)` |
| `Date [01/11/1999]` | `DateSerial(2000, True, 1)` |
| `Date [00:58:59]` | `TimeSerial(True, 1, 1)` |
| `String [  :-1]` | `Partition(True, 0, 10, 5)` |
| `Integer [1]` | `IIf(True, 1, 2)` |
| `String [Application-defined or object-defined error]` | `Error(True)` |
| `Date [29/12/1899]` | `CVDate(True)` |

- **They follow the rule above:** Null is 94, Empty is 0 or "", and True is -1.
- **`CVDate` passes a Null through.**

### Str of a Date and of a Boolean: a space for a variable, none for a value (2026-12-23, #8119, `/make`, native and p-code, SP6)

**The question.** `Str` puts a space in front of a number that isn't negative. The rows above have `Str(#1/2/2003#)` with none, and
[a Date's fraction of a second](a-dates-fraction-of-a-second.md) has `Str$(e)` with one. Which is it?

**The probe.** 41 calls, each alone in a Sub, with the Date 2 January 2003, under English (United Kingdom) settings. `Str$`, `VBA.Str` and
`VBA.Str$` answered as `Str` did wherever they were tried. Both builds logged the same.

| `Str` of | Answer |
|---|---|
| a Date variable: a local, a Static, a module's, a ByVal or ByRef parameter, a Function's own name inside it | `" 02/01/2003"` |
| a Type's Date field, `.D` in a `With` over the Type, an element of a Date array | `" 02/01/2003"` |
| a ByRef `As Variant` parameter that was given a Date variable | `" 02/01/2003"` |
| a Date variable holding -1.5 | `" 29/12/1899 12:00:00"` |
| a literal, a `Const`, a function's result, `(d)`, `d + 0`, `CDate(d)`, `CVar(d)`, `IIf(True, d, d)` | `"02/01/2003"` |
| a Variant holding a Date: a variable, a Type's field, an array's element | `"02/01/2003"` |
| a class's Public variable or property, early- or late-bound, or in a `With` | `"02/01/2003"` |
| a Boolean variable; `True`; `(b)` | `" True"`; `"True"`; `"True"` |
| `CDbl(d)`; a Currency 5; an Integer 5 | `" 37623"`; `" 5"`; `" 5"` |

**So both rows are right.** The space depends on whether `Str` was handed the variable itself or a value. That it's the variable's address
that makes the difference is reasoned; the table is what was seen.

HexIDE puts the space before every Date but a negative one ([#8119](https://github.com/hexide-io/HexIDE/issues/8119)).

### The Mid statement, Dir's second argument, and Time$ and Date$ on their own (2026-12-23, #8022, `/make`, native and p-code, SP6)

**The probe.** Each statement alone in a Sub under `On Error Resume Next`. `s` is "abcdef", and `P.vbp` is a file in the current folder.
Both builds logged the same.

| Statement | Result |
|---|---|
| `Mid(s, Null) = "ZZ"`; `Mid(s, 2, Null) = "ZZ"` | 94 |
| `Mid(s, Empty) = "ZZ"`; `Mid(s, True) = "ZZ"`; `Mid(s, 0) = "ZZ"`; `Mid(s, 2, True) = "ZZ"` | 5 |
| `Mid(s, 2, Empty) = "ZZ"` | no error, and `s` is unchanged |
| `Mid(s, 2) = "ZZ"`; `Mid(s, 2, 1) = "ZZ"` | `aZZdef`; `aZcdef` |
| `Dir("P.vbp", Null)`; `Dir("P.vbp", Empty)`; `Dir("P.vbp", True)` | 94; "P.vbp"; 5 |

- **`Mid$` does the same as `Mid`,** and `Dir` answers the same way for a file that isn't there, with "" for Empty.
- **`Time$` and `Date$` need no `VBA.` in front:** each is a String, `12:15:05` and `12-23-2026`.
- **`Replace$` compiles,** alone and as `VBA.Replace$`, and is a String. `VBA.Int$(2.5)` is "Type-declaration character does not match
  declared data type".

### Command$, Dir$, Input$ and InputB$, and Date$ and Time$ assigned to (2026-12-25, `/make`, native and p-code, SP6)

**The question.** The first section left `Command$`, `Dir$`, `Input$` and `InputB$` unprobed. And what does an assignment to `Date$` or `Time$` make of bad text?

**The probe.** Each expression alone under `On Error Resume Next`, each EXE run unelevated on the Win10 guest's console on 2026-12-25 (hexide-vb6). The two builds
logged the same 70 lines. File 7 held `abcdefghijkl`, read from the start.

| Expression | Result |
|---|---|
| `Command$`, `Command$()`, `Command`, `Command()` | a String, empty with no arguments given |
| `Dir$("C:\Windows\win.ini")` | `win.ini` |
| `Dir$` after that, which is the next match | an empty String |
| `Dir$()` once more | error 5 |
| `Dir$("nosuch.xyz")`, a folder or a drive that isn't there | an empty String |
| `Dir$(App.Path & "\d*.txt")`, then `Dir$` | `d1.txt`, then `d2.txt` |
| `Input$(2, #7)`, `Input$(1, 7)`, `Input(1, #7)` | Strings, the next characters. The `#` can be left out |
| `Input$(0, #7)` | an empty String |
| `Input$(99, #7)`, more than is left | error 62 |
| `Input$(-1, #7)` | error 5 |
| `Input$(1, #44)`, not open | error 52 |
| `LenB(InputB$(2, #7))` | 2 |

| Assignment | Error |
|---|---|
| `Date$ = "abc"`, `Date$ = ""`, `Time$ = "abc"`, `Time$ = "25:00"` | **5** |
| `Date = "abc"`, `Time = "abc"` | 13 |
| `Date$ = "13-32-2026"` | 70 |
| `Date$ = Date$`, `Time$ = Time$`, `Date = Date`, `Time = Time` | 70: the program had no right to set the clock |

- **`Date$` and `Time$` as statements raise 5 for text that can't be read,** and `Date` and `Time` raise 13.
- `Date$ = "13-32-2026"` was refused for want of the right, and not as a bad date. What a program with the right gets wasn't tried.

**Not measured:** `Command$` with arguments; a program allowed to set the clock.

## `Date$`, `Time$` and other names with a type character and no brackets (2026-12-23, #8138, `/make`, native and p-code, SP6)

**The question.** What do `Date$` and `Time$` give, do the regional settings change it, and which other functions take a type character bare?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-23 (hexide-int). The two builds logged the same lines. The user's short date and time formats were changed with `SetLocaleInfo` between passes, and put back.

**`Date$` is always a String, mm-dd-yyyy, and `Time$` always a String, 24-hour hh:mm:ss.** That held for all four settings:

| Short date and time format | `#1/2/2026 1:02:03 PM# & ""` | `Date$` | `Time$` |
|---|---|---|---|
| dd/MM/yyyy, HH:mm:ss | 02/01/2026 13:02:03 | mm-dd-yyyy | hh:mm:ss |
| M/d/yyyy, h:mm:ss tt | 1/2/2026 1:02:03 PM | the same | the same |
| dd.MM.yyyy, HH.mm.ss | 02.01.2026 13.02.03 | the same | the same |
| yy-M-d, H:mm | 26-1-2 13:02:03 | the same | the same |

- **`VBA.Date$`, `VBA.DateTime.Date$` and `Date$()`** are the same String, and so with `Time$`.
- **They work inside a call:** `Len(Date$)` is 10, `Len(Time$)` 8, and `Left$(Time$, 5)` the hours and minutes.

**Others, each in a project of its own,** as the whole right-hand side of an assignment to a Variant:

| Written | Result |
|---|---|
| `Timer!` | a Single |
| `Rnd!`, `Rnd!(1)` | a Single |
| `FreeFile%` | an Integer |
| `Error$`, with no error | a String, "" |
| `Error$(5)` | "Invalid procedure call or argument" |
| `Now$`, `VBA.Now$`, `Now#`, `Timer$`, `Timer#`, `Rnd#` | compile error "Type-declaration character does not match declared data type" |
| `Date#` | compile error "Variable not defined" |

**Not settled:** one line that joined several of these with `&` after `Lg "..."` was refused with "Variable required - can't assign to this expression". Split into single statements it compiled, and which part was refused wasn't isolated.

### `$` on the library names the rows above leave out (2026-12-26, #742, `/make`, native and p-code, SP6)

**The question.** Which other library functions take a `$`? A program with `Replace$(s, ",", "")` in it builds in VB6, and HexIDE stopped at it.

**The probe.** 40 names, each called with a `$` as the whole right side of an assignment to a Variant, in a Sub of its own. A statement VB6 didn't compile was taken out
and noted. Both builds logged the same.

| With a `$` | Names |
|---|---|
| **runs, and gives a String** as it does without | `Replace`, `Join`, `StrReverse`, `CStr`, `TypeName`, `MonthName`, `WeekdayName`, `FormatNumber`, `FormatCurrency`, `FormatPercent`, `FormatDateTime`, `GetSetting`, and `InputBox`, which was only compiled |
| **runs, and keeps its own type** | `CDbl` a Double, `CInt` an Integer, `CDate` a Date, `StrComp` an Integer, `LenB` a Long, `UBound` a Long |
| **"Type-declaration character does not match declared data type"** | `Split`, `Filter`, `Partition`, `Switch`, `Round`, `DateAdd`, `DatePart`, `DateSerial`, `Year`, `IsNumeric`, `VarType`, `RGB`, `AscB`, `Now`, `Timer`, `FreeFile`, `Shell`, `EOF`, `Rnd`, `Sqr` |
| **"Sub or Function not defined"** | `StrConv` |

**So a function declared `As String` takes the character, and one that gives a Variant without having a `$` twin doesn't:** `Partition$` is refused, though its result is text. The
conversions, `LenB`, `StrComp` and `UBound` ignore it, as `Len`, `Abs` and `CLng` do.

**Not run:** the other conversions (`CBool`, `CByte`, `CCur`, `CSng`, `CDec`, `CVErr`), and any name not in the table. HexIDE stops at those, naming #742.
