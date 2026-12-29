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

### Comparing, searching and counting with half a character (2026-12-25, #8860, `/make`, native and p-code, SP6)

**The question.** `If StrConv(s, vbFromUnicode) <> "" Then` compares a String of an odd number of bytes for every other name. What does VB6
make of the last byte, there and in a number?

**The probe.** Six modules that build each String from its bytes. Two of them compare 140 random pairs each, one under `Option Compare Text`,
with `StrComp` in its three forms and all six operators. The bytes were drawn from 00, 01, 20, 41, 61, 62, E9 and FF, so that the two halves of a
character pull different ways. Native and p-code logged the same lines.

**A comparison goes by characters, then by the half against the low byte of the other's character there, then by length.** That's right for
all 140. Two rules that aren't:

| Bytes | VB6 | By bytes | With the half as a character |
|---|---|---|---|
| 61 00 00 and 00 20 FF | less: U+0061 and U+2000 | greater | less |
| 62 FF 62 and 62 FF 01 61 61 FF | greater: 62 and the low byte 01 | greater | less: U+0062 and U+6101 |
| 20 and 01 E9 | greater | greater | less |

**Under `Option Compare Text`, and in `StrComp(a, b, 1)`, the half has no part in it.** 01 and 61 are equal there, both being no text at all, and
so are 62 61 and 62 61 41.

**Searching goes by whole characters too.** With the bytes 61 00 62 00 63:

| Expression | Result |
|---|---|
| `InStr` of 62 00; of 62 00 63; of 63; of 63 from 2 | 2; 2; 1, as for ""; 2 |
| `InStr` of 61 in 61 | 0: no text to look in |
| `InStrRev` of 62 00; of 63 | 2; 2 |
| `a Like "ab"`; `"a?"`; `"a??"` | True; True; False |
| `Replace("x12y", a, "z")` and `Split("x12y", a)(1)` with 31 00 32 00 38 in `a` | `xzy`; `y` |
| a Collection's key: that text added, then `c("12")` | the item |

**A number reads the half as a character.** With 31 00 32 00 38 in `a`, which is "12" and the byte of an 8:

| Statement or expression | Result |
|---|---|
| `CInt(a)`, `CLng`, `CDbl`, `CSng`, `CByte`, `CCur`, `CDec`; `Val(a)`; `Abs(a)`, `Int(a)`, `Fix(a)`, `Round(a, 1)`, `Str$(a)` | 128 |
| `n = a` for an Integer, a Double and a Byte; `For n = a To a + 1`; `k(a)` | 128; 128 and 129; `k(128)` |
| `a - 1`, `1 - a`, `10 / a`, `a \ 5`, `a Mod 5`, `a ^ 2`, `-a` | 127, -127, 0.078125, 25, 3, 16384, -128 |
| `Not a`, `a And 7`, `a Or 1`, `a Xor 1` | Longs: -129, 0, 129, 129 |
| `Hex$(a)`, `Oct$(a)`, `Sgn(a)`, `Sqr(a)`, `CBool(a)`, `If a Then` | `80`, `200`, 1, 11.3137084989848, True, taken |
| `Len(Space$(a))`, `Len(String$(a, "x"))` | 128 |
| `IsNumeric(a)`; `CInt` of 61 00 62 00 63 | True; error 13 |
| `v = 12`, `v > 13` with it in a Variant | False; True: text is above a number |
| `Err.Raise 5, , a`, then `Err.Description` | `128`, six bytes |

The likeliest reason (reasoned): a String ends in a 0, and what converts it reads on past its length to that 0. So the half finds its other half
there. The obvious guess was that every use drops it, as the text functions do.

**`+` joins the bytes** of two Strings, in Variants too. Beside Empty the String stays as it is, beside Null it's Null, and beside a number it's
read as one.

**`Asc` of 61 is error 5,** as of "", and so is `AscW`. `AscB` is 97. **`Select Case`** goes as the operators, for `Case b`, `Case Is > b` and
`Case "" To b`.

### In HexIDE (#8828, #8860)

All of it runs but these: `Format` of a Byte array is error 13, and `Format` and `Put #` of a String with an odd number of bytes are refused as not
built. The compile errors aren't raised, or are error 13 as the line runs. `StrConvBytesTests` has the rows. The comparisons, searches and
numbers have theirs in `HalfCharacterTests`. A `Select Case` of such a String against a number is refused, since it wasn't measured.
