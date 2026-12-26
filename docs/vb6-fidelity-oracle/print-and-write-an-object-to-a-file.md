## `Print #` and `Write #` of an object (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** 367 programs write an object to a file and then read the file's bytes: 8 statements, and the object from 9 places (a variable `As Object` or Variant, a Function, a Collection, a Type's field, in parentheses). Run on the Win10 guest on 2026-12-25 (hexide-vb6). Native code and p-code agree on every row.

**Both write the object's default value, and raise an error when there is none.** `Pe` has no default member, `De`'s is the Integer 5.

| `x` is | `Print #1, x` | `Write #1, x` | Error |
|---|---|---|---|
| a `De` | ` 5 ` and a line end | **`"5"`**, in quotes | |
| a `Pe` | nothing | nothing | 438 |
| Nothing | nothing | nothing | 91 |
| a Collection | nothing | nothing | 450 |
| an object whose default needs an argument | nothing | nothing | 449 |

- **`Write #` puts a default value in quotes, whatever its type.** In parentheses, `Write #1, (o)`, it's the number without them: `5`. (discriminating: `Write #1, o` gives `"5"` and `Write #1, (o)` gives `5`; rules out that `Write #` looks at the value's type)
- **What stands before the object is in the file already when the error comes:** `Print #1, "a"; x; "b"` leaves `a`, and `Write #1, 5, x, 6` leaves `5,`. There's no line end, so the next `Print #` goes on behind it.
- **With `(o)` nothing is written at all,** since the parentheses read the value before the statement begins. `(v)` with a Variant is like `v`.
- `Print #1, x & "s"` with a Variant holding Nothing is 13, and with one holding a Collection 438. `As Object` they're 91 and 450.

`Debug.Print` can't be measured this way: a compiled program leaves the whole statement out, its Function calls included.

**HexIDE,** in a build of `6b3fbd8ec` with #8828 on it, writes and raises the same for `Print #`, but for two forms: with `(o)` it writes what stands before it, and `x & "s"` with a Variant is 91 and 450. A default that needs an argument, and `Write #` of any object, stop the program as not implemented (#1521).
