## Format's masks for text, its brackets, and its exponents (2026-12-23, #8001, `/make`, native and p-code, SP6, and the IDE)

**The question.** What does each part of a mask do when it meets a value it wasn't written for: text under a number mask, a number
under a text mask, `[Red]`, an exponent with three places before the point? (Measured by hexide-docs, sitting 9. The rules below were
worked out by rdcore, from these rows. 479 calls. Native, p-code and F5 in the IDE agreed on every one. en-GB.)

**How far to trust the rules.** rdcore fitted them to the first three sets of rows, then predicted 100 random calls before they were
run. 98 were right, where the build before the fix had 40. The two misses, which the rules below now cover:

| Call | VB6 | Predicted | Why |
|---|---|---|---|
| `Format(True, "(E+:x")` | `(E+:x` | error 13 | the `:` makes it a date mask, and a Boolean under one is the day -1 or 0 |
| `Format(-5, ".e% E+")` | `-.e% E+4` | another text | a point alone is enough to make a mask scientific: no `0` or `#` is needed |

### Text masks: `@` and `&`

Count the `@` and `&` in the mask, and call that N.

- **N characters or fewer:** they fill the last places. An empty place in front prints a space for `@` and nothing for `&`. With `!`
  anywhere, they fill the first places instead.
- **More than N:** the first N fill the places, and the rest is written after the whole mask. With `!`, only the last N are used.
- **`<` or `>` anywhere** changes the case of all of the text. Both together change nothing.

| Call | Text |
|---|---|
| `Format("a", "x@@@y")`; `Format("a", "!@@@x")` | `x  ay`; `a  x` |
| `Format("ab", "(@@@) @@@")`; `Format("ab", "(&&&) &&&")` | `(   )  ab`; `() ab` |
| `Format("abcd", "@x@y")`; `Format("abcd", "!@x@y")` | **`axbycd`; `cxdy`** |
| `Format("555123456789", "(@@@) @@@-@@@@")`; with `!` in front | `(555) 123-456789`; `(512) 345-6789` |
| `Format("abc", "x<y")`; `Format("AbC", "<@>@")` | `xyabc`; `AbC` |
| `Format(-5, "@@@@")`; `Format(True, "@@@@@@")` | two spaces and `-5`; two spaces and `True` |

### Text under any other mask

- **Text that isn't a number, a date, a Boolean or a percentage comes back as it is:** `Format("abc", "Currency")`, `"0.00E+00"`, `"dd/mm"`,
  `"Yes/No"` and `"0;0;0;x"` all give `abc`. It's never an error. `FormatNumber("abc")` and `FormatDateTime("abc")` are 13.
- **Text that is one of those is read as it first:**

| Text | Under a number mask | With no mask |
|---|---|---|
| `"5%"` | 0.05: `Format("5%", "0.00")` is `0.05`, and `"0%"` gives `5%`. `CDbl("5%")` is 13 | `0.05` |
| `"12/31/1999"` | 36525 | `31/12/1999` |
| `"6:00"` | 0.25 | `06:00:00` |
| `"True"` | -1 | `True` |
| `"(5)"`; `"£5"`; `"&H10"`; `"1E3"`; `"1,234"` | -5; 5; 16; 1000; 1234 | the same |
| `"007"`; `"1.50"` | 7; 1.5 | `7`; `1.5` |
| `"$5"`; `"%5"` | not numbers in en-GB: unchanged | |

- **`"1 2"` is a date, the 1st of February this year.**
- **Text keeps every digit, large or small, where a Double keeps 15:** `Format("12345678901234567890", "0")` is `12345678901234567890`, and
  `Format("1E-30")` is `1E-30`. Text past a Double's range, `"1E400"`, comes back unchanged, and so does `"5%%"`.

### Brackets and `*`

- **`[…]` disappears with what's in it,** whatever that is: `Format(5, "[Red]0.00")`, `"[>5]0"`, `"[$-409]0.00"` and `"0[0]"`. A mask of nothing else
  is no mask: `Format(5, "[Red]")` is `5`. A `[` with no end takes the rest. `[h]:nn` loses the hours: `:00`.
- **`*` disappears with the character after it:** `Format(5, "$* 0.00")` is `$5.00`, and `Format(5, "*0")` is empty.
- **`_` is plain text,** and a `0` after it is still a place: `Format(5, "0_0")` is `0_5`.

### Exponent masks

Count the `0` and `#` before the point, and call that N.

- **The number is written with N digits before the point,** whatever text or commas the mask has, and the exponent follows from that.
- **With no place before the point,** N is 0. A point alone is enough to make a mask scientific.
- **A `%` or a scaling comma changes the number first,** even a `%` after the exponent.
- **When rounding adds a digit, the exponent goes up instead.**
- **A `#` after the point shows the digits the number is written with, zeros included.** 500 is written with three, and 5 with one. With more
  digits than places it's rounded, and loses its zeros.

| Call | Text |
|---|---|
| `Format(12345, "##0.0E+0")`; `Format(0.5, "##0E+0")` | **`123.5E+2`; `500E-3`** |
| `Format(12345, "0-0.0E+0")`; `Format(12345, "#,##0E+0")` | `1-2.3E+3`; `1,235E+1` |
| `Format(5, ".0E+0")` | `.5E+1` |
| `Format(5, "0%E+00")`; `Format(5, "0.00E+00%")` | `5%E+02`; `5.00E+02%` |
| `Format(9996, "##0E+0")` | `100E+2` |
| `Format(5, "0.##E+00")`; `Format(500, "0.##E+00")`; `Format(5000, "0.##E+00")` | **`5.E+00`; `5.00E+02`; `5.E+03`** |
| `Format(5, "0E+0 V")`; `Format(5, "0E+00.0")` | `5E+0 V`; `5E+00.0`: what follows the exponent is text |

### Masks with no place for the number, and masks that begin with a date code

- **A mask of text alone prints the text, with the number's sign:** `Format(5, "kg")` is `kg`, and `Format(-5, "kg")` `-kg`. With a second section it has no
  sign: `Format(-5, "kg;lb")` is `lb`.
- **A point is enough to hold a number:** `Format(5.7, ".")` is `6.`, and `Format(0.5, ".%")` `50.%`. A `%` alone isn't: `Format(5, "%")` is `%`.
- **`/` and `:` make a date mask** where they come before any place: `Format(5, "/0")` is `/0`.
- **A Boolean under a date mask is the day -1 or 0,** and under a number mask -1 or 0.
- **A named format has to match whole.** `Format(1234.5, "Fixed ")` is `Fixe18 `, with the day of the month. The case doesn't matter.

### Every row

The answer is in square brackets, so that spaces show. Two masks are written in two halves, `"[Red]" & "(0)"`, only because this
repository's link checker takes the whole one for a link.

```text
Format(1234, "kg")                                   [kg]
Format(5, "$$")                                      [$$]
Format(5, "%")                                       [%]
Format(5, "  ")                                      [  ]
Format(5, "-")                                       [-]
Format(-5, "Total")                                  [-Total]
Format(5, "Total")                                   [Total]
Format("abc", "Total")                               [abc]
Format("5", "Total")                                 [Total]
Format(#1/2/2003#, "Total")                          [Total]
Format(True, "Total")                                [-Total]
Format(5, "rope")                                    [rope]
Format(5, "x,x")                                     [x,x]
Format(5, "E+")                                      [E+]
Format(5, "e")                                       [e]
Format(5, "a.b")                                     [a5.b]
Format(5, """x""")                                   [x]
Format("abc", """x""")                               [abc]
Format(5, ":%")                                      [:%]
Format(5, ": kg")                                    [: kg]
Format(5, "-:#,##0")                                 [-:#,##0]
Format(5, "/")                                       [/]
Format(5, "/0")                                      [/0]
Format(5, "!")                                       []
Format("abc", "!")                                   []
Format("abc", "x!")                                  [x]
Format("abc", "!x")                                  [x]
Format(5, "!0.00")                                   [0.00]
Format(5, "!kg")                                     [kg]
Format("abc", "<")                                   [abc]
Format("ABC", "<x")                                  [xabc]
Format("ABC", "x<")                                  [xabc]
Format("abc", ">x@")                                 [xABC]
Format("abcd", "@x@")                                [axbcd]
Format("abcd", "x@@ @@ @@x")                         [x   ab cdx]
Format(5, "<0")                                      [05]
Format(5, "&0")                                      [50]
Format(5, "@@ 0")                                    [ 5 0]
Format(5, "@0@")                                     [ 05]
Format("abc", "@0@")                                 [a0bc]
Format(5, "@.00")                                    [5.00]
Format("abc", ";@")                                  [abc]
Format("abc", "@;x;y")                               [abc]
Format(5, "0;@")                                     [5]
Format(-5, "0;@")                                    [@]
Format(5, "d;m")                                     [4]
Format(-5, "d;m")                                    [25]
Format(0, "d;m")                                     [30]
Format(5, "d;0")                                     [4]
Format(5, "d.0")                                     [4.0]
Format(5.25, "hh:nn:00")                             [06:00:00]
Format(#1/2/2003#, "yyyy 0")                         [2003 0]
Format(#1/2/2003#, "dd/mm/yyyy;0")                   [02/01/2003]
Format(5, "0%E+00")                                  [5%E+02]
Format(5, "0.00E+00%")                               [5.00E+02%]
Format(5, "%0E+00")                                  [%5E+00]
Format(12345, "##0.0E+0")                            [123.5E+2]
Format(12345, "00.0E+00")                            [12.3E+03]
Format(0.00012345, "##0.0E+0")                       [123.5E-6]
Format(12345, "#,##0E+0")                            [1,235E+1]
Format(12345, "###E+0")                              [123E+2]
Format(12345, "0,E+00")                              [1E+01]
Format(5, "0E+0 V")                                  [5E+0 V]
Format(0.5, "0.0E+0 kg")                             [5.0E-1 kg]
Format(5, "0E+#")                                    [5E+0]
Format(12345678901#, "0E+#")                         [1E+10]
Format(5, "0E+00.0")                                 [5E+00.0]
Format(5, "0.0E+0E+0")                               [5.0E+0E+0]
Format(5, "0E+0,0")                                  [5E+00]
Format(0, "##0E+0")                                  [000E+0]
Format(0, "0.00E+00;x;zero")                         [zero]
Format(-12345, "0.0E+0;(0.0E+0)")                    [(1.2E+4)]
Format(5, ".0E+0")                                   [.5E+1]
Format(-1234, "0(,")                                 [-1(]
Format(12.345, "%#,##0")                             [%12]
Format(1.005, "0###0.")                              [00001.]
Format(1234.5, "#%#")                                [12345%0]
Format(True, "(#,")                                  [(]
Format(5, "0;-0;;""x""")                             [5]
Format(0, "0;-0;;""x""")                             [0]
Format(100, "#,;;""a""")                             [a]
Format(-5, "#:;")                                    [-5:]
Format(-400, "0,;(0,)")                              [0]
Format(-1600, "0,;(0,)")                             [(2)]
Format(-0.4, "#;(#)")                                []
Format(0, "#;(#)")                                   []
Format(0, "#;(#);")                                  []
Format(1234, "0;0;0;x;y")                            [1234]
Format(Null, "0;0;0;x;y")                            [x]
Format(-5, "0;""minus """)                           [minus ]
Format(-5, "0;0 ""below""")                          [5 below]
Format(5, "#,##0.00;[Red]-#,##0.00")                 [5.00]
Format(-5, "#,##0.00;[Red]-#,##0.00")                [-5.00]
Format(5, "[Blue]0")                                 [5]
Format(5, "0_0")                                     [0_5]
Format(5, "_0")                                      [_5]
Format(5, "*0")                                      []
Format(5, "0*")                                      [5]
Format(5, "0* ")                                     [5]
Format(5, "0'x'")                                    [5'x']
Format(5, "0\")                                      [5]
Format(5, "0""x")                                    [5x]
Format("1E3", "0.00E+00")                            [1.00E+03]
Format("5%", "0")                                    [0]
Format("$5", "0.00")                                 [$5]
Format("(5)", "0.00")                                [-5.00]
Format(" 12 ", "0.00")                               [12.00]
Format("12/31/1999", "0")                            [36525]
Format("True", "0")                                  [-1]
Format("True", "Yes/No")                             [Yes]
Format("abc", "Yes/No")                              [abc]
Format("abc", "Currency")                            [abc]
Format("abc", "dd/mm")                               [abc]
Format(True, "0.00")                                 [-1.00]
Format(True, "Currency")                             [-£1.00]
Format(True, "Percent")                              [-100.00%]
Format(#1/2/2003 6:00:00 PM#, "Currency")            [£37,623.75]
Format(#1/2/2003 6:00:00 PM#, "0.00")                [37623.75]
Format(#1/2/2003 6:00:00 PM#, "Yes/No")              [Yes]
Format(#1/2/2003 6:00:00 PM#, "#,##0.0;x")           [37,623.8]
Format(1234.5, "currency ")                          [18/05/1903 12:00:00urre018/05/1903 12:00:00138 ]
Format(1234.5, "Fixed;0")                            [Fixe18]
Format(-1234.5, "$#,##0.00;($#,##0.00)")             [($1,234.50)]
```

```text
Format("abcd", "@x@y")                               [axbycd]
Format("abcd", "!@@")                                [cd]
Format("abcd", "!@x@y")                              [cxdy]
Format("a", "!@@@x")                                 [a  x]
Format("a", "x@@@y")                                 [x  ay]
Format("555123456789", "(@@@) @@@-@@@@")             [(555) 123-456789]
Format("555123456789", "!(@@@) @@@-@@@@")            [(512) 345-6789]
Format("ab", "(@@@) @@@")                            [(   )  ab]
Format("ab", "(&&&) &&&")                            [() ab]
Format("ab", "!(&&&) &&&")                           [(ab) ]
Format("ab", "!(@@@) @@@")                           [(ab )    ]
Format("abc", "x<y")                                 [xyabc]
Format("abc", "<@@x")                                [abxc]
Format("abc", "x@")                                  [xabc]
Format("abc", "&x")                                  [axbc]
Format("abc", "@@x!")                                [bcx]
Format("abc", "@!@")                                 [bc]
Format("AbC", "<@>@")                                [AbC]
Format("AbC", "@<")                                  [abc]
Format("AbC", "<>")                                  [AbC]
Format("AbC", "><")                                  [AbC]
Format(-5, "@@@@")                                   [  -5]
Format(-5, "@x@")                                    [-x5]
Format(True, "@@@@@@")                               [  True]
Format(#1/2/2003#, "@@@")                            [02/01/2003]
Format("ab", "@@@ d")                                [ ab d]
Format("ab", "@ 0 #")                                [a 0 #b]
Format(5, "[Red]0.00")                               [5.00]
Format(5, "[x]0")                                    [5]
Format(5, "[0]0")                                    [5]
Format(5, "0[x]")                                    [5]
Format(5, "0[0]")                                    [5]
Format(5, "[]0")                                     [5]
Format(5, "[0")                                      []
Format(5, "0]")                                      [5]]
Format(5, "[Red]")                                   [5]
Format(5, "[>5]0")                                   [5]
Format(5, "[$-409]0.00")                             [5.00]
Format(5, "[#]")                                     [5]
Format(5, "[0.0]")                                   [5]
Format(5, "\[0\]")                                   [[5]]
Format(-5, "[Red]" & "(0)")                          [-(5)]
Format(-5, "0;[Red]" & "(0)")                        [(5)]
Format(#1/2/2003 6:00:00 PM#, "[h]:nn")              [:00]
Format(#1/2/2003 6:00:00 PM#, "[Red]dd/mm")          [02/01]
Format("abc", "[x]@")                                [abc]
Format("5%", "0.00")                                 [0.05]
Format("5%", "0%")                                   [5%]
Format("5%")                                         [0.05]
Format("5%", "Percent")                              [5.00%]
Format("5%", "Fixed")                                [0.05]
Format("%5", "0")                                    [%5]
Format("5 %", "0.00")                                [0.05]
Format("-5%", "0.00")                                [-0.05]
FormatNumber("5%")                                   [0.05]
FormatPercent("5%")                                  [5.00%]
CDbl("5%")                                           err 13
Format("12/31/1999", "0.00")                         [36525.00]
Format("12/31/1999", "Fixed")                        [36525.00]
Format("12/31/1999", "Currency")                     [£36,525.00]
Format("12/31/1999", "Yes/No")                       [Yes]
Format("6:00", "0.00")                               [0.25]
Format("True", "0.00")                               [-1.00]
Format("True", "Fixed")                              [-1.00]
Format("False", "Yes/No")                            [No]
Format("0", "Yes/No")                                [No]
Format("5", "True/False")                            [True]
Format("abc", "True/False")                          [abc]
Format("abc", "On/Off")                              [abc]
Format("Yes", "Yes/No")                              [Yes]
Format("abc", "Fixed")                               [abc]
Format("abc", "Standard")                            [abc]
Format("abc", "Percent")                             [abc]
Format("abc", "Scientific")                          [abc]
Format("abc", "General Number")                      [abc]
Format("abc", "General Date")                        [abc]
Format("abc", "Long Date")                           [abc]
Format("abc", "Short Time")                          [abc]
Format("abc", "hh:nn")                               [abc]
Format("5", "Long Date")                             [04 January 1900]
Format("5", "General Number")                        [5]
Format("1,234.50", "General Number")                 [1234.5]
Format("True", "General Number")                     [-1]
Format("True", "dd/mm")                              [29/12]
Format("5%", "dd/mm/yyyy")                           [30/12/1899]
FormatNumber("abc")                                  err 13
FormatNumber("12/31/1999")                           [36,525.00]
FormatNumber("True")                                 [-1.00]
FormatDateTime("abc")                                err 13
Format("£5", "0.00")                                 [5.00]
Format("£5", "Currency")                             [£5.00]
Format("(5)", "Currency")                            [-£5.00]
Format("1 2", "0")                                   [46054]
Format("&H10", "0")                                  [16]
Format("1D2", "0")                                   [100]
Format("abc", "0.00E+00")                            [abc]
Format("5", "kg")                                    [kg]
Format("-5", "kg")                                   [-kg]
Format("abc", "0;0;0;x")                             [abc]
Format(1234.5, " Currency")                          [ 18/05/1903 12:00:00urre018/05/1903 12:00:00138]
Format(1234.5, " Fixed")                             [ Fixe18]
Format(1234.5, "Fixed ")                             [Fixe18 ]
Format(1234.5, "YES/NO")                             [Yes]
Format(1234.5, "general number")                     [1234.5]
Format(-5, "kg")                                     [-kg]
Format(-5, "%")                                      [-%]
Format(-5, "  ")                                     [-  ]
Format(-5, """x""")                                  [-x]
Format(-5, "kg;lb")                                  [lb]
Format(-5, "kg;")                                    [-kg]
Format(-0.4, "kg")                                   [-kg]
Format(0, "kg")                                      [kg]
Format(0, "kg;lb;oz")                                [oz]
Format(5, ".")                                       [5.]
Format(5.7, ".")                                     [6.]
Format(-5, "x.")                                     [-x5.]
Format(0, ".")                                       [.]
Format(5, "./.")                                     [5./.]
Format(5, ",")                                       [,]
Format(1234, ",.")                                   [,1234.]
Format(0.5, ".%")                                    [50.%]
Format(0.5, "%.")                                    [%1.]
Format(5, "x/0")                                     [x/0]
Format(5, "\/0")                                     [/5]
Format(5, "0.0/0")                                   [5.0/0]
Format(5, "$/0")                                     [$/0]
Format(12345, "000.0E+00")                           [123.5E+02]
Format(0.5, "##0E+0")                                [500E-3]
Format(9996, "##0E+0")                               [100E+2]
Format(99999, "00E+0")                               [10E+4]
Format(12345, "0.0,E+0")                             [1.2E+4]
Format(12345, "0,0E+0")                              [12E+3]
Format(12345, "#.#E+0")                              [1.2E+4]
Format(12345, "#E+0")                                [1E+4]
Format(0, "#.#E+0")                                  [0.E+0]
Format(0, ".0E+0")                                   [.0E+0]
Format(12345, ".00E+00")                             [.12E+05]
Format(0.00005, ".00E+00")                           [.50E-04]
Format(-12345, "##0.0E+0")                           [-123.5E+2]
Format(12345, "##0.0##E-00")                         [123.45E02]
Format(12345, "0-0.0E+0")                            [1-2.3E+3]
Format(5, "0E+0 e")                                  [5E+0 e]
Format(5, "* 0")                                     [5]
Format(5, "$* 0.00")                                 [$5.00]
Format(5, "0*x0")                                    [05]
Format(5, "\*0")                                     [*5]
Format("ab", "*@@")                                  [ab]
Format(#1/2/2003#, "*dd")                            [2]
Format(#1/2/2003#, "d* m")                           [21]
```

```text
Format("007")                                        [7]
Format(" 12 ")                                       [12]
Format("1,234")                                      [1234]
Format("1.50")                                       [1.5]
Format("12/31/1999")                                 [31/12/1999]
Format("6:00")                                       [06:00:00]
Format("True")                                       [True]
Format("1E3")                                        [1000]
Format("&H10")                                       [16]
Format("(5)")                                        [-5]
Format("£5")                                         [5]
Format("1 2")                                        [01/02/2026]
Format("-0")                                         [0]
Format("abc")                                        [abc]
Format("5%", "")                                     [0.05]
Format("007", "")                                    [7]
Format("007", Empty)                                 [7]
Format("12/31/1999", "")                             [31/12/1999]
Format("007", "General Number")                      [7]
Format("5%", "General Number")                       [0.05]
Format("12/31/1999", "General Number")               [36525]
Format("6:00", "General Number")                     [0.25]
Format("(5)", "General Number")                      [-5]
Format("12/31/1999", "General Date")                 [31/12/1999]
Format("007", "General Date")                        [06/01/1900]
Format("True", "General Date")                       [29/12/1899]
Format("007", "[Red]")                               [7]
Format("abc", "[Red]")                               [abc]
Format(-5, "[Red]")                                  [-5]
Format(#1/2/2003#, "[Red]")                          [02/01/2003]
Format(5, "0.##E+00")                                [5.E+00]
Format(50, "0.##E+00")                               [5.0E+01]
Format(500, "0.##E+00")                              [5.00E+02]
Format(5000, "0.##E+00")                             [5.E+03]
Format(120, "0.##E+00")                              [1.20E+02]
Format(1200, "0.###E+0")                             [1.200E+3]
Format(12000, "0.######E+0")                         [1.2000E+4]
Format(0.5, "0.##E+00")                              [5.E-01]
Format(0.05, "0.##E+00")                             [5.E-02]
Format(1.5, "0.##E+00")                              [1.5E+00]
Format(15.5, "0.####E+00")                           [1.55E+01]
Format(100.5, "0.####E+00")                          [1.005E+02]
Format(0, "0.##E+00")                                [0.E+00]
Format(0, "0.0##E+0")                                [0.0E+0]
Format(1E10, "0.##E+00")                             [1.E+10]
Format(1E20, "0.##E+00")                             [1.E+20]
Format(1.2E20, "0.####E+00")                         [1.2E+20]
Format(999.5, "0.##E+00")                            [1.E+03]
Format(9999, "0.##E+00")                             [1.E+04]
Format(CCur(5), "0.##E+00")                          [5.E+00]
Format(CCur(500), "0.##E+00")                        [5.00E+02]
Format(CDec("500"), "0.##E+00")                      [5.00E+02]
Format(CSng(500), "0.##E+00")                        [5.00E+02]
Format("500", "0.##E+00")                            [5.00E+02]
Format(500, "#.##E+00")                              [5.00E+02]
Format(500, "##0.##E+0")                             [500.E+0]
Format(500, "##.##E+0")                              [50.0E+1]
Format(5, "##0.##E+0")                               [500.E-2]
Format(12345, "##0.0##E-00")                         [123.45E02]
Format(12345, "##0.####E-00")                        [123.45E02]
Format(500, "0.00%E+0")                              [5.00%E+4]
Format(5000, "0,.##E+0")                             [5.E+0]
Format(#1/2/2003#, "dd @")                           [02 @]
Format("abc", "d@")                                  [abc]
Format(5, "d@")                                      [4@]
Format(#1/2/2003#, "dd!mmm")                         [02!Jan]
Format(#1/2/2003#, "dd<mmm")                         [02<Jan]
Format("abc", "x.@")                                 [abc]
Format("abc", "@.d")                                 [a.dbc]
Format(5, "x!0")                                     [x0]
```

The random sample, predicted before it was run:

```text
Format("True", "#,###.##")                           [-1.]
Format("1,234.5", "0000 0000")                       [0000 1235]
Format(1E10, "!&&&&")                                [0000]
Format("True", "0.###")                              [-1.]
Format(#1/2/2003#, "@@ 0")                           [02 0/01/2003]
Format(#1/2/2003#, "ddd 0")                          [Thu 0]
Format("5", "yyyy 0")                                [1900 0]
Format("True", "nn:ss")                              [00:00]
Format("True", "$0.00")                              [-$1.00]
Format(-1234, "0_0")                                 [-123_4]
Format(" 12 ", "00:00")                              [00:12]
Format(0.05, "d;m")                                  [30]
Format(-2.5, "0 0")                                  [-0 3]
Format(12.345, "yyyy 0")                             [1900 0]
Format(0.05, "0|0")                                  [0|0]
Format("1,234.5", "(000) 000-0000")                  [(000) 000-1235]
Format(2.5, " Fixed ")                               [ Fixe1 ]
Format(CCur(1234.5678), "yyyy 0")                    [1903 0]
Format(#2/29/2004 1:02:03 PM#, "0^0")                [3804^7]
Format("1E3", "0\%")                                 [1000%]
Format(" 12 ", "0 metres")                           [12 metres]
Format("12/31/1999", "\x0")                          [x36525]
Format(0.001, """x""@")                              [x0.001]
Format(-0.5, "(000) 000-0000")                       [-(000) 000-0001]
Format(-2.5, "0 e")                                  [-3 ]
Format(123456789.125, "@;""none""")                  [123456789.125]
Format("Hello World", "yyyy")                        [Hello World]
Format(12, ".00")                                    [12.00]
Format(CSng(0.1), "0 e")                             [0 ]
Format(-0.001, "#,###.##")                           [.]
Format(0.5, " Fixed ")                               [ Fixe30 ]
Format(True, """x""@")                               [xTrue]
Format(#2/29/2004 1:02:03 PM#, "0|0")                [3804|7]
Format(#1/2/2003#, "0^0")                            [3762^3]
Format(1, "yyyy 0")                                  [1899 0]
Format(1234.5678, "!00e)0:")                         [00e)0:]
Format(123456789.125, """a""#e##0")                  [a123456e789]
Format(100, """a""# 000 kg")                         [a 100 kg]
Format(1234567, "000#,##0\d)#)")                     [01,234,56d)7)]
Format(-1234, "!x")                                  [x]
Format(1E10, "#£00##0$#!")                           [10000£00000$0!]
Format(-5, ".e% E+")                                 [-.e% E+4]
Format(-12.345, "\dkg(-&")                           [dkg(--12.345]
Format(0.001, "!00\d(00:")                           [00d(00:]
Format(0.1, "£xxE-\d%(")                             [£xxE-d%(]
Format(-0.5, "%0,")                                  [%0]
Format(999.995, ":#&#(")                             [:#&#(]
Format(-12.345, "000!0")                             [-001!2]
Format(1.005, "+;""a"";:")                           [+]
Format(1.5E-7, ")%E+:")                              [)%E+:]
Format(100, ":.&;:,/")                               [:.&]
Format(-1234.5678, ":#,##0#,##0E-")                  [:#,##0#,##0E-]
Format(999.995, "$/)E+ e#,##0")                      [$/)E+ e#,##0]
Format(False, "0000e")                               [0000]
Format(True, "(E+:x")                                [(E+:x]
Format(1, " 0E-&")                                   [ 1E0&]
Format(CSng(0.1), " +kge")                           [ +kge]
Format(CDec("1234.5678"), "+##£00 #")                [+1£23 5]
Format(CLng(70000), "-.:x/.")                        [-70000.:x/.]
Format(-12.345, "- &")                               [- -12.345]
Format(0.001, "Fixed")                               [0.00]
Format(0.001, "0.00""p""")                           [0.00p]
Format(12.345, "0.0##")                              [12.345]
Format(0.001, "\d d")                                [d 30]
Format(123456789.125, """x""0")                      [x123456789]
Format("1E3", "Currency")                            [£1,000.00]
Format(#2/29/2004 1:02:03 PM#, "AMPM")               [PM]
Format(1, "0.0")                                     [1.0]
Format(CDate(37623.5), "0.00%")                      [3762350.00%]
Format(0.05, "#.0")                                  [.1]
Format(99.5, "0 @")                                  [100 @]
Format(CDate(37623.5), "h:nn AM/PM")                 [12:00 PM]
Format(#12/31/1999 11:59:58 PM#, "#")                [36526]
Format(CDate(37623.5), "hh:nn")                      [12:00]
Format("5", "nn")                                    [00]
Format(12.345, "h")                                  [8]
Format(CCur(-0.5), "!@@@@@@")                        [-0.5  ]
Format(1.5E-7, "dddd, d mmmm yyyy")                  [Saturday, 30 December 1899]
Format(-12.345, "#.0")                               [-12.3]
Format(#6:30:00 AM#, "£0")                           [£0]
Format(1, "0<")                                      [1<]
Format(-1234.5678, ";0")                             [1235]
Format(-2.5, "mmm-yy")                               [Dec-99]
Format("5", "0.00e+00")                              [5.00e+00]
Format("1,234.5", "&&&")                             [1,234.5]
Format(0, "($00\d (/")                               [($00d (/]
Format(-0.5, "0x")                                   [-1x]
Format(100, """a""#0;x!0")                           [a100]
Format(12.345, "x),##0$-)")                          [x),12$-)]
Format(1.5E-7, "-%$#,##0")                           [-%$0]
Format(0.1, ";-;0")                                  []
Format(5, "0,x£")                                    [0x£]
Format(99.5, ",#0/""a""$")                           [,100/a$]
Format(0.05, ":)00\d")                               [:)00d]
Format(1234.5678, "-#")                              [-1235]
Format(-2.5, ";;#,##0e,")                            []
Format(100, "/\d&:;/##0")                            [/d&:]
Format(CSng(1234.567), "##0##0")                     [1235]
Format(-5, "0E+#")                                   [-5E+0]
Format(12, "kg#!")                                   [kg12!]
```

Strings with very small numbers or many digits, and `e-` in a section:

```text
Format("1E-30")                                      [1E-30]
Format("1E-30", "0.00E+00")                          [1.00E-30]
Format("1D-30", "0.00E+00")                          [1.00E-30]
Format("1.5E-29", "0.00E+00")                        [1.50E-29]
Format("1.23456789E-25", "0.00000E+00")              [1.23457E-25]
Format("0.000000000000000000000000000001", "0.00E+00") [1.00E-30]
Format("0.000000000000000000000000000001")           [1E-30]
Format("1E-5")                                       [0.00001]
Format("0.00001")                                    [0.00001]
Format("1E30")                                       [1E+30]
Format("1E15")                                       [1000000000000000]
Format("12345678901234567890", "0")                  [12345678901234567890]
Format("12345678901234567890")                       [12345678901234567890]
Format("1234567890123456")                           [1234567890123456]
Format("0.12345678901234567890", "0.00000000000000000000") [0.12345678901234567890]
Format("0.12345678901234567890")                     [0.1234567890123456789]
Format("12345678901234567890", "General Number")     [12345678901234567890]
FormatNumber("12345678901234567890")                 [12,345,678,901,234,567,890.00]
Format("5%%", "0.00")                                [5%%]
Format("5%%")                                        [5%%]
Format("%", "0.00")                                  [%]
Format("1E400")                                      [1E400]
Format("1E400", "0")                                 [1E400]
Format(0, "0;(0);e+")                                [e+0]
Format(0, "0;(0);e-x")                               [e0x]
Format(0, "0;(0);E-00")                              [E00]
Format(0, "0;(0);xE-")                               [xE0]
Format(0, "0;(0);e--")                               [e0-]
Format(-5, "0;e-")                                   [e2]
Format(-5, "0;xE-0")                                 [xE2]
Format(5, "E-00")                                    [E-05]
Format(5, "xE-0")                                    [xE-5]
Format(5, "xE-")                                     [xE-]
Format(5, "E-;0")                                    [E-]
Format(1E300, "Scientific")                          [1.00E+300]
Format(1E30, "0.00E+00")                             [1.00E+30]
Format(1.23456789012345E+30, "0.00E+00")             [1.23E+30]
```

**In HexIDE,** #8001 follows all but six of the 1,029 `Format` rows rdcore has as tests, all from this sitting: two that read today's year, and four with `e-` in a third or fourth section
(reported by rdcore, 2026-12-23).
