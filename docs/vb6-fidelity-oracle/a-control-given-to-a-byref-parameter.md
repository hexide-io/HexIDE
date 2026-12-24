## A control, a form or Me given to a ByRef parameter (2026-12-23, #8106)

**The question.** A parameter is ByRef unless it says otherwise, so a procedure that sets it sets the caller's variable. What if the
caller gave it `Text1`, which isn't a variable? `Set box = Nothing` at the end of a procedure is a common habit, and in HexIDE it took
the control off the caller's form.

**The probe.** VB6 SP6, `/make`, 203 programs, each a project of its own, built as native code and as p-code. The two printed the same for every
one. Form1 has `Text1`, which holds "still", and `Text2(0)`, which holds "two". Each procedure printed what its parameter had become,
and the caller then printed `Text1.Text` and `TypeName(Text1)`.

**The control is as it was, whatever the procedure does to its parameter:**

| In the procedure | The parameter | The parameter afterwards | `Text1` |
|---|---|---|---|
| `Set a = Nothing` | `a`, `a As TextBox`, `a As Control`, `a As Object` | `Nothing` | still, a TextBox |
| `Set a = Text2(0)` | `a`, `a As TextBox` | "two" | still |
| `ReDim a(3)` | `a` | `Variant()` | still |
| `a = 5` | `a` | an Integer | still |

That's so for `P Text1`, `P Me.Text1`, `P (Text1)`, `P Controls("Text1")`, `P Text2(0)`, `P Form2.Text1`, `P .Text1` inside `With Me`, and
`Module2.Fill Text1`, a call that names the procedure's module.

**What goes to the control's own members does reach it.** `a.Text = "new"` sets the box's text, and so does `a = 5` in a parameter
`As TextBox` or `As Object`, where it's a Let to the default property.

**`Me` is as it was too,** given to `a`, `a As Form` or `a As Form1`. So is a form given as `Forms(0)` or `Text1.Parent`. In a class, `Me` given
to `a` or `a As C` stays, `Set a = New C` in the procedure makes an object that goes when the procedure ends, and the caller's own
object goes once. That holds when `Class_Terminate` gives `Me` to a procedure, whether it reads it or sets it to `Nothing`.

**Terminate comes when the last variable goes,** for a form and for a class, whether the procedure given `Me` ended normally, ended in an
error, or had set its parameter to `Nothing`. The copy doesn't hold the object past the call.

**The copy is a variable of the parameter's own type.** Given `Me`, `a As C` refuses an object of another class with 13 and keeps the one it had,
and an untyped `a` takes it. It's the same for a control, for a form, and for the object a Function returned.

**An object put in the parameter goes when the call ends,** whatever was given: `Set a = New D`, with `Text1`, `Me` or `5` given, ByRef or
ByVal, runs D's `Class_Terminate` before the caller goes on, after an error too.

**An element of a `ParamArray` is the same:** with `P Text1` and `Sub P(ParamArray a())`, `Set a(0) = Nothing` and `Set a(0) = Text2(0)` leave `Text1` as it was.
Given a variable that holds the control, the variable is set. **`Me` can't be given to a `ParamArray` at all:** the call raises 438 in a class and
450 in a form, the errors for reading its default.

**`ReDim` lets go of what the variable held,** at once: an object in a Variant, and each object in an array.

| `v` holds an object, or an array of one | Terminate | `v` afterwards |
|---|---|---|
| `ReDim v(2)`, `ReDim v(2) As Long` | at the `ReDim` | the new array |
| `ReDim v(5 To 2)`, error 7 | at the `ReDim` | Empty |
| `ReDim v(-1)`, error 9; `ReDim Preserve v(2)`, error 13 | not | the object, still |
| `b() As C`, or a Variant array, dimensioned again; an element cut off by `ReDim Preserve` | at the `ReDim` | the new array |
| `b() As C`, `ReDim b(5 To 2)` or `ReDim b(-1)`, error 9 | at the `ReDim` | erased |

**An array's objects go in the order they're held in,** the first subscript turning fastest, and all before the next statement: `b(0, 0)`, `b(1, 0)`, `b(0, 1)`,
`b(1, 1)`. It's the same for `b() As C`, a Variant array, an array in a Variant, and a Type's array field, and for `Erase` and `b = Empty`.
**The array is replaced after they've gone.** A `Class_Terminate` that reads `UBound(b)` during `ReDim b(5)` finds the old bound.

**A variable is shared, as any other is:**

| Given | In the procedure | In the caller |
|---|---|---|
| `f`, with `Dim f As Form` | `Set a = Nothing` | `f` is `Nothing` |
| `v`, a Variant that holds the control | `ReDim a(3)` | `v` is a `Variant()` |
| `Form1`, by its name | `Set a = Nothing` | `Form1` is `Nothing`. Naming it again loads a second one: `Forms.Count` is 2, and its `Tag` is empty. |
| a procedure's own parameter, passed on to another procedure | `Set a = Nothing` | `Nothing` in both, and `Text1` is still there |

**`ReDim a(3)` with `a` given a variable `As Control` or `As TextBox`** is 13, and the variable keeps its control.

**In parentheses, an object is its default member.** `P (c)` never gives `c` itself, whatever the parameter is: `a`, `ByVal a`, `a As Variant`, `a As Object`,
`a As Impl`, `a As IHas`, an Optional one or a `ParamArray`.

| `P (x)`, and `Call P((x))` | |
|---|---|
| `x` holds an object whose class has no default member, however `x` is declared; `(GetC())`; `(New Impl)` | 438, at the call |
| `x` is `Nothing` | 91 |
| `x`'s class has a default Property Get returning "dflt" | a String, "dflt". To `a As Object` or `a As Impl` it doesn't compile: Type mismatch |
| `x`'s class has a default Property Get that returns an object | that object |
| `(Text1)`, `(Me.Text1)` | a String, the text. To `a As Object` it doesn't compile |
| `(Controls("Text1"))` | the TextBox |
| `(Me)`, in a form | an object whose `TypeName` is "Object". To `a As String`, 450 |

It's the same wherever an argument can be: a Sub, a Function in an expression, a method called through `Object`, a property's index on either side of `=`, a named
argument, `RaiseEvent`, `CallByName`, a class's default member and `Collection.Add`. Each argument is read in its turn: `Two Say(), (c)` runs `Say` first.

Without them the object goes in: `T New Impl`, `T GetC()`, and `I GetC()`, whose parameter `As IHas` calls the interface's member.

**The rule.** ByRef shares a variable. A control's name on its form, and `Me`, are values, and VB6 passes a copy of a value.

**In HexIDE** each of these does what VB6 does, except that:
- a control in parentheses, a form's `(Me)`, and an object in parentheses given to `Collection.Add` or in `b((c)) = 1`, are given as they are (#8155);
- `ReDim` of a parameter that stands for a typed variable replaces it (#7913);
- a `ParamArray` given `Me` takes it;
- an object that only the call holds, given to a parameter that's then set to something else, goes when the call ends. VB6 lets it go at the `Set`.

**Not measured:** a whole control array given to a parameter, and a control that isn't VB6's own.
