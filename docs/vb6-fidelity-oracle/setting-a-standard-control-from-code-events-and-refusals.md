## Setting a standard control from code: which events run, and which numbers it refuses (2026-12-26, native and p-code, SP6)

**The question.** Random programs that only set properties of a form's controls turned up rules that no page had. Which statements raise `Change` or `Click`, and which values are an error?

**The probe.** 250 rows, each on a form of its own. A row sets the control up, clears the log, runs its statement under `On Error Resume Next`, and logs the events, `Err.Number` and what the control reads afterwards. Every row ran on a form that was only loaded and on one that was shown. **All 250 were the same on both, and in both builds.**

### A Label has a `Change`

`Label1` stands at `lab`.

| Statement | `Change` |
|---|---|
| `Label1.Caption = "x"`, `Label1 = "x"`, `= 5`, `= ""` | once |
| `Label1.Caption = "LAB"` | once: the comparison sees the case (discriminating: capitals only) |
| `Label1.Caption = "lab"`, `Label1.Caption = Label1.Caption` | none |
| `Label1.Caption = "x": Label1.Caption = "x"` | once |
| the same through `With`, `CallByName`, or a `For Each` over `Controls` | once |
| `lbl(1).Caption = "x"`, in a control array | once, with `Index` 1 |
| a Label with `AutoSize`, `Caption = "longer text"` | once |
| `Label1.Tag = "x"` | none |

**The event runs inside the assignment,** and only when the caption becomes another one.

### A CommandButton's `Value` is True inside its Click

| Statement | Events, with `Command1.Value` read in the Click | Afterwards |
|---|---|---|
| `Command1.Value = True`, `Command1 = True`, `Command1.Value = 1` | Click, **True** | False |
| `Command1.Value = False` | none | False |
| `Command1_Click`, the procedure called | Click, **False** | False |
| `Command1.Value = True` twice | Click twice, True each time | False |
| the same with `Enabled = False`, or with `Visible = False` | **Click, True** | False |

So a Click can tell a real one from a call of its procedure. A disabled button still clicks from code. A click by mouse or key is further down.

### A scroll bar's `SmallChange` and `LargeChange`

The same for an HScrollBar and a VScrollBar, and for both properties:

| Value | Result |
|---|---|
| `0`, `-1` | **380**, and the old value stays |
| `1`, `50`, `1000` with `Max` 100, `32767` | taken: neither is compared with the range |
| `32768` | 6, Overflow |
| `"3"`, `2.5` | 3 and 2 |

### A ComboBox loses its typed text when `ListIndex` is refused

`Combo1` has style 0, `cmb` typed in, and nothing selected. The list is empty, or has `a` and `b`.

| Statement | Error | `Text` afterwards |
|---|---|---|
| `ListIndex = 5`, `= -2`, `= Combo1.ListCount` | 380 | **empty** |
| `ListIndex = -1`, `ListIndex = Combo1.ListIndex` | none | `cmb` |
| `List(1) = "new"`, with two items | none | **empty** |
| `List(1) = "new"`, with an empty list | 381 | `cmb` |
| `AddItem "z"`, `RemoveItem 0` | none | `cmb` |
| `Clear` | none | empty |

**No event tells of it.** With `b` selected, the refused `ListIndex` leaves `b` selected, and `List(1) = "new"` changes the text to `new`, without an event either. A combo with style 2 raises the same errors.

### A ListBox with MultiSelect takes any `ListIndex`

`MultiSelect` 1 and 2 gave the same rows. A list without it, for comparison, is on the right.

| Statement | MultiSelect 1 or 2 | MultiSelect 0 |
|---|---|---|
| `ListIndex` of an empty list, read | **0** | -1 |
| empty, `ListIndex = 0` | no error, no Click | 380 |
| empty, `ListIndex = 1`, `= 5`, `= -2` | no error, **Click**, and it reads back 1, 5, -2 | 380 |
| `a` and `b`, `ListIndex = 5`, `= -2` | the same, and `Text` is empty | 380 |
| `ListIndex = -1` | Click, and it reads -1 | Click only if an item was selected |
| `ListIndex` set to what it is | nothing | nothing |

**With MultiSelect, `ListIndex` is only where the focus rectangle would stand.** It checks nothing, and raises Click whenever the number changes. Larger numbers and what comes after them are further down. How [`Selected`, `SelCount` and `Text`](a-listboxs-selected-selcount-and-text-with-multiselect-and-without.md) go with it has its own page.

### `TopIndex = 0` is taken by an empty ListBox

Measured on 2026-12-27, on a form that was loaded and not shown, native and p-code alike.

| `TopIndex =` | ListBox, empty or after `Clear` | FileListBox with no files | ComboBox, empty or after `Clear` | ListBox or ComboBox with three items |
|---|---|---|---|---|
| 0 | **runs, reads 0** | runs, reads 0 | error 380 | runs, reads 0 |
| -1, -2 | error 380 | error 380 | error 380 | error 380 |
| 1 | error 380 | error 380 | error 380 | not asked |
| 2, the last item | | | | runs, and reads 0, as all three fit |
| 3 | not asked | not asked | not asked | error 380 |

So `List1.TopIndex = List1.ListCount - 1` is error 380 in an empty list, and `= 0` isn't.

### `SelText` always raises `Change`

| `Text1` holds | Statement | `Change` | Then |
|---|---|---|---|
| `abc`, nothing selected | `SelText = ""` | **once** | `abc`, `SelStart` 0 |
| nothing | `SelText = ""` | **once** | nothing |
| `abc`, `b` selected | `SelText = Text1.SelText` | **once** | `abc`, `SelStart` 2, nothing selected |
| `abc`, `b` selected | `Text = Text1.Text` | none | `b` is still selected |
| nothing | `Text = ""` | none | |

**`Text` compares, and `SelText` doesn't.** So a `Change` handler that writes the box's own text back ends by itself, and one that uses `SelText` doesn't (reasoned, not checked).

## More on the same rules (2026-12-29, native and p-code, SP6)

**The probe.** 580 rows on a form that was only loaded, 616 on one that was shown, and 129 of these with real keys and clicks, one program at a time. Both builds agreed in all rows without keys and in all 129.

### A CommandButton's `Value` in a Click by hand, and in a Click inside a Click

| How the Click comes | `Value` in it |
|---|---|
| the mouse, Space, Enter, Alt and its letter, Enter with `Default`, Esc with `Cancel` | **True** |
| `Command1_Click` called from other code; called from inside a Click | False; True, since that one still runs |

- **False in `MouseDown`,** which comes before the Click, in `MouseUp`, which comes after it, and in `KeyUp`, which comes before a Click by Space.
- **In the Click, `Command1.Value = False` changes nothing:** still True, no event. `Command1.Value = True` raises a second Click inside the first, and `Value` is still True in the first one after it. `DoEvents` leaves it True.
- Another button of the array, clicked by code from inside: in its Click `cmd(0).Value` is False and `cmd(1).Value` True.

### `SmallChange` and `LargeChange`, all values

With the property at 7, on both scroll bars and for both properties: `0`, `-1`, `-32768`, `"0"`, `Empty`, `True`, `False`, `0.4` and `0.5` are 380 and leave 7. `1`, `32767`, `"3"` and `0.6` give 1, 32767, 3 and 1. `32768` is 6, `"x"` 13 and `Null` 94. The same through an `As Object` variable and `CallByName`.

### Which statements take a ComboBox's typed text

`Style` 0 and 1 alike, with `typed` in the edit box and no item selected:

| Statement | Error | `Text` afterwards |
|---|---|---|
| `ListIndex = 5`, `= -2`, `= ListCount`, with items or without | 380 | **empty** |
| `List(ListCount) = "new"`, `List(-1) = "new"`, which add an item | none | **empty** |
| `ListIndex = 40000`, `"x"`, `Null` | 6, 13, 94 | `typed` |
| `List(9) = "new"`, `List(-5) = "new"` | 381, -2147024882 | `typed` |
| `AddItem "z", 9`, `RemoveItem 9` | 5 | `typed` |
| `ItemData(0) = 5` | none | `typed` |

`List(-5)` of an empty ComboBox is 381. No rule I'd defend for that pair.

### A ListBox with MultiSelect whose `ListIndex` is outside the list

`MultiSelect` 1 and 2 are alike but where the table says so. Any Integer is taken, from -32768 to 32767. 40000 is 6.

- **What reads it:** `Text` and `List(ListIndex)` are `""`. `Selected(ListIndex)` and `ItemData(ListIndex)` are 381.
- **Where the list goes,** 60 items, four rows high, `TopIndex` at 30: `ListIndex = 60`, `100` or `32767` make it 56, the last page. **`-1` and `-2` make it 0.** An ordinary list stays at 30 with -1.

| Then | `ListIndex` was 9, of 4 items | was -2 or -1 |
|---|---|---|
| `AddItem`, at the end or at 0 | 9 | stays |
| `RemoveItem`, any of them | 2, the last one left | stays |
| `Clear`; in a list that's empty already | 0; stays | **0**; stays |
| the first `AddItem` into an empty list | 0 | 0 |
| `Selected(1) = True` | 1, with a Click | 1, with a Click |
| `Text = "i2"` | 9, with a Click | stays, with a Click |
| `List(1) = "q"` | 9, and 2 with `MultiSelect` 2 | stays |

| Key | from 5 of 2 items, or 100 of 60 | from -2 or -1 |
|---|---|---|
| Down, Up, End, Page Up, Page Down, Space | the last item | 0. End: the last. Page Down: the number plus a page |
| Home, or the items' first letter | 0 | 0 |

Each raises one Click. In an empty list no key does anything.

**A list with check boxes, `Style` 1,** takes any number too. Empty, it reads -1 whatever was set, in the Click as well, and the Click comes when the number becomes another one, starting from 0.
