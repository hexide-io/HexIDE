# A Function's own name without a type is a Variant, and `Len` of a Variant

## A Function's own name without a type (2026-12-26, #8985, `/make`, native and p-code, SP6)

**The question.** In its own code, a Function's name is its result so far. For a Function without a type, or `As Variant`, is it a Variant in every
comparison and calculation, or has it the type of what it holds? HexIDE took it as the second: `Find = 0: If Find = ""` raised error 13.

**It's a Variant, and answers as a local one does.** 41 operations with 14 values, each with a local Variant and with the own name of an untyped Function, a
Function `As Variant`, an untyped Property Get and a class's Function: all 2,296 answers are the local's. Some of them:

| | `F = ""` | `F = "5"` | `F > "10"` | `F < "abc"` | `F = 5` | `F * 10000` | `Select Case F` |
|---|---|---|---|---|---|---|---|
| `F = 0` | False | False | False | True | False | Integer 0 | else |
| `F = 5` | False | True | True | True | True | Long 50000 | five |
| `F = 12345&` | False | False | True | True | False | Long 123450000 | above |
| `F = "abc"` | False | False | True | False | False | error 13 | above |
| `F = True` | False | False | True | True | False | Integer -10000 | above |
| `F = Empty` | True | False | False | True | False | Integer 0 | none |
| `F = Null` | Null | Null | Null | Null | Null | Null | else |

`Select Case F` stands before `Case ""`, `Case "5"`, `Case 5`, `Case Is > "10"` and `Case Else`, and the table says which of them ran: none, five, number, above or else.

**Not run:** a result declared as an array, as in `As Variant()`.

## `Len` and `LenB` of a Variant that isn't a variable (2026-12-26, #8986, `/make`, native and p-code, SP6)

**The question.** `Len(n)` of a Long is 4, its size, and `Len(5)` doesn't compile. What's `Len` of an untyped Property Get or Function that gives a number?

**The length of the text, in every way to write it:** `Len(PV)`, `Len(FV)`, `Len(FV())`, `Len(M.PV)`, `Len(M.FV)`, `Len(M.FV())`, `Len((PV))`, the same with a class's members, early and late
bound, and a Property Get `As Variant`. `LenB` is twice that. HexIDE ended the program with "Variable required" for those without brackets.

| It gives | `Len` | `LenB` |
|---|---|---|
| 0 | Long 1 | Long 2 |
| 5 | Long 1 | Long 2 |
| 12345 as Long | Long 5 | Long 10 |
| 2.5 | Long 3 | Long 6 |
| text 5 | Long 1 | Long 2 |
| text abc | Long 3 | Long 6 |
| no text | Long 0 | Long 0 |
| True | Long 4 | Long 8 |
| a Date | Long 10 | Long 20 |
| Empty | Long 0 | Long 0 |
| Null | Null | Null |
| a Byte | Long 1 | Long 2 |
| a Currency | Long 3 | Long 6 |
| a Decimal | Long 1 | Long 2 |

**A Variant parameter has its text's length too, whatever the caller's variable is.** `Sub Show(x)`, given a Long that holds 12345, prints 5 for `Len(x)` and 10 for `LenB(x)`, where the caller's own
`Len(n)` is 4. HexIDE gave the variable's size.

| The caller's variable | `Len(x)` / `LenB(x)` | `Len` / `LenB` of the variable |
|---|---|---|
| Long, 12345 | 5 / 10 | 4 / 4 |
| Integer, 123 | 3 / 6 | 2 / 2 |
| Double, 2.5 | 3 / 6 | 8 / 8 |
| Single, 1.25 | 4 / 8 | 4 / 4 |
| Date, 2 January 2000 | 10 / 20 | 8 / 8 |
| Boolean, True | 4 / 8 | 2 / 2 |
| Currency, 1.5 | 3 / 6 | 8 / 8 |
| Byte, 7 | 1 / 2 | 1 / 1 |
| String, "abcdef" | 6 / 12 | 6 / 12 |
| `String * 5` holding "ab" | 5 / 10 | 5 / 10 |

It's the same for `x`, `x As Variant`, `ByVal x`, `Optional x`, a ParamArray's element and a parameter handed on, and whether a local variable, a module's, an array's element or a Type's field was given.
The date's length is that of the guest's short date, dd/mm/yyyy.

**The probes.** Two console-less Sub Main programs, 84 procedures for the first two questions, and another session's 685 rows for the third.
