## `Input #`: dates between `#`s, and numbers with a type character (2026-12-28, #9140, `/make`, native and p-code, SP6)

**The question.** `Write #` writes a date as `#1998-01-02#`. What does `Input #` make of the other ways to write one, and of `3#` or `&HFFFF&`?

**The probe.** 380 texts, each alone on a line, read into a Variant with `Input #1, v`. 292 of them were also read into a Boolean, Date, Long, Integer, Byte, Single, Double, Currency and String. **The native build gave the same in every row.** A second run asked the dates and numbers under English, German, French and Japanese regional settings: no difference.

### Dates

**What stands between the `#`s is read as a date literal in the code is:** month first, a month's name, AM or PM. What isn't a date is the String as written, with its `#`s.

| In the file | VB6 |
|---|---|
| `#1/2/98#`, `#1998-1-2#`, `#1-2-1998#`, `#1998/01/02#`, `#1 2 1998#`, `#2-Jan-1998#`, `#1998-Jan-02#`, `# 1998-01-02 #` | 2 January 1998 |
| `#Jan 5 1998#`, `#5 Jan 1998#`, `#5 January 1998#` | 5 January 1998 |
| `#13/1/1998#`, `#1/13/1998#` | 13 January 1998 |
| `#1/2/29#`, `#1/2/49#`, `#1/2/50#`, `#0099-01-01#` | the years 2029, 2049, 1950, 1999 |
| `#1/2#`, `#Jan 5#` | this year |
| `#1998-01#`, `#1/1998#` | 1 January 1998 |
| `#5:30#`, `#5 PM#`, `#5PM#`, `#12 AM#`, `#13:30 PM#`, `#1.5#` | 05:30, 17:00, 17:00, 00:00, 13:30, 01:05 |
| `#1/2/1998 5:30 PM#`, `#5:30 PM 1/2/1998#`, `#1998-01-02 1:2:3#` | date and time |
| `#13:14:15.5#`, `#24:00:00#`, `#1.2.1998#`, `#1998-01-02T13:14:15#`, `#1998#`, `#19980102#`, `#1#`, `#0#`, `#-1#`, `#2/30/1998#`, `#13/13/1998#`, `#Jan#`, `#Monday 5 January 1998#`, `##`, `###`, `#`, `#1998-01-02`, `#1998-01-02#x` | the String as written |

### Words between `#`s

`#TRUE#`, `#FALSE#` and `#NULL#` count in capitals only: `#true#`, `#Null#`, `#TRUE#x` and `#TRUE #` are the String as written. `#ERROR 5#` is an Error 5: capitals, one blank, a whole number, `#`. Up to a Long is taken, `#ERROR -1#` too. `#error 5#`, `#ERROR#`, `#ERROR 5.5#`, two blanks, `#ERROR 5x#` and `#ERROR 3000000000#` are the String.

**A Boolean or a Date** takes `#TRUE#` and `#FALSE#`, or a date. Every other field that begins with `#` is error 13, also what a Variant takes as a String: `#abc#`, `#TRUE`, `##`, `#ERROR 5#`. A number variable gets 0.

### Numbers

**A type character** stands right behind the number: `%`, `&`, `!`, `#` or `@`, after an exponent too. What follows it doesn't count: `5#5`, `1.5#x` and `1#INF` are the Doubles 5, 1.5 and 1. `5$` has none, nor has `5.5.5#` or `1e3.5#`, where the number ends before the second point.

| In the file | Variant | Long | Single | Double | Currency |
|---|---|---|---|---|---|
| `3#`, `1e3#`, `5.#` | Double | 3, 1000, 5 | the number | the number | the number |
| `3!`, `1e3!` | Single | 3, 1000 | | | |
| `7&`, `5.0&`, `1e3&`, `-2147483648&` | Long | the number | | | |
| `4%`, `1.0%`, `10e-1%`, `-32768%` | Integer | 4, 1, 1, -32768 | | | |
| `1.5@`, `1.10000@`, `1e3@` | Currency | 2, 1, 1000 | | | |
| **Not whole, with `%` or `&`:** `3.7%`, `15e-1&`, `.5%`, and `0.0%`, `0.0&` | the String | 13 | 13 | 13 | 13 |
| **More than four places, with `@`:** `1.23456@`, `0.99999@`, `922337203685477.58071@` | the String | 13 | 13 | 13 | 13 |
| **Too large for that type:** `40000%`, `-32769%`, `99999999999&`, `922337203685477.5808@`, `1e400#` | the String | 6 | 6 | 6 | 6 |
| `1e39!`, `3.5e38!` | the String | 6 | 6 | **1E+39, 3.5E+38** | 6 |
| `16777217!` | Single 1.677722E+07 | 16777216 | 1.677722E+07 | **16777217** | 16777216 |
| `1e-46!` | Single 0 | 0 | 0 | **1E-46** | 0 |

- **A Double reads the number itself** and passes over the `!`. Every other type gets the Single.
- Then the variable's own limits count, as they do for any value: `300%` into a Byte is 6.
- A String keeps the text as written, `3#`.

### A Boolean and a Date

**A Boolean and a Date take a number with a type character, and one with `&`,** where a plain number is error 6. True or False; the day with that number, and 6 beyond a Date's range:

| In the file | Boolean | Date |
|---|---|---|
| `3#`, `4%`, `7&` | True | 2, 3 and 6 January 1900 |
| `0#`, `0%`, `1e-50!` | False | the zero date |
| `1.5@` | True | 31 December 1899, 12:00 |
| `&H1F`, `&HFFFF` | True | 30 January 1900, 29 December 1899 |
| `3.7%` | 13 | 13 |
| `40000%` | 6 | 6 |
| `1234567890123456#`, `922337203685477.5807@`, `&H80000000` | True | 6 |
| `3`, `1.5`, `1e3`, `1e3.5#`, `5$` | 6 | 6 |

### Numbers with `&`

| In the file | Variant |
|---|---|
| `&H1F&`, `&HFFFF&`, `&H8000&`, `&HFFFFFFFF&` | Long 31, 65535, 32768, -1 |
| `&H1F!`, `&H1F#`, `&H1F@` | Single, Double, Currency 31 |
| `&H8000%`, `&HFFFF%` | Integer -32768, -1 |
| `&H12345%`, `&HFFFFF%` | the String; 6 for the typed ones |
| `&17`, `&7`, `&177777`, `&200000`, `&1F` | octal without the `O`: Integer 15, 7, -1, Long 65536, Integer 1 |
| `&8`, `&O8`, `&H`, `&HG` | the String, and 0 for a number |

### Where a field ends

290 more rows: 68 lines, the first field read into a Variant, Boolean, Date, String, Long or Double, then two Variants. `5` and `x` are what the next `Input #1, v` gives.

**A field that begins with `#` ends at the comma or at the line's end, whatever stands in it:** another `#`, a blank, a tab, a quotation mark. Blanks at its end are cut off, a tab isn't.

| In the file | Variant or String | Boolean | Date | Long or Double |
|---|---|---|---|---|
| `#TRUE#x,5` | `#TRUE#x`, then 5 | 13, then 5 | 13, then 5 | 0, then 5 |
| `#TRUE# x,5` | `#TRUE# x`, then 5 | 13, then 5 | 13, then 5 | 0, then **`x`** |
| `#TRUE# ,5` | True (a String: `#TRUE#`), then 5 | True, then 5 | 13, then 5 | 0, then 5 |
| `#1998-01-02# 7,5` | `#1998-01-02# 7`, then 5 | 13, then 5 | 13, then 5 | 0, then **7** |
| `###,5`, `#a#b#c,5`, `#TRUE#"x",5` | as written, then 5 | 13, then 5 | 13, then 5 | 0, then 5 |
| `#abc def,5` | `#abc def`, then 5 | 13, then 5 | 13, then 5 | 0, then **`def`** |
| `#abc "d,e",5` | `#abc "d`, then `e"` | 13, then `e"` | 13, then `e"` | 0, then **`d,e`** |
| **`#Jan 2, 1998#,5`** | `#Jan 2`, then 1998 | 13, then 1998 | 13, then 1998 | 0, then 2 |

- **A comma ends it between the two `#`s too,** so a date with a comma in it is two fields.
- **A number variable gets 0 and stops at the first blank or tab** as well as at the comma. Blanks and then a comma are one end.
- After an error 13 the reading goes on behind the field.

**A field that begins otherwise:**

| In the file | Variant | Boolean, Date | Long |
|---|---|---|---|
| `a b,5`, `TRUE x,5` | the whole text, then 5 | **False or the zero date, then `b` or `x`** | 0, then `b` or `x` |
| `5 x,5` | **5, then `x`** | 6, then `x` | 5, then `x` |
| `5# 7,6`, `&H1F x,5` | the number, then what follows the blank | the same | the same |
| `abc #TRUE#,5` | the whole text, then 5 | False, then True | 0, then True |
| `"a" x,5` | `a`, then `x` | False, then `x` | 0, then `x` |
| `"a"x,5` | `a`, then `x` | False, then **5** | 0, then **5** |
