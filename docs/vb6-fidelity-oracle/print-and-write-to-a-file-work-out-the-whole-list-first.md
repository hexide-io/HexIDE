## `Print #` and `Write #` work out the whole list before they write (2026-12-29, `/make`, native and p-code, SP6)

**The question.** `Print #1, "a"; 1 / z; 7` with `z` at 0 raises 11. Is the `a` in the file by then? And `Write #1, obj` puts the object's default value in quotes: whatever its type?

**The probe.** 170 rows, each statement once as `Print #` with semicolons and once as `Write #` with commas. A trace notes which functions and `Property Get`s ran, in order, and the file is read back afterwards. `m` is a class whose default member `Value`, a Currency, stands at 12.5. 40 more rows write a second line after an error, and 52 have a function later in the list that changes something earlier. Native and p-code gave the same in all of them.

### Two steps

1. **Every item is worked out, from left to right,** the numbers in `Spc(n)` and `Tab(n)` too. An object stays an object. An error here means that nothing is written.
2. **Then the items are written one after the other,** and an object's default member is read when its turn comes. An error here leaves what stood before it.

| Statement | In the file | Error | Trace |
|---|---|---|---|
| `Print #1, "a"; 1 / z; 7` | **nothing** | 11 | |
| `Print #1, "a"; m; 1 / z` | **nothing** | 11 | `Value` isn't read |
| `Print #1, "a"; Spc(1 / z); 7` | nothing | 11 | |
| `Print #1, m; FSet(m)`, where `FSet` sets `m.Value` to 99 and gives 1 | ` 99  1 ` | | `FSet`, then `Value` |
| `Print #1, m; Fn(1); Fn(2)` | ` 12.5  1  2 ` | | both functions, then `Value` |
| `Print #1, "a"; p; 7`, `p` without a default member | `a` | 438 | |
| **`Print #1, "a"; (p); 7`** | **nothing** | 438 | |
| `Print #1, "a"; bad; 7`, whose default raises 1234 | `a` | 1234 | |
| `Print #1, "a"; (bad); 7` | nothing | 1234 | |

`Write #` does the same in every row, with its comma: `"a",` and the error.

- **In parentheses an object is a value,** so its default member is read in step 1. (discriminating: `p` and `(p)` raise the same error and leave a different file.)
- **A function in the list that prints to the same file writes first:** `Print #1, "a"; PrintsB(); "c"` puts the line `b` before the line `a 1 c`.
- **After an error in step 2 there's no line break.** A `Write #1, "z"` that follows goes on in the same line: `"a","z"`.
- **Variables are read after all the functions have run.** `Print #1, gI; SetsGI()`, with `gI` at 1 and a function that sets it to 9 and gives 1, writes ` 9  1 `. That held for a Long, a String, a Double, a Boolean, a Variant, an array's element, a Type's field and `Text1`.

### What `Write #` puts in quotes

The obvious reading of `"12.5"`, "an object's default value is always in quotes", is too wide:

| The default member gives | `Write #1, 1, g, 2` |
|---|---|
| a number, of any type | its text in quotes: `1,"5",2`, `".25"`, `"-.5"`, `"1E-20"`, `"1E+20"` |
| a String | in quotes, as ever: `"q""r"`, `""` |
| **True or False, Null, an Error, a Date** | **without quotes:** `#FALSE#`, `#NULL#`, `#ERROR 5#`, `#2000-01-02 03:04:05#` |
| Empty | nothing between the commas |
| another object, whatever it is, or Nothing | `1,` and error 13 |

`Print #` has error 13 for another object as well. It writes the values as it writes a Variant: ` 5 `, ` 2.5 `, `Null`, and ` 0.5 ` for the Decimal 0.5.

### Objects of VB6's own

| Item | `Print #` | `Write #` |
|---|---|---|
| `Form1.Text1`, `Check1`, `Option1`, `Label1` in one list | `t1 0 FalseL1` | `"t1","0",#FALSE#,"L1"` |
| `Form1.Command1` | `False` | `#FALSE#` |
| `Form1.List1` with nothing selected | nothing, no error | `""` |
| `Err`; `Form1.Font` | ` 0 `; `MS Sans Serif` | `"0"`; `"MS Sans Serif"` |
| `Form1`, `Form1.Controls`, a Collection | 450 | 450 |
| `Nothing`, or a variable that is Nothing | 91 | 91 |

`(c)` with a Collection doesn't compile: "Argument not optional".

[The same statements with an object from nine places](print-and-write-an-object-to-a-file.md) have a page of their own.

**Not measured:** `Debug.Print`, which a compiled program leaves out; a form's `Print`; a file opened For Random or Binary.
