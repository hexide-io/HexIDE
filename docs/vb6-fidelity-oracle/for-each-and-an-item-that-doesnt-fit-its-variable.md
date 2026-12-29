## `For Each` and an item that doesn't fit its variable (2026-12-26, #9006, `/make`, native and p-code, SP6)

**The question.** `For Each o In c`, with `o` declared as one class, meets an item of another class, a number or a text. Which error comes, what does `o` hold then, and where does `On Error Resume Next` go on?

**The probe.** `o As Collection` and `o As Pn`, a class of the project's. The Collection holds good and bad items in several orders. The body logs `TypeName(o)`. Both classes and both builds gave the same.

| The item | Error | `o` afterwards |
|---|---|---|
| an object of another class | 13, "Type mismatch" | **Nothing** |
| a number or a text | 424, "Object required" | **what it held before** |
| Nothing | none, the body runs | Nothing |

**`Set o = v` with an object of another class is 13 too, but there `o` keeps its object.** (discriminating: the same class of object, by `Set` and by `For Each`.) So `For Each` lets go of the old item first, and `Set` doesn't.

**Under `On Error Resume Next`, it depends on which item is bad:**

| The bad item is | What runs |
|---|---|
| the first | **the body, once,** with `Err` set and `o` as in the table above. Then the loop goes on with the next item |
| a later one | the loop **ends** there. The items behind it aren't visited |

The error comes from the `For Each` line for the first item and from `Next` for the others. `Resume Next` goes on behind the statement that failed: behind `For Each` stands the body, and behind `Next` what follows the loop. That's reasoned from the rows, and it's the same rule as in [an error in a block's own line](resume-next-into-a-block.md).
