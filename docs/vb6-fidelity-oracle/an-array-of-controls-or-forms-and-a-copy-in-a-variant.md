## An array of controls or forms: what its elements take, and a copy in a Variant (2026-12-30, #9129, `/make`, native and p-code, SP6)

**The question.** `Dim boxes(2) As TextBox`, and then `Set boxes(1) = o`, where `o` holds a CommandButton. Does an element keep to its type as a variable does? And when the whole array has gone into a Variant?

**The probe.** VB6 SP6 (6.00.9782), `/make` native and p-code, on a Windows 10 guest (US English), 1,313 rows in two tables. The first: ten types (`TextBox`, `VB.TextBox`, `CommandButton`, `Control`, `Form`, `Form1`, `MDIForm`, `Object`, a class of the project, `Collection`), seven values, a variable and five kinds of arrays, the value out of an `Object` and out of a Variant. The second: an array of nine of these types put into a Variant in fourteen ways, and then its element 1 set. Native and p-code gave the same but for 20 rows, named below.

### What an element takes

| Declared | takes | anything else |
|---|---|---|
| `As TextBox`, `VB.TextBox`, `CommandButton` | that control | 13 |
| `As Control` | each control | 13, forms too |
| `As Form` | each form | 13 |
| `As Form1` | Form1's | 13, Form2 too |
| `As MDIForm` | nothing that was tried: no MDI form was there | 13 |
| a class, `As Collection` | its own objects | 13 |
| `As Object` | all | |

- **An element does exactly as a variable of the type.** So for `Dim a(2)`, `Dim a()` with `ReDim`, `ReDim a(2) As`, two dimensions, `Static`, an array of the module and one in a Type. Nothing is always taken, and after a 13 the element keeps what it had. (discriminating: `Set a(1) = o` with a CommandButton; rules out an array whose elements are plain Objects)
- Written straight, `Set a(1) = Form1.Command1`, it compiles and raises 13 too.
- **A parameter `x() As TextBox` keeps to its type:** `Set x(1) = o` inside raises 13. An array `As CommandButton` for it doesn't compile, "ByRef argument type mismatch".
- `TypeName` of such an array is `Object()` whatever the type, `VarType` 8201, and an element that's still empty is `Nothing`.
- `For Each` goes over all elements, the empty ones as Nothing. Over a dynamic array without `ReDim` it's error 92.
- `a(1) = "new"` goes to the TextBox's Text. On an empty element it's 91.

### In a Variant, the elements take any object

| The array `a` goes into | `Set` of a wrong object there | `a(1)` afterwards |
|---|---|---|
| `v = a`; a Static one; the module's; `w = v`; a function's result | taken | as before |
| a Type's field, `u.V = a`; the same in an array of Types | taken | as before |
| an element, `w(0) = a`, of a fixed or a `ReDim` array; a Type's array of Variants | taken | as before |
| `v = Array(a)` | taken | as before |
| a class's `Public V As Variant` | taken | as before |
| a `ByVal x As Variant` parameter | taken | as before |
| **a `ByRef x As Variant` parameter** | taken | **the wrong object, in the caller's typed array** |

- **What's in a Variant is an array of Objects,** so nothing looks at the type any more. (discriminating: `v = a: Set v(1) = New Collection` with `a` As TextBox gives a Collection; rules out that the copy knows its type)
- **`b = v`, back into `b() As TextBox`, takes the whole array** and looks at no element. `b(1)` is then a Collection.
- `ReDim Preserve v(3)` keeps it `Object()`, with `Nothing` in the new element. `Erase v` leaves an `Object()`.
- `v(2) = 5` on an empty element is 91.

**The 20 rows:** in `r = QR(a, o) & " " & TypeName(a(1))`, where `QR` sets the element through its ByRef Variant, p-code names the new object and native code the old one. Whether native code reads `a(1)` first or gives `QR` a copy wasn't asked.

**HexIDE** on main at `b85f8368a` has 922 of the 1,312 rows that compile: an element `As TextBox`, `CommandButton`, `Form` or `Form1` takes everything ([#9129](https://github.com/hexide-io/HexIDE/issues/9129)), and a copy `As Control`, of a class or `As Collection` still refuses in a Variant.
