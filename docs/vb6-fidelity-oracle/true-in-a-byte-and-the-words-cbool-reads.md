# True in a Byte, and the words CBool reads (2026-12-24, #8383, `/make`, native and p-code, SP6)

Found by measuring late-bound arguments for #8370, where a Boolean handed to a Byte ran and HexIDE raised 6. `bt` is a Boolean that
holds True, `vt` a Variant that does, `by` a Byte. Two probes, 469 lines between them. **Native code and p-code agree** except in
the `Select Case` table. [Another run, a day earlier](true-in-a-byte-and-a-number-past-the-date-range.md), asked about True in a Byte too,
and the two agree on every row they share.

**The obvious guess was error 6,** since True is -1 and a Byte takes 0 to 255. **It's 255.** HexIDE had the guess until #8238.

| | VB6 |
|---|---|
| `CByte(True)`, `CByte(bt)`, `CByte(vt)`, `CByte(CVar(bt))` | 255, a Byte |
| `by = True`, `by = bt`, `by = vt`, `by = (i < 0)` where that's True, `by = IIf(bt, True, False)` | 255 |
| into a `Type`'s field, a fixed or dynamic array's element, a class's Public field or its `Property Let`, early or late bound | 255 |
| handed to `ByVal a As Byte`, to `a As Byte` as `True` or `(bt)`, or returned by a `Function … As Byte` | 255 |
| `Const K As Byte = True`, and `Optional ByVal a As Byte = True` left out | 255 |
| `ChrB(bt)` | one byte, 255 |
| `String$(2, bt)` | two of character 255 |
| `Hex(CByte(bt))`, `CInt(CByte(bt))`, `CByte(bt) + 1` | `FF`, 255, 256 |
| any of these with False | 0 |

**An arithmetic result is a number by then:** `by = bt + 0` is error 6. `by = Not bt` is 0, `by = bt And 1` is 1, and `by = Abs(bt)`
and `by = -bt` are 1.

**Beside a Byte, in an operator:** with `by` 255, `by = bt` and `by = vt` are True. With `by` 254, `by < bt` is True. With `by` 5,
`by + bt` is 4, `by * bt` -5, `by And bt` 5, `by Xor bt` -6 and `by Eqv bt` 5, all Integers. `bt ^ by` with `by` 2 is 1.

**Every other type takes True as -1:** Integer, Long, Single, Double, Currency, a Date (29 December 1899) and `CDec`.

**`For`, with a Byte counter,** takes True as 255 for its start, its limit and its step. Under `On Error Resume Next`:

| | Err | times round | `by` after |
|---|---|---|---|
| `For by = bt To 255`, `= True`, `= vt` | 6, from going past 255 | 1 | 255 |
| `For by = 250 To True` | 6, from the same | 6 | 255 |
| `For by = 0 To bt`, `To vt`, left after nine times round | 0 | 9 | 8 |
| `For by = 0 To 5 Step bt` | 0 | 1 | 255 |
| `For by = 5 To 0 Step bt` | 0 | 0 | 5 |
| `For by = False To 2` | 0 | 3 | 3 |

**`Select Case by`,** which of four values each Case matches. No error in any of them:

| p-code | 0 | 1 | 254 | 255 | native code |
|---|---|---|---|---|---|
| `Case True` | – | – | – | – | the same |
| `Case bt` | – | – | – | – | the same |
| `Case vt` | – | – | – | yes | the same |
| `Case False` | yes | – | – | – | the same |
| `Case bf` | yes | – | – | – | the same |
| `Case vf` | yes | – | – | – | the same |
| `Case True To 255` | yes | yes | yes | yes | the same |
| `Case 0 To True` | yes | yes | yes | yes | none |
| `Case bt To 255` | yes | yes | yes | yes | the same |
| `Case Is = True` | – | – | – | – | the same |
| `Case Is = bt` | – | – | – | – | the same |
| `Case Is < True` | yes | yes | yes | – | none |
| `Case Is > True` | – | – | – | – | all four |
| `Case Is > bt` | – | – | – | – | all four |
| `Case Is <> True` | yes | yes | yes | yes | the same |
| `Case Is <> bt` | yes | yes | yes | yes | the same |
| `Case Is <> vt` | yes | yes | yes | – | the same |
| `Case Is >= True` | – | – | – | yes | all four |
| `Case Is <= True` | yes | yes | yes | yes | none |
| `Case Is >= bt` | – | – | – | yes | all four |
| `Case Is <= bt` | yes | yes | yes | yes | none |
| `Case Is < bt` | yes | yes | yes | – | none |
| `Case Is < vt` | yes | yes | yes | – | the same |
| `Case Is > vt` | – | – | – | – | the same |
| `Case Is >= vt` | – | – | – | yes | the same |
| `Case Is <= vt` | yes | yes | yes | yes | the same |
| `Case vt To 255` | – | – | – | yes | the same |
| `Case 0 To vt` | yes | yes | yes | yes | the same |
| `Case 0 To bt` | yes | yes | yes | yes | none |
| `Case True To True` | – | – | – | – | the same |
| `Case bt To bt` | – | – | – | – | the same |
| `Case False To True` | – | – | – | – | the same |
| `Case (by = by)` | – | – | – | – | the same |
| `Case i > 0` | yes | – | – | – | the same |

In p-code a typed True, a literal, a variable or a comparison, is 255 to `Is <`, `<=`, `>` and `>=`. It equals no Byte at all, so
`Case True` never matches, though `by = True` is True for 255. As the low bound of a `To` it's below everything. As the high bound
it's 255, unless the low bound is a Boolean too. A Variant's True is 255 throughout. That describes the table. I'd not defend it as a
rule.

**A range with a Boolean in it,** 132 of them in p-code on 2026-12-26, with the bounds `True`, `bt`, `(by = by)`, `False`, `bf`, `vt`, `vf`, a Long 5,
0, 1, 255, -1, a Variant holding a Byte and `CByte(True)`. Two typed Booleans, constant or not, are the numbers -1 and 0:

| Range | Bytes it holds, of 0, 1, 254 and 255 |
|---|---|
| `False To True`, `True To True` | none |
| `True To False`, `False To False` | 0 |
| `False To vt`, `True To vt` | all |
| `False To vf`, `True To vf` | 0 |
| `True To 1`, `True To` a Long 5 | 0 and 1 |
| `0 To True`, `vf To True` | all |
| `1 To True`; `255 To True`, `vt To True` | 1, 254 and 255; 255 |
| `vt To False`, `1 To False` | none |
| -1 as either bound | error 6 |

[All 132](../../IDE/HexIDE.Runtime.Tests/TestData/BooleanRanges/rows.txt) are a test's data.

**`Select Case bt`** matches `Case 255`, `-1`, `1`, `by` and `2 To 255`, and not `0`. With False it matches only `0`.

**`CBool` of a String,** and the same into a Boolean variable:

| Text | |
|---|---|
| `True`, `true`, `TRUE`, `False`, in any case | the Boolean |
| `#TRUE#`, `#FALSE#`, in capitals | the Boolean |
| `#true#`, `#True`, ` #TRUE#`, `#1#` | 13 |
| ` True`, `True `, ` True `, `True` and a tab | 13 |
| `T`, `Yes`, empty | 13 |
| ` 1 `, `0.4`, `&H1` | True |

`If "#TRUE#" Then` runs its Then. `If " True " Then` is 13, and `Not "#TRUE#"` is 13. `"True"`, `"False"` and `"#TRUE#"` into any
number type are 13.

**`CDate(Empty)` and `CVDate(Empty)`** are 0, a Date: midnight on 30 December 1899.

**`Input #` from a file `Write #` made with True** left a Byte at 0, with no error.

**In HexIDE** (#8238, #8383): all of it, `Select Case` as in p-code. Until 2026-12-26 `Case False To True` held every Byte here.
