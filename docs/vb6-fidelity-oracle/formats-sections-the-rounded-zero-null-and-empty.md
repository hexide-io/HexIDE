## Format's sections: the rounded zero, an empty section, and Null and Empty (2026-12-23, #8001, `/make`, native and p-code, SP6, and the IDE)

**The question.** Which section does a number take when it rounds to zero, what does a section left empty print, and what do
`Null`, `Empty` and `""` give? Microsoft's page for `Format` answers the second. HexIDE raised 13 for `Format(Empty, "0.00")`.
(hexide-docs, sitting 9, for rdcore. 546 calls. Native, p-code and F5 in the IDE agreed on every one. en-GB.)

### The section goes by the rounded text, not the value

| Call | Text |
|---|---|
| `Format(0.001, "0.00;-0.00;zero")`, and `0.004`, `-0.001`, `1.5E-29` | **`zero`** |
| `Format(0.005, "0.00;-0.00;zero")` | `0.01` |
| `Format(0.00001, "0%;;zero")`, `Format(400, "0,;;zero")`, `Format(0.4, "#;;zero")` | `zero` |
| `Format(-0.4, "0;(0);zero")`; `Format(-0.5, "0;(0);zero")` | `zero`; `(1)` |
| `Format(-400, "0,;(0,);zero")`; `Format(-600, "0,;(0,);zero")` | `zero`; `(1)` |
| `Format(-1E-29, "0.00;(0.00);zero")` | `zero` |
| `Format(1E-29, "0.000E+00;;zero")` | `1.000E-29`: an exponent mask never rounds to zero |
| `Format(0.004, """a""0.00""b"";;zero")`, `Format(-0.004, "$0.00;;zero")` | `zero` |

**A negative number that rounds to zero loses its sign,** and doesn't use the second section:

| Call | Text |
|---|---|
| `Format(-0.001, …)` with `"0.00"`, `"0.00;(0.00)"`, `"#,##0.00"`, `"Fixed"` or `"Standard"` | `0.00` |
| `Format(-0.4, "0")`, `Format(-0.4, "0;(0)")`; `Format(-0.4, "#")` | `0`; empty |
| `Format(-0.001, "#.##")` | `.` |
| `Format(-0.001, "Currency")`, `FormatCurrency(-0.001)` | `£0.00` |
| `Format(-0.00001, "0.00%")`, `"Percent"`, `FormatPercent(-0.00001)` | `0.00%` |
| `Format(-0.001, "0.00%")` | `-0.10%` |
| `FormatNumber(-0.001)`, and with `vbTrue` for the brackets; `FormatNumber(-0.4, 0)` | `0.00`; `0` |
| `Format(-0.001, "-0.00")` | `-0.00`: that minus is the mask's |
| `Format(-0.001, "0.0E+00")` | `-1.0E-03` |

Currency, Decimal, Single and the String `"-0.001"` gave the same as Double.

### A section left empty

| Call | Text |
|---|---|
| `Format(-5, …)` with `"0.00;;zero"`, `"0.00;"` or `"0.00;;"` | `-5.00` |
| `Format(-5, "$#,##0;;zero")` | `-$5`, the minus before the whole of it |
| `Format(0, "0.00;;")`, `Format(0, "0.00;(0.00);")`, `Format(0.001, "0.00;;")` | `0.00` |
| `Format(5, ";0.00")`, `Format(0, ";0.00")` | empty |
| `Format(-5, ";0.00")` | `5.00` |
| `Format(5, ";;zero")`, `Format(-5, ";;zero")`; `Format(0, ";;zero")` | empty; `zero` |
| `Format(5, ";")`, `Format(5, ";;;")` | empty |

**An empty second or third section uses the first one's mask. An empty first section prints nothing,** and the others fall back
to that.

### Null, Empty and an empty String

**None of them is ever an error.** Each gives an empty string with no mask, with `""`, and with every mask below but the last
two rows':

| Mask | `Null` | `Empty` | `""` |
|---|---|---|---|
| `0.00`, `0;(0);zero`; `0` | empty; not run | empty | not run; empty |
| `@`, `@@@`, `!@@@`, `&`, `>` | empty | empty | empty (`@@@`, `&` only) |
| `yyyy`, `General Date`, `Short Date` | empty | empty | empty (the first two only) |
| `Fixed`, `Standard`, `Scientific`, `Yes/No`, `On/Off`, `True/False`, `General Number` | empty | empty | empty (`Fixed`, `Yes/No` only) |
| `@;none` | `none` | `none` | `none` |
| `0;(0);zero;none` | **`non`** | **`non`** | empty |

- `vbNullString` with `@;none` is `none`. `Format("abc", "@;none")` is `abc`, and `Format("a", "@@@;none")` two spaces and `a`.
- `Format("abc", "0;(0);zero;none")` is `abc`.
- `Format$(Null, "0;;;none")` is `non`, so `Format$` is no stricter.

### What a third or fourth section does to a word

**`non` is no slip: a section loses an `e` that ends it.** Each word below was the third section, given 0, and the fourth, given
Null. The two gave the same text but for the last row.

| Section | Text |
|---|---|
| `Nothing`, `Null`, `N/A`, `empty`, `nil`, `Exceed`, `None.`, `e1`, `xEy`, `one e two`, `zero`, `am/pm`, `e+0`, `E+00`, `%` | as written |
| `none`; `date`; `n0ne` | `non`; `dat`; `n0n` |
| `ee`; `Ee` | `e`; `E` |
| `0 e` | `0` and a space |
| `""none""`; `non\e` | `none` |
| `a,b` | `ab` |
| `e-`; `nonE-0` | **`e0`; `nonE0`** |
| `0.00`; `#` | `0.00`; empty |
| `e`, `E` | empty for Null; **`0`** for 0 |

So letters that mean something in a mask of their own, `n`, `d`, `m`, `e`, print as themselves there: `Format(5, "none")` is
`0o0e`, with the minutes twice. A trailing `e`, a comma and `e-` still count as mask characters. That a lone `e` in the third
section gives `0` fits it ending up empty, and falling back to the first, `0`. That's inferred.

### Words in a mask: which character decides

**The first code character decides whether it's a number mask or a date mask.**

**A digit placeholder first: a number mask, and letters print as themselves.** With 5, `0 metres`, `0 euros`, `0 items`, `0 pieces`, `0 degrees`,
`0 kg`, `0 days`, `0 hrs`, `0 seconds`, `0 min`, `0 m`, `0 hours`, `0 each`, `0 yards`, `0 am`, `0 per day`, `0 Years`, `0 Weeks`, `0 Quarter`, `0 cents`, `0 GBP` and
`0 'q'` each gave 5 and the rest as written. `Format(1234, "#,##0 pieces")` is `1,234 pieces`. **An `e` is where it goes wrong:**

| Mask | 5 | 40000 |
|---|---|---|
| `0 mile`; `0 people`; `0 % done` | **`5 mil`; `5 peopl`; `500 % don`** | the same way |
| `0 e`, `0 E`, `0e`, `0.00e`, `#e` | the `e` is gone | the same |
| `0e1`; `0 e0` | `5e1`; `0 e5` | `40000e1`; `4000 e0` |
| `0 e+`; `0e+`; `0 e+ x`; `0 E+0 e` | `5 e+0`; `5e+0`; `5 e+0 x`; `5 E+0 e` | `4 e+4`; `4e+4`; `4 e+4 x`; `4 E+4 e` |
| `0 e-` | `5 e0` | `4 e4` |

So **an `e` is an exponent only with `+` or `-` straight after it, is dropped when it ends the section, and prints otherwise.** `0:00` is `0:05`, and
`0/10` is `0/15`: after a placeholder, a separator is plain.

**A date letter first: a date mask, and `0` prints as `0`.**

| Mask | 5 | 40000 |
|---|---|---|
| `Page 0`, `Level 0`, `EUR 0.00`, `Total 0`, `x0`, `R$0`, `kr 0`, `(0)` | the word and the number | the same |
| `Total #,##0.00` | `Total 5.00` | `Total 40,000.00` |
| **`Total: 0`** | **`Total: 0`** | `Total: 0`: the colon separates times |
| `No. 0`; `Rs. 0.00`; `Hello 0` | `0o. 0`; `R0. 0.00`; `0ello 0` | the same |
| `Qty 0`; `Item 0`; `Day 0`; `Sum 0` | `1t4 0`; `Ite1 0`; `4a4 0`; `0u1 0` | `3t187 0`; `Ite7 0`; `6a187 0`; `0u7 0` |
| `USD 0.00`; `DM 0.00`; `Amount: 0.00` | `U04 0.00`; `41 0.00`; `A1ou0t: 0.00` | `U06 0.00`; `67 0.00`; `A7ou0t: 0.00` |
| `Count 0`; `Record 0` | `04/01/1900ou0t 0`; `Re04/01/1900or4 0` | with `06/07/2009` |

- **One letter before a `0`:** `c`, `d`, `h`, `m`, `n`, `q`, `s`, `w` and `y` are date codes, and `a`, `b`, `e`, `g`, `o`, `p`, `t`, `x` and `z` are plain.
- **The first section decides for them all:** `Format(-5, "0;Day 0")` is `Day 5`, and `Format(5, "Day 0;0;0")` is `4a4 0`.
- **Signs and zero:** `Format(-5, "Page 0")` is `-Page 5`, `Format(-5, "0 up;0 degrees below")` is `5 degrees below`, and `Format(0, "0;0;no change")` is **`no chang`**.
- **A Date is its number under a number mask:** `Format(#1/2/2003#, "0 metres")` is `37623 metres`.
- `Format(5, "[0]")` is `5`, without the brackets, and `Format(5, "*0*")` is empty.

### Text between the digits

**VB6 fills the placeholders from the point outward, and leaves the text where it stands.** What doesn't fit goes in the first one.

| Call | Text |
|---|---|
| `Format(5551234567#, "(000) 000-0000")`, or with `#`s; the String too | `(555) 123-4567` |
| `Format(1234567, "(000) 000-0000")`; `"(###) ###-####"` | `(000) 123-4567`; **`() 123-4567`** |
| `Format(-5551234567#, "(000) 000-0000")` | `-(555) 123-4567` |
| `Format(123456789, "000-00-0000")`; `Format(20240131, "0000-00-00")` | `123-45-6789`; `2024-01-31` |
| `Format(20240131, "0000/00/00")`, `"0000 00 00"`; `Format(123456, "00:00:00")`, `"00/00/00"` | `2024/01/31`, `2024 01 31`; `12:34:56`, `12/34/56` |
| `Format(5, "##-##")`; `Format(5, "0-#")`; `Format(5, "0##")` | `-5`; `0-5`; `005` |
| `Format(12, "#-#-#-#")`; `Format(0, "#-#-#-#")`; `Format(12, "0-0-0-0")` | `--1-2`; `---`; `0-0-1-2` |
| `Format(12345, "0-0-0-0")` | `12-3-4-5` |
| `Format(1234567, "#,##0-00")`; `Format(1234567, "0-00,0")`; `Format(1234567, "0,0-0")` | `1,234,5-67`; `1,234,-567`; `1,234,56-7` |
| `Format(0.1234, "0.00 00")`; `Format(5.5, "0.0-0")`; `Format(1234.5, "00-00.0-0")` | `0.12 34`; `5.5-0`; `12-34.5-0` |
| `Format(5, "0 0")`; `Format(55, "0 0")`; `Format(5, "0 #")` | `0 5`; `5 5`; `0 5` |

- **A digit from 1 to 9 is text:** `"1-0"` gives `1-5`, `"1 0"` `1 5`, `"0.5"` `5.5` and `"123"` `123`.
- **The minus goes before the whole mask:** `Format(-5, "-0")` is `--5`, `"+0"` `-+5`, `"0-"` `-5-`, `"(0)"` `-(5)` and `"$0"` `-$5`.
- **After a placeholder, `@`, `&`, `<`, `>`, `!` and `_` are text.** `Format(5, "!0")` is `0`. `(@@@) @@@-@@@@` gives `(555) 123-4567`, for the number and the String.

### Which point, comma and percent count

| Call | Text |
|---|---|
| `Format(0.5, ".00")`; `Format(5.5, ".00")`; `Format(0.5, "$.00")` | `.50`; `5.50`; `$.50` |
| **`Format(5, "Approx. 0")`** | **`Approx5. 0`**: the first point in the mask is the decimal point |
| `Format(5, "0.0.0")`; `Format(5.25, "0.0.0")`; `Format(5, "0.0 .0")`; `Format(5, "..0")`; `Format(5, "0..")` | `5.0.0`; `5.2.5`; `5.0 .0`; `5..0`; `5..` |
| `Format(1234567, "#,##0,.0")`; `"0,.00"`; `"0,"`; `"0,,"`; `"#,"` | `1,234.6`; `1234.57`; `1235`; `1`; `1235` |
| `Format(1234567890, "0,,.0")` | `1234.6` |
| **`Format(5, "0 a,b")`; `Format(5, "0,b")`; `Format(1234567, "0 b,")`** | **`0 ab`; `0b`; `1235 b`**: with no point in the mask, a comma after the last placeholder divides by 1000, however far after. After a point it doesn't: `#,##0.0,` in [Verified findings](verified-findings.md) |
| `Format(5, "Ex, 0")`; `Format(1234567, ",0")`; `Format(5, "a,0")` | `Ex, 5`; `,1234567`; `a,5`: before the first, it's text |
| `Format(1234567, "##,##,##0")`, `"0,0"`, `"#,#"`; `"000,000,000"` | `1,234,567`; `001,234,567` |
| `Format(5, "0""%""")`, `Format(5, "0\%")` | `5%` |
| **`Format(5, "0%%")`**; `Format(0.05, "0%-0%")` | **`50000%%`**; `50%-0%`: each percent multiplies by 100 |
| `Format(5, "%0")`; `Format(5, "0 % 0")` | `%5`; `50 % 0`: before the first placeholder, it's text |

### A Decimal's and a Currency's digits

The 15-digit rounding in [Format of a number beyond Decimal's range](format-of-a-number-beyond-decimals-range.md) is a Double's alone.

| Value | Mask | Text |
|---|---|---|
| `CDec("0.1234567890123456789012")`, and minus it | 22 places | all 22 digits; with a minus |
| the same | `0.00%` | `12.35%` |
| `CDec("1234567890123456789012345")` | `0`, or none | `1234567890123456789012345` |
| the same | `0%`; `#,##0.00`; `0.00E+00` | `123456789012345678901234500%`; `1,234,567,890,123,456,789,012,345.00`; `1.23E+24` |
| `CDec("12345678901234567.89")` | `0.00` | `12345678901234567.89` |
| `CCur("922337203685477.5807")` | `0.0000`; `#,##0.00` | `922337203685477.5807`; `922,337,203,685,477.58` |

### The point on its own

| Call | Text |
|---|---|
| `Format(5, …)` with `"#.##"`, `"0.##"`, `"#,##0.##"`, `"0."` or `"0.##;(0.##)"` | `5.` |
| `Format(0, "#.##")`; `Format(0.5, "#.##")`; `Format(5.5, "0.##")` | `.`; `.5`; `5.5` |
| `Format(5, "0.#%")`; `Format(-5, "#.##")`; `Format(5, "$0.##")`; `Format(5, "0.##"" kg""")` | `500.%`; `-5.`; `$5.`; `5. kg` |
| `Format(500, "0.##E+00")` | `5.00E+02`: after the point, `#` pads like `0` in an exponent mask |

**Also:** `Round(-0.001, 2)` is Double 0, and `Str$` of it is ` 0`, so it isn't a negative zero that shows.

**Later the same day,** in [Format's masks for text, brackets and exponents](formats-masks-for-text-brackets-and-exponents.md): a date mask ignores its later
sections, `Format(-5, "d;m")` being `25`, and a fifth section is never used.

**Not measured:** a locale other than en-GB.

**In HexIDE,** #8001 follows these rows but for `e-` and `nonE-0` in a third or fourth section (reported by its author, rdcore, 2026-12-23).
