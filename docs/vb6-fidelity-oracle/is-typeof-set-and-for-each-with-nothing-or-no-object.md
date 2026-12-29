## Is, TypeOf, Set and For Each with Nothing, and with a Variant that holds no object (2026-12-27, native and p-code, SP6)

**The question.** `If v Is Nothing Then` is the usual way to ask for an object. What does it say of a Variant that holds Empty, a number, Null or an array? And what do `TypeOf`, `Set` and `For Each` make of Nothing?

**The probe.** 308 small procedures, each under `On Error Resume Next`, which say which part of the `If` ran and which error had been raised. Measured on 2026-12-26, native and p-code alike.

### Is

| | The Variant holds Nothing | An object | Empty, 5, 0, "ab", Null, an array or an Error value |
|---|---|---|---|
| `v Is Nothing`, `Nothing Is v` | True | False | **error 424** |
| `v Is a2`, a2 being that object | False | True | **424** |
| `v Is v` | True | True | **424** |
| `Not v Is Nothing` | False | True | **424** |

- **`Is` never says False for a Variant without an object. It raises 424, "Object required",** also for Empty, so for a Variant that was never set.
- It's the same for a Type's field and an array's element that are Variants, and with the Variant on the right.
- **Under `On Error Resume Next` the `Then` part runs.** `If v Is Nothing Then` and `If Not v Is Nothing Then` both do for a Variant with a number in it.

### TypeOf

| `TypeOf x Is Ca` | |
|---|---|
| x is Nothing, `As Ca`, `As Object`, an interface, a Variant, a field, an element or a function's result | **error 91** |
| x is an object of the class, or one that implements the interface | True |
| x is an object of another class | False |
| x is a Variant holding Empty, 5, 0, "ab", Null, an array or an Error value | **False, without an error** |

- **`TypeOf` and `Is` divide the cases the other way round:** Nothing is an error for `TypeOf` and none for `Is`. A Variant without an object is an error for `Is` and none for `TypeOf`. (discriminating: the same Variant with 5, 424 beside False)
- The class asked for makes no difference, `Object` included. `TypeOf v Is Object` is False for a Variant with 5 in it.
- Under `On Error Resume Next` the `Then` part runs for Nothing here too.

### Set from a Variant that holds no object

| Target | Error | The target after that |
|---|---|---|
| a Variant, a Type's Variant, a Variant element, an object's Public Variant | **13** | unchanged |
| the Variant itself, `Set v = v` | **13** | unchanged |
| `As Ca`, `As Object`, `As Collection`, an interface, a Type's field, an element, an object's Public field, a `Property Set` | **424** | not asked with an object in it |

- **The error goes by the target:** 13 for a Variant, 424 for everything declared as an object. The value makes no difference. (discriminating: the two rows)
- An object of another class into `As Collection` is 13.
- Set from a Variant that holds Nothing works everywhere.

### For Each over what isn't a collection

Under `On Error Resume Next`:

| `For Each` over | Error | With a Variant as the loop's variable |
|---|---|---|
| Nothing, `As Collection`, `As Object` or in a Variant | **424** | 424 |
| a Variant holding Empty or 5 | **424** | **13** |
| an object that isn't a collection | **438** | 438 |

**The body runs once, with the loop's variable as it was before, and `Next` raises 92.** After that an object variable still has its old value, and a Variant is Empty.

### Not measured

A target that held an object before the refused `Set`. A class with a `NewEnum` member. A control in the place of the object.
