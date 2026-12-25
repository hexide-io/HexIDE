## A UserControl's own keys, and its KeyPreview (2026-12-23, #8195, `/make`, native and p-code, SP6)

**The question.** When does a UserControl's own KeyDown, KeyPress or KeyUp run? With `KeyPreview` on it, who sees a key first, and what does changing the argument do?

**The probe.** Two programs on the guest's own console, with real keys, 230 and 246 steps. Each handler logs, and one of them sets its argument to 0 or another value. Native and
p-code wrote the same lines.

- **UCe** holds nothing.
- **UCq** has `KeyPreview` True and holds a TextBox, Text1, with "abc" and the caret after the b.
- **UCn** has `KeyPreview` True and holds a UCq.
- **UCb** has `KeyPreview` True and holds two CommandButtons.

### The rule

- **A UserControl with nothing in it to take the focus raises its own three events,** whatever its `KeyPreview`. A key's argument set to 0 there does nothing.
- **With a control inside it focused,** its events run only with `KeyPreview` True, before that control's.
- **The order, from UCn's text box, with the form's `KeyPreview` True: UCn, the form, UCq, Text1.** Every container but the nearest comes first, from the inside out, the form last. Then comes the
  nearest container, then the control.
- **Those outer ones change the key itself.** KeyDown set to 0 stops everyone after it, and there's no KeyPress. Set to 65, it's an A for everyone after, whose KeyPress is 97.
- **The nearest container changes only what the control is told.** Its KeyDown set to 0 keeps the control's KeyDown from running, and what the key does, but the KeyPress still comes.
- **KeyPress set to 0** stops everyone after it, and the letter. **KeyUp set to 0** stops everyone after it.
- **The outer ones never see the keys the control keeps for itself.** For a text box: the arrows, Home and End, with or without Shift or Ctrl, and Delete alone. For an empty UserControl:
  the arrows. The nearest container sees them all.
- **Tab, and Enter or an arrow on a CommandButton inside one, raise no key events anywhere.** Ctrl+Tab raises KeyDown and KeyUp.

### Two UserControls, one in the other: K typed in the text box, the form's `KeyPreview` True

| What a handler does | Raised, in this order | Text1 after |
|---|---|---|
| nothing | UCn KeyDown 75 0, Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 75 0, UCn KeyPress 107, Form KeyPress 107, UCq KeyPress 107, UCq.Text1 KeyPress 107, UCn KeyUp 75 0, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abkc |
| UCn's KeyDown sets 0 | UCn KeyDown 75 0, UCn KeyUp 75 0, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abc |
| UCn's KeyDown sets 65 | UCn KeyDown 75 0, Form KeyDown 65 0, UCq KeyDown 65 0, UCq.Text1 KeyDown 65 0, UCn KeyPress 97, Form KeyPress 97, UCq KeyPress 97, UCq.Text1 KeyPress 97, UCn KeyUp 75 0, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abac |
| UCn's KeyPress sets 0 | UCn KeyDown 75 0, Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 75 0, UCn KeyPress 107, UCn KeyUp 75 0, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abc |
| UCn's KeyPress sets 120 | UCn KeyDown 75 0, Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 75 0, UCn KeyPress 107, Form KeyPress 120, UCq KeyPress 120, UCq.Text1 KeyPress 120, UCn KeyUp 75 0, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abxc |
| UCn's KeyUp sets 0 | UCn KeyDown 75 0, Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 75 0, UCn KeyPress 107, Form KeyPress 107, UCq KeyPress 107, UCq.Text1 KeyPress 107, UCn KeyUp 75 0 | abkc |
| the form's KeyDown sets 0 | UCn KeyDown 75 0, Form KeyDown 75 0, UCn KeyUp 75 0, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abc |
| the form's KeyDown sets 65 | UCn KeyDown 75 0, Form KeyDown 75 0, UCq KeyDown 65 0, UCq.Text1 KeyDown 65 0, UCn KeyPress 97, Form KeyPress 97, UCq KeyPress 97, UCq.Text1 KeyPress 97, UCn KeyUp 75 0, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abac |
| the form's KeyPress sets 0 | UCn KeyDown 75 0, Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 75 0, UCn KeyPress 107, Form KeyPress 107, UCn KeyUp 75 0, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abc |
| the form's KeyPress sets 120 | UCn KeyDown 75 0, Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 75 0, UCn KeyPress 107, Form KeyPress 107, UCq KeyPress 120, UCq.Text1 KeyPress 120, UCn KeyUp 75 0, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abxc |
| the form's KeyUp sets 0 | UCn KeyDown 75 0, Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 75 0, UCn KeyPress 107, Form KeyPress 107, UCq KeyPress 107, UCq.Text1 KeyPress 107, UCn KeyUp 75 0, Form KeyUp 75 0 | abkc |
| UCq's KeyDown sets 0 | UCn KeyDown 75 0, Form KeyDown 75 0, UCq KeyDown 75 0, UCn KeyPress 107, Form KeyPress 107, UCq KeyPress 107, UCq.Text1 KeyPress 107, UCn KeyUp 75 0, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abkc |
| UCq's KeyPress sets 0 | UCn KeyDown 75 0, Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 75 0, UCn KeyPress 107, Form KeyPress 107, UCq KeyPress 107, UCn KeyUp 75 0, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abc |
| UCq's KeyPress sets 120 | UCn KeyDown 75 0, Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 75 0, UCn KeyPress 107, Form KeyPress 107, UCq KeyPress 107, UCq.Text1 KeyPress 120, UCn KeyUp 75 0, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abxc |

### One UserControl: K typed in the text box, the form's `KeyPreview` True

| What a handler does | Raised, in this order | Text1 after |
|---|---|---|
| nothing | Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 75 0, Form KeyPress 107, UCq KeyPress 107, UCq.Text1 KeyPress 107, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abkc |
| UCq's KeyDown sets 0 | Form KeyDown 75 0, UCq KeyDown 75 0, Form KeyPress 107, UCq KeyPress 107, UCq.Text1 KeyPress 107, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abkc |
| UCq's KeyDown sets 65 | Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 65 0, Form KeyPress 107, UCq KeyPress 107, UCq.Text1 KeyPress 107, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abkc |
| UCq's KeyUp sets 0 | Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 75 0, Form KeyPress 107, UCq KeyPress 107, UCq.Text1 KeyPress 107, Form KeyUp 75 0, UCq KeyUp 75 0 | abkc |
| UCq's KeyUp sets 65 | Form KeyDown 75 0, UCq KeyDown 75 0, UCq.Text1 KeyDown 75 0, Form KeyPress 107, UCq KeyPress 107, UCq.Text1 KeyPress 107, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 65 0 | abkc |
| the form's KeyDown sets 65 | Form KeyDown 75 0, UCq KeyDown 65 0, UCq.Text1 KeyDown 65 0, Form KeyPress 97, UCq KeyPress 97, UCq.Text1 KeyPress 97, Form KeyUp 75 0, UCq KeyUp 75 0, UCq.Text1 KeyUp 75 0 | abac |

### An empty UserControl, the form's `KeyPreview` True

| Key | Raised, in this order |
|---|---|
| k | Form KeyDown 75 0, UCe KeyDown 75 0, Form KeyPress 107, UCe KeyPress 107, Form KeyUp 75 0, UCe KeyUp 75 0 |
| Left | UCe KeyDown 37 0, UCe KeyUp 37 0 |
| Down | UCe KeyDown 40 0, UCe KeyUp 40 0 |
| Home | Form KeyDown 36 0, UCe KeyDown 36 0, Form KeyUp 36 0, UCe KeyUp 36 0 |
| Delete | Form KeyDown 46 0, UCe KeyDown 46 0, Form KeyUp 46 0, UCe KeyUp 46 0 |
| F1 | Form KeyDown 112 0, UCe KeyDown 112 0, Form KeyUp 112 0, UCe KeyUp 112 0 |
| Shift | Form KeyDown 16 1, UCe KeyDown 16 1, Form KeyUp 16 0, UCe KeyUp 16 0 |
| Numpad5 | Form KeyDown 101 0, UCe KeyDown 101 0, Form KeyPress 53, UCe KeyPress 53, Form KeyUp 101 0, UCe KeyUp 101 0 |
| CapsLock | Form KeyDown 20 0, UCe KeyDown 20 0, Form KeyUp 20 0, UCe KeyUp 20 0 |
| Shift+K | Form KeyDown 16 1, UCe KeyDown 16 1, Form KeyDown 75 1, UCe KeyDown 75 1, Form KeyPress 75, UCe KeyPress 75, Form KeyUp 75 1, UCe KeyUp 75 1, Form KeyUp 16 0, UCe KeyUp 16 0 |
| Ctrl+K | Form KeyDown 17 2, UCe KeyDown 17 2, Form KeyDown 75 2, UCe KeyDown 75 2, Form KeyPress 11, UCe KeyPress 11, Form KeyUp 75 2, UCe KeyUp 75 2, Form KeyUp 17 0, UCe KeyUp 17 0 |
| Ctrl+A | Form KeyDown 17 2, UCe KeyDown 17 2, Form KeyDown 65 2, UCe KeyDown 65 2, Form KeyPress 1, UCe KeyPress 1, Form KeyUp 65 2, UCe KeyUp 65 2, Form KeyUp 17 0, UCe KeyUp 17 0 |
| Ctrl+Enter | Form KeyDown 17 2, UCe KeyDown 17 2, Form KeyDown 13 2, UCe KeyDown 13 2, Form KeyPress 10, UCe KeyPress 10, Form KeyUp 13 2, UCe KeyUp 13 2, Form KeyUp 17 0, UCe KeyUp 17 0 |
| Shift+Enter | Form KeyDown 16 1, UCe KeyDown 16 1, Form KeyDown 13 1, UCe KeyDown 13 1, Form KeyPress 13, UCe KeyPress 13, Form KeyUp 13 1, UCe KeyUp 13 1, Form KeyUp 16 0, UCe KeyUp 16 0 |
| Shift+Down | Form KeyDown 16 1, UCe KeyDown 16 1, UCe KeyDown 40 1, UCe KeyUp 40 1, Form KeyUp 16 0, UCe KeyUp 16 0 |
| Alt+K | Form KeyDown 18 4, UCe KeyDown 18 4, Form KeyDown 75 4, UCe KeyDown 75 4, Form KeyUp 75 4, UCe KeyUp 75 4, Form KeyUp 18 0, UCe KeyUp 18 0 |
| Ctrl+Tab | Form KeyDown 17 2, UCe KeyDown 17 2, Form KeyDown 9 2, UCe KeyDown 9 2, Form KeyUp 9 2, UCe KeyUp 9 2, Form KeyUp 17 0, UCe KeyUp 17 0 |

With the form's `KeyPreview` False it's the same without the form's lines. A UserControl with `KeyPreview` True and nothing in it gave the same lines.

### A CommandButton in a UserControl with `KeyPreview`, the form's True

| Key | Raised, in this order |
|---|---|
| k | Form KeyDown 75 0, UCb KeyDown 75 0, UCb.Command1 KeyDown 75 0, Form KeyPress 107, UCb KeyPress 107, UCb.Command1 KeyPress 107, Form KeyUp 75 0, UCb KeyUp 75 0, UCb.Command1 KeyUp 75 0 |
| Space | Form KeyDown 32 0, UCb KeyDown 32 0, UCb.Command1 KeyDown 32 0, Form KeyPress 32, UCb KeyPress 32, UCb.Command1 KeyPress 32, Form KeyUp 32 0, UCb KeyUp 32 0, UCb.Command1 KeyUp 32 0, UCb.Command1 Click |
| Enter | UCb.Command1 Click |
| Esc | Form KeyDown 27 0, UCb KeyDown 27 0, UCb.Command1 KeyDown 27 0, Form KeyPress 27, UCb KeyPress 27, UCb.Command1 KeyPress 27, Form KeyUp 27 0, UCb KeyUp 27 0, UCb.Command1 KeyUp 27 0 |
| Right | nothing |
| Down | nothing |
| F2 | Form KeyDown 113 0, UCb KeyDown 113 0, UCb.Command1 KeyDown 113 0, Form KeyUp 113 0, UCb KeyUp 113 0, UCb.Command1 KeyUp 113 0 |
| Delete | Form KeyDown 46 0, UCb KeyDown 46 0, UCb.Command1 KeyDown 46 0, Form KeyUp 46 0, UCb KeyUp 46 0, UCb.Command1 KeyUp 46 0 |
| Space, UCb's KeyDown sets 0 | Form KeyDown 32 0, UCb KeyDown 32 0, Form KeyPress 32, UCb KeyPress 32, UCb.Command1 KeyPress 32, Form KeyUp 32 0, UCb KeyUp 32 0, UCb.Command1 KeyUp 32 0 |
| Space, UCb's KeyPress sets 0 | Form KeyDown 32 0, UCb KeyDown 32 0, UCb.Command1 KeyDown 32 0, Form KeyPress 32, UCb KeyPress 32, Form KeyUp 32 0, UCb KeyUp 32 0, UCb.Command1 KeyUp 32 0, UCb.Command1 Click |
| Space, UCb's KeyUp sets 0 | Form KeyDown 32 0, UCb KeyDown 32 0, UCb.Command1 KeyDown 32 0, Form KeyPress 32, UCb KeyPress 32, UCb.Command1 KeyPress 32, Form KeyUp 32 0, UCb KeyUp 32 0 |

**In HexIDE on main** a UserControl's three events never run and `KeyPreview` on one does nothing. From its code, not run: the form gets the arrows typed in a text box inside one too.
