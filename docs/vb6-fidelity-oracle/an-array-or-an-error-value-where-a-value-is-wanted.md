## An array or an Error value where a value is wanted (2026-12-25, `/make`, native and p-code, SP6)

**The question.** A Variant holds an array, an Error value or an argument that was left out. What does it give a Long, a Date or a String, a parameter, a loop bound or an operator?

**The probe.** VB6 SP6 `/make`, each EXE run unelevated on the Win10 guest's console on 2026-12-25 (hexide-vb6), each row alone under `On Error Resume Next`. 182 rows: seven values, each in 26 places. The values were
a copy of a Long array, `Array(1, 2)` and `Array()` in a Variant, `CVErr(5)`, a missing argument handed back in a Variant, and `Array(1, 2)` and `Split("1 2")` written in place.

**Every row is error 13,** as native code and as p-code:

| Where | |
|---|---|
| `x = v`, `x` a Long, Integer, Byte, Single, Double, Currency, Date, String or Boolean | 13, and `x` keeps what it had |
| a `ByVal` parameter of each of those nine types | 13 at the call |
| `For i = 1 To v`, `z(v)`, `If v Then`, `Select Case v` with `Case 0` | 13 |
| `d + v` with `d` a Date, `5 + v`, `"x" & v`, `Null < v` | 13 |

- **An array is never 0, and an Error value never leaves a date as it was.** (discriminating: `Array()`, which holds nothing; rules out reading its first element, or its count)
- **Null doesn't win over an array:** `Null < v` is 13 and not Null.
- **The two builds differ in one place,** what runs after the error under `Resume Next`. The body of `For i = 1 To v` ran once as p-code, and ten times as native code, where the probe's own limit stopped it.

**Not measured:** a declared array, `x = a`, which VB6 won't compile; `ReDim z(v)`; the types of an array's elements beyond Long and Variant.

### `Is`, and an object parameter, given what isn't an object (2026-12-25, `/make`, native and p-code, SP6)

**The question.** `v Is Nothing` with `v` a number, and a number given to a parameter `As Object`.

**The probe.** As above, 54 rows: nine values, each in six places. `ob` is an `As Object` variable that is Nothing.

| `v` holds | `v Is Nothing`, `Nothing Is v`, `v Is ob`, `If v Is Nothing Then` | a parameter `ByVal x As Object` or `As Collection` |
|---|---|---|
| 5, Empty, Null, a String, an array, `CVErr(5)`, a missing argument | **error 424** | **error 424** at the call |
| Nothing | True | runs, with Nothing |
| a Collection | False | runs, with the Collection |

- **`Is` never answers False for something that isn't an object.** (discriminating: Empty, which might pass for Nothing; rules out "no object is Nothing")
- Under `Resume Next`, `If v Is Nothing Then` runs its Then branch after the 424, as any `If` whose condition fails does.
