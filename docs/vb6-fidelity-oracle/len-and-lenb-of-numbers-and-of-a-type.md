## `Len` and `LenB` of numbers, however they're reached, and of a Type (2026-12-26, `/make`, native and p-code, SP6)

**The question.** `Len` of a number variable is its size in memory. Is it for an array's element, a Type's field, a parameter, a class's variable? And what's `LenB` of a whole Type, which programs use to fill in a structure's size?

**The probe.** 496 rows with ten types reached in 23 ways, and 71 Types. Run on the Win10 guest on 2026-12-26 (hexide-vb6). Native code and p-code agree on every row.

**A typed number has its size, and `Len` and `LenB` are the same:**

| Byte | Integer, Boolean | Long, Single | Double, Currency, Date |
|---|---|---|---|
| 1 | 2 | 4 | 8 |

That's so for a variable, a local, Static or module's one, `Module1.x`, an element of any array, set or not, a Type's field, a field of an array of Types, `.x` in a `With`, a ByRef and a ByVal parameter, and `(x)`.

**Three ways lead to the text's length instead:**

- **a Variant,** also an element of an array in a Variant: 5 is 1 and `LenB` 2, True is 4 and 8, a Date of 1 January 2000 is 10 and 20 with a British short date
- **a class's variable, late bound:** `Len(o.F)`
- `Len(Empty)` is 0, `Len(Null)` Null into a Variant and 94 anywhere else

**What has no place in memory doesn't compile,** "Variable required - can't assign to this expression": a class's variable or Property early bound, a Function's result, a sum, a literal, a Const and an Enum's member, unless it's a String or a Variant.

**A Type:** `Len` adds up the fields, and `LenB` is what it takes in memory. This gave all 71 right, checked by a script:

| Field | `Len` | `LenB` | Starts at a multiple of |
|---|---|---|---|
| Byte | 1 | 1 | 1 |
| Integer, Boolean | 2 | 2 | 2 |
| Long, Single, String, an object, a dynamic array | 4 | 4 | 4 |
| Double, Currency, Date | 8 | 8 | **4** |
| Variant | 16 | 16 | 4 |
| `String * n` | n | 2n | **1** |
| a fixed array | the elements added up | the same | what its element needs |
| a Type | its own | its own | the largest of its fields |

`LenB` of the whole is then rounded up to the largest of the starts. For `Byte, Double` it's 12 and `Len` is 9. `VarPtr(a(1)) - VarPtr(a(0))` is `LenB` in every row. (discriminating: `Byte, Double` is 12; rules out a start at 8, which gives 16. And `Byte, String * 1` is 3; rules out a start at 2)

**Of a Type, both are an Integer up to 32,767 and a Long from 32,768 on** (2026-12-30, six Types from 32,766 to 40,004 bytes). Each goes by its own count: with `s As String * 16384`, `LenB` is a Long and `Len` an Integer. `LenB(v) + 1` at 32,767 is error 6.

**`LSet` from one Type to another copies the memory as `LenB` counts it:** [the page on LSet](lset-between-two-user-defined-types.md#a-string--n-behind-a-byte-2026-12-30-9275) has the bytes.

**HexIDE 0.12.0** has 312 of the 408 rows on numbers that run. What's wrong is in [#8965](https://github.com/hexide-io/HexIDE/issues/8965).
