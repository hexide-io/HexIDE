## Text to bytes and back: StrConv with vbFromUnicode and vbUnicode, and a Byte array as a String (2026-12-25, #8828, `/make`, native and p-code, SP6, Windows 10)

**The question.** `StrConv(s, vbFromUnicode)` and `StrConv(b, vbUnicode)` are how VB6 programs go from text to bytes and back. What do they
give, for which arguments, and where can a String of an odd number of bytes go? What is a Byte array where a String is wanted?

**The probe.** 214 one-module programs in a guest with code page 1252, each built both ways. A helper logs a value as its type, its `LenB` and
its bytes, by storing it into a Byte array. **Native and p-code agree except on two rows,** which are at the end.

### StrConv

| Expression | Result |
|---|---|
| `StrConv("ABC", vbFromUnicode)`; of `"AB"`; of `""` | a String of the bytes 41 42 43; 41 42; none |
| of `é€`; of U+0416; of U+2100 and U+FF41 | E9 80; 3F; 3F 61, the best fit |
| of U+0081 and U+008D; of U+D83D and U+DE00 | 81 8D; 3F 3F, one `?` for each half of the pair |
| of `12.5`; `True`; `Empty`; `Null` | `12.5` as text; `True` as text; none; Null |
| of `"A" & Chr$(0) & "B"` | 41 00 42 |
| of `ChrB(65)`; of `"A" & ChrB(66)` | none; 41: half a character is dropped |
| of the Byte arrays 41 00 42 00 and 41 00 42 | 41 42; 41 |
| `StrConv("AB", vbUnicode)`; of `12`; of `ChrB(65)`; of `Null` | 41 00 00 00 42 00 00 00, a character for each byte; `1`, Chr(0), `2`, Chr(0); `A`; Null |
| `StrConv(b, vbUnicode)` of 41 42 43; of E9 80; of 81 8D 8F; of 41 00 42 | `ABC`; `é€`; U+0081, U+008D, U+008F; `A`, Chr(0), `B` |
| the same with `b()`, with a Variant that holds the array, and with `b(1 To 3)` | the same |
| of an array never dimensioned; of an Integer array | ""; error 13 |
| `StrConv(b, vbUpperCase)` of the bytes of `"ab"` | `AB` |

**An LCID picks the code page:** U+0416 with 1049 is C6, U+3042 with 1041 is 82 A0, and `é` with 1041 is `e`. Back again, C6 with 1049 is
U+0416, 82 A0 with 1041 is U+3042, and a lead byte alone, 82, is U+30FB. 99999 is error 5, and so are the conversions 129 and 192.

### Where such a String can go

`StrConv("ABC", vbFromUnicode)`, three bytes, comes back as those three from a String or Variant variable, an element of a String array, a Type's
field, a Collection, a `ByVal` or `ByRef` String or Variant parameter, an Optional one, a ParamArray and a Function's result.

| Into | Result |
|---|---|
| a `String * 4` | 41 42 20 00 20 00 20 00: the whole characters, and spaces |
| `b() As Byte`, by `b =` or `b() =`, a Type's array field, or a Function `As Byte()` | 0 To 2, whatever its bounds were |
| `""` into it | 0 To -1 |
| `b(0 To 2) As Byte` | "Can't assign to array", a compile error |

**A `b() As Byte` parameter takes the String of an expression,** as its bytes: `Cnt(StrConv("ABC", vbFromUnicode))`, `Cnt(s & "B")`,
`Cnt(UCase$("ab"))`, `Cnt((s))`, a Function's String or Variant result. A literal, a String variable and a Variant variable, whatever it
holds, are "Type mismatch: array or user-defined type expected". So is any String for a parameter of another type of array.

### A Byte array as a String

| Statement or expression, `b` holding 41 00 42 00 | Result |
|---|---|
| `s = b`, `s = b()`, into an element, a field, a `ByVal` String parameter, a Function's String result; `CStr(b)` | `AB` |
| 41 00 42 into `s` | those three bytes |
| one never dimensioned; one of two dimensions; one 1 To 4 | ""; error 13; `AB` |
| into a `String * 4` | `AB` and two spaces |
| `Left`, `Right`, `Mid`, `UCase`, `LCase`, `Trim`, `LTrim`, `RTrim`, `StrReverse`, `Replace`, `Split`, `Format`, `LeftB`, `RightB`, `MidB` of it | as of `AB` |
| `InStr`, `InStrRev`, `InStrB`, `Asc`, `AscB`, `Val`, `Hex`, `StrComp`, `String(2, b)` of it | error 13 |
| `Len(b)`, `LenB(b)`; of a Variant that holds it | "Variable required - can't assign to this expression"; error 13 |
| `b & "x"`, `b = "AB"` | "Type mismatch", a compile error |
| `v & "x"`, `"x" & v`, `v & v`, `v & Null` with the array in a Variant | joined as text |
| `v = "AB"`, `v + "x"` | error 13 |
| `Print #1, b`; of 41 00 42; `Write #1, v` | `AB`; `A`; `"AB"` |
| an Integer array into a String; through a Variant | "Type mismatch", a compile error; error 13 |

### What a text function does with the odd byte

`o` holds the three bytes 61 62 43. This adds to [the first page's](the-byte-string-functions.md) few rows.

| Expression | Bytes |
|---|---|
| `Left(o, 1)`; `Left(o, 2)`; `Mid(o, 1, 1)`; `Mid(o, 2)`; `Mid(o, 2, 1)`; `Mid(o, 3)` | 61 62; all three; 61 62; 43; 43; none |
| `Right(o, 1)`; `Right(o, 2)` | **62 43**, counted from the last byte; all three |
| `CStr`, `CVar`, `IIf(True, o, 1)`, `Choose(1, o)`, `Switch(True, o)`, `Array(o)(0)` | all three |
| `UCase`, `LCase`, `Trim`, `LTrim`, `RTrim`, `StrReverse`, `Replace`, `Split`, `Format`; `Join(Array(o, o), "")` | 61 62; 61 62 61 62: the half character goes |
| `StrConv(o, vbUpperCase)` | 3F 00: U+6261 isn't in the code page |
| `o & 1`; `1 & o`; `o & True` | 61 62 43 31 00; 31 00 61 62 43; and `True` in the same way |
| `Print #1, o`; `Write #1, o` | `?`; `"?"`: the whole characters, through the code page |

**Measured, but no rule I would defend.** These two rows differ from build to build:

- `n = b` with `n As Integer` gave 8209 natively and -868 in p-code, with no error.
- `Put #1, 1, s` with three bytes in `s` wrote one byte: 41 natively, 00 in p-code.

### In HexIDE (#8828)

All of it runs but these: `Format` of a Byte array is error 13, and `Format` and `Put #` of a String with an odd number of bytes are refused as not
built. The compile errors aren't raised, or are error 13 as the line runs. `StrConvBytesTests` has the rows.
