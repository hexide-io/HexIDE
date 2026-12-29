## An object given to a Property Let, without Set (2026-12-25, #8946, SP6)

**The obvious guess is that `x.P = h` reads the default member of `h`, as `v = h` does, and gives `P` that value. VB6 gives `P` the
object.** What the parameter of the Property Let is declared as decides: a Variant or any kind of object gets the object itself, and
only a plain type, such as `Long`, gets the default member's value.

**The question.** HexIDE read the default member for every assignment to a member, before it knew what the member was. A Property Let
`As Variant` got the number 5 for a `Held`, without a word, and one `As Object` or `As Held` raised 424.

**The probe.** 37 Sub Main programs, nine small ones for what doesn't compile, made with `/make` as p-code and as native code, and run on the Win10 guest's console. Each
property logs `TypeName` and `IsObject` of what it got, and each statement its error. The two builds agree on every row but the order
at the end.
- `Held` has a default `Property Get Value() As Long`, which returns 5. `Plain` has no default member.
- *Early* is a receiver declared as its class, *late* one declared `As Object`.

### By the parameter's type

| `P` is declared | early, `x.P = h` | late, `x.P = h` | late, `x.P = plain` | late, `x.P = 5` |
|---|---|---|---|---|
| `(ByVal q As Held)` | the object, a `Held` | the object, a `Held` | error 13 | error 13 |
| `(q As Held)` | the object, a `Held` | the object, a `Held` | error 13 | error 13 |
| `(ByVal q As Object)` | the object, a `Held` | the object, a `Held` | the object, a `Plain` | error 13 |
| `(ByVal q As Variant)` | the object, a `Held` | the object, a `Held` | the object, a `Plain` | a value, `Long` |
| `(ByVal q As Long)`, beside a `Property Set (ByVal q As Held)` | a value, `Long` | a value, `Long` | error 13 | a value, `Long` |

- A `Property Set` beside the Let changes nothing: the Let runs.
- Early-bound, `x.P = n` with `n As Long` and `P` `As Held` doesn't compile: "Type mismatch". An `As Held` variable given to a `P` `As Plain` does, and is
  error 13.
- Early-bound, `x.P = plain` with `P` `As Long` is error 438, also from an `As Object` variable. Late-bound it's 13.
- `ByVal q As Double`, `Date`, `Boolean` and an Enum get the value as well, converted. Late-bound, a `Plain` given to a Double or an Enum is 13.

### By the value

| Given | `As Variant` | `As Object` | an object type of its own | a plain type |
|---|---|---|---|---|
| `Form1.Text1`, a TextBox holding "abc" | the object, a `TextBox` | the object, a `TextBox` | `As TextBox`, `As Control`: the object, a `TextBox` | `As String`: a value, `String`; `As Double`: error 13 |
| `Form1` | the object, a `Form1` | the object, a `Form1` | `As Form`, `As Form1`: the object, a `Form1` | not run |
| a Collection | the object, a `Collection` | not run | `As Collection`: the object, a `Collection` | not run |
| `Form1.Font` | not run | not run | `As StdFont`: the object, a `Font` | not run |
| `Form1.Picture` | not run | not run | `As StdPicture`, `As IPictureDisp`: the object, a `Picture` | not run |
| a `Held` variable that is Nothing | Nothing | Nothing | `As Held`: Nothing | `As Long`: error 91, late-bound error 13 |

- Each was run early and late, and gave the same but where it's said. `Form1` for a Variant and an Object was run late only. Early-bound, a
  Variant that is Nothing goes as the `Held` variable does.
- Late-bound, an object of another class is 13 for `As Held`, `As StdFont`, `As StdPicture`, `As Collection` and `As Form`.

### However the property is reached

Each of these gives the four properties the same as `x.P = h` does, the object for `Variant`, `Object` and `Held` and the value for `Long`:
- with an index, `x.P(1) = h`, early and late;
- `.P = h` in `With x`;
- `Me.P = h` and a bare `P = h` in the class's own code, and `CallByName x, "P", VbLet, h`;
- a property of a standard module, `P = h` and `M.P = h`, and one of a form, `Form1.P = h`;
- through an interface, `Dim x As IFoo`;
- a UserControl's property, set from the form it's placed on, `Form1.UC1.P = h`, or through a variable `As UC`, `As Control` or `As Object`, and
  a bare `P = h` in its own code. `As Control` counts as late-bound: a `Plain` for a Long is 13 there. Its `Tag`, which belongs to the container,
  takes the value.

Run for `As Variant` alone, and handed the object too: `Let x.P = h`, a `ByRef` parameter, and `x.P = a(0)` and `c(1)`, from an array and a
Collection.

Late-bound, a property with a Set and no Let is error 450.

### A default property

With `DVar`, `DHel` and `DLng` for classes whose default property's Let takes a Variant, a `Held` and a `Long`:

| Statement | `DVar` | `DHel` | `DLng` |
|---|---|---|---|
| `x = h`, `x` declared as the class | the object, a `Held` | the object, a `Held` | not run |
| `x = h`, `x As Object` | the object, a `Held` | the object, a `Held` | not run |
| `a(1) = h`, an array of the class | the object, a `Held` | the object, a `Held` | a value, `Long` |
| `w.F = h`, with `Public F As` the class | **a value, `Long`** | **error 13** | a value, `Long` |

- **A class's Public variable is the exception.** VB6 reads the default member of `h` before the variable's own default property runs, early
  and late, and whether the variable is declared as the class or `As Object`. A `DHel` there gets a Long, which is 13.
- `a(1) = h` with `a() As Object`, a module's Public variable `M.X = h`, a Property Get that returns a `DVar`, and a Function's result,
  `MakeDVar() = h`, give the object. So do an array of a module, `M.a(1) = h`, and a variable declared `As New DVar`.
- `x = plain` with a `DLng` is error 438 early and error 13 late. `x = h` with `x` Nothing is error 91.
- A Public Variant field, `w.V = h`, holds the value 5 afterwards, a Long, also where it held a `DVar` before.

### A default property with an index

`Property Let Item(ByVal k As Variant, ByVal q As T)` as the default member, as a class of the program's own that stands for a list has it:

| Statement | `q As Variant` | `q As Object` | `q As Held` | `q As Long` |
|---|---|---|---|---|
| `b(1) = h`, `b` declared as the class | the object, a `Held` | the object, a `Held` | the object, a `Held` | a value, `Long` |
| `b(1) = h`, `b` `As Object` | the object, a `Held` | the object, a `Held` | the object, a `Held` | a value, `Long` |
| `b(1) = h`, `b` in a Variant | the object, a `Held` | the object, a `Held` | the object, a `Held` | a value, `Long` |

- `b!k = h`, and `!k = h` in `With b`, give a Variant parameter the object, too, and so does an index that a Property Get leaves to what it
  returns, `x.Items(1) = h`, whether that is declared as the class or `As Object`.
- An array's element `As Variant` is no default property: `a(1) = h` puts the value 5 there, also where it held a `DVar`.

Where the object with the index comes from changes nothing about that, only when something goes wrong, and when the object is made. From four
more probes, 378 rows, 2026-12-26, for `("x") = h` and `("x") = plain` after each of these. *Made* is the object's `Class_Initialize`, *default
read* that of `h`:

| What the index stands on | `q As Held`, given `h` | `q As Held`, given `plain` | `q As Long`, given `h` | `q As Long`, given `plain` |
|---|---|---|---|---|
| `b`, declared `As New` the class, at its first use | made, the object, a `Held` | error 13 | default read, made, a value, `Long` | error 438 |
| `b`, declared as the class, holding Nothing | error 91 | error 13 | default read, error 91 | error 438 |
| `a(0)` of the class, `F()` as the class, a module's `M.b` as the class | the object, a `Held` | error 13 | default read, a value, `Long` | error 438 |
| `a(0)` of the class, holding Nothing | error 91 | error 13 | default read, error 91 | error 438 |
| `a(0)`, `F()` and `M.b` declared `As Object` or `As Variant`, a class's Public variable, declared `As Object` or reached late | the object, a `Held` | error 13 | default read, a value, `Long` | error 13 |
| a class's Public variable, reached late, holding Nothing | error 438 | error 438 | error 438 | error 438 |

- `q As Variant` and `q As Object` go as `q As Held` does, except that they take the `plain` too.
- **Early-bound, an object of the wrong class is 13 before the statement looks at anything else:** before an object `As New` is made, and where `b`
  is Nothing. `b.P = plain` with `P` `As Held` does the same.
- Reached late, `s.F("x") = h` with `Public F As New` the class makes the object first and then reads the default member of `h`. So does
  `.Item("x") = h` in `With b`. `b.Item("x") = h` reads it first, as `b("x") = h` does.
- An array in a class's Public Variant, reached late, is 451 for `so.VA(1) = h`, and so is a number there. Nothing is read. `va(0)(1) = h`, with an array in
  an element of `va`, puts the value there.
- **With several index groups, what's declared for the one before the last decides.** `x.Items(1)("k") = h`, `a(0)(1)("k") = h` and
  `M.F()("k") = h` go as a variable of that class does where the Property Get, the array or the Function is declared as the class: `As Long`, `h` is
  read first and `plain` is 438, and `As Held`, `plain` is 13, all before `Items` runs. Where one of them is declared `As Object` or `As Variant`,
  or `x` is an object variable, `Items` runs first, then `h` is read, and `plain` is 13 in both.
- Reached through `As Object` or a Variant, Nothing is error 91 and an Empty element error 13, whatever is given, without its being read.
- That is p-code's order. Native code makes the object of an early-bound `As New` variable before anything else in the statement, also where the
  statement then fails with 13 or 438. It also runs `Items` before it looks at `h` or `plain`.

### A module's own property (2026-12-26, native and p-code)

A property of a standard module does the same as a class's, written bare or with the module's name: 261 statements with a Let that takes a Variant, an Object, a class, a Long or a
String, with a Get beside it, with an index and with Optional ones, each given an object with a default member, one without, and one in a Variant.

### Where the receiver isn't a plain variable

One more probe, 407 rows, 2026-12-26. `h` is a `Held`, whose default member is read first where that's said, and `plain` a `Plain`.

**A ByRef parameter `v As Variant` that shares an object variable of the caller's.** `v = …` goes to the default member of the object in it, and the
caller's variable keeps its object, whatever is given. The value is always read first, as for any Variant:

| The caller's variable | `v = h` | `v = plain` | `v = n`, Nothing | `v = 5` |
|---|---|---|---|---|
| `As Plain`, or `As Object` holding a `Plain`; an element or a field too | default read, error 438 | error 438 | error 91 | error 438 |
| either of them, holding Nothing | default read, error 91 | error 438 | error 91 | not run |
| `As DVar`, or `As Object` holding one; an element or a field too | default read, a value, `Long` | error 438 | error 91 | a value, `Integer` |
| `As DHel` | default read, error 13 | error 438 | error 91 | not run |

A Variant of the caller's takes the value, and its object goes.

**A parameter `x As Object` or as a class, ByVal or ByRef, and a Function's own name** take `x = h` as a variable of that type does.

**A Type's field:** `t.b("k") = h`, `t.a(1) = h` and `t.d = h` do what `b("k") = h`, `a(1) = h` and `d = h` do, and so with Nothing in the field.

**What a class's Function returns** takes the object as what a Property Get returns does: `w.F = h`, `w.F() = h`, `w.M(1) = h` and `w.M(1)("k") = h`. Late-bound,
`o.F() = h` F runs and its result's Let gets the object, a `Held`, but **without the parentheses, `o.F = h` is error 450** and F isn't run.

**Through an interface, with an index:** `i("k") = h` with `i As IVar` hands `IVar_Item` the object itself, a `Held`.

**A receiver found as the program runs** needn't be a variable `As Object`. `oa(0).P = h`, `x.Child.P = h`, `F().P = h`, `M.o.P = h`, `c(1).P = h` with a Collection and
`t.o.P = h` are late-bound where the element, the member or the Function is declared `As Object`: with `P` `As Long`, `plain` is
error 13, and Nothing there is
error 91 without `h` being read. An element that is Empty is error 424, without it as well.

**A class without a default member** raises this before the value is read, whatever the value is, for a variable, an array's element and a Type's field: error 438.
What a Property Get or a Function returns runs first, and then it's the same: F runs, error 438.
Late-bound with parentheses, `o.G() = h` runs a Property Get twice before that error: get runs, get runs, error 438.

**With two index groups on an array of a class,** `a(Ix())(Ik()) = V()`, p-code runs `V()`, then `Ik()`, then `Ix()`. Native code runs `Ix()`, `V()`, `Ik()`.

**One row resisted explanation.** In a `Function F() As Variant` that holds a `Plain`, `F = h` raises nothing, and `TypeName(F)` is "Empty" afterwards. With a
`DVar`, a `DHel` or a `DLng` in it, it's "Long". Only `Plain` has a `Class_Terminate`, which runs as the object goes.

### A module's Function on the left side

`F = v`, `F() = v`, `F(1) = v` and `M.F() = v` run F, and the default member of what it returns takes the value. The same goes for `F().P = v` and
`M.F().P = v`, and in a class's code for the class's own Functions. Two more probes, 194 and 334 rows, 2026-12-26:

| F is declared, and returns | `F() = h` | `F() = plain` | `F() = 5` |
|---|---|---|---|
| `As DVar` | F runs, the object, a `Held` | F runs, the object, a `Plain` | F runs, a value, `Integer` |
| `As DLng` | default read, F runs, a value, `Long` | error 438 | F runs, a value, `Long` |
| `As Variant` or `As Object`, a `DVar` | F runs, the object, a `Held` | F runs, the object, a `Plain` | F runs, a value, `Integer` |
| `As Variant` or `As Object`, a `DLng` | F runs, default read, a value, `Long` | F runs, error 13 | F runs, a value, `Long` |
| `As Variant` or `As Object`, Nothing | F runs, error 91 | F runs, error 91 | F runs, error 91 |
| `As Variant`, 3 | F runs, error 424 | F runs, error 424 | F runs, error 424 |

With a class declared, the default member is read before F runs, and so is the error for a value without one. The value comes before F's own argument: `F(Ix()) = V()` as DLng is
value, default read, index, F runs, a value, `Long`. That order is p-code's. Native code runs F first in some of these rows.

**In F's own code** `F = v` is its result, and `F(1) = v` calls F again, also as `M.F(1) = v`. Measured for a Function `As Variant` that holds an object; not for one that holds an array.

**An index that F doesn't take** goes to the default member of what it returns: `F("k") = h` as BVar is F runs, the object, a `Held`. Late-bound, `o.F("k") = h` is F runs, error 451.

**What VB6 doesn't compile** (native and p-code alike):

| | |
|---|---|
| `F() = 5`, `F = 5` or `F(1) = 5`, with F `As Long`, `As String` or `As Long()` | "Function call on left-hand side of assignment must return Variant or Object" |
| `F = 5`, with F `As Object` and an argument that isn't Optional | "Argument not optional" |
| `F = 5`, with F a Sub | "Expected Function or variable" |

### What a Property Get returns

`g.G = V()`, where G has no Let. `V()` returns an object whose default member logs that it's read:

| G returns | early | late |
|---|---|---|
| a `DVar`, declared `As DVar` | value, getter, the object, a `Loud` | value, getter, the object, a `Loud` |
| a `DVar`, declared `As Object` | value, getter, the object, a `Loud` | value, getter, the object, a `Loud` |
| a `DVar`, declared `As Variant` | value, getter, the object, a `Loud` | value, getter, the object, a `Loud` |
| a `DLng`, declared `As DLng` | value, default read, getter, a value, `Long` | value, getter, default read, a value, `Long` |
| a `DLng`, declared `As Object` | value, getter, default read, a value, `Long` | value, getter, default read, a value, `Long` |
| a `DLng`, declared `As Variant` | value, getter, default read, a value, `Long` | value, getter, default read, a value, `Long` |
| a `Plain`, declared `As Object` | value, getter, error 438 | value, getter, error 438 |

### Late-bound, for a plain type

**The property reads the default member itself then, and whatever goes wrong there is 13.** For a parameter `As Long` through an `As Object`
variable, that is 13 for Nothing, a `Plain`, a Collection, `Form1` and a TextBox with "abc" in it, with an index as well. It's the same for a
default property reached through an `As Object` variable, and for one in a class's Public variable, whatever that is declared as:
`w.F = 5` with a default property that takes an Object is error 13. Early-bound, `x.P = c` with a Collection for a Long doesn't compile, "Argument not
optional".

### A picture

A picture's default member is its `Handle`, a Long. With `LoadPicture("t.bmp")` for the value:

| The property | gets |
|---|---|
| `Property Let Pict(q)` of a form, `Form1.Pict = …` | the object, a `Picture` |
| the same of a class | the object, a `Picture` |
| `(ByVal q As StdPicture)` of a form, and of a class through `As Object` | the object, a `Picture` |
| `(ByVal q As Long)` of a form | a value, `Long` |
| a UserControl's `Pict(q)`, `Form1.UC1.Pict = …`, and its `(ByVal q As StdPicture)` given `Form1.Picture`, neither with a Property Set | **error 450** |
| a class's `Public Fld As Variant` | the value: it holds a Long afterwards |

No rule is known for the 450 of a UserControl. A `Held` and a TextBox go into the same kind of property there without an error.

### In parentheses

From a second probe of 984 rows, made for #8155 on 2026-12-26, native and p-code alike: `x.P = (v)` with a Variant hands the object over as `x.P = v` does.
`x.P = (o)` with an `As Object` variable, or a Function `As Object`, gives the value: 5, or 438 without a default member, 91 for Nothing and 450
for a Collection.

### How long it lives

A property that keeps the object, `Set m = q`, given `Make()`, which returns a new one: the object lives until the property lets go of it. The second
`k.Item = Make()` ends the first object, and `Set k = Nothing` the second, early and late, for a parameter `As` the class and `As Variant`.

### The order

`V()` returns an object whose default member logs that it's read, and `R()` the receiver, declared as its class. This is p-code's order.
Native code calls `R()` before `V()`.

| Statement | What runs, in order |
|---|---|
| `R().PVar = V()` | value, receiver |
| `R().PLng = V()` | value, default read, receiver |
| `RObject().PVar = V()` | value, receiver |
| `RObject().PLng = V()` | value, receiver, default read |
| `Nothing .PVar = V()` | value, error 91 |
| `Nothing .PLng = V()` | value, default read, error 91 |
| `late Nothing .PVar = V()` | value, error 91 |
| `late Nothing .PLng = V()` | value, error 91 |
| `late no such member = V()` | value, error 438 |
| `early field V = V()` | value, default read |

- Early-bound, the default member is read before the receiver, and only where the parameter wants a plain type. Late-bound it's read after the
  receiver, so a receiver that is Nothing is 91 without it, and so is a member that isn't there, with 438.
- **A default property with an index, late-bound, is in another order:** `b(Ix()) = V()` with `b As Object` runs `Ix()` before `V()`, native and
  p-code. Early-bound p-code runs `V()` first.

**What HexIDE does with it.** It gives each property what VB6 gives it. It refuses, as not implemented, `b!k = h` on a class, a record's field declared `As New` (#7121), and a picture's `Handle` (#2626), so a Long gets no picture. It differs here:
- `b(Ix()) = V()` late-bound runs `V()` first.
- `F = h` in a Function `As Variant` that holds a `Plain` leaves a Long there, where VB6 leaves Empty.
- A picture for a UserControl's Property Let goes in, where VB6 raises 450.
- An early-bound receiver with side effects of its own runs before the default member is read, where some class has a property of the same name
  that can take an object.

**Not run:** a Property Let of an OCX.
