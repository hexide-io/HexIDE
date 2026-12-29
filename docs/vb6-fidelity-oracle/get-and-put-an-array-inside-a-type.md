## `Get` and `Put` with an array inside a Type, and a fixed array of `String * n` from a Random file (2026-12-28, #9144, #9145, #179, `/make`, native and p-code, SP6)

**The question.** `Put #1, , t.a` where `a` is an array: what's written? And how does `Get` read a fixed array of fixed-length Strings from a file opened `For Random`?

**The probe.** 80 rows for the fields and 200 for the Strings, the file's bytes read back afterwards. **The native build gave the same in every row.**

### An array that's a field

| The field | `Put #1, 1, t.f` in `Binary` writes |
|---|---|
| `n(1 To 3) As Integer` | 6 bytes, the three numbers |
| `m(1, 1) As Integer` | 8 bytes: `m(0,0)`, `m(1,0)`, `m(0,1)`, `m(1,1)` |
| `b(1 To 5) As Byte` | 5 bytes |
| `s(1 To 2) As String * 3` | 6 bytes, `abcdef` |
| `sa(1 To 2) As String` | 7 bytes for `"ab"` and `"c"`: each with its length in 2 bytes |
| `va(1 To 2) As Variant` | 9 bytes for `5` and `"c"`: each with its type in 2 bytes |
| `ea(1 To 2) As` another Type, an Integer and a Long | 12 bytes |
| `d() As Long`, two elements | 8 bytes |
| `ed() As` another Type | the elements |

- **The bytes are those of an array variable of the same type,** and `Get` reads them back into another variable's field.
- **In `Random`** they're the same, and one record. A dynamic array has 10 bytes in front, its number of dimensions and its bounds, as an array variable has.
- The same inside `With t` (`Put #1, , .n`), for a Type in a standard module (`Gt.n`), and for an element of an array of Types (`Ga(2).n`).

### `Get` into a fixed array of `String * n`

The file holds `ABCDEFGHIJKL…`, and `a(1 To 2) As String * 3`. **The array is one record: its elements one behind the other, `n` bytes each, with nothing in front.**

| `Open` | `Get #1, 1, a` | `Get #1, 2, a` |
|---|---|---|
| `Random`, without `Len` (128) | `ABC`, `DEF` | what stands at byte 129 |
| `Len = 6` | `ABC`, `DEF` | `GHI`, `JKL` |
| `Len = 8` | `ABC`, `DEF` | `IJK`, `LMN` |
| `Len = 20` | `ABC`, `DEF` | `UVW`, `XYZ` |
| `Len = 5` or 4 | **error 59.** `a(1)` is `ABC`, `a(2)` keeps what it had | |

- **Error 59 when the record is shorter than the array.** The elements that fit whole are read, the others keep their text, and the place in the file doesn't move.
- **Past the file's end every missing character is `Chr$(0)`,** without an error: `ABCD` in the file gives `ABC`, and `D` with two of them. An empty file gives nothing else. `EOF` is True then.
- `a(1, 1) As String * 2` is read in the order `a(0,0)`, `a(1,0)`, `a(0,1)`, `a(1,1)`.
- Letters beyond ASCII go by the code page, as in `Binary`.
