## A String in arithmetic (2026-10-14, #1047, #770)

What does VB6 do with a String operand to `+ - * / \ Mod ^` and unary minus? Before this, HexIDE raised Type
mismatch for every one, so `Text1.Text * 2` stopped the run. These runs were made:
- 76 cells, run as native code, as p-code and in the IDE (`/runexit`), under the guest's en-GB locale and again under
  de-DE, the locale switched with `Set-Culture` and restored afterwards;
- then 135 cells of result type, native and p-code.

**Native code, p-code and the IDE agree on every cell, in both locales.**

**A numeric String is read as a number, by CDbl's own reader.** Each of 22 edge strings was run as `s * 1` and as
`CDbl(s)`. The two agreed every time:

| String | en-GB | de-DE |
|---|---|---|
| `"1e3"`, `"1D3"` | 1000 | 1000 |
| `" 6 "`, `"+6"` | 6 | 6 |
| `"-6"`, `"6-"`, `"(6)"` | -6 | -6 |
| `"&H10"`, `"&O10"`, `"&HFFFF"` | 16, 8, 65535 | the same |
| `"1,000"` | 1000 | **1** |
| `"6,5"` | **65** | 6.5 |
| `"6.5"` | 6.5 | **65** |
| `"6.5e1"` | 65 | **650** |
| `"abc"`, `""`, `"  "`, `"True"`, `"0x10"`, `"$6"` | Err 13 | Err 13 |
| `"1e400"` | Err 6 | Err 6 |

The locale's thousands separator is skipped wherever it falls, and its decimal separator is the point. So under de-DE
`"1.5" * 2` is 30. `"£6"` was meant to be measured and wasn't: the harness read the probe as UTF-8 where it had been
written as Latin-1, so the cell ran as `"?6"`.

**The String takes a Double's place in the result table.** Against each partner, both ways round:

| partner | `+`, `-` | `*` | `/` | `\`, `Mod` | `^` |
|---|---|---|---|---|---|
| Byte, Integer, Long, Single, Double, Boolean | Double | Double | Double | Long | Double |
| Currency | **Currency** | Double | Double | Long | Double |
| Decimal | Decimal | Decimal | **Decimal** | Long | Double |
| Date | **Date** | Double | Double | Long | Double |

That is the table a Double operand gets, Currency's dominance under `+` and `-` included. `i = "6" * 2` stores Integer 12.

**`+` concatenates a String beside a String or beside Empty, and adds otherwise:**
- `"6" + "2"` is the String `"62"`, and so is the same pair held in two Variants;
- `"6" + Empty` and `Empty + "6"` are the String `"6"`;
- `"6" + 2`, `2 + "6"`, a Variant 6 + `"2"`, and a Variant `"6"` + a Variant 2 are all Double 8;
- `"6" + True` is Double 5, and `"6" + Null` is Null.

`"6" - Empty` is Double 6, and `"6" * Empty` is Double 0.

**Resisted explanation: a Boolean divided by a String.** `True \ "6"` is the Boolean **True**, and `True Mod "6"` is the
Boolean **False**, where `"6" \ True` is the Long -6 and `True / "6"` the Double -0.166666666666667. With a Boolean
on the left, `\` and `Mod` behave as if the String were read as a Boolean: -1 \ -1 is 1, and -1 Mod -1 is 0.
That fits both cells, but it is a fit to two cells, not a rule that has been tested.

### HexIDE

Since #1047, every arithmetic operator reads a String operand through `ToNum`, the reader `CDbl`, a store into a number
and a property assignment already share. It reads it as a Double, and the existing result table does the rest. `ToNum`
itself now reads:
- the locale's thousands separator, which also fixes #770, where `Label1.Left = "1,5"` raised 13 and VB6 stores 15;
- a trailing sign;
- parentheses;
- a `D` exponent.

`+` gives back the String when the other operand is Empty. `True \ "6"` and `True Mod "6"` are refused as not
implemented, because read as a Double they would be a Long 0, a wrong value. Pinned in `StringOperandArithmeticTests`,
each cell under a stated culture. The `"0" / "0"` cell left out of #234 is pinned now as well: Err 6.

What it still does not do:
- **`"6" * CCur(2)` and `"6" / CDec(2)`** come out as Currency and Double, where VB6 gives Double and Decimal. HexIDE gets
  the same two pairs wrong for any Double operand, which is #230.
- **A String compared to a number** is #211.

## Text with a currency symbol (2026-12-23, #8231)

What does VB6 read as a number when the text has a currency symbol? Every run was
native code and p-code on SP6, and the two agreed on every row. The symbol was made by `Chr$(163)` or taken from `FormatCurrency`,
never typed into the source.

**Text with the settings' own symbol is a number everywhere.** With `t = "£5.25"` under en-GB, every conversion, a store into every
scalar type, every arithmetic and logical operator, a comparison, and `Abs`, `Int`, `Round`, `Sqr`, `Hex$`, `Left$`'s length and
`DateSerial`'s month all read 5.25, and `IsNumeric(t)` is True. Only `Val` gives 0. `IsDate("£5")` is False, but `CDate("£5")` is
04/01/1900, five days in.

**What may stand round the number.** All 7,465 arrangements of up to five of: the symbol, `+`, `-`, `(`, `)`, a space, and one `5`.
VB6 reads 287 of them as 5 and 234 as -5, and raises 13 for the rest. One rule gives them all:

- one sign, before or after, **or** a pair of brackets, never both: `"-(5)"` and `"(-5)"` are 13;
- the symbol at most once before the number, and **any number of times after it**: `"5££"` and `"£5£"` are 5, `"££5"` is 13;
- spaces anywhere round it, inside the brackets too.

`CCur`, `CDbl`, a store and `IsNumeric` agreed on every one. The symbol can't stand inside the number (`"1£5"`, `"5£E2"`) or by a
hexadecimal one (`"£&HFF"`), and `"£1E400"` is 6, with `IsNumeric` False.

**The settings hold two pairs of separators, one for numbers and one for money, and VB6 reads either pair, with a symbol or without
one.** The guest's settings were switched with `Set-Culture` and put back. `S` is the settings' own symbol. fr-CH writes 1,5 but
1.50 CHF, and de-AT puts a no-break space in 1 234,5 but a point in 1.234,50:

| `CDbl` of | en-US, `$` | de-DE, `€` | fr-CH, `CHF` | de-AT, `€` |
|---|---|---|---|---|
| `"S12.50"` | 12.5 | 1250 | 12,5 | 1250 |
| `"S12,50"` | 1250 | 12,5 | 12,5 | 12,5 |
| `"12.50S"` | 12.5 | 1250 | 12,5 | 1250 |
| `"12,50S"` | 1250 | 12,5 | 12,5 | 12,5 |
| `"12,50 S"` | 1250 | 12,5 | 12,5 | 12,5 |
| `"12.50 S"` | 12.5 | 1250 | 12,5 | 1250 |
| `"-S12.50"` | -12.5 | -1250 | -12,5 | -1250 |
| `"-S12,50"` | -1250 | -12,5 | -12,5 | -12,5 |
| `"S1.5"` | 1.5 | 15 | 1,5 | 15 |
| `"S1,5"` | 15 | 1,5 | 1,5 | 1,5 |
| `"1,5S"` | 15 | 1,5 | 1,5 | 1,5 |
| `"1.5S"` | 1.5 | 15 | 1,5 | 15 |
| `"S1,234.50"` | 1234.5 | 1,2345 | Err 13 | 1,2345 |
| `"S1.234,50"` | 1.2345 | 1234,5 | Err 13 | 1234,5 |
| `"1.234,50 S"` | 1.2345 | 1234,5 | Err 13 | 1234,5 |
| `"1,234.50 S"` | 1234.5 | 1,2345 | Err 13 | 1,2345 |
| `"S1'234.50"` | Err 13 | Err 13 | Err 13 | Err 13 |
| `"S1'234,50"` | Err 13 | Err 13 | Err 13 | Err 13 |
| `"S1 234,50"` | Err 13 | Err 13 | 1234,5 | 1234,5 |
| `"1.5"` | 1.5 | 15 | 1,5 | 15 |
| `"1,5"` | 15 | 1,5 | 1,5 | 1,5 |
| `"1.234,5"` | 1.2345 | 1234,5 | Err 13 | 1234,5 |
| `"1,234.5"` | 1234.5 | 1,2345 | Err 13 | 1,2345 |
| `"1'234.5"` | Err 13 | Err 13 | Err 13 | Err 13 |
| `"S5"` | 5 | 5 | 5 | 5 |
| `"5S"` | 5 | 5 | 5 | 5 |
| `"5 S"` | 5 | 5 | 5 | 5 |
| `"(S5)"` | -5 | -5 | -5 | -5 |
| `"S5SS"` | 5 | 5 | 5 | 5 |
| `"SS5"` | Err 13 | Err 13 | Err 13 | Err 13 |
| `"$5"` | 5 | Err 13 | Err 13 | Err 13 |
| `"$12.50"` | 12.5 | Err 13 | Err 13 | Err 13 |
| `"12.50$"` | 12.5 | Err 13 | Err 13 | Err 13 |
| `"E5"` | Err 13 | Err 13 | Err 13 | Err 13 |
| `"5 E"` | Err 13 | Err 13 | Err 13 | Err 13 |
| `"D5"` | Err 13 | Err 13 | Err 13 | Err 13 |
| `"CHF5"` | Err 13 | Err 13 | 5 | Err 13 |
| `"CHF 12.50"` | Err 13 | Err 13 | 12,5 | Err 13 |
| `"EUR 5"` | Err 13 | Err 13 | Err 13 | Err 13 |
| `"5 EUR"` | Err 13 | Err 13 | Err 13 | Err 13 |

So `"1.5"` is 1.5 under fr-CH and 15 under de-AT, though neither writes a number that way. An ordinary space is read as the no-break one
is. `CDbl(FormatCurrency(1234.5))` came back as 1234.5 under all four.

**Where the two pairs contradict each other, the number's meaning wins,** even beside a symbol. The same Windows was given separators one by
one, written here as a number and as money. `{tab}` is a tab:

| `CDbl` of | 1,234.5 and £1,234.5 | 1.234,5 and £1,234.5 | 1,234.5 and £1.234,5 | 1 234,5 and £1,234.5 | 1 234,5 and £1 234,5 |
|---|---|---|---|---|---|
| `"1.5"` | 1.5 | 15 | 1.5 | 1,5 | Err 13 |
| `"1,5"` | 15 | 1,5 | 15 | 1,5 | 1,5 |
| `"1,234"` | 1234 | 1,234 | 1234 | 1,234 | 1,234 |
| `"1.234"` | 1.234 | 1234 | 1.234 | 1,234 | Err 13 |
| `"1,234.50"` | 1234.5 | 1,2345 | 1234.5 | Err 13 | Err 13 |
| `"1.234,50"` | 1.2345 | 1234,5 | 1.2345 | Err 13 | Err 13 |
| `"S1,234"` | 1234 | 1,234 | 1234 | 1,234 | 1,234 |
| `"S1,234.50"` | 1234.5 | 1,2345 | 1234.5 | Err 13 | Err 13 |
| `"S1.234,50"` | 1.2345 | 1234,5 | 1.2345 | Err 13 | Err 13 |
| `"1.5,5"` | 1.55 | 15,5 | 1.55 | Err 13 | Err 13 |
| `"1 234"` | Err 13 | Err 13 | Err 13 | 1234 | 1234 |
| `"1{tab}234"` | Err 13 | Err 13 | Err 13 | Err 13 | Err 13 |
| `"5 ,"` | Err 13 | Err 13 | Err 13 | 5 | 5 |
| `"5,-"` | -5 | -5 | -5 | -5 | -5 |
| `"5-,"` | Err 13 | Err 13 | Err 13 | Err 13 | Err 13 |
| `"(5),"` | Err 13 | Err 13 | Err 13 | Err 13 | Err 13 |
| `"1.5 ,"` | Err 13 | Err 13 | Err 13 | Err 13 | Err 13 |
| `"5S,"` | Err 13 | Err 13 | Err 13 | Err 13 | Err 13 |
| `"1,,2"` | 12 | Err 13 | 12 | Err 13 | Err 13 |
| `"5E1,"` | Err 13 | Err 13 | Err 13 | Err 13 | Err 13 |

So under the second, `"£1,234"` is 1.234, though that's how the settings write a thousand pounds. A thousands separator may stand
anywhere after the first digit, or straight after the last one, but not after a space, a sign, a bracket, a symbol or an exponent.
Between digits a space is read where the separator is a no-break one; a tab or a line break never is.

**The symbol is read in either case, and before an exponent's letter.** With the symbol `AED`, `"aed5"` is 5 and `"AED5D1"` 50. With the symbol
`E`, `"E5"`, `"5E"` and `"E5E"` are 5, `"5E1E"` is 50, and `"D5"` is 13.

**Text is read up to its first NUL,** as a number, a date or a Boolean, and by `Format`: `"5" & Chr$(0) & "-"` is 5, and
`"1/2/2003" & Chr$(0)` a date. 28 texts, each through eleven expressions. So a fixed-length String that's part filled reads as what was put in
it. A NUL first, or inside what has to be complete, is 13: `"(5" & Chr$(0) & ")"`.

**`Format` and `FormatNumber` read text as a Decimal, up to its 28 places:** `Format$("0.4" & String$(27, "9"), "0")` is `0`, with a symbol
or without. One place more, and it's `1`.

**Overturned:** an earlier probe had `CDate("£5")` as 13. Its `£` had reached VB6 as `?`.
