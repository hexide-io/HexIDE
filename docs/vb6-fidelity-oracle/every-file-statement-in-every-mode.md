## Every file statement in every mode, and what a file number, a record and a width take (2026-12-28, #2554, `/make`, native and p-code, SP6)

**The question.** Which statements does each mode allow, `Width #` on a Random file among them? And what do they do with a text, a fraction, Null, a Boolean or an object where a number is wanted?

**The probe.** 26 statements in eight modes on a file of 11 bytes (`12,ab`, a line break, `34`, a line break), then twelve statements with 19 values, each written in place and held in a Variant: 628 rows. **The native build gave the same in every row, and so did the Variant.**

### The rules that the tables show

- **`Width #`, `Seek #`, `Lock #` and `Reset` work in every mode,** `Width #` on a Random and a Binary file too.
- **`Unlock #1` without a `Lock` before it is error 70** in every mode.
- **A file opened `Binary Access Write`** gives error 75 to `Get` and error 52 to `Input #`. `Input$(1, 1)` gives a character that isn't in the file, without an error. **`Line Input #` never returns.**
- **`FileAttr(1, 2)` is error 5,** as 3 is.
- **Fractions are rounded to even:** 2.5 is 2. **A text with a number in it is taken, any other is 13.** Null is 94, `CVErr` and an array 13, Nothing 91. An object gives its default member.
- **0, Empty, True and -1 as a record or a place are 63.** As a file number they're 52, but `Close 0` does nothing. As a width, 0 is allowed and -1 is 5.
- **70000 as a file number is 6,** and `Width #1, 70000` 6 as well. `Seek #1, 70000` and `Put #1, 70000, i` go there: the file has 70,001 bytes after it.

### Every statement in every mode

| Statement | Output | Append | Input | Binary | Random | Binary Access Read | Binary Access Write | Random Access Read |
|---|---|---|---|---|---|---|---|---|
| `Print #1, "a"` | done | done | error 54 | error 54 | error 54 | error 54 | error 54 | error 54 |
| `Write #1, "a"` | done | done | error 54 | error 54 | error 54 | error 54 | error 54 | error 54 |
| `Put #1, , i` | error 54 | error 54 | error 54 | done | done | error 75 | done | error 75 |
| `Get #1, , i: r = i` | error 54 | error 54 | error 54 | 12849 | 12849 | 12849 | error 75 | 12849 |
| `Input #1, s: r = s` | error 54 | error 54 | "12" | "12" | error 54 | "12" | error 52 | error 54 |
| `Line Input #1, s: r = s` | error 54 | error 54 | "12,ab" | "12,ab" | error 54 | "12,ab" | **hangs** | error 54 |
| `Width #1, 40` | done | done | done | done | done | done | done | done |
| `Seek #1, 2` | done | done | done | done | done | done | done | done |
| `r = Seek(1)` | 1 | 1 | 1 | 1 | 1 | 1 | 1 | 1 |
| `r = Loc(1)` | 0 | 0 | 1 | 0 | 0 | 0 | 0 | 0 |
| `r = LOF(1)` | 0 | 11 | 11 | 11 | 11 | 11 | 11 | 11 |
| `r = EOF(1)` | True | True | False | False | False | False | False | False |
| `r = Input$(1, 1)` | error 54 | error 54 | "1" | "1" | error 54 | "1" | "K" | error 54 |
| `r = Input(1, #1)` | error 54 | error 54 | "1" | "1" | error 54 | "1" | "K" | error 54 |
| `r = InputB(1, #1)` | error 54 | error 54 | "" | "" | error 54 | "" | "" | error 54 |
| `Lock #1` | done | done | done | done | done | done | done | done |
| `Unlock #1` | error 70 | error 70 | error 70 | error 70 | error 70 | error 70 | error 70 | error 70 |
| `Lock #1, 1: Unlock #1, 1` | done | done | done | done | done | done | done | done |
| `r = FileAttr(1, 1)` | 2 | 8 | 1 | 32 | 4 | 32 | 32 | 4 |
| `r = FileAttr(1, 2) <> 0` | error 5 | error 5 | error 5 | error 5 | error 5 | error 5 | error 5 | error 5 |
| `r = FileAttr(1, 3)` | error 5 | error 5 | error 5 | error 5 | error 5 | error 5 | error 5 | error 5 |
| `r = FileAttr(1)` | 2 | 8 | 1 | 32 | 4 | 32 | 32 | 4 |
| `Print #1,` | done | done | error 54 | error 54 | error 54 | error 54 | error 54 | error 54 |
| `Print #1, Spc(3); 5` | done | done | error 54 | error 54 | error 54 | error 54 | error 54 | error 54 |
| `Print #1, Tab(3); 5` | done | done | error 54 | error 54 | error 54 | error 54 | error 54 | error 54 |
| `Reset` | done | done | done | done | done | done | done | done |

### A value where a number is wanted, on a `Binary` file of 11 bytes

| `x` | `Lock #1, x` | `Lock #1, 1 To x` | `Seek #1, x`: `Seek(1)` | `Get #1, x, i`: `i` | `Put #1, x, i`: `LOF(1)` | `Width #1, x` | `Input$(x, 1)` | `LOF(x)` | `Close x` | `Line Input #x, s` | `Print #x, 5` | `EOF(x)` |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| `0` | error 63 | error 63 | error 63 | error 63 | error 63 | 1 | "" | error 52 | 1 | error 52 | error 52 | error 52 |
| `1` | done | done | 1 | 12849 | 11 | 1 | "1" | 11 | 1 | "12,ab" | error 54 | False |
| `-1` | error 63 | error 63 | error 63 | error 63 | error 63 | error 5 | error 5 | error 52 | error 52 | error 52 | error 52 | error 52 |
| `2.5` | done | done | 2 | 11314 | 11 | 1 | "12" | error 52 | 1 | error 52 | error 52 | error 52 |
| `"1"` | done | done | 1 | 12849 | 11 | 1 | "1" | 11 | 1 | "12,ab" | error 54 | False |
| `"x"` | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 |
| `""` | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 |
| `True` | error 63 | error 63 | error 63 | error 63 | error 63 | error 5 | error 5 | error 52 | error 52 | error 52 | error 52 | error 52 |
| `Null` | error 94 | error 94 | error 94 | error 94 | error 94 | error 94 | error 94 | error 94 | error 94 | error 94 | error 94 | error 94 |
| `Empty` | error 63 | error 63 | error 63 | error 63 | error 63 | 1 | "" | error 52 | 1 | error 52 | error 52 | error 52 |
| `CVErr(5)` | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 |
| `#1/1/1900#` | done | done | 2 | 11314 | 11 | 1 | "12" | error 52 | 1 | error 52 | error 52 | error 52 |
| `CCur(1)` | done | done | 1 | 12849 | 11 | 1 | "1" | 11 | 1 | "12,ab" | error 54 | False |
| `CDec(1)` | done | done | 1 | 12849 | 11 | 1 | "1" | 11 | 1 | "12,ab" | error 54 | False |
| `70000` | done | done | 70000 | 0 | 70001 | error 6 | "12,ab" | error 6 | error 6 | error 6 | error 6 | error 6 |
| `1E+20` | error 6 | error 6 | error 6 | error 6 | error 6 | error 6 | error 6 | error 6 | error 6 | error 6 | error 6 | error 6 |
| `Nothing` | error 91 | error 91 | error 91 | error 91 | error 91 | error 91 | error 91 | error 91 | error 91 | error 91 | error 91 | error 91 |
| `Array(1)` | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 | error 13 |
| `NumOf(1)` | done | done | 5 | 3426 | 11 | 1 | "12,ab" | error 52 | 1 | error 52 | error 52 | error 52 |
