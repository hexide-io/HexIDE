## What parentheses give of an object (2026-12-24, #8155)

**The question.** `P (Text1)` gives `P` the text, because parentheses read the default member
([the ByRef page](a-control-given-to-a-byref-parameter.md)). But `P (Controls("Text1"))` gives it the TextBox. What decides, and does
it hold where the parentheses aren't an argument's?

**The probe.** VB6 SP6, `/make`, 210 programs, each a project of its own, built as native code and as p-code. `U(a)` printed what its
parameter was. Form1 has `Text1`, which holds "still", and `Text2(0)`, which holds "two". `K` is a class with no default member, and `KD`
one whose default member is "dflt". The two builds agreed on every row here, except where the table says so.

**The rule.** Parentheses read the default member of the object inside, with one exception: what a call hands back in a **Variant** goes on
as it is.

| Inside the parentheses | `U (x)` |
|---|---|
| a control by its name: `Text1`, `Me.Text1`, `Me!Text1`, `Text2(0)`, `Form2.Text1`, `.Text1` in `With Me` | its value |
| a variable: a local, a `Static`, an undeclared one, a parameter, a module's; `As TextBox`, `As Control`, `As Object` or a Variant | its value |
| an array's element, a `ParamArray`'s, a Type's field, whatever its type | its value |
| a function or a property `As TextBox` or `As Object`; a form's `Public PO As Object`, read as `Me.PO` | its value |
| `x(1)(1)`: an array in a Variant array, and a Collection in a Collection | its value |
| a function or a property that returns a Variant | **the object** |
| any member read late-bound: `o.Text1`, `o.GetK()`, whatever type it returns | **the object** |
| a Collection's item: `c(1)`, `c.Item(1)`, `c!k`, `c(1).Item(1)` | **the object** |
| `Controls("Text1")`, `Me.Controls("Text1")`, `Forms(0)` | **the object** |
| a form's or a class's public Variant, read through the object: `Me.PV`, `h.V`. By its own name, `PV`, it's a variable | **the object** |
| `IIf(…)`, `Choose(…)`, `CVar(Text1)`, `CallByName(…)` | **the object** |

`((x))` is the same as `(x)`. With `K` in place of the control, "its value" is error 438, and with `Nothing` it's 91. A call that hands back
`Nothing` in a Variant gives `Nothing`.

**Each control's value** is its default member, with its type:

| | |
|---|---|
| `Label1`, `Frame1` | the caption, a String |
| `Text1`, `Combo1`, `List1` | the text, a String |
| `Command1`, `Option1` | `Value`, a Boolean |
| `Check1`, `HScroll1` | `Value`, an Integer |
| `Timer1` | `Enabled`, a Boolean |
| `Line1` | `Visible`, a Boolean |
| `Shape1` | `Shape`, an Integer |
| `Picture1`, `Image1` | the picture's handle, a Long. 0 with no picture |
| `Drive1`, `Dir1`, `File1` | `Drive`, `Path` and `FileName`, Strings |
| `Text1.Font` | the font's name, a String |
| `Err` | its number, a Long |
| `Screen`, `App`, `Clipboard` | 438 |
| `Controls`, `Forms` | 450 |

**A form's value is its `Controls`.** `(Me)`, `(Form1)`, `(f)` with `f` a `Form` or a `Form1`, and `(Text1.Parent)` give an object whose `TypeName` is
"Object": it `Is Controls`, and `a.Count` and `a("Text1")` work on it. `S (Me)`, with a String parameter, is 450, and so is `(f)` when `f`
is `As Object` or a Variant, and `(Text1.Container)`.

**It isn't about arguments.** The same is read wherever parentheses are:

| | |
|---|---|
| `TypeName((Text1))`, `VarType((Text1))`, `IsObject((Text1))` | "String", 8, False |
| `TypeName((k))` with `k` a `K`; `CStr((k))`; `v = (k)` | 438 |
| `TypeName((c(1)))`, `c` a Collection | "TextBox" |
| `v = Array((Text1))`, `c.Add (Text1)`, `v = IIf(True, (Text1), 0)` | the text |
| `v = Array((k))`, `c.Add (k)` | an error, and nothing is added. `Array` gives 13 and not 438 |
| `c.Add (c(1))` | the control |

**`Set`, `Is` and `With` take a Variant's object.** With `w` a Variant that holds `Text1`, `Set v = (w)` sets the control, `(w) Is Text1` is True and
`With (w)` works on it, though `U (w)` gives the text. A variable `As Object` doesn't have that: `Set v = (o)` and `With (o)` are 424.

**What doesn't compile:** `Set v = (Text1)`, "Object required"; `(Text1) Is Text1` and `(t) Is Nothing`, "Type mismatch"; `O (Text1)` with a parameter
`As Object`, "Type mismatch", where a variable `As Object` or a Variant is 424 as it runs; `With (Text1)`; `For Each x In (c)` and
`TypeOf (w) Is TextBox`, "Syntax error".

**The two builds differ** in one row: `O (GetK())` and `O (c(1))`, a Variant's object given to a parameter `As Object`, work as p-code, and are 424 as
native code.

**In HexIDE** each does what VB6 does as p-code, except that:
- a line that VB6 won't compile raises an error as it runs, or runs;
- `Array((k))` is 438;
- `With (w)` isn't read;
- a control whose default member HexIDE doesn't have is refused by name.

**Not measured:** a UserControl in parentheses, which is given as it is, and the controls of `MSCOMCTL.OCX` and the other libraries.
