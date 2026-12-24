## A control's or form's number property has its declared type when it's read by name (2026-12-23, #8110, `/make`, native and p-code, SP6)

**The question.** A variable `As Long` keeps its type in `Select Case` and arithmetic, and a Variant holding a Long doesn't
([A typed selector and a Variant one](a-typed-selector-and-a-variant-one.md)). Which is `Text1.MaxLength`? The CommonDialog's
`Color` and String properties such as `Tag` were measured already. A form's and an intrinsic control's own numbers weren't.

**The probes.** Three projects, each built native and as p-code, and native and p-code logged the same in every row. Each holds one
form, loaded and not shown, and reads its properties from a standard module, except where a row says "in the form".

### Every route to a property

Each route has the same four tests:
- **text:** `Select Case x: Case Is < "10"`. A typed 9 is below it, as a number. A Variant 9 isn't, as text.
- **fraction:** `Case Is < x + 0.4`. A typed Integer or Long converts the Case value to its own type, so it isn't taken.
- **overflow:** `(x + 100) * 30000 * 30000`. Typed, it's error 6. A Variant widens to a Double.
- **`VarType(x)`.**

The numbers read were 9, except:
- 8.25 for the font sizes, 8 for `Controls.Count`, and 1 for `Forms.Count`, `App.Major`, `Arr.Count`, `Arr.UBound` and `Arr(1).Index`;
- 0 for `Err.Number`, `App.Revision` and `Screen.MousePointer`, and True for `Selected(0)`;
- 15 for `Screen.TwipsPerPixelX`, 400 for `Font.Weight`, and 270 for `TextWidth`.

| Read as | `VarType` | text | fraction | overflow |
|---|---|---|---|---|
| `Form1.Text1.MaxLength` | Long | taken | else | error 6 |
| `Text1.MaxLength`, in the form | Long | taken | else | error 6 |
| `Me.Text1.MaxLength` | Long | taken | else | error 6 |
| `BackColor`, in the form | Long | taken | else | error 6 |
| `Me.BackColor` | Long | taken | else | error 6 |
| `Form1.BackColor` | Long | taken | else | error 6 |
| `tb.MaxLength`, `tb As TextBox` | Long | taken | else | error 6 |
| `f1.BackColor`, `f1 As Form1` | Long | taken | else | error 6 |
| `fg.BackColor`, `fg As Form` | Long | taken | else | error 6 |
| `f1.Text1.MaxLength` | Long | taken | else | error 6 |
| `ct.MaxLength`, `ct As Control` | Long | else | taken | Double |
| `ob.MaxLength`, `ob As Object` | Long | else | taken | Double |
| `va.MaxLength`, `va As Variant` | Long | else | taken | Double |
| `Form1.Controls("Text1").MaxLength` | Long | else | taken | Double |
| `Form1!Text1.MaxLength` | Long | taken | else | error 6 |
| `Forms(0).BackColor` | Long | else | taken | Double |
| `Form1.Arr(1).MaxLength` | Long | taken | else | error 6 |
| `Form1.HScroll1`, its default member | Integer | taken | else | error 6 |
| `hs`, `hs As HScrollBar`, its default member | Integer | taken | else | error 6 |
| `Form1.List1.ItemData(0)` | Long | taken | else | error 6 |
| `Form1.List1.ListCount` | Integer | taken | else | error 6 |
| `Form1.Controls.Count` | Integer | else | taken | Double |
| `Forms.Count` | Integer | taken | taken | Double |
| `Screen.TwipsPerPixelX` | Single | else | taken | Single |
| `Screen.MousePointer` | Integer | taken | else | error 6 |
| `App.Major` | Integer | taken | else | error 6 |
| `App.Revision` | Integer | taken | else | error 6 |
| `Err.Number` | Long | taken | else | error 6 |
| `Form1.Text1.Font.Size` | Currency | taken | taken | Currency |
| `Form1.Text1.FontSize` | Single | taken | taken | Single |
| `Form1.Text1.Font.Weight` | Integer | else | else | error 6 |
| `Form1.List1.Selected(0)` | Boolean | else | else | error 6 |
| `Form1.Arr.Count` | Integer | taken | else | error 6 |
| `Form1.Arr.UBound` | Integer | taken | else | error 6 |
| `Form1.Arr(1).Index` | Integer | taken | else | error 6 |
| `CallByName(Form1.Text1, "MaxLength", VbGet)` | Long | else | taken | Double |
| `Form1.ScaleX(9, 1, 1)` | Single | taken | taken | Single |
| `Form1.TextWidth("abc")` | Single | else | taken | Single |
| `RGB(9, 0, 0)` | Long | taken | else | error 6 |
| `Form1.Point(1, 1)` | Long | taken | else | error 6 |
| `With Form1.Text1`, `.MaxLength` | Long | taken | else | error 6 |
| `With Form1`, `.BackColor` | Long | taken | else | error 6 |

**What the rows show:**
- **A property VB6 can look up when it compiles has its declared type:** through the form's or control's own name, `Me`, `With`, a
  variable `As TextBox`, `As Form` or `As Form1`, a control array's element, and `Form1!Text1`.
- **A property it looks up as the program runs gives a Variant:** through `As Object`, `As Variant`, `As Control`, `Controls("Text1")`,
  `Forms(0)` and `CallByName`. `(discriminating: `Forms(0).BackColor`; rules out going by the object's class)`
- **`Form1!Text1` is early and `Form1.Controls("Text1")` is late,** though both name the control the same way.
- **The `Forms` and `Controls` collections are looked up late too.** `Controls.Count` and `Forms.Count` give a Variant, where a control
  array's `Arr.Count` is a typed Integer. `(discriminating: `Forms.Count`; rules out every `Count` being typed)`
- **`Font.Size` is a Currency, and `FontSize` a Single.**
- **Two rows don't decide it:** a typed Single and a Variant give the same four answers for 15 and for 270, so from these `Screen.TwipsPerPixelX`
  and `TextWidth` could be either.
- **`Screen.TwipsPerPixelX` is typed.** With `by As Byte` holding 9, `Select Case Screen.TwipsPerPixelX * by` takes `Case Is > "9"`, natively and
  as p-code (2026-12-23, one of 900 random rows). A Variant 135 would compare with "9" as text, and not be taken. `TextWidth` is still open.

### Sixteen properties, by name and through `As Object`

`late` is the same property through `Dim o As Object`. The value is what the property held. "fraction" compares it with itself plus 0.4.

| Property, value | Type | text `<` | text `>` | fraction | overflow | late: text `<` | text `>` | fraction | overflow |
|---|---|---|---|---|---|---|---|---|---|
| `Text1.MaxLength`, 9 | Long | taken | else | else | error 6 | else | taken | taken | Double |
| `Text1.SelStart`, 0 | Long | taken | else | else | – | taken | else | taken | – |
| `Text1.TabIndex`, 1 | Integer | taken | else | else | error 6 | taken | else | taken | Long |
| `HScroll1.Value`, 9 | Integer | taken | else | else | error 6 | else | taken | taken | Long |
| `HScroll1.Max`, 9 | Integer | taken | else | else | error 6 | else | taken | taken | Long |
| `Timer1.Interval`, 9 | Long | taken | else | else | error 6 | else | taken | taken | Double |
| `Label1.BackColor`, 9 | Long | taken | else | else | error 6 | else | taken | taken | Double |
| `Label1.Alignment`, 2 | Integer | taken | else | else | error 6 | else | taken | taken | Long |
| `Form1.ScaleMode`, 3 | Integer | taken | else | else | error 6 | else | taken | taken | Long |
| `Form1.BackColor`, 9 | Long | taken | else | else | error 6 | else | taken | taken | Double |
| `Picture1.ScaleMode`, 3 | Integer | taken | else | else | error 6 | else | taken | taken | Long |
| `Check1.Value`, 2 | Integer | taken | else | else | error 6 | else | taken | taken | Long |
| `List1.ListCount`, 9 | Integer | taken | else | else | error 6 | else | taken | taken | Long |
| `List1.ListIndex`, 8 | Integer | taken | else | else | error 6 | else | taken | taken | Long |
| `Label1.Left`, 9 | Single | taken | else | taken | – | else | taken | taken | – |
| `Label1.Visible`, True | Boolean | else | else | else | – | else | taken | taken | – |

`Text1.SelStart`, `Label1.Left` and `Label1.Visible` have no overflow test.

### 900 random expressions

900 lines made at random from 14 such properties, two more read through `As Object`, variables of eight types and two Variants, literals, 15
operators, 13 functions and `Select Case`. Native code and p-code agreed on all 900.

HexIDE, at main 463f5301b with #8128 merged, gives VB6's answer for 853. With these reads typed by the rule above, it gives it for 897, and
none of the 853 changed. Of the last three, one is `Boolean Mod String` (#1047), one divides a Boolean by a String, and one reads `Screen`,
which that trial left untyped.

### What each property is declared as

VB6's own type library, `VB6.OLB`, lists every property's type, as the Object Browser shows it. All sixteen above match it. Read on
2026-12-23, it gives a number or Boolean property the same type on every intrinsic control and on a form, with one exception: `Value` is a
Boolean on a CommandButton and an OptionButton, and an Integer on a CheckBox and the scroll bars.

- **Long:** `BackColor`, `BorderColor`, `FillColor`, `ForeColor`, `HelpContextID`, `hDC`, `hWnd`, `Interval`, `ItemData`, `MaskColor`,
  `MaxLength`, `SelLength`, `SelStart` and `WhatsThisHelpID`.
- **Single:** `CurrentX`, `CurrentY`, `FontSize`, `Height`, `Left`, `ScaleHeight`, `ScaleLeft`, `ScaleTop`, `ScaleWidth`, `Top`, `Width`, `X1`,
  `X2`, `Y1` and `Y2`.
- **Integer:** every other number, such as `Alignment`, `BorderStyle`, `Index`, `ListCount`, `Max`, `ScaleMode`, `TabIndex` and `WindowState`.

On those, `Screen` and `App`, HexIDE answers 387 of these reads, and each has the type VB6 declares.

### Not measured

- **The ActiveX controls VB6 came with,** apart from the CommonDialog.
- **A UserControl's own properties.**
