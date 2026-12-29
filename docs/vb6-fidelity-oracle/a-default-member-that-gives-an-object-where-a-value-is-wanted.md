## A default member that gives an object, where a value is wanted (2026-12-29, `/make`, native and p-code, SP6)

**The question.** `b` is an object whose default member gives another object, or Nothing. What does `s = b` do, or `CStr(b)`, `If b Then`, `Left$(b, 1)`? For operators see [an object used as a value](an-object-used-as-a-value.md).

**The probe.** A class `Nd` with a default `Property Get D() As Variant`, which gives what was put in: 5, Nothing, an object of a class without a default member, a Collection, or another `Nd` that gives one of these, up to three in a row. Each in a variable `b` declared `As Object` and as a Variant, in 255 statements and functions. A second set took the same object from 26 places: a function, a Collection, an array, a Type, a member early- and late-bound, parentheses. 5,582 rows in all, native and p-code the same in each. A third set counted: a class whose default member gives its own object and writes a star each time.

**The answer: how far VB6 reads, and which error comes when it finds no value, depends on who asks.** "A read" asks an object for its default member. If that gives an object with a default member of its own, the next read asks that one. Where there's still an object after the last read, it's 13. *First find* is what the first read gives: Nothing / an object without a default member / a Collection. *Later* is the same at the second or third read.

| Who asks | Reads | First find | Later |
|---|---|---|---|
| **a. Something with a type of its own:** storing into a String, a number, a Date or a Boolean, also a Type's field, an array's element or a property of an object or a control, `Text1.Text = b`, `Text1 = b`; `List1.AddItem b`, `Text1.Move b`; a ByVal argument; a parameter that VBA declares `As String`, `As Long` and so on; `For` bounds and `Step`; `ReDim` bounds; an array's subscript; `Mid$(t, b) =`; `Case b`, `Case Is >= b`, `Case 1 To b`; `Like`; `CDate`, `Len`, `Val`. **What isn't in another row belongs here** | 3 | 91 / 438 / 450 | 13 |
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

*The arguments of row e:* the text of `UCase`, `LCase`, `Trim`, `RTrim`, `Left`, `Right` and `Mid`, all **without** `$`; the length of `Mid`; both texts of `InStr` and of `StrComp`; `StrConv`'s text; `Split`'s delimiter; `CDec`, `CVDate`, `Year`, `Month`, `Day`, `Hour`, `Weekday`; the date in `DateAdd`, `DateDiff` and `DatePart`; `Partition`; `Randomize`, `Rnd`, `Error$`. (`LTrim` wasn't asked, and nor was the length of `Mid$`: the same, reasoned and not asked.) With `$`, `UCase$` and the like take a String and belong to row a, and so do the numbers in `Left` and `Mid`.

*"In a Variant"* is a Variant variable, field or element, a Collection's item, a function `As Variant`, and whatever a late-bound call gives. A function `As Object` or as a class, and an array of Objects, count as declared.

*Another object at the end of the chain:* a control or `Err` gives its own default member (a TextBox its text), a form is 450 and `App` 438, in the place where a Collection is 450.

**Checked:** the table was written as a program and compared with 4,280 of the rows, all those that ask for a value from a chain of these. It says the right thing in each.

- **What decides is the type of the parameter that VBA's library declares.** (discriminating: `Trim$(b)` and `Trim(b)`, 91 and 13 for the same `b` that gives Nothing.) A String or a Long is asked for by the compiled program, three reads and the object's own error. A Variant goes to the function with the object in it, and the function reads twice at most.
- **`v = b` never fails.** It reads once and stores what it finds, so `v` can hold an object or Nothing after a line without `Set`.
- **Comparing and `Hex` have no limit:** the class that gives itself was read more than sixty times, until it raised an error of its own.
- **`Format$` and `Print #` read once,** so an object that stands for another object with a value of 5 is 13 there, and "5" in `Trim$`.
- **Parentheses read once themselves,** before anybody asks: `Trim((b))` with `b As Object` is 91 where `Trim(b)` is 13. A Variant in parentheses isn't read in `s = (v)`, but it is in `Trim((v))`.
- `IsNull`, `IsEmpty`, `IsNumeric`, `IsDate`, `IsError` and `IsArray` are False for every object that gives an object, and `VarType` is 9, also where the inner object gives 5. See the next section.
- **A Collection's index is a row of its own:** `c(b)`, `c.Add 1, b` and `c.Remove b` are 13 for an object without a default member and for a Collection. **With an object that gives Nothing the program crashes.**

**Overturned:** the first reading of these rows, some hours earlier, said "I have no rule for which use belongs to which line", and that `v = b` gives the 5, or 91 for Nothing. The row had read `gV = b` and then `r = gV`: two reads, one in each line.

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
