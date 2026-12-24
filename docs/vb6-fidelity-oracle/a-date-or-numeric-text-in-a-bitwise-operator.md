## A Date, or numeric text, as an operand of `And`, `Or`, `Xor` or `Not` (2026-11-30, #5914, SP6)

**The obvious guess, and what it misses.** [Bitwise And / Or / Xor / Not](bitwise-and--or--xor--not--the-result-type-ladder.md)
measured whole-number, floating, Currency, Boolean and Empty operands. A Date or a String operand wasn't measured, and
HexIDE refuses both unless the text is a plain integer. The guess would be "Type mismatch", since neither is a number. VB6
converts both, as it converts a Double.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-30.
- **The probe:** one module whose `Sub Main` assigns each expression to a Variant under `On Error Resume Next`, and
  writes its `VarType` and value, or its error number, to a file.
- **The builds:** native code (`CompilationType=0`) and p-code (`CompilationType=-1`), each run as an EXE. Every row was
  the same both ways.

| Expression | Value | `VarType` |
|---|---|---|
| `CDate(2) And 3` | 2 | 3 (Long) |
| `CDate(2) Or 1`, `CDate(2) Xor 1` | 3 | 3 |
| `Not CDate(2)` | -3 | 3 |
| `CDate(2.5) And 3` | 2: the serial 2.5 rounds to 2 | 3 |
| `CDate(3.5) Or 0` | 4: 3.5 rounds to 4 | 3 |
| `CDate(0.75) And 1` | 1 | 3 |
| `#1/1/1900# And 1` | 0: the serial is 2 | 3 |
| `CDate(-1) And 1` | 1 | 3 |
| `"2.5" And 3` | 2 | 3 |
| `"3.5" Or 0` | 4 | 3 |
| `Not "2.5"` | -3 | 3 |
| `"1e1" And 15` | 10 | 3 |
| `" 4 " And 7` | 4 | 3 |
| `"&H10" Or 1` | 17 | 3 |

So a Date is its serial, and numeric text, exponent, spaces and `&H` included, is its number. Each then rounds half to
even to a Long, as a Double operand does, and the result is a Long.

**Beside Null,** the same conversion comes first, then the Null rule of the bitwise page's Null sections:

| Expression | Value | `VarType` |
|---|---|---|
| `CDate(0.75) And Null` | Null: 0.75 rounds to 1 | 1 |
| `CDate(0.4) And Null` | 0 | 3 (Long) |
| `CDate(1.5) Or Null` | 2 | 3 |
| `CDate(0.25) Or Null` | Null | 1 |
| `"2.5" And Null` | Null | 1 |
| `"0.4" And Null` | 0 | 3 |
| `"1.5" Or Null`, `"1e1" Or Null` | 2, 10 | 3 |
| `"0.4" Or Null` | Null | 1 |
| `"2.5" Xor Null` | Null | 1 |
| `"" And Null` | **error 13** | |

**HexIDE, at `d711d787f`,** with these operators unchanged on later main: every row in the first table raises error 13 except `" 4 " And 7`, which is
already 4. That was run in HexIDE's interpreter.

**`Eqv`, `Imp`, and the edges of the conversion** (the same day, build and method, one later probe):

| Expression | Value | `VarType` |
|---|---|---|
| `CDate(2.5) Eqv 3` | -2: 2.5 rounds to 2 | 3 (Long) |
| `CDate(2) Imp 1` | -3 | 3 |
| `CDate(3.5) Imp 0` | -5: 3.5 rounds to 4 | 3 |
| `"2.5" Eqv 3` | -2 | 3 |
| `"1e1" Imp 0` | -11 | 3 |
| `"&H10" Eqv 16` | -1 | 3 |
| `CDate(2.5) Imp Null` | -3 | 3 |
| `Null Imp "2.5"` | 2 | 3 |
| `"2147483647.4" And 1` | 1 | 3 |
| `"-2.5" And -1` | -2 | 3 |
| `"1,5" And 7` | 7: the comma is read as a thousands separator, so the text is 15, under the VM's regional settings, which weren't recorded | 3 |
| `CDate("12/31/9999 23:59:59") And 1` | 0: the serial rounds up to 2958466 | 3 |
| `CByte(3) And CDate(2)` | 2 | 3 |
| `CInt(3) Or "4"` | 7 | 3 |
| `"3000000000" And 1` | **error 6**, Overflow, not 13 | |
| `"$3" And 7` | error 13 | the settings weren't noted, and [the settings' own symbol makes a number](a-string-in-arithmetic.md#text-with-a-currency-symbol-2026-12-23-8231) (#8231) |
| `"True" And 7` | error 13 | |
| `"12/31/1999" And 7` | error 13 | |

So `Eqv` and `Imp` convert as the other three do. Text that names a number outside Long's range overflows rather than
mismatching. Text holding another currency's sign, `True` or a date isn't converted.

**Not measured:** text holding a Currency or Date literal in other forms; a Double operand outside Long's range.
