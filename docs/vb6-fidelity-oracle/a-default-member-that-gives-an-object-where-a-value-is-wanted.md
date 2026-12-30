## A default member that gives an object, where a value is wanted (2026-12-29, `/make`, native and p-code, SP6)

**The question.** `b` is an object whose default member gives another object, or Nothing. What does `s = b` do, or `CStr(b)`, `If b Then`, `Left$(b, 1)`? For operators see [an object used as a value](an-object-used-as-a-value.md).

**The probe.** A class `Nd` with a default `Property Get D() As Variant`, which gives what was put in: 5, Nothing, an object of a class without a default member, a Collection, or another `Nd` that gives one of these, up to three in a row. Each in a variable `b` declared `As Object` and as a Variant, in 255 statements and functions. A second set took the same object from 26 places: a function, a Collection, an array, a Type, a member early- and late-bound, parentheses. 5,582 rows in all, native and p-code the same in each. A third set counted: a class whose default member gives its own object and writes a star each time.

**The answer: how far VB6 reads, and which error comes when it finds no value, depends on who asks.** "A read" asks an object for its default member. If that gives an object with a default member of its own, the next read asks that one. Where there's still an object after the last read, it's 13. *First find* is what the first read gives: Nothing / an object without a default member / a Collection. *Later* is the same at the second or third read.

| Who asks | Reads | First find | Later |
|---|---|---|---|
| **a. Something with a type of its own:** storing into a String, a number, a Date or a Boolean, also a Type's field, an array's element or a property of an object or a control, `Text1.Text = b`, `Text1 = b`; `List1.AddItem b`, `Text1.Move b`; a ByVal argument; a parameter that VBA declares `As String`, `As Long` and so on; `For` bounds and `Step`; `ReDim` bounds; an array's subscript; `Mid$(t, b) =`; `Case b`, `Case Is >= b`, `Case 1 To b`; `Like`; `CDate`, `Len`, `Val`. **What isn't in another row belongs here,** but for `Dir` and `CurDir`, further down | 3 | 91 / 438 / 450 | 13 |
| the same with the object **in a Variant** | 2 | 13 | 13 |
| **b.** `CStr`, `CLng`, `CInt`, `CDbl`, `CSng`, `CCur`, `CByte`, `CBool`, `CVErr` | 4 | 91 / 438 / 450 | the same at the second read, 13 at the third |
| the same with the object **in a Variant** | 3 | 91 / 438 / 450 | 13 |
| **c.** `=`, `<>`, `<`, `>`, `<=`, `>=` against a value; the value behind `Select Case`; `Hex`, `Oct`, with `$` or without | **no limit** | 91 / 438 / 450 | the same |
| **d.** `Str`, `Str$`, the second argument of `String$`, `Environ$` | 3 | 91 / 438 / 450 | 13 |
| **e. Something that takes a Variant:** `If`, `ElseIf`, `While`, `Do`, `Loop`; the first argument of `IIf`, the conditions of `Switch`; a Variant's array's subscript, also `Array(…)(b)`; and the arguments listed below | 2 | 13 | 13 |
| **f.** the first argument of `Format`, `Format$`, `FormatNumber`, `FormatCurrency`, `FormatPercent`, `FormatDateTime` and `Round`; the arguments that `CallByName` passes on; `Print #`, `Picture1.Print`; a control's property **through an `Object`,** `q.Text = b` | 1 | 13 | 13 |
| **g.** `+ - * / \ Mod ^ &`, `And Or Xor Eqv Imp Not`, a minus sign, `Abs`, `Int`, `Fix` | 2 | 13 / 438 / 438 | 13 |
| the same with the object **in a Variant** | 1 | 13 | 13 |
| **h. Storing into a Variant without `Set`,** `v = b`: a variable, a field, an element, an object's Public variable, a function's result | 1 | **no error: the object or Nothing is stored** | |

*The arguments of row e:* the text of `UCase`, `LCase`, `Trim`, `RTrim`, `Left`, `Right` and `Mid`, all **without** `$`; the length of `Mid`; both texts of `InStr` and of `StrComp`; `StrConv`'s text; `Split`'s delimiter; `CDec`, `CVDate`, `Year`, `Month`, `Day`, `Hour`, `Weekday`; the date in `DateAdd`, `DateDiff` and `DatePart`; `Partition`; `Randomize`, `Rnd`, `Error$`. (`LTrim` and the length of `Mid$` too, asked later the same day.) With `$`, `UCase$` and the like take a String and belong to row a, and so do the numbers in `Left` and `Mid`.

*"In a Variant"* is a Variant variable, field or element, a Collection's item, a function `As Variant`, and whatever a late-bound call gives. A function `As Object` or as a class, and an array of Objects, count as declared.

*Another object at the end of the chain:* a control or `Err` gives its own default member (a TextBox its text), a form is 450 and `App` 438, in the place where a Collection is 450.

**Checked:** the table was written as a program and compared with 4,280 of the rows, all those that ask for a value from a chain of these. It says the right thing in each.

- **What decides is the type of the parameter that VBA's library declares.** (discriminating: `Trim$(b)` and `Trim(b)`, 91 and 13 for the same `b` that gives Nothing.) A String or a Long is asked for by the compiled program, three reads and the object's own error. A Variant goes to the function with the object in it, and the function reads twice at most.
- **`v = b` never fails.** It reads once and stores what it finds, so `v` can hold an object or Nothing after a line without `Set`.
- **Comparing and `Hex` have no limit:** the class that gives itself was read more than sixty times, until it raised an error of its own.
- **`Format$` and `Print #` read once,** so an object that stands for another object with a value of 5 is 13 there, and "5" in `Trim$`.
- **Parentheses read once themselves,** before anybody asks: `Trim((b))` with `b As Object` is 91 where `Trim(b)` is 13. A Variant in parentheses isn't read in `s = (v)`, but it is in `Trim((v))`. Which place does what is further down, under [brackets and `CVar`](#in-brackets-and-after-cvar-2026-12-29-9227).
- `IsNull`, `IsEmpty`, `IsNumeric`, `IsDate`, `IsError` and `IsArray` are False for every object that gives an object, and `VarType` is 9, also where the inner object gives 5. See the next section.
- **A Collection's index is a row of its own:** `c(b)`, `c.Add 1, b` and `c.Remove b` are 13 for an object without a default member and for a Collection. **With an object that gives Nothing the program crashes.**

**Overturned:** the first reading of these rows, some hours earlier, said "I have no rule for which use belongs to which line", and that `v = b` gives the 5, or 91 for Nothing. The row had read `gV = b` and then `r = gV`: two reads, one in each line.

### File functions, more functions, and an object beside Null (2026-12-29, #9227)

**The question.** Which row of the first table do the functions belong to that weren't asked there: `Dir`, `CurDir`, `FileLen`, `Open` and others? And what does an object do beside `Null`?

**The probe.** The same class, and four controls on a form. 5,034 rows, then 302 with a class that writes a word each time it's read, native and p-code the same in each.

**`Dir` and `CurDir`, with `$` or without, are a row of their own.** They read **once**, and take **only a String**:

| `b`'s default member gives | `Dir(b)`, `Dir$(b)`, `CurDir(b)`, `CurDir$(b)` |
|---|---|
| a text | works |
| a number, Empty, Null, Nothing, any object, also one that has a text behind it | **13** |

- **That isn't about objects.** `Dir(5)`, `Dir(True)`, `Dir(Null)`, a Long, and a Variant that holds 5 or Empty are 13 as well. `Dir("")` runs.
- **So `Dir(Text1)`, `Dir(Label1)` and `Dir(Combo1)` work,** by name, in a variable of any kind and from a Collection. `Dir(Check1)` is 13: its value is a number.
- **Overturned:** "`Dir$(b)` is 13 with any object", read from an earlier table in which every object had a number behind it.
- **`LoadPicture(b)`** reads once too, and is 13 where that gives an object, Nothing or Null. But it takes a number as a file name, 53 "File not found: '5'", and Empty as no picture.

**The others fit the rows that are there:**

| Row | Also |
|---|---|
| a | `FileLen`, `GetAttr`, `FileDateTime`, `Open`, `ChDir`, `Name`, the second argument of `Dir`, `Space`, `Chr`, `Asc`, `AscW`, `LenB`, `StrReverse`, `InStrRev`, `Replace`, the text of `Split`, the count in `String`, `RGB`, `QBColor`, `Sgn`, `Exp`, `MonthName`, `WeekdayName`, `DateValue`, `TimeValue` |
| d | `Environ` without `$` |
| e | `LTrim`, the length of `Mid$` and of `Mid`, `Error` without `$` |

**`+`, `-`, `*` and `/` beside Null.** Either side, and `Null` written there or in a Variant:

| `b` | Declared `As Object` or as its class | In a Variant |
|---|---|---|
| gives a number, Empty, Null, Nothing, an object with or without a value, a Collection | **Null,** after one read | **Null, and `b` isn't read at all** |
| gives the text "x" | Null for `+`, 13 for the other three | Null |
| gives an error value or an array | 13 | Null |
| is Nothing itself / has no default member / is a Collection or a form | 91 / 438 / 450 | Null |

- **`b + CVErr(5)` with `b` in a Variant** is 13, and `b` isn't read either.
- **Every other operator stays in its row:** `b & Null`, `b \ Null`, `Mod`, `^` and the logical ones read as in row g, comparisons as in row c, `Like` as in row a, and Null is dealt with after that. So `b ^ Null` is 13 where `b` gives Nothing, and `b * Null` is Null.
- **With values the same rule shows:** `"x" + Null` is Null, `"x" - Null`, `"x" * Null` and `CVErr(5) + Null` are 13.

### In brackets, and after `CVar` (2026-12-29, #9227)

**The question.** `Trim$((b))`, `CStr((b))`, `Trim$(CVar(b))`: do the brackets read the object, does `CVar`, and what do they hand on?

**The probe.** 165 places where a value is wanted, each with `b` and `(b)`, 71 of them with `CVar(b)` and `(CVar(b))` too, with `b As Object` and as a Variant. `b`'s default member gives 5, or an object that gives 5, up to four in a row, or Nothing at the first or the second read, or an object without a default member. The class writes a word each time it's read. 6,608 rows, native and p-code the same in each.

| Written | What happens |
|---|---|
| `(b)`, with `b As Object` | read **once,** in all 165 places. What that gives goes on in a Variant |
| `(v)`, with the object in a Variant, in the places listed below | read **once** too |
| `(v)` in any other place | **not read:** the same as `v` without brackets |
| `CVar(b)`, `CVar(v)` | **not read.** The object goes on in a Variant, also where `b` is declared `As Object` |
| `(CVar(b))` | the same as `CVar(b)`, also in `Trim((CVar(b)))` |

**Where `(v)` is read:** an argument that VBA's function takes as a Variant.

- *Text:* `Trim`, `LTrim`, `RTrim`, `UCase`, `LCase` and the text of `Left`, `Right` and `Mid`, all without `$`; the length of `Mid` and `Mid$`; `Str`, `Str$`; `Format`, `Format$` and its second argument, `FormatNumber`, `FormatPercent`, `FormatCurrency`, `FormatDateTime`; the text of `StrConv`; the delimiter of `Split`; the second argument of `String$`; `Error`, `Error$`, `Environ$`.
- *Numbers and dates:* `Round`, `Rnd`, `Partition`, `CDec`, `CVDate`, `Year`, `Month`, `Day`, `Hour`, `Weekday`, the date in `DateAdd`, `DateDiff` and `DatePart`.
- *The rest:* `IIf`'s condition, `Switch`, `IsNull`, `IsNumeric`, `VarType`, `TypeName`.

**Where it isn't,** 108 places:

- `Trim$`, `LTrim$`, `RTrim$`, `UCase$`, `LCase$` and the text of `Left$`, `Right$` and `Mid$`; `Len`, `LenB`, `Val`, `Asc`, `AscW`, `StrReverse`, `Replace`, `Split`'s text, `InStr`, `InStrRev`, `StrComp`.
- Numbers for `Space`, `Chr`, `ChrW`, `String`, `Left`, `Right` and `Mid`; `RGB`, `QBColor`, `Sqr`, `Sgn`, `Exp`, `Log`, `Sin`, `Atn`; `DateSerial`, `TimeSerial`, `MonthName`, `WeekdayName`, `DateValue`, the number in `DateAdd`; `Choose`.
- **`CStr`, `CLng`, `CInt`, `CDbl`, `CSng`, `CCur`, `CBool`, `CByte`, `CDate`, `CVErr`, `Abs`, `Int`, `Fix`.**
- The operators; `If`, `ElseIf`, `While`, `Case`, `For`, `ReDim`, `LSet`, `Mid$(t, (v)) =`; any array's subscript; ByVal arguments; storing, with or without a type, also into a control's property; `List1.AddItem (v)`, `TextWidth((v))`.

In `Hex`, `Hex$`, `Oct`, `Oct$`, `Select Case (v)` and comparisons, which read without a limit, it can't be told.

- **So one read can be the difference between a value and 13.** Where `o` gives an object that gives an object that gives 5, with `o As Object`: `Trim$(o)` and `Trim$((o))` are "5", `Trim$(CVar(o))` is 13. In a Variant `v`: `Trim$(v)`, `Trim$((v))` and `Trim(v)` are 13, `Trim((v))` is "5". (discriminating: `Trim((v))` beside `Trim$((v))`; rules out "brackets always read".)
- **With `VBA.` in front twenty of these places change sides,** `CStr` and `Len` among them: the next section.
- **`TypeName((v))` names what the first read gives,** so "Integer" for an object that gives 5, and `TypeName(v)` the class.
- **How often a function asks:** `InStr`'s first object is asked twice, so two reads where `b` gives 5, and `Trim(b)` needs one. `DatePart` needs two, `DateAdd` and `DateDiff` three for their date.
- **Checked:** each of the 165 places is wholly on one side in all seven chains, but for the seven that read without a limit. Where the brackets' read gives Nothing it's 91; but 13 in `Round`, `FormatNumber`, `FormatPercent`, `FormatCurrency` and `FormatDateTime`, and with `b As Object` also in `Abs`, `Int`, `Fix` and with an arithmetic or logical operator or `&`; and `IsNull`, `IsNumeric`, `VarType` and `TypeName` answer without an error, and a ByVal argument `As Variant` gets the Nothing.

### With `VBA.` in front (2026-12-30, #9227)

**The question.** `VBA.CStr((v))` read the brackets where `CStr((v))` doesn't. Which functions differ like that, and in what?

**The probe.** 104 functions and arguments with `VBA.` in front, `b` and `(b)`, the seven chains of the section before. 3,024 rows, native and p-code the same in each, beside the same rows without `VBA.`.

**The rule: with `VBA.` in front, a function reads `(v)` where the library declares that parameter as a Variant.** That's so in all 100 places where it can be told; the declared types are those in the VBA library's own type library. Without `VBA.`, VB6 has its own way for twenty of them.

| `(v)` with the object in a Variant | Functions |
|---|---|
| **read with `VBA.`, not read without,** 20 | `CBool`, `CByte`, `CCur`, `CDate`, `CDbl`, `CInt`, `CLng`, `CSng`, `CStr`, `CVErr`, `Abs`, `Int`, `Fix`, `Sgn`, `Len`, `LenB`, both texts of `InStr` and of `StrComp` |
| read with and without, 35 | `Trim`, `UCase`, `Year`, `CDec`, `Format`, `Round`, `IIf` and the others listed as read above |
| not read, with or without, 45 | the parameters declared as a String, a number or a Date: `Trim$`, `Val`, `Asc`, `Replace`, `InStrRev`, `Sqr`, `Exp`, `Sin`, `Chr`, `Space`, `RGB`, `DateSerial`, `MonthName`, `Choose`, the number in `Left` and `Right`, `Split`'s text |
| can't be told, 4 | `Hex`, `Hex$`, `Oct`, `Oct$`, which read without a limit |

The 84 of the last three lines are the same with and without `VBA.` in every row, reads included. The twenty differ in 136 of their 560 rows.

**Without brackets they differ too.** With `VBA.` in front, `Dim b As Object` is as `Dim b As Variant`: the same in all 55 of the first two lines. Without it, an `Object` gets one read more in sixteen of the twenty, all but `InStr` and `StrComp`. What each is like, results and reads both; "5 in two" is an object whose default member gives an object that gives 5:

| Function, with `VBA.` | `b` | `(b)` |
|---|---|---|
| the nine: `CBool`, `CByte`, `CCur`, `CDbl`, `CInt`, `CLng`, `CSng`, `CStr`, `CVErr` | 5 in up to three; in four **13** (without `VBA.`, `As Object`: 5) | in four too |
| `CDate` | as `Year(b)`: in up to two (without, `As Object`: three) | as `Year((b))`: in up to three |
| `Len`, `LenB`, `StrComp` | as `Trim(b)`: in up to two (without, `Len` and `LenB` `As Object`: three) | as `Trim((b))`: in up to three |
| `Abs`, `Int`, `Fix` | in up to two (without, in a Variant: one) | in up to three (without: two, in a Variant one) |
| `InStr` | in up to two, as without | in up to three (without, in a Variant: two) |
| `Sgn` | **in one only,** from two on 13 (without: three, in a Variant two) | in two |

- So `VBA.CLng(b)` can be an error where `CLng(b)` is a value, and `VBA.Abs(v)` a value where `Abs(v)` is an error. (discriminating: `StrComp((v), "5")` beside `VBA.StrComp((v), "5")`, both parameters Variants; rules out "the declared type decides" without `VBA.`.)
- **The library's module in front does the same as `VBA.`:** `Strings.Len`, `VBA.Strings.Len`, `Conversion.CLng`, `Conversion.CDate`, `Math.Abs`, `Math.Sgn`, `Strings.StrComp`, `Strings.InStr`, `Strings.Trim` and `Strings.Space`, 252 rows of each spelling, all as with `VBA.`.
- **Two pairs of brackets are one:** `CLng(((b)))` is `CLng((b))`, in 98 rows with and without `VBA.`.

### Two such objects compared

`a = b` and `a < b`, where `a`'s default member gives 5, a text or Null and `b`'s gives Nothing: 13. Where `a`'s gives Nothing and `b`'s a Collection: 450.

### VarType and the Is functions, by the default member (2026-12-26, #9003, `/make`, native and p-code, SP6)

**The question.** `VarType` and seven Is functions read an object's default member where it has one. What do they say where it can't be read without an index, or where it gives something else than a value?

**The probe.** 13 classes, one for each kind of default member, each in a variable of its own class, in an `Object` and in a Variant. Each member writes a line as it runs. Both builds gave the same 520 lines, and the three
kinds of variable the same answers.

| The default member | It runs | `VarType` | `IsEmpty` | `IsNumeric` | `IsArray` | the other Is functions |
|---|---|---|---|---|---|---|
| a Property Get, `It(i)` | no | 9 | False | False | False | False |
| a Function, `It(i)` | no | 9 | False | False | False | False |
| a Property Let alone | no | 9 | False | False | False | False |
| none | | 9 | False | False | False | False |
| a Property Get, `It(Optional i)`, giving 5 | yes | 2 | False | True | False | False |
| one that gives an array | yes | 8204 | False | False | True | False |
| one that gives an object with an index of its own, one with a value of 5, or a Collection | yes, once | 9 | False | False | False | False |
| one `As Object` that gives `Nothing` | yes | 9 | False | False | False | False |
| a Sub | yes | 0 | True | True | False | False |
| a Public Variant, never set | | 0 | True | True | False | False |
| one that raises an error | yes | 9 | False | False | False | False |

`IsObject` is True and `TypeName` the class in every row, and neither runs the member.

- **Where there's no value to have, the object itself is the answer,** and no error. Everywhere else such an object is 449 or 450 (#174). (discriminating: the Property Let alone; rules out "a member that needs arguments is
  449", which holds for `CStr`.)
- **What the member gives isn't read any further.** An object with a value of 5 is still 9.
- **An error in the member never reaches the program.** `r = VarType(k)` is 9 without a handler, with `On Error GoTo` and with `On Error Resume Next`, and the next statement runs. `Err` keeps the error's number, source and text. A
  second probe raised 1234 in a Property Get, a Function and a Sub, 1234 with a source and a text, and `1 \ 0`, and set the property's value before an error: 9 each time. A member with a handler of its own gives its value, and
  Err is 0; with `On Error Resume Next` in the member it gives its value too, and Err keeps the number, 9 in the row asked. (discriminating: `On Error GoTo`; rules out "it's an ordinary error, and Resume Next kept the result", which was the first reading here.)
- **Measured, but no rule:** in `"VarType: " & VarType(k) & ", Err " & Err.Number`, `Err.Number` is still 0, and in the next statement 1234. With `VarType(k)` and `IsEmpty(k)` before it in the expression, it's 1234.
- Not asked: what the VB6 IDE's Break in Class Module does with such an error.

**Asked again on 2026-12-29** with 31 classes and 1,322 rows, native and p-code: the same. New among them: a Property Set alone, a `ParamArray`, an array of Longs (`VarType` 8195), CVErr (10), a member that gives its own object (9, read once), a Public variable `As Object` that is Nothing (9). An error that was in `Err` before the call stays there where the member raises none.

### A Variant with empty parentheses

Asked on the same day, 32 rows. `v` holds 5, a text, Empty, Null, an Error value, a Collection, Nothing or an array of two.

| Statement | Error |
|---|---|
| `Erase v()`, `x = v()`, `v() = 7` | 9 for all eight, and `v` keeps what it held |
| `Erase v` | 13, and nothing for the array, which is empty afterwards |
