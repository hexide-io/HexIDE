## An object given ByRef: when the procedure works on a copy, and what the caller sees (2026-12-27, #8429, native and p-code, SP6)

**The question.** A procedure takes an object ByRef and sets its parameter to another object, or to Nothing. When does the caller's own variable change: at once, when the procedure ends, or never, if it ends with an error?

**The probe.** A module variable is handed to a parameter, and the procedure
- sets the parameter to a new object or to Nothing, and then reads the caller's variable by its own name;
- or sets the caller's variable by its name, and then reads its parameter;
- and ends normally or with `Err.Raise 5`.

Each object writes down when it goes (`Class_Terminate`). `Cx` is a class that implements `IFoo`. Every pair was called through a module's Sub, early-bound on an object, and late-bound. A second program did the same for numbers, texts, Variants and Collections and for `CallByName`: 344 rows. Measured on 2026-12-26, native and p-code alike.

### Shared, or a copy

| The variable | The parameter | A module's Sub, or early-bound | Late-bound, `CallByName` |
|---|---|---|---|
| `As Cx` | `As Cx` | shared | **a copy** |
| `As Object` | `As Object` | shared | shared |
| `As IFoo` | `As IFoo` | shared | not measured |
| `As Collection` | `As Collection` | shared | **a copy** |
| `As Cx` | `As IFoo`, `As Object` | **a copy** | a copy |
| `As Object` | `As Cx`, `As IFoo` | **a copy** | a copy |
| `As Variant` | `As Cx`, `As IFoo`, `As Object` | not measured | error 13, and the procedure doesn't run |

**It's shared when both are declared with the same type and the compiler knows the parameter. Late-bound only `As Object` is shared.** (discriminating: `As Cx` to `As Cx`, early and late)

### What the caller sees

The variable held object 1, and the procedure sets its parameter to object 9.

| | Shared | A copy |
|---|---|---|
| the caller's variable, read during the call | 9 | **1** |
| object 1 goes | at the `Set` | **when the procedure ends** |
| afterwards | 9 | 9 |
| afterwards, if the procedure ended with an error | 9 | **1; object 9 goes** |

**One exception:** a variable `As Object` given late-bound to a parameter `As Cx` or `As IFoo` gets the new object also after an error. Early-bound it keeps the old one. Measured, no rule that I'd defend.

**If the caller's variable gets another object during the call,** with a copy the parameter still has object 1. When the procedure ends without an error, **object 1 is written back over the new one,** though the procedure never touched its parameter. After an error the new one stays.

### Everything else

Numbers, texts, Booleans and Variants given to a parameter of their own type are shared in every kind of call, late-bound too: a change made before an error is seen afterwards. In brackets, late-bound `o.Change (n)`, nothing is seen; an object in brackets is error 438 here, since `Cx` has no default member.

A Function behaves as a Sub does. So do a Property Get's parameter and the index of a Property Let, late-bound with `As Cx`.

### Not measured

A form or a control as the object. A property or an array's element given ByRef early-bound; a `Cx` element given late-bound to a parameter `As Cx` keeps its object after an error, as a variable does.
