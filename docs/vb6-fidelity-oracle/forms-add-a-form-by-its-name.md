## `Forms.Add`, a form by its name (2026-12-28, `/make`, native and p-code, SP6)

**The question.** What does `Forms.Add("Form2")` give, and has the form been loaded by then?

**The probe.** 82 statements in a standard module, each in a procedure of its own, in a project of 18 forms, one of them an MDI form and one its child. The form logs its Load and Unload. Native and p-code gave the same.

| | |
|---|---|
| `TypeName(Forms.Add("Fn"))` | `Fn` |
| `Forms.Count` before and after, `Visible` | one more, False. `Form_Load` has run |
| `Forms.Add("Fn") Is Fn` | False: a new one, not the form's own |
| two calls | two instances |
| `Forms.Add("FN")` | the same as `"Fn"` |
| `Set o = Forms.Add("Fn")` with `o As Fn`, then `o.Hits = 3` | taken, and `Fn.Hits` stays 0 |
| `Forms.Add "Fn"` as a statement | one form more |
| `With Forms.Add("Fn")`, `Forms.Add("Fn").Caption` | the form's |
| `Load o` afterwards | nothing more, `Forms.Count` stays |
| `o.Show`, `Unload o` | as with any instance |
| `For Each f In Forms` | the new one comes last |
| `Forms.Add("Form1")`, the startup form's name | another `Form1` |
| `Forms.Add("Nope")`, `("")`, `(5)`, `("Num")` for a class, `("Prog.Fn")` with the project's name | **error 424, "Object required"** |
| `Forms.Remove 0` | error 438 |
| `Forms(0)`, `Forms.Item(0)` | the first form |

### What it takes as a name

| | |
|---|---|
| `Forms.Add(Text1)`, `(Label1)`, or either through `As Object` | the control's text is the name |
| an object without a default (a form, a Collection), Nothing | error 13 |
| Null, `CVErr(5)`, an array | error 13 |
| Empty, `""`, `5`, `True` | error 424 |
| `" Fn"`, `"Fn "`, `"Fn" & vbTab`, `"[Fn]"` | error 424 |
| `"Fn" & Chr$(0)` | `Fn` |

### How it's called

- **Without an argument, or with two, it compiles and raises error 450 as it runs:** as a statement, with `Set`, and through `As Object`. A named argument is error 448.
- **What it gives is late-bound,** as `Forms(0)` is: `Forms.Add("Fn").Nope` compiles and raises 438.
- `Set f = Forms.Add("Fn")` with `f As Form2` is error 13, and the new form stays loaded.
- `CallByName(Forms, "Add", vbMethod, "Fn")` works. With `vbGet`, `vbLet` and `vbSet` it's error 380.

### MDI forms

- **`Forms.Add("Child")` for a form with `MDIChild` True loads the MDI form first,** when none is loaded. In `Forms` the MDI form stands before the child.
- **The MDI form's own name is error 426, `Only one MDI Form allowed`,** once it's loaded.
