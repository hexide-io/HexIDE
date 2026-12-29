## A click on a TreeView's or ListView's label, and controls inside a UserControl (2026-12-28, #9128, `/make`, native and p-code, SP6)

**The question.** Does one click on a label open its editor when the control didn't have the focus? And do a Timer, a TreeView, a ListView and an MSFlexGrid behave the same inside a UserControl?

**The probe.** A form with a TextBox (`TabIndex` 0), a TreeView and a ListView in View 2 with three items each, `LabelEdit` 0, and a UserControl with the same controls. The clicks were real, by `mouse_event`, on the label's middle in the TreeView and 8 pixels into it in the ListView, then 1.5 s of nothing. Native and p-code gave the same but for some milliseconds.

### One click on a label

| Before the click | `BeforeLabelEdit` |
|---|---|
| nothing selected, the focus in the TextBox; click the **first** | **yes, about 500 ms after `Click`** |
| the second selected, the focus in the TextBox; click the second | yes, about 500 ms after |
| the second selected, the focus in the control; click the second | yes, about 500 ms after |
| the first selected, the focus in the TextBox; click the second | no |
| nothing selected, the focus in the TextBox; click the second | no |

- **TreeView and ListView do the same.** The order is `GotFocus`, `Click`, `BeforeLabelEdit`.
- **What counts is whether the item is the selected one when the press arrives.** In the first row it is: the focus comes first and selects the first item.
- `Cancel = True` in `BeforeLabelEdit`: no editor and no `AfterLabelEdit`. Without it the editor is there.
- A click in the ListView's column beside the text selects nothing and raises only `Click`.

### Inside a UserControl

- **A Timer's own tick is dropped while its handler waits.** `Interval` 50, the second handler waits 400 ms in `DoEvents`: the third tick comes about 60 ms after the handler ends, on a form and in a UserControl. **A Timer of the same name on the other of the two goes on ticking meanwhile.**
- **`StartLabelEdit`** raises `BeforeLabelEdit` inside the call. With `Cancel = True` there's no editor afterwards, nor `AfterLabelEdit`; otherwise the editor is there when the call returns.
- **`MSFlexGrid.Sort = 9`** raises `Compare` for the same pairs of rows as on a form: 19 times for seven rows.
