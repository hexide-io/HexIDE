## The control a shown form focuses (2026-10-28, #2436)

**The question.** When a form is shown, which of its controls gets the focus, and when, against `Form_Load` and
`Form_Activate`? HexIDE gives none of them the focus (#2436).

**The probe.** Eight projects, built native and p-code, run in the guest's console session. In most, Form1 holds Text1
(TabIndex 0), Text2 (1) and Command1 (2). Each logs `Form_Load`, `Form_Activate` and every control's `GotFocus`. A
Timer then reads `Screen.ActiveControl` and `Me.ActiveControl` and unloads the form. Native and p-code logged the same
lines in every case.

| Case | Logged |
|---|---|
| Form1 the startup form | `Form_Load`, `Form_Activate`, `Text1_GotFocus`; ActiveControl Text1 |
| Text1 `Enabled = False` | `Form_Load`, `Form_Activate`, **`Text2_GotFocus`**; Text2 |
| Text1 `Visible = False` | the same: Text2 |
| Text1 `TabStop = False` | the same: Text2 |
| A Label at TabIndex 0, Text1 at 1, Text2 at 2 | `Text1_GotFocus`; Text1 |
| `Text2.SetFocus` in `Form_Load` | **5**, "Invalid procedure call or argument", then `Form_Activate`, `Text1_GotFocus`; Text1 |
| `Me.Show` then `Text2.SetFocus` in `Form_Load` | `Form_Activate`, `Text1_GotFocus`, `Text2_GotFocus`; Text2. **Not inside `Form_Load`, as this page said until 2026-12-23,** from this probe, which didn't log where Load ended: [they come once it has ended](a-forms-resize-activate-and-deactivate.md#a-form-shown-or-hidden-inside-its-own-load-2026-12-23-8066-make-native-and-p-code-sp6) (#8066) |
| Sub Main: `Form1.Show vbModal` | `Form_Load`, `Form_Activate`, `Text1_GotFocus`; Text1; then the line after the Show |

`Me.ActiveControl` read the same as `Screen.ActiveControl` in every case.

So:
- **The first control in tab order that can take the focus gets it:** enabled, visible, with TabStop True, and not a
  Label.
- **Its `GotFocus` comes after `Form_Activate`,** for a modal form too.
- **`SetFocus` before the form is visible is error 5.** After `Me.Show` in the same `Form_Load` it works at once, and the events, the first
  control's `GotFocus` included, come once Load has ended (#8066).

### Containers, and a form without a tab stop (2026-12-28, `/make`, native and p-code, SP6)

**The probe.** 60 forms with one to several controls each, random in kind, `TabIndex`, `Enabled`, `Visible` and `TabStop`, some inside a Frame or a PictureBox, 20 of the forms MDI children. Shown one after the other on the VM's desktop, two `DoEvents`, then `ActiveControl`. Native and p-code gave the same, and **one rule gives all 60 answers:**

1. The controls in the order of `TabIndex` over the whole form, **those inside a Frame or a PictureBox among them.** A Frame and a Label never count, a PictureBox does.
2. Without those that are disabled or hidden, or whose container is.
3. The first with `TabStop` True.
4. **If none has `TabStop` True, the first of them all the same.** Four forms showed it, with a PictureBox and with a ListBox as the first.
5. `ActiveControl` is Nothing only where step 2 leaves nothing: nine forms.

In seven forms the control was inside a Frame, in one inside a PictureBox.
