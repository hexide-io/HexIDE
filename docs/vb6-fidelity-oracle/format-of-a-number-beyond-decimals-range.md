## Format of a number beyond Decimal's range (2026-10-26, #2118)

Measured with vb6.exe SP6, `/make`, native and p-code identical on every row, under en-GB.

### The rule

A fixed or standard mask writes the number out in full. VB6 rounds it to **15 significant digits** and then pads
with zeros to the decimal point, so a `Double`'s 16th and 17th digits are dropped, and so are the exact digits of its
binary value. `2 ^ 100` is exactly 1267650600228229401496703205376, but prints as `1267650600228230000000000000000`.
Grouping, signs and section choice behave as they do for any other number. Scientific notation appears only where the
mask asks for it, as before ([Verified findings](verified-findings.md), "Out-of-decimal-range magnitudes").

### Rows

| Expression | vb6.exe |
|---|---|
| `Format(1.23456789012345E+30, "0.00")` | `1234567890123450000000000000000.00` |
| `Format(-1E+30, "0.00")` | `-1000000000000000000000000000000.00` |
| `Format(1.23456789012345E+30, "#,##0")` | `1,234,567,890,123,450,000,000,000,000,000` |
| `Format(-1E+30, "#,##0")` | `-1,000,000,000,000,000,000,000,000,000,000` |
| `Format(1E+30, "#,##0")` | `1,000,000,000,000,000,000,000,000,000,000` |
| `Format(1.26765060022823E+30, "0")` | `1267650600228230000000000000000` |
| `Format(2# ^ 100, "0")` | `1267650600228230000000000000000` |
| `Format(1.2345678901234567E+30, "0")` | `1234567890123460000000000000000`: rounded at the 15th digit |
| `Format(1E+29, "0.00")` | `100000000000000000000000000000.00` |
| `Format(7.9E+28, "0")` | `79000000000000000000000000000` |
| `Format(1.5E+300, "0")` | `15` and 299 zeros: 301 digits |
| `Format(1.23456789012345E+30, "0.00E+00")` | `1.23E+30` |
| `Format$(1.23456789012345E+30, "0.00")` | `1234567890123450000000000000000.00`, as `Format` |
| `Format(1.23456789012345E+30, "Fixed")` | `1234567890123450000000000000000.00` |
| `Format(1.23456789012345E+30, "Standard")` | `1,234,567,890,123,450,000,000,000,000,000.00` |
| `Format(-1.23456789012345E+30, "#,##0.00;(#,##0.00)")` | `(1,234,567,890,123,450,000,000,000,000,000.00)` |

### What HexIDE did

The numeric engine is built on `decimal`, which can't hold these values, so HexIDE fell back to scientific notation
for every mask: `Format(1E+30, "0.00")` printed `1E+30`. That was recorded as a divergence in Verified findings.
#2118 replaces it with the rule above.

### Percent, currency, exponents and the three functions (2026-12-23, #8001, `/make`, native and p-code, SP6, and the IDE)

**The question.** The rows above are fixed and grouped masks. What about a percent, which multiplies first, a named format,
`FormatNumber` and its neighbours, and a number too small for Decimal? (hexide-docs, sitting 9. All three runs agreed. en-GB.)

| Call | Text |
|---|---|
| `Format(8E26, "0%")`; `Format(7.9E26, "0%")` | 8 and 28 zeros, `%`; 79 and 27 zeros, `%` |
| `Format(1E27, "0.00%")`, `Format(1E27, "Percent")` | 1 and 29 zeros, `.00%` |
| `Format(1E30, "0%")`; `Format(1E30, "Percent")` | 1 and 32 zeros, `%`; the same, `.00%` |
| `Format(1.23456789012345E30, "#,##0%")` | `123,456,789,012,345,000,000,000,000,000,000%` |
| `Format(1E30, "Currency")`, `FormatCurrency(1E30)` | `£1,000,000,000,000,000,000,000,000,000,000.00` |
| `Format(1E30, "#,##0,")` | `1,000,000,000,000,000,000,000,000,000` |
| `FormatNumber(1E30)`; `FormatNumber(1.5E300)` | grouped in full, `.00` |
| `FormatPercent(1E27)` | `100,000,000,000,000,000,000,000,000,000.00%` |
| `FormatPercent(1E30)` | `100,000,000,000,000,000,000,000,000,000,000.00%` |
| `Format(1E30)`, `Format(1E30, "General Number")` | `1E+30` |
| `Format(-1E30, "0;(0)")` | the digits in brackets |
| `Format("1E30", "0.00E+00")`; `Format("1000000000000000000000000000", "0%")`, Strings | `1.00E+30`; 1 and 29 zeros, `%` |
| `Format(-2.5E30, "0.0E-0")`; `Format(CSng(1E30), "0.00E+00")` | `-2.5E30`; `1.00E+30` |
| `Format(1E300, "0.00E+00")`; `Format(1E-300, "0.00E+00")` | `1.00E+300`; `1.00E-300` |
| `Format(1E-30, "0.00E+00")`; `Format(1.23456E-100, "Scientific")` | `1.00E-30`; `1.23E-100` |
| `Format(1.23456E-27, "0.00E+00")` | `1.23E-27` |
| `Format(1.23456789012345E-20, "0.00000000000000E+00")` | `1.23456789012345E-20` |
| `Format(1E-30, "0.00")`; `Format(1E-30, "0%")` | `0.00`; `0%` |

- **Nothing changes at Decimal's limit.** 7.9E28, 7.9228162514264E28 and 7.93E28 gave the same shapes with `"0.00E+00"`,
  `"Fixed"`, `"Currency"` and `FormatNumber`.
