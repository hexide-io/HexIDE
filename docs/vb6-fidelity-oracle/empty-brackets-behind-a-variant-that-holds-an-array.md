## Empty brackets behind a Variant that holds an array: `For Each x In v()` (2026-12-26, `/make`, native and p-code, SP6)

**The question.** `v()` behind an array's name is the array. What is it behind a parameter that's a Variant and holds one: does `For Each x In v()` compile, loop or raise an error?

**The probe.** 50 programs: ten uses by five ways to declare the parameter, each given nine things (fixed and dynamic arrays of Integer, String and Variant, a Variant holding `Array(5, 7, 9)`, the call itself, a Long and Empty). Then 39 more: 13 uses by three declarations, each given ten objects or a String. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest, unelevated, on 2026-12-26 (hexide-vb6). The two builds gave the same.

| Parameter | `For Each x In v()`, `UBound(v())`, `y = v()`, `IsArray(v())`, `v()(1)` | `For Each x In v`, `UBound(v)`, `y = v`, `v(1)` |
|---|---|---|
| `v`, `v As Variant`, `ByVal v` | **all compile, and all raise error 9** | work |
| `v() As Integer` | work | work |

- **On a Variant `v()` is an element with its index left out: "Subscript out of range",** whatever it holds. `Join(v(), "-")` with a String array is 9 too.
- **An object in the Variant changes nothing:** a Collection, Nothing, seven classes with and without a default member and a TextBox are 9 in eleven uses, `Set x = v()`, `v() = 5`, `Show v()` and `v().Count` among them.
- **With a Long or Empty in it,** `v()` is 9 as well, where `v(1)`, `UBound(v)` and `For Each x In v` are 13. (discriminating: 9 against 13 for the same value)
- **A ParamArray acts as a declared array:** `UBound(v())` and `IsArray(v())` work.
- **A parameter `As Object` is another matter: `v()` calls its default member.** `x = v()` gives 5 for a class whose default Property gives 5. It's 450 for a Collection, 449 for a member that needs its index, 438 without a default member and 91 for Nothing. `For Each x In v()` walks the array or the Collection that the default member gives, where `For Each x In v` is 438.
- Under `On Error Resume Next` the loop's body runs once with `x` Empty, and then `Next` raises 92.

**Not measured:** a Variant variable that isn't a parameter.
