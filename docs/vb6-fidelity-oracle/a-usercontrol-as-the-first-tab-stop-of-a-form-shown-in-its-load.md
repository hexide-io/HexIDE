## A UserControl as the first tab stop of a form shown in its `Form_Load` (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** A form with a private UserControl at TabIndex 0 and a TextBox at 1. `Form_Load` logs "load 1", runs `Me.Show` (or doesn't), logs "load 2", runs `DoEvents` and logs "load 3". Every event of the form and the UserControl is logged. Eight programs: with and without `Me.Show`, the UserControl with a TextBox in it and with nothing in it, the form as the startup form and as `Form2` shown from a button's Click. Run on the Win10 guest on 2026-12-25 (hexide-vb6), for #8248 and #8192. Native code and p-code give the same order.

| | with `Me.Show` | without |
|---|---|---|
| 1 | form Initialize | form Initialize |
| 2 | UserControl Initialize, ReadProperties, Resize | the same |
| 3 | load 1 | load 1 |
| 4 | **form Resize** | |
| 5 | load 2 | load 2 |
| 6 | UserControl **Show** | UserControl **Show** |
| 7 | UserControl **EnterFocus** | load 3 |
| 8 | form **Activate** | form Resize |
| 9 | `uc1_GotFocus` | UserControl EnterFocus |
| 10 | the GotFocus of its TextBox | form Activate |
| 11 | form Paint, UserControl Paint | `uc1_GotFocus`, the GotFocus of its TextBox |
| 12 | load 3 | form Paint, UserControl Paint |

- **`Me.Show` itself raises only the form's Resize.** The rest waits for the `DoEvents`.
- **Without `Me.Show`, the `DoEvents` in the Load raises the UserControl's Show,** before the form is shown.
- **EnterFocus comes before the form's Activate, and `uc1_GotFocus` after it.**
- **With nothing in the UserControl,** its own GotFocus stands where the TextBox's does. With a TextBox in it, `UserControl_GotFocus` never comes.
- The form's own GotFocus never comes. `ActiveControl` is `uc1`.
- **As a second form,** `Command1_LostFocus` and Form1's Deactivate come between EnterFocus and the second form's Activate. `Form2.Show` returns after load 3 with `Me.Show`, and right after the form's Resize without it.

**For whoever runs it again:** VB6 creates the UserControl during `/make` as well, up to twice, and its events run then. `App.LogMode` is 0 in those lines and 1 in the program's own.
