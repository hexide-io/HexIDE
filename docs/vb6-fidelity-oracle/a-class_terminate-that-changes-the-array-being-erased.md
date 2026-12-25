## A `Class_Terminate` that changes the array being erased (2026-12-25, #7929, `/make`, native and p-code, SP6)

**The question.** `Erase a` and `ReDim a(4)` let the array's objects go one by one, and each one's `Class_Terminate` runs. What if that handler reads, changes, resizes or erases the same array? PR #8365 left `ReDim` and `End` open.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row, 32 in all. `a` is a module's array, `a() As K1` or `a() As Variant`, with
`a(0)` to `a(2)` holding the objects `n0`, `n1` and `n2`. The statement was `Erase a` or `ReDim a(4)`. The first `Class_Terminate` to run did what the first column says, and the later ones only logged their name. Native and p-code logged the same lines. The four combinations of array and
statement gave the same objects in the same order in every row.

| The first `Class_Terminate` | The objects go in this order | After that |
|---|---|---|
| reads `a(1).Nm` | n0, n1, n2 | it goes on |
| `Set a(2) = Nothing` | n0, n2, n1 | it goes on |
| `Set a(2) = New K1` | n0, n2, n1, new | it goes on |
| `ReDim Preserve a(3)`, larger | n0, n1, n2 | it goes on |
| `ReDim Preserve a(0)`, smaller | n0, n1, n2 | **the program crashes** after the inner statement |
| `ReDim a(1)` | n0, n1, n2 | typed: **the program crashes** after the inner statement; Variant: it goes on |
| `Erase a` | n0, n1, n2 | **the program crashes** after the inner statement |
| `End` | n0 | the program ends there, and no other object's `Class_Terminate` runs |

- **Reading and setting elements is safe.** The other elements are still there while the first one goes, and an object put in a later element goes with the rest.
- **Resizing or erasing the array from inside runs, raises nothing, and then the program is lost.** The inner statement let the remaining objects go, and the line after it ran. Then the EXE died with an access violation, 0xC0000005, native and p-code
  alike. (scope: the rows above)
- **Two don't crash:** a larger `ReDim Preserve`, and `ReDim a(1)` on an array of Variants. Both ended with the bounds of the outer statement: none after `Erase`, and 4 after `ReDim a(4)`.
- **No object went twice** in any row, up to the crash.

**So a crash isn't something to copy.** Where VB6 crashes, any answer that lets each object go once and carries on is better.

**Not measured:** an array in a form or a local one; the same through a Collection; the IDE.

**In HexIDE,** seen on PR #8365 by its reviewer: each of these lets every object go once, with no fault.
