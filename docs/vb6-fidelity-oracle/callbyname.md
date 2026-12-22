## CallByName (2026-10-28, #2519)

Measured on vb6.exe SP6, every row built native and as p-code, which logged the same lines. The oracle VM is an en-GB machine: `Format(1234.5, "Currency")` is `£1,234.50` and a date reads `28/10/2026`. The probe's class:

```vb
Public x As Integer                                    ' a field
Public Property Get P() As Variant / Let P(ByVal v)    ' Let logs "Let P <v>"
Public Property Get O() As Object / Set O(ByVal v)     ' Set logs "Set O"
Public Property Get Item(ByVal i As Integer) As String ' "item " & i
Public Function F(ByVal a As Integer, ByVal b As Integer) As Long   ' a + b
Public Function G(Optional ByVal a As Variant, Optional ByVal b As Integer = 7) As String
Public Function H(ParamArray rest() As Variant) As String           ' "count " & n
Public Sub S(ByVal a As Variant)                       ' logs "S <a>"
Public Sub Twice(ByRef n As Integer)                   ' n = n * 2
```

**What the rows say:**
- `VbGet` 2, `VbLet` 4, `VbMethod` 1, `VbSet` 8. The name is found in any case. **3 (Get and Method together) reads the
  field; 0 and 16 are 438.** An unknown or empty name is 438.
- Arguments are converted as a direct call's are (`"2"` and 3.6 give 6), Optional and ParamArray parameters work, and
  **a ByRef argument is written back** (`n` 4 becomes 8).
- Too few arguments is 449, and too many 450. `VbGet` on a method is 450.
- An object result needs `Set`: without it, a Collection result is 450.
- **The object Nothing is 5, not 91**, and a non-object, a Variant holding 5, is 424. A Variant holding Null as the name
  is 94. (A literal `Null` as the name is VB6's compile-time "Type mismatch"; here it may be refused as the statement
  runs, as `interpreter-core` allows.)
- **A Collection's `Count` is a method:** `CallByName(k, "Count", VbGet)` is 438 and `Item` needs `VbMethod`. Its type
  library declares both as methods, and `CallByName` checks the call type against that.
- A Sub called as a value gives Empty, with no error. `VBA.CallByName` is the same function.

| Expression | Result | Type | Err |
|---|---|---|---|
| `vbGet, vbLet, vbMethod, vbSet` | `2 4 1 8` | String | 0 |
| `CallByName c, "x", VbLet, 5` | `x 5` | | 0 |
| `CallByName(c, "x", VbGet)` | `5` | Integer | 0 |
| `CallByName(c, "X", VbGet) (case)` | `5` | Integer | 0 |
| `CallByName c, "P", VbLet, "hello"` | `P hello` | | 0 |
| `CallByName(c, "P", VbGet)` | `hello` | String | 0 |
| `CallByName c, "O", VbSet, k` | `O Is k True` | | 0 |
| `CallByName(c, "O", VbGet) (object, with Set)` | object | Collection | 0 |
| `CallByName(c, "O", VbGet) (object, without Set)` |  |  | 450 |
| `CallByName(c, "Item", VbGet, 3)` | `item 3` | String | 0 |
| `CallByName(c, "F", VbMethod, 2, 3)` | `5` | Long | 0 |
| `CallByName(c, "F", VbMethod, "2", 3.6)` | `6` | Long | 0 |
| `CallByName(c, "F", VbMethod, 2)` |  |  | 449 |
| `CallByName(c, "F", VbMethod, 2, 3, 4)` |  |  | 450 |
| `CallByName(c, "F", VbGet, 2, 3)` |  |  | 450 |
| `CallByName(c, "G", VbMethod)` | `IsMissing(a) True, b 7` | String | 0 |
| `CallByName(c, "G", VbMethod, 1, 2)` | `IsMissing(a) False, b 2` | String | 0 |
| `CallByName(c, "H", VbMethod, 1, 2, 3)` | `count 3` | String | 0 |
| `CallByName(c, "H", VbMethod)` | `count 0` | String | 0 |
| `CallByName c, "S", VbMethod, "s1"` | `ok` | | 0 |
| `CallByName(c, "S", VbMethod, "s2") (a Sub as a value)` |  | Empty | 0 |
| `CallByName c, "Twice", VbMethod, n (ByRef)` | `n 8` | | 0 |
| `CallByName(c, "Nope", VbGet)` |  |  | 438 |
| `CallByName(c, "Nope", VbMethod)` |  |  | 438 |
| `CallByName(c, "x", 3)` | `5` | Integer | 0 |
| `CallByName(c, "x", 0)` |  |  | 438 |
| `CallByName(c, "x", 16)` |  |  | 438 |
| `CallByName(c, "", VbGet)` |  |  | 438 |
| `CallByName(c, nv (a Variant holding Null), VbGet)` |  |  | 94 |
| `CallByName(o (Nothing), "x", VbGet)` |  |  | 5 |
| `CallByName(five (a Variant holding 5), "x", VbGet)` |  |  | 424 |
| `CallByName k, "Add", VbMethod, "a", "ka"` | `Count 1` | | 0 |
| `CallByName(k, "Count", VbGet)` |  |  | 438 |
| `CallByName(k, "Item", VbMethod, "ka")` | `a` | String | 0 |
| `CallByName(k, "Item", VbGet, 1)` |  |  | 438 |
| `CallByName(Err, "Number", VbGet)` | `0` | Long | 0 |
| `VBA.CallByName(c, "x", VbGet)` | `5` | Integer | 0 |
| `TypeName(CallByName(c, "F", VbMethod, 1, 1))` | `Long` | String | 0 |

## A Collection's methods through CallByName (2026-11-18, #4688)

**The question.** The section above measured `Add` with an item and a key, and `Item` with an index. That leaves the
rest of a Collection's surface through `CallByName`, and whether its errors are `CallByName`'s own or the
Collection's.

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, which logged all 26 rows identically.
- **The setup:**
  - `k` is a module-level `Collection`, and `Fill` makes it hold `"x"` keyed `"kx"` and `"y"` keyed `"ky"`;
  - `C1` is a class with one Public field and no default member;
  - `v` is a Variant and `o` an Object.
- **The read:** each row stops at its first error and logs the error number.

| Setup | Statement | VB6 |
|---|---|---|
| empty `k` | `v = CallByName(k, "Count", VbMethod)` | `TypeName(v)` Long, 0 |
| `Fill` | `CallByName(k, "Count", VbMethod)` | 2 |
| `Fill`, `Set vk = k` (a Variant) | `CallByName(vk, "Count", VbMethod)` | 2 |
| `Fill` | `v = CallByName(k, "Add", VbMethod, "a")` | `TypeName(v)` Empty; `k.Count` 3, `k(3)` "a" |
| `Fill` | `CallByName k, "Add", VbMethod, "b", "kb", 1` | `k.Count` 3, `k(1)` "b", `k("kb")` "b" |
| `Fill` | `CallByName k, "Add", VbMethod, "c", "kc", "kx"` | `k.Count` 3, `k(1)` "c" |
| `Fill` | `CallByName k, "Add", VbMethod, "d", "kx"` | 457 |
| `Fill` | `CallByName k, "Remove", VbMethod, 1` | `k.Count` 1, `k(1)` "y" |
| `Fill` | `CallByName k, "Remove", VbMethod, "ky"` | `k.Count` 1, `k(1)` "x" |
| `Fill` | `v = CallByName(k, "Remove", VbMethod, 1)` | `TypeName(v)` Empty, `k.Count` 1 |
| `Fill` | `CallByName k, "Remove", VbMethod, 5` | 9 |
| `Fill` | `CallByName k, "Remove", VbMethod, "nokey"` | 5 |
| `Fill` | `v = CallByName(k, "Item", VbMethod, 5)` | 9 |
| `Fill` | `v = CallByName(k, "Count", VbMethod, 1)` | **450** |
| `Fill` | `v = CallByName(k, "Item", VbMethod)` | 450 |
| `Fill` | `v = CallByName(k, "Nope", VbMethod)` | 438 |
| `Fill` | `v = CallByName(k, "Item", VbLet, "a")` | 438 |
| `k` holds a `New C1` | `TypeName(CallByName(k, "Item", VbMethod, 1))` | C1 |
| `k` holds a `New C1` | `Set o = CallByName(k, "Item", VbMethod, 1)` | `TypeName(o)` C1, `o Is k(1)` True |
| `k` holds a `New C1` | `Set v = CallByName(k, "Item", VbMethod, 1)` | C1, True |
| `k` holds a `New C1` | `v = CallByName(k, "Item", VbMethod, 1)`, without `Set` | 438 |
| `k` holds a `New Collection` | `TypeName(CallByName(k, "Item", VbMethod, 1))` | Collection |
| `Fill` | `k.Remove 5` (direct) | 9 |
| `Fill` | `k.Remove "nokey"` (direct) | 5 |
| `Fill` | `v = k(5)` (direct) | 9 |
| `k` holds a `New C1` | `v = k(1)` (direct), without `Set` | 438 |

**Readings:**
- **`VbMethod` reaches all four members:**
  - `Count` gives a Long;
  - `Add` takes one to three arguments, including a Before index or key;
  - `Remove` takes an index or a key;
  - `Add` and `Remove` used as values give Empty.
- **The Collection's own errors pass through unchanged,** as the direct calls in the last four rows show: 9 for an
  index out of range, 5 for an unknown key, 457 for a key already used.
- **The arity errors are `CallByName`'s own:** `Count` given an argument and `Item` given none are both 450. A
  late-bound call of `Count` with an argument is 451 ([`collection.md`](collection.md), `o.Count(1)`), so this isn't the late-bound path either.
- **An object item comes back as an object.** It needs `Set`. Without it, the assignment reads the object's default
  member, so a class with none is 438, as the direct `v = k(1)` is, and a Collection, whose `Item` needs an argument,
  is 450, as the section above found for a property.
- `VbLet` on `Item` and an unknown name with `VbMethod` are both 438.

**Not measured:** `Add` with four arguments, or with none; `Remove` with none or two; `VbSet`; omitted arguments.

## A control's and a form's members through CallByName (2026-11-18, #4520)

**The question.** #4508 measured one control member through `CallByName`, a CommonDialog's Color. Does `CallByName` reach a built-in control's and a form's properties and methods generally, and with which errors?

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, which logged all 56 rows identically.
- **The form:** a ListBox `List1`, a ComboBox `Combo1`, a TextBox `Text1` and a PictureBox `Picture1`. Every row ran in `Form_Load`, before the form showed, under `On Error Resume Next`.
- **The helper:** `G what, o, member, kind, args…` ran `v = CallByName(o, member, kind, args…)` into a Variant `v`, through a `ByVal o As Object` parameter, and logged `TypeName(v)` and its value or the error. A statement row is `CallByName …` on its own.

**Properties:**

| Statement | VB6 |
|---|---|
| `CallByName(Text1, "Text", VbGet)`; and `"text"` | String, the text: names are case-insensitive |
| `CallByName Text1, "Text", VbLet, "abc"` | ok; `Text1.Text` is abc |
| `CallByName(Text1, "Left", VbGet)` | **Single** 2400 |
| `CallByName Text1, "Left", VbLet, 300`, then `"400"` | ok; 300, then 400: a String converts |
| `CallByName(Text1, "Name", VbGet)` | String "Text1" |
| `CallByName(Text1, "Visible", VbGet)` | Boolean False (the form hadn't shown yet) |
| `CallByName(Text1, "", VbGet)` | String "abc": an empty name reads the default member, `Text` |
| `CallByName(List1, "ListCount", VbGet)`; `Combo1`'s | **Integer** 2; Integer 0 |
| `CallByName List1, "ListCount", VbLet, 5` | **383** "Set not supported (read-only property)" |
| `CallByName(List1, "List", VbGet, 1)` | String "a" |
| `CallByName List1, "List", VbLet, 0, "zz"` | ok: the index comes first, the value last |
| `CallByName(List1, "List", VbGet)`, no index | **385** "Need property array index" |
| `CallByName(Me, "Caption", VbGet)`; `VbLet, "NewCap"` | String; ok |
| `CallByName(Text1, "Font", VbGet)` into a Variant | String "MS Sans Serif": **the Font's default member**, its Name |
| `Set o = CallByName(Text1, "Font", VbGet)`, `o As Object` | ok; `TypeName(o)` Font |
| `CallByName Text1, "Font", VbSet, f`, `f` a `New StdFont` named Courier New | ok; `Text1.Font.Name` Courier New |
| `CallByName Text1, "Font", VbLet, f` | ok |
| `CallByName(Text1, "Container", VbGet)` into a Variant | **450**: the form's default member needs an argument |
| `CallByName(Me, "Text1", VbGet)` into a Variant | String "abc": the control's default member |
| `Set o = CallByName(Me, "Text1", VbGet)` | ok; `TypeName(o)` TextBox |
| `CallByName(v, "Text", VbGet)`, `v` a Variant holding Text1 | String "abc" |

**Methods:**

| Statement | VB6 |
|---|---|
| `CallByName Text1, "Move", VbMethod, 500, 2500` | ok; at 500, 2500 |
| `CallByName Text1, "SetFocus", VbMethod` | **5**, as `Text1.SetFocus` is before the form shows |
| `CallByName List1, "AddItem", VbMethod, "a"`; `"b", 0` | ok; `[b][a]` |
| `CallByName List1, "AddItem", VbMethod`, no argument | **450** |
| `CallByName List1, "AddItem", VbMethod, "c", 0, 1`, one too many | **450**, and nothing is added |
| `CallByName List1, "RemoveItem", VbMethod, 0` | ok |
| `CallByName List1, "Clear", VbMethod` | ok; `ListCount` 0 |
| `CallByName(Picture1, "ScaleX", VbMethod, 1440, vbTwips, vbPixels)` | Single 96 |
| `CallByName(Me, "TextWidth", VbMethod, "abc")` | Single 270 |
| `CallByName Me, "Move", VbMethod, 800, 900` | ok; the form at 800, 900 |

**The wrong call type, and a missing member:**

| Statement | VB6 |
|---|---|
| `CallByName(Text1, "Foo", VbGet)`, `VbLet, 1`, `VbMethod` | **438** each |
| `CallByName(Text1, "Text", VbMethod)`: a property as a method | **438** |
| `CallByName(Text1, "Move", VbGet, 1, 2)`; `CallByName(List1, "Clear", VbGet)`: a method as a property | **438** |
| `CallByName Text1, "Text", VbSet, "x"`: Set on a String property | **438** |
| `CallByName(Text1, "Text", 3)`: VbGet Or VbMethod | String "abc": read as a property |

**Readings:**
- **`CallByName` on a control or a form reaches its own properties and methods** with the types the control gives them: Single for Left, Integer for ListCount, String for Text.
- **The call type must fit the member.**
  - A method through `VbGet`, a property through `VbMethod`, and `VbSet` on a property that isn't an object are all 438, as an unknown name is.
  - Call type 3 reads a property.
- **A property's own errors pass through:** 383 for a read-only one, 385 for a property array read with no index.
- **Arity is 450, `CallByName`'s own,** in both directions, as #4688 found for a Collection.
- **An object property, read into a Variant without `Set`, gives its default member.** The Font's is its Name, the form's (through `Container`) needs an argument, so 450, and a control's is its value property. With `Set`, it gives the object.
- **A Variant holding the control works as the control does.**

**Not measured:**
- other controls' members;
- `VbSet` with a non-object;
- omitted arguments;
- named arguments to `CallByName` itself.

## The other intrinsic controls, `VbSet`, and a form's own members through CallByName (2026-12-22, #7569, SP6)

**The question.** #4520 measured five controls and a form's built-in members. What do the others do, by name, by an empty name and by
`_Default`? What does `VbSet` do? And does a form's own code answer?

**The probe.** VB6 SP6, `/make` as native code and as p-code, run unelevated on the Win10 guest's console by hexide-docs. The two builds logged the same lines. A row that didn't compile was a project of its own. Each row ran under `On Error Resume Next`, in this order, on a shown `Form1`, so a later row sees what an earlier one stored.

**The controls.** A read shows the value's `TypeName` and the value. A write shows the property read back.

| Call | Result |
|---|---|
| `CallByName(Command1, "Caption", VbGet)` | String Cmd |
| `CallByName Command1, "Caption", VbLet, "new"` | String new |
| `CallByName(Command1, "Style", VbGet)` | Integer 1 |
| `CallByName Command1, "Style", VbLet, 0` | **382** Set not supported at runtime |
| `CallByName(Command1, "Value", VbGet)` | Boolean False |
| `CallByName Command1, "Value", VbLet, 1` | Boolean False |
| `CallByName(Command1, "Cancel", VbGet)` | Boolean False |
| `CallByName Command1, "Cancel", VbLet, True` | Boolean True |
| `CallByName(Command1, "Default", VbGet)` | Boolean False |
| `CallByName Command1, "Default", VbLet, True` | Boolean True |
| `CallByName(Command1, "", VbGet)` | Boolean False |
| `CallByName(Command1, "_Default", VbGet)` | Boolean False |
| `CallByName Command1, "_Default", VbLet, 1` | no error |
| `CallByName(Command1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(Check1, "Caption", VbGet)` | String Chk |
| `CallByName Check1, "Caption", VbLet, "new"` | String new |
| `CallByName(Check1, "Value", VbGet)` | Integer 1 |
| `CallByName Check1, "Value", VbLet, 1` | Integer 1 |
| `CallByName(Check1, "Alignment", VbGet)` | Integer 0 |
| `CallByName Check1, "Alignment", VbLet, 1` | Integer 1 |
| `CallByName(Check1, "", VbGet)` | Integer 1 |
| `CallByName(Check1, "_Default", VbGet)` | Integer 1 |
| `CallByName Check1, "_Default", VbLet, 1` | no error |
| `CallByName(Check1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(Option1, "Caption", VbGet)` | String Opt |
| `CallByName Option1, "Caption", VbLet, "new"` | String new |
| `CallByName(Option1, "Value", VbGet)` | Boolean False |
| `CallByName Option1, "Value", VbLet, 1` | Boolean True |
| `CallByName(Option1, "", VbGet)` | Boolean True |
| `CallByName(Option1, "_Default", VbGet)` | Boolean True |
| `CallByName Option1, "_Default", VbLet, 1` | no error |
| `CallByName(Option1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(Label1, "Caption", VbGet)` | String Lab |
| `CallByName Label1, "Caption", VbLet, "new"` | String new |
| `CallByName(Label1, "AutoSize", VbGet)` | Boolean False |
| `CallByName Label1, "AutoSize", VbLet, True` | Boolean True |
| `CallByName(Label1, "BorderStyle", VbGet)` | Integer 0 |
| `CallByName Label1, "BorderStyle", VbLet, 1` | Integer 1 |
| `CallByName(Label1, "", VbGet)` | String new |
| `CallByName(Label1, "_Default", VbGet)` | String new |
| `CallByName Label1, "_Default", VbLet, 1` | no error |
| `CallByName(Label1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(Frame1, "Caption", VbGet)` | String Fra |
| `CallByName Frame1, "Caption", VbLet, "new"` | String new |
| `CallByName(Frame1, "BorderStyle", VbGet)` | Integer 1 |
| `CallByName Frame1, "BorderStyle", VbLet, 1` | Integer 1 |
| `CallByName(Frame1, "", VbGet)` | String new |
| `CallByName(Frame1, "_Default", VbGet)` | String new |
| `CallByName Frame1, "_Default", VbLet, 1` | no error |
| `CallByName(Frame1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(HScroll1, "Value", VbGet)` | Integer 7 |
| `CallByName HScroll1, "Value", VbLet, 1` | Integer 1 |
| `CallByName(HScroll1, "Min", VbGet)` | Integer 0 |
| `CallByName HScroll1, "Min", VbLet, 2` | Integer 2 |
| `CallByName(HScroll1, "Max", VbGet)` | Integer 100 |
| `CallByName HScroll1, "Max", VbLet, 50` | Integer 50 |
| `CallByName(HScroll1, "SmallChange", VbGet)` | Integer 1 |
| `CallByName HScroll1, "SmallChange", VbLet, 3` | Integer 3 |
| `CallByName(HScroll1, "", VbGet)` | Integer 2 |
| `CallByName(HScroll1, "_Default", VbGet)` | Integer 2 |
| `CallByName HScroll1, "_Default", VbLet, 1` | **380** Invalid property value |
| `CallByName(HScroll1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(VScroll1, "Value", VbGet)` | Integer 8 |
| `CallByName VScroll1, "Value", VbLet, 1` | Integer 1 |
| `CallByName(VScroll1, "LargeChange", VbGet)` | Integer 1 |
| `CallByName VScroll1, "LargeChange", VbLet, 4` | Integer 4 |
| `CallByName(VScroll1, "", VbGet)` | Integer 1 |
| `CallByName(VScroll1, "_Default", VbGet)` | Integer 1 |
| `CallByName VScroll1, "_Default", VbLet, 1` | no error |
| `CallByName(VScroll1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(Timer1, "Interval", VbGet)` | Long 300 |
| `CallByName Timer1, "Interval", VbLet, 500` | Long 500 |
| `CallByName(Timer1, "Enabled", VbGet)` | Boolean True |
| `CallByName Timer1, "Enabled", VbLet, False` | Boolean False |
| `CallByName(Timer1, "", VbGet)` | Boolean False |
| `CallByName(Timer1, "_Default", VbGet)` | Boolean False |
| `CallByName Timer1, "_Default", VbLet, 1` | no error |
| `CallByName(Timer1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(Image1, "Stretch", VbGet)` | Boolean False |
| `CallByName Image1, "Stretch", VbLet, True` | Boolean True |
| `CallByName(Image1, "BorderStyle", VbGet)` | Integer 0 |
| `CallByName Image1, "BorderStyle", VbLet, 1` | Integer 1 |
| `CallByName(Image1, "", VbGet)` | Long 0 |
| `CallByName(Image1, "_Default", VbGet)` | Long 0 |
| `CallByName Image1, "_Default", VbLet, 1` | **13** Type mismatch |
| `CallByName(Image1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(Shape1, "Shape", VbGet)` | Integer 0 |
| `CallByName Shape1, "Shape", VbLet, 2` | Integer 2 |
| `CallByName(Shape1, "BorderColor", VbGet)` | Long -2147483640 |
| `CallByName Shape1, "BorderColor", VbLet, 255` | Long 255 |
| `CallByName(Shape1, "", VbGet)` | Integer 2 |
| `CallByName(Shape1, "_Default", VbGet)` | Integer 2 |
| `CallByName Shape1, "_Default", VbLet, 1` | no error |
| `CallByName(Shape1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(Line1, "X1", VbGet)` | Single 2100 |
| `CallByName Line1, "X1", VbLet, 2200` | Single 2200 |
| `CallByName(Line1, "BorderWidth", VbGet)` | Integer 1 |
| `CallByName Line1, "BorderWidth", VbLet, 2` | Integer 2 |
| `CallByName(Line1, "", VbGet)` | Boolean True |
| `CallByName(Line1, "_Default", VbGet)` | Boolean True |
| `CallByName Line1, "_Default", VbLet, 1` | no error |
| `CallByName(Line1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(Drive1, "Drive", VbGet)` | String c: |
| `CallByName Drive1, "Drive", VbLet, "c:"` | String c: |
| `CallByName(Drive1, "", VbGet)` | String c: |
| `CallByName(Drive1, "_Default", VbGet)` | String c: |
| `CallByName Drive1, "_Default", VbLet, 1` | **68** Device unavailable |
| `CallByName(Drive1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(Dir1, "Path", VbGet)` | String the project's folder |
| `CallByName Dir1, "Path", VbLet, App.Path` | String the project's folder |
| `CallByName(Dir1, "", VbGet)` | String the project's folder |
| `CallByName(Dir1, "_Default", VbGet)` | String the project's folder |
| `CallByName Dir1, "_Default", VbLet, 1` | **76** Path not found |
| `CallByName(Dir1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(File1, "Pattern", VbGet)` | String *.* |
| `CallByName File1, "Pattern", VbLet, "*.bmp"` | String *.bmp |
| `CallByName(File1, "ListCount", VbGet)` | Integer 1 |
| `CallByName File1, "ListCount", VbLet, 3` | **383** Set not supported (read-only property) |
| `CallByName(File1, "", VbGet)` | String |
| `CallByName(File1, "_Default", VbGet)` | String |
| `CallByName File1, "_Default", VbLet, 1` | **53** File not found |
| `CallByName(File1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(Data1, "Caption", VbGet)` | String Dat |
| `CallByName Data1, "Caption", VbLet, "new"` | String new |
| `CallByName(Data1, "ReadOnly", VbGet)` | Boolean False |
| `CallByName Data1, "ReadOnly", VbLet, True` | Boolean True |
| `CallByName(Data1, "", VbGet)` | String new |
| `CallByName(Data1, "_Default", VbGet)` | String new |
| `CallByName Data1, "_Default", VbLet, 1` | no error |
| `CallByName(Data1, "Nope", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(mnuA, "Caption", VbGet)` | String A |
| `CallByName mnuA, "Caption", VbLet, "new"` | String new |
| `CallByName(mnuA, "Checked", VbGet)` | Boolean False |
| `CallByName mnuA, "Checked", VbLet, True` | Boolean True |
| `CallByName(mnuA, "", VbGet)` | Boolean True |
| `CallByName(mnuA, "_Default", VbGet)` | Boolean True |
| `CallByName mnuA, "_Default", VbLet, 1` | no error |
| `CallByName(mnuA, "Nope", VbGet)` | **438** Object doesn't support this property or method |

**Call types, methods and arguments:**

| Call | Result |
|---|---|
| `CallByName Command1, "Move", VbMethod, 50, 60` | 50,60 |
| `CallByName Command1, "SetFocus", VbMethod` | Command1 |
| `v = CallByName(Command1, "SetFocus", VbMethod)` | Empty |
| `CallByName Label1, "Refresh", VbMethod, 1` | **450** Wrong number of arguments or invalid property assignment |
| `CallByName(Command1, "Caption", VbMethod)` | **438** Object doesn't support this property or method |
| `CallByName(Command1, "Refresh", VbGet)` | **438** Object doesn't support this property or method |
| `CallByName(Command1, "Caption", 3)` | String Cmd |
| `CallByName(Command1, "Caption", 0)` | **438** Object doesn't support this property or method |
| `CallByName(Command1, "Caption", VbGet, 1)` | **385** Need property array index |
| `CallByName Command1, "Caption", VbLet (no value)` | **446** Object doesn't support named arguments |
| `CallByName Command1, "Caption", VbSet, "x"` | **438** Object doesn't support this property or method |
| `CallByName Command1, "Name", VbLet, "x"` | **382** Set not supported at runtime |
| `CallByName HScroll1, "Value", VbLet, 9999` | **380** Invalid property value |
| `CallByName HScroll1, "Value", VbLet, "abc"` | **13** Type mismatch |
| `CallByName(Command1, "Font", VbGet).Name` | Font True |
| `CallByName(Command1, "Parent", VbGet)` | Form1 |
| `CallByName(Command1, "Container", VbGet)` | Form1 |

**`VbSet` and `VbLet` with an object.** `p` is a 16 by 16 bitmap from `LoadPicture`. For a picture, the result is its `Type`.

| Call | Result |
|---|---|
| `CallByName Image1, "Picture", VbSet, p` | 1 |
| `CallByName Image1, "Picture", VbLet, p` | 1 |
| `CallByName Image1, "Picture", VbSet, Nothing` | 0 |
| `CallByName Picture1, "Picture", VbSet, p` | 1 |
| `CallByName Picture1, "Picture", VbLet, p` | 1 |
| `CallByName Picture1, "Picture", VbSet, Nothing` | 0 |
| `CallByName Command1, "Picture", VbSet, p` | 1 |
| `CallByName Command1, "Picture", VbLet, p` | 1 |
| `CallByName Command1, "Picture", VbSet, Nothing` | 0 |
| `CallByName Command1, "DragIcon", VbSet, p` | **380** Invalid property value |
| `CallByName Command1, "DragIcon", VbLet, p` | **380** Invalid property value |
| `CallByName Command1, "DragIcon", VbSet, Nothing` | 0 |
| `CallByName Command1, "MouseIcon", VbSet, p` | **380** Invalid property value |
| `CallByName Command1, "MouseIcon", VbLet, p` | **380** Invalid property value |
| `CallByName Command1, "MouseIcon", VbSet, Nothing` | 0 |
| `CallByName Image1, "_Default", VbSet, p` | 1 |
| `CallByName Image1, "_Default", VbLet, p` | 1 |
| `CallByName Image1, "_Default", VbSet, Nothing` | 0 |
| `CallByName Image1, "", VbSet, p` | 1 |
| `CallByName Image1, "", VbLet, p` | 1 |
| `CallByName Image1, "", VbSet, Nothing` | 0 |
| `CallByName VbSet Font, a StdFont` | Arial 14.25 |
| `CallByName VbLet Font, a StdFont` | Courier New |
| `CallByName VbSet Font, Nothing` | **380** Invalid property value |
| `CallByName VbSet Font, a Picture` | **13** Type mismatch |
| `CallByName VbSet Container, Frame1` | Frame1 |
| `CallByName VbSet Parent, Form2` | **383** Set not supported (read-only property) |

**A form's own members.** `Form1` has `Public Pub As Variant`, `Public PubObj As Object`, `Private Priv`, `Public Function Fn(ByVal a As Long)`,
`Public Sub Sb(ByVal a As Long)`, a Public `Prop` with Get, Let and Set, and `Private Sub Hidden()`. The first argument is `Form1`:

| Member and call type | Result |
|---|---|
| `Pub VbGet` | String pub |
| `Pub VbLet` | 5 |
| `Pub VbSet Form2` | Form2 |
| `PubObj VbSet Form2` | Form2 |
| `PubObj VbLet Form2` | **450** Wrong number of arguments or invalid property assignment |
| `Pub VbMethod` | **438** Object doesn't support this property or method |
| `Priv VbGet` | **438** Object doesn't support this property or method |
| `Fn VbMethod 3` | String Fn3 |
| `Fn VbGet 3` | **450** Wrong number of arguments or invalid property assignment |
| `Fn VbMethod no argument` | **449** Argument not optional |
| `Sb VbMethod 4` | Sb4 |
| `v = Sb VbMethod 4` | Empty |
| `Prop VbLet 6` | Let6 |
| `Prop VbGet` | String Let6 |
| `Prop VbSet Form2` | SetForm2 |
| `Hidden (Private) VbMethod` | **438** Object doesn't support this property or method |
| `"" VbGet` | **450** Wrong number of arguments or invalid property assignment |
| `"_Default" VbGet` | **450** Wrong number of arguments or invalid property assignment |
| `"_Default" VbGet, "Command1"` | CommandButton |
| `"Command1" VbGet` | CommandButton |
| `"Command1" VbSet Nothing` | **438** Object doesn't support this property or method |
| `"Command1" VbLet "x"` | **13** Type mismatch |
| `"Command1_Click" VbMethod` | **438** Object doesn't support this property or method |

**What it shows.**
- **An empty name and `_Default` are the control's default member,** on every control tried.
- **A CommandButton's `Value` set to 1 reads back False,** as a button that has been clicked and released would (reasoned).
- **A wrong call type is 438:** `VbMethod` on a property, `VbGet` on a method, `VbSet` on a String property.
- **A read-only or design-time property keeps its own error** when written: 383 or 382.
- **An argument given to a property that takes none is 385,** and `VbLet` with no value is 446.
- **`VbLet` and `VbSet` both store a picture or a Font.** An intrinsic control's object property takes either, but a form's own
  `Public PubObj As Object` takes `VbSet` only: `VbLet` is 450.
- **`VbMethod` is needed for a Function.** `VbGet` on one that takes an argument is 450. A Private member is 438.
- **A form's default member needs its index:** 450 without one, and the control with one.

**Not measured:** a control array's element; `CallByName` with 3 on a method; a `Property Get` with parameters; the OLE container.

## A control array's element, call type 3 on a method, and a property with parameters through CallByName (2026-12-22, #7723, SP6)

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-docs). The two builds logged the same lines. `Arr` is a CommandButton array of two. `k1` is a class with `Fn(a)`, and with Get,
Let and Set `Two(a, Optional b = 7)`. `Form1` has a `Property Get FTwo(a, b)`.

| Call | Result |
|---|---|
| `CallByName(Form1.Arr(1), "Caption", VbGet)`; `"Index"` | the element's Caption; 1 |
| `CallByName Form1.Arr(1), "Caption", VbLet, "new"`; `"Move", VbMethod, 50, 60` | both work |
| `CallByName(Form1, "Arr", VbGet)`; with 1 after it | the array, `TypeName` Object; the element, CommandButton |
| `CallByName Form1.Command1, "Move", 3, 50, 60` | moves it |
| `v = CallByName(Form1.Command1, "Refresh", 3)` | no error, and `v` is Empty |
| `CallByName(k1, "Fn", 3, 2)` | the Function's result |
| `CallByName(k1, "Two", VbGet, 1, 2)`; with 1 alone | `Two(1, 2)`; `Two(1)`, with `b` 7 |
| `CallByName(k1, "Two", VbGet)`; with 1, 2, 3 | 449; 450 |
| `CallByName k1, "Two", VbLet, 1, 2, 5`; `VbLet, 1, 5` | `Two(1, 2) = 5`; `Two(1) = 5` |
| `CallByName k1, "Two", VbSet, 1, 2, Form1` | `Set Two(1, 2) = Form1` |
| `CallByName(Form1, "FTwo", VbGet, 1, 2)` | the form's own property |

**What it shows.** The last argument of a `VbLet` or `VbSet` is the value, and those before it are the indexes. Call type 3,
`VbGet + VbMethod`, reaches a method as it reaches a property.

## Call types 0 to 8 on a form's and a class's own members, and moving a control array's element (2026-12-22, #7569, `/make`, native and p-code, and IDE, SP6)

**The question.** The call type is a set of flags: `VbMethod` 1, `VbGet` 2, `VbLet` 4, `VbSet` 8. What does 3, a method
or a property, reach, and does it take arguments? What do the others raise?

**The probe.** The same members in a form and in a class, run on the Win10 guest's console on 2026-12-22 (hexide-docs),
as native code, as p-code and in the VB6 IDE. The form and the class agreed in every row.
`Two(ByVal a, Optional ByVal b = 7)` returns `10 * a + b`, and `Fn(a)` returns `a + 1`. An error number in the table, or
the value:

| Member | 1, `VbMethod` | 2, `VbGet` | 3 | 0 |
|---|---|---|---|---|
| `F`, a public Integer field | 438 | 5 | 5 | 438 |
| `One`, a Property Get | 450 | 5 | 5 | 438 |
| `Two`, with 1 | 450 | 17 | 17 | 438 |
| `Two`, with 1 and 2 | 450 | 12 | 12 | 438 |
| `Two`, with nothing | 450 | 449 | 449 | 438 |
| `Fn`, a Function, with 1 | 2 | 450 | 2 | 438 |
| `Fn0`, a Function of no arguments | 9 | 450 | 9 | 438 |
| `Nope`, which isn't there | 438 | 438 | 438 | 438 |

- **3 reaches both, arguments included:** a property as 2 does, and a Function as 1 does.
- **1 on a property is 450, and on a public field 438.** 2 on a Function is 450.
- **0 is 438 for everything.** So are 5 and 6, `VbMethod` or `VbGet` with `VbLet`, on `F` and `Two`.
- **4 and 8 with no value:** on `F` 446, and on `Two` with 1, 449 for a Let and 450 for a Set.

**The result is a Variant under 2 and 3 alike.** With `F` holding 5, `CallByName(x, "F", n) < v` with `v = "2"` is True,
and `* 7000` is 35000, a Long.

**A public Variant field takes `VbLet` and `VbSet` whatever it holds,** an array, a number or Empty: 5 replaced the
array, and so did `Form1`.

**A control array's element, moved.** `Load Arr(1)`, then `Set Form1.Arr(1).Container = Form1.Frame1`, or the same by
`CallByName` with `VbSet`, shown before the move or after it:

| Read | All four |
|---|---|
| `Arr(1).Container.Name`; `GetParent` of its window | `Frame1`; the Frame |
| then `Unload Arr(1)` | no error. The window is gone, `Controls.Count` is one less, and `Arr.UBound` is 0 |

## Every name a control's list leaves out, written and called, and the hidden methods (2026-12-22, #7569, `/make`, native and p-code, SP6)

**The question.** [Does a running control answer a name its list leaves
out?](a-controls-name-and-index-at-run-time.md#does-a-running-control-answer-a-name-its-list-leaves-out-2026-11-23-5443-sp6)
*read* every such name, and left writes and calls open. It also left open what the hidden `AddItem`, `RemoveItem` and
`Clear` do, which fifteen of the lists have though the control doesn't.

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on
2026-12-22 (hexide-docs). The two builds logged the same lines. One control of each of 20 intrinsic classes, all but the
OLE container, was given every one of the 210 names in `VB6-members.jsonl` that its own list leaves out: 121 names for a
PictureBox, up to 200 for a Timer. Each went through `CallByName` five ways: `VbMethod` with no argument and with one,
`VbLet` with 1, `VbSet` with a form, and 3.

**Every one of them is 438, but for the Timer's `Left` and `Top`:**

| The Timer's `Left` or `Top` | Error |
|---|---|
| `VbGet`, or 3 | 393, "Get not supported at runtime" |
| `VbLet` | 382, "Set not supported at runtime" |
| `VbMethod`, or `VbSet` with a form | 438 |

**The hidden methods,** on a Label, a TextBox, a Frame, a CommandButton, a CheckBox, an OptionButton, both scroll bars,
a Timer, the three file lists, a Shape, a Line and an Image. All fifteen gave the same answers:

| Call | Error |
|---|---|
| `AddItem` with one argument; `RemoveItem` with one; `Clear` with none | 438 |
| `AddItem` with none, or with three; `RemoveItem` with none; `Clear` with one | **450** |
| `Clear` with `VbGet` or `VbLet` | 438 |
| `o.AddItem "x"` and `o.Clear`, late-bound | 438 |

**A Shape's and a Line's hidden `Drag`,** with 0: no error.

**So for `CallByName`, a control's list decides,** with two exceptions: the Timer's `Left` and `Top`, which it leaves
out, and the three hidden methods, which it has. The number of arguments is checked before the method is refused
(discriminating: `Clear` with one argument, 450 where `Clear` is 438; rules out the control simply lacking the method).

**Not measured:** the OLE container; `Drag` with other arguments; names in no intrinsic control's list.
