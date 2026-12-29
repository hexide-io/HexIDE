## An argument two listeners share, and a control of another form in a `WithEvents` variable (2026-12-25, #8018, `/make`, native and p-code, SP6)

**The questions.** Two listeners hear one event, and the first sets its object argument to Nothing. What does the second get? And which controls can be `Set`, from outside, into another form's `Public WithEvents` variable? PR #8537 left both open.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row. Native and p-code logged the same lines.

**The argument.** Each handler logs what it got, and then changes it:

| The event's argument | The first listener | The second gets |
|---|---|---|
| `ByVal o As K1` | gets the object, `Set o = Nothing` | **the object,** still alive |
| `o As K1`, ByRef | gets the object, `Set o = Nothing` | **Nothing.** The object went as the first let it go, and the raiser's own variable was Nothing afterwards |
| `ByVal n As Integer`, raised with 1 | gets 1, `n = n + 1` | 1 |

- **Each listener has a ByVal argument of its own, and they share a ByRef one** with each other and with the raiser.

**A control of `Form2` or `Form1` into `Form3`'s variable:**

| Statement | VB6 |
|---|---|
| `Set Form3.t = Form2.Text1`, `t As TextBox` | works; `Form3` hears `t_Change` |
| the same through an `Object` | works |
| `Set Form3.lv = Form2.L1`, `lv As MSComctlLib.ListView` | works |
| `Set Form3.t = Form2.C1`, a CommandButton; the same through an `Object` | 13 |
| `Set Form3.u = Form2.Text1`, `u As U1`, a project UserControl | 13 |
| `Set Form3.u = Form1.x`, `x` a `U1`, **with `Form1` loaded** | works; `Form1`'s `x_Ping` runs first, and then `Form3`'s `u_Ping` |
| the same with `Form1` **not loaded** | **13,** and `Form1` still isn't loaded |

- **The class decides,** and a wrong one is 13.
- **A UserControl on a form that isn't loaded can't be put in a variable of its class.** `Dim y As U1: Set y = Form1.x` is 13 as well, with no `WithEvents`. `Set o = Form1.x` into an `Object` works and `TypeName(o)` is `U1`, and then `Set Form3.u = o` is 13.
  Whether `Form3` is loaded doesn't matter. (discriminating: the last two rows; rules out the kind of variable)
- **A TextBox and a ListView don't need the form loaded first:** `Form2` hadn't been named before in those rows.
- **With `Form1` loaded, each of 20 spellings worked:** from the form itself, a module or `Form3`; through `Me`, `Controls("x")`, an `Object`, `.Object` and a Function returning `Me`; and by a Property Set or a Sub's argument, ByVal and ByRef.
- **`y Is x` is False after `Set y = x`.** `x` is the control with what the form adds to it, and `y` the control's own object.

**Not measured:** an element of a UserControl array; the IDE; a form of its own class as the receiver.
