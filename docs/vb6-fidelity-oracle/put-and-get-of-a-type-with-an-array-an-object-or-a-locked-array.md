## `Put` and `Get` of a Type with an array, an object or a locked array in it, and of fixed-length Strings in an array (2026-12-28, #4925, #179, `/make`, native and p-code, SP6)

**The question.** What does `Put` write for a Variant field that holds an array with objects in it? What does `Get` do with a field whose array is in use? And how does a Random file hold `Dim a(1 To 2) As String * 3`?

**The probe.** 129 rows, each with a file of its own, in hexadecimal. The Type is `a As Integer: v As Variant: b As Integer`, with `a` = 1 and `b` = 2. **The native build gave the same in every row.**

### `Put` of a Variant field

| `v` holds | `Binary` | `Random Len = 60` |
|---|---|---|
| `Array(1, 2)` | `01 00`, `0C 20 01 00`, `02 00 00 00 00 00 00 00`, `02 00 01 00`, `02 00 02 00`, `02 00` | the same bytes |
| `Array(Array(1))` | `01 00`, `0C 20 01 00 01 00 00 00 00 00 00 00`, `0C 20 01 00 01 00 00 00 00 00 00 00 02 00 01 00`, `02 00` | the same |
| `Array("ab", Null, Empty)` | …, `08 00 02 00 61 62`, `01 00`, `00 00`, `02 00` | the same |
| `Array(CVErr(5))` | …, `0A 00 05 00 0A 80`, `02 00` | the same |
| `Array()` | `01 00`, `0C 20 01 00 00 00 00 00 00 00 00 00`, `02 00` | the same |
| an erased array of Longs | `01 00`, `03 20 00 00`, `02 00` | the same |
| **`Array(1, New Collection)`** | **error 13, and the file ends in the middle:** `01 00 0C 20 01 00 02 00 00 00 00 00 00 00 02 00 01 00 09 00` | **error 13, and nothing is written** |
| `Array(Nothing)`, `Array(New Num)` | error 13, up to the element's type `09 00` | error 13, nothing |
| an array of `Object`, or of a class | error 13 after `01 00 09 20` | error 13, nothing |
| a Collection, an object with a default value, Nothing | error 13 after `01 00 09 00` | error 13, nothing |

- **So a Binary file gets everything up to the object and its type, a Random file nothing at all.** An object's default member isn't asked.
- **A dynamic field `d() As Variant`** does the same: with an object in it, the bytes up to `09 00`, and error 13.
- **`Get` over a Variant field** takes the place of whatever it held: arrays with objects, a Collection and Nothing among them, 19 kinds asked.

### `Get` while the field's array is in use

| | |
|---|---|
| `For Each e In t.v`, and `Get #1, 1, t` in it | error 10. **Nothing of the record is taken,** `t.a` before it neither. The loop goes on over the old elements |
| `t.v(1)` given `ByRef` to a Sub that does the `Get` | error 10, and nothing is taken |
| `For Each e In t.d`, a dynamic array of Longs | no error. **The record is taken, and the loop still goes over the old elements** |
| `t.d(1)` given `ByRef` | no error, the record is taken |

### An array of fixed-length Strings

`Dim a(1 To 2) As String * 3` with `abc` and `de`, `Put #1, 1, a`, and read back.

| | `a(1 To 2) As String * 3` | `ReDim a(1 To 2) As String * 3` | `a(1 To 2) As String` |
|---|---|---|---|
| `Binary` | `61 62 63 64 65 20` | the same 6 bytes | `03 00 61 62 63 02 00 64 65` |
| `Random`, 128 and `Len = 20` | the same 6 bytes, and it reads back | `01 00 02 00 00 00 01 00 00 00` in front of them, and it reads back | the same 9 bytes, and it reads back |
| `Len = 9` to 15 | written | **error 59** | written |
| `Len = 6` to 8 | written | error 59 | error 59 |
| `Len = 5` | error 59 | error 59 | error 59 |

- **A fixed array of fixed-length Strings has no lengths and no bounds in either kind of file.** In a Type it's the same. It needs a record of just its characters.
- **After such a `Put`, `Get` has no error,** except for the fixed array with `Len = 5`, where it's 59 too. The file is empty.

An array of `OLE_COLOR`, and an object, in a Type don't compile with `Put` and `Get`: "Can't Get or Put an object reference variable or a variable of user-defined type containing an object reference".
