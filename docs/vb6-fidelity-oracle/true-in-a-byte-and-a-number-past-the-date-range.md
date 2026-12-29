# True in a Byte, and a number past the Date range (2026-12-23, `/make`, SP6)

Issue [#8238](https://github.com/hexide-io/HexIDE/issues/8238).

**How it was measured:** 197 projects, each running one statement, or one statement once for each value of a list, under
`On Error Resume Next`. Each was built as native code and as p-code. The two agreed on every row but the eleven marked below.
A second run asked for more of True in a Byte, and for [the words CBool reads](true-in-a-byte-and-the-words-cbool-reads.md).

## True is 255 in a Byte

| Statement | VB6 |
|---|---|
| `b = True`; `b = bo`, a Boolean variable; `b = v`, a Variant holding True | 255 |
| `b = (n = 5)`; `b = n > 3 And n < 9`; `b = Not False`; `b = CBool(7)`; `b = InStr("abc", "b") > 0`; `b = IIf(True, True, 0)` | 255 |
| `b = T`, with `Const T = True`; `b = Command1.Enabled`; `b = k.B`, a class's Boolean | 255 |
| into an element of a fixed or a ReDim'd array, a Type's field, a `ByVal` argument, a Byte Function's result | 255 |
| `Const B As Byte = True`; `Optional ByVal z As Byte = True`, left out and given True | 255 |
| `CByte(True)`; `Hex(CByte(True))`; a Byte holding True, written by `Put` | 255; `FF`; one byte, 255 |
| `For b = 250 To True` | six times, then error 6 on the step past 255 |
| `For b = 0 To 255 Step bo`, `bo` True | 0 and 255, then error 6: the step is 255 |

**False is 0 everywhere,** and True is -1 in every other numeric type: Integer, Long, Single, Double, Currency, Decimal and Date.

**The obvious guess was Overflow,** since True is -1 and -1 doesn't fit. VB6 gives error 6 only when the -1 is a number:

| Statement | VB6 |
|---|---|
| `b = -1`, from a Variant; `b = CInt(True)`; `b = "-1"` | 6 |
| `b = "True"` | 13 |
| `b = -True`; `b = Abs(True)` | 1, both: arithmetic makes True -1 first |
| `b = 3: b = b + True`; `b = 7: b = b - True` | 2; 8 |
| `b = 3: b = b * True`; `b Or True`; `b Xor True` | 6, each |
| `b = 3: b = b And True`; `b = Not b` | 3; 252 |

## True beside a Byte in Select Case

`b` is 255, 1 or 0, declared `As Byte`. P-code's answers:

| Case | 255 | 1 | 0 |
|---|---|---|---|
| `Case True`, `Case (5 > 3)`, `Case bo`, `Case Is = True` | **no** | no | no |
| `Case Is <> True` | **matches** | matches | matches |
| `Case Is < True` | no | matches (native: no) | matches (native: no) |
| `Case Is > True` | no (native: matches) | no (native: matches) | no (native: matches) |
| `Case Is >= bo` | matches | no (native: matches) | no (native: matches) |
| `Case 0 To True` | matches (native: no) | matches (native: no) | matches (native: no) |
| `Case 200 To True` | matches (native: no) | no | no |
| `Case True To 255` | matches | **matches** | **matches** |
| `Case v`, a Variant holding True | **matches** | no | no |
| `Case CByte(True)` | matches | no | no |
| `Case False` | no | no | matches |
| `Case -1`; `Case "True"` | 6; 13 | 6; 13 | 6; 13 |

A selector that isn't a declared Byte:

| Selector | Case | VB6 |
|---|---|---|
| `True`, or a Boolean variable | `Case b`, with `b` 255 and 1; 0 | matches, both; no: read as CBool reads it |
| a Variant holding True | `Case b`, with `b` 255; 1; 0 | matches; no; no |
| a Variant holding the Byte 255 | `Case True`; `Case bo` | matches, both |
| a Variant holding the Byte 1; 0 | `Case True` | no, both |

And `=` finds a Byte of 255 equal to True, and 1 less than it.

**What resisted explanation:**
- **No Byte equals True in `Select Case`, 255 included,** where `=` says 255 does, and a Variant's True does.
- **`Case True To 255` holds 0 and 1,** where `Case Is >= bo` doesn't.
- Native code compares a Boolean True as -1 in these, which explains its column. P-code mixes -1 and 255.

## A number past the Date range is 13 from a Variant, and 6 from a typed variable

`3000000`, past the last day, 31/12/9999:

| Statement | VB6 |
|---|---|
| `d = v` and `CDate(v)`, a Variant holding it as a Double, a Currency, a Long, a Single or a Decimal | **13** |
| the same into a Date element, a Date field and a `ByVal` Date argument | **13** |
| `d = v + 0`; `CDate(v + 0)`; `CDate((v))` | **13** |
| `d = x` and `CDate(x)`, with `x` declared Double, Currency, Long or Single | 6 |
| `d = 3000000`; `d = 3000000#`; `CDate(3000000)`; `d = CDbl(v)` | 6 |

**This explains a row [left open in November](a-date-outside-the-date-range.md):** `d = v + 1` was 13, where `CDate(2958466#)` was 6. The
first comes from a Variant and the second doesn't.

**HexIDE (#8238).** Follows p-code on every row. It raised 6 for True into a Byte wherever it was, and refused the module for the Const.

**Not measured:** a Byte property of a control; a Variant compared with another Variant, one of them a Byte and the other True.
