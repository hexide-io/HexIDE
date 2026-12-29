## `Err` while an error lets a statement's objects go (2026-12-26, p-code and native, SP6)

**The question.** A statement makes an object and then fails: `Set a(9) = New K1`, `x = Make(1).V / 0`. The object goes, so its `Class_Terminate` runs. Is the error in `Err` by then, and does it survive what `Class_Terminate` does to `Err`?

**The probe.** 20 statements that fail with a fresh object in hand, each in 11 places: by itself, in a one-line `If` with and without `Else`, in a block, in a loop on one line, in a Sub without a handler. 28 more have the object in the header of an `If`, `Select Case`, `For`, `Do`, `While`, `With` or `For Each`. Each ran under `On Error Resume Next` and under a handler ending in `Resume Next`, with five kinds of `Class_Terminate`. That makes 2,760 rows in p-code. In native code the program with the headers ended by itself in the middle, so 2,480 rows can be compared.

`goes 9` below means that `Class_Terminate` ran and read 9 in `Err.Number`.

| `Class_Terminate` holds | `Set a(9) = Make(1)`, p-code | `x = Make(1).V / z`, p-code | the same, native |
|---|---|---|---|
| nothing about `Err` | goes 9, after it 9 | goes 11, after it 11 | goes 11, after it 11 |
| a call that swallows an error 6 | goes 9, after it 9 | goes 11, after it 11 | goes 11, after it **6** |
| `On Error Resume Next`, no error | goes 9, after it 9 | goes 11, after it 11 | goes 11, after it **0** |
| `Err.Clear` | goes 9, after it 9 | goes 11, after it 11 | goes 11, after it **0** |
| `On Error GoTo h: Err.Raise 7`, handled there | goes 9, after it 9 | goes 11, after it 11 | goes 11, after it **0** |

### P-code, and so the IDE

1. **The error is in `Err` before the objects go.** Every `Class_Terminate` reads the number of the statement's error. They go before the handler runs, and before the next statement.
2. **Whatever `Class_Terminate` does to `Err`, the statement's error is back afterwards.** The next object, the handler and the next statement read the right number. (discriminating: `Err.Clear` in there)
3. **Two objects of one statement go in the order they were made:** `Make(1).V + Make(2).Bad` lets 1 go, then 2, and both read 5. A local object of the called function goes before the function's argument.
4. **In a Sub without a handler** the statement's object goes first, then the Sub's local ones, and all read the number.

**Without an error on its way nothing is put back.** After `If Make(1).V Then` with a `Class_Terminate` that swallows an error 6, the first statement of the block reads 6. (discriminating: the same `Class_Terminate`, no error in the statement)

### Native code

The first `Class_Terminate` reads the statement's number too, but **what it leaves in `Err` stays there,** for the next object, the handler and the next statement. In `Make(1).V + Make(2).Bad` with an `Err.Clear`, object 1 reads 5 and object 2 reads 0. 1,240 of the 2,480 rows differ from p-code in something the program itself reads.

**`Set a(9) = New K1` and `Set a(9) = Make(1)` make no object in native code:** it finds the index wrong first. P-code makes the object, or calls `Make`, and then looks at the index.

### An object in a header goes before the body

`If Make(1).V Then`, `ElseIf`, `Select Case Make(1).V`, `Case Make(1).V`, `For i = Make(1).V To …`, `Step Make(1).V` and `For Each x In List(Make(1))` let it go before the first statement of the block. `Do While Make(1).V > n` does so before each pass. **Only `With Make(1)` keeps its object,** until `End With`.
