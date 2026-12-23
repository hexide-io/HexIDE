## Enter and Escape in an open menu, beside a default and a Cancel button (2026-12-23, SP6)

Which gets Enter and Escape while a form's menu is open: the menu, or the form's default and Cancel buttons? HexIDE gave them to the buttons, so
Escape pressed Cancel and the menu stayed open.

**The probe.** Two `/make` projects, SP6, native and p-code, run on a console with real key presses from `keybd_event`. The form has a text box, a combo box,
an OK button with `Default = True`, a Cancel button with `Cancel = True`, and the menu `&Menu`. That holds `&Do` and the submenu `&Sub`, which holds `&Each`.
One opened the menu with Alt+M, the other with a click. Each took five steps with the focus in the text box and five in the combo. **The two builds logged the same at
all 20 steps, and the two boxes gave the same events.**

| Keys after Alt+M | What ran |
|---|---|
| (the menu opens) | `mnuTop_Click` |
| Enter | `mnuDo_Click`, the first item |
| Down, Enter, Enter | `mnuSub_Click`, then `mnuEach_Click` |
| Escape, Escape | nothing |
| Escape, Escape, then Enter | OK's Click |
| Escape, Escape, then Escape | Cancel's Click |

| Keys after a click on `&Menu` | What ran |
|---|---|
| (the menu opens) | `mnuTop_Click` |
| Down, Enter | `mnuDo_Click`, the first item |
| Enter | nothing: no item is marked yet |
| Escape, Enter, Escape, Escape | `mnuTop_Click` again, for the Enter |
| Escape, Escape | nothing |
| Escape, Escape, then Escape | Cancel's Click |

- **An open menu has both keys.** Neither button's Click runs while it's open.
- **Two Escapes leave a menu, however it was opened:** the first closes its popup, and the second leaves the bar. Between them, Enter opens the popup again. After that both keys
  are the buttons' again. HexIDE closed a menu opened by mouse on the first, so a second pressed Cancel.
- **The box's selection was the same after every step,** and `ActiveControl` was the box throughout.

**Not measured:** a popup menu from `PopupMenu`; a UserControl's own default button.
