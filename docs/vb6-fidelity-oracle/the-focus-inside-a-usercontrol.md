## The focus inside a UserControl: where it goes, and the events (2026-12-23, #8063, `/make`, native and p-code, SP6)

**The question.** Tab, SetFocus or a click takes the focus into a UserControl with controls of its own. Which control gets it, who is told, and in what order?

**The probe.** One form in the guest's own console session, with real keys and clicks. Its tab order is Text2, m1, e1, n1, m2, Command9. m1 and m2 are a UCm, which holds TextA,
TextB and CommandC in that order. e1 is a UCe, which holds nothing. n1 is a UCn, which holds another UCe called in1, then TextD. Every focus event and Validate logs. Native and
p-code wrote the same lines.

| Step | `ActiveControl` after | Raised, in this order |
|---|---|---|
| Tab 1 | m1 | Text2 Validate, UCm EnterFocus, Text2 LostFocus, m1 GotFocus, UCm.TextA GotFocus |
| Tab 2 | m1 | UCm.TextA Validate, UCm.TextA LostFocus, UCm.TextB GotFocus |
| Tab 3 | m1 | UCm.TextB Validate, UCm.TextB LostFocus, UCm.CommandC GotFocus |
| Tab 4 | e1 | m1 Validate, UCe EnterFocus, UCm.CommandC LostFocus, UCm ExitFocus, m1 LostFocus, e1 GotFocus, UCe GotFocus |
| Tab 5 | n1 | e1 Validate, UCe EnterFocus, UCn EnterFocus, UCe LostFocus, UCe ExitFocus, e1 LostFocus, n1 GotFocus, UCn.in1 GotFocus, UCe GotFocus |
| Tab 6 | n1 | UCe LostFocus, UCe ExitFocus, UCn.in1 LostFocus, UCn.TextD GotFocus |
| Tab 7 | m2 | UCn.TextD Validate, n1 Validate, UCm EnterFocus, UCn.TextD LostFocus, UCn ExitFocus, n1 LostFocus, m2 GotFocus, UCm.TextA GotFocus |
| Tab 8 | m2 | UCm.TextA Validate, UCm.TextA LostFocus, UCm.TextB GotFocus |
| Tab 9 | m2 | UCm.TextB Validate, UCm.TextB LostFocus, UCm.CommandC GotFocus |
| Tab 10 | Command9 | m2 Validate, UCm.CommandC LostFocus, UCm ExitFocus, m2 LostFocus, Command9 GotFocus |
| Tab 11 | Text2 | Command9 LostFocus, Text2 GotFocus |
| Shift+Tab 1 | Command9 | Text2 Validate, Text2 LostFocus, Command9 GotFocus |
| Shift+Tab 2 | m2 | UCm EnterFocus, Command9 LostFocus, m2 GotFocus, UCm.TextA GotFocus |
| Shift+Tab 3 | n1 | UCm.TextA Validate, m2 Validate, UCe EnterFocus, UCn EnterFocus, UCm.TextA LostFocus, UCm ExitFocus, m2 LostFocus, n1 GotFocus, UCn.in1 GotFocus, UCe GotFocus |
| Shift+Tab 4 | e1 | n1 Validate, UCe EnterFocus, UCe LostFocus, UCe ExitFocus, UCn.in1 LostFocus, UCn ExitFocus, n1 LostFocus, e1 GotFocus, UCe GotFocus |
| Shift+Tab 5 | m1 | e1 Validate, UCm EnterFocus, UCe LostFocus, UCe ExitFocus, e1 LostFocus, m1 GotFocus, UCm.TextA GotFocus |
| Shift+Tab 6 | Text2 | UCm.TextA Validate, m1 Validate, UCm.TextA LostFocus, UCm ExitFocus, m1 LostFocus, Text2 GotFocus |
| Shift+Tab 7 | Command9 | Text2 Validate, Text2 LostFocus, Command9 GotFocus |
| Shift+Tab 8 | m2 | UCm EnterFocus, Command9 LostFocus, m2 GotFocus, UCm.TextA GotFocus |
| Shift+Tab 9 | n1 | UCm.TextA Validate, m2 Validate, UCe EnterFocus, UCn EnterFocus, UCm.TextA LostFocus, UCm ExitFocus, m2 LostFocus, n1 GotFocus, UCn.in1 GotFocus, UCe GotFocus |
| Shift+Tab 10 | e1 | n1 Validate, UCe EnterFocus, UCe LostFocus, UCe ExitFocus, UCn.in1 LostFocus, UCn ExitFocus, n1 LostFocus, e1 GotFocus, UCe GotFocus |
| Shift+Tab 11 | m1 | e1 Validate, UCm EnterFocus, UCe LostFocus, UCe ExitFocus, e1 LostFocus, m1 GotFocus, UCm.TextA GotFocus |
| Text2, then Form1.m1.SetFocus | m1 | UCm EnterFocus, Text2 LostFocus, m1 GotFocus, UCm.TextA GotFocus |
| Tab inside m1 | m1 | UCm.TextA Validate, UCm.TextA LostFocus, UCm.TextB GotFocus |
| Text2, then Form1.m1.SetFocus | m1 | UCm EnterFocus, Text2 LostFocus, m1 GotFocus, UCm.TextA GotFocus |
| click m1's TextB | m1 | UCm.TextA Validate, UCm.TextA LostFocus, UCm.TextB GotFocus |
| click m1's own area, the focus in its TextB | m1 | nothing |
| Text2, then click m1's own area, the focus in Text2 | m1 | Text2 Validate, UCm EnterFocus, Text2 LostFocus, m1 GotFocus, UCm.TextA GotFocus |
| click m2's TextB, the focus in m1 | m2 | UCm.TextA Validate, m1 Validate, UCm EnterFocus, UCm.TextA LostFocus, UCm ExitFocus, m1 LostFocus, m2 GotFocus, UCm.TextB GotFocus |
| click m2's CommandC | m2 | UCm.TextB Validate, UCm.TextB LostFocus, UCm.CommandC GotFocus, UCm.CommandC Click |
| Text2, then Form1.n1.SetFocus | n1 | UCe EnterFocus, UCn EnterFocus, Text2 LostFocus, n1 GotFocus, UCn.in1 GotFocus, UCe GotFocus |
| Tab inside n1 | n1 | UCe LostFocus, UCe ExitFocus, UCn.in1 LostFocus, UCn.TextD GotFocus |
| Text2, then Form1.m2.SetFocus | m2 | UCm EnterFocus, Text2 LostFocus, m2 GotFocus, UCm.TextA GotFocus |

Names with a dot are inside a control: `UCm.TextA GotFocus` is UCm's `TextA_GotFocus`, `m1 GotFocus` is the form's `m1_GotFocus`, and `UCm EnterFocus` is
`UserControl_EnterFocus`. Each click on m1's own area raised UserControl_Click too, which is on [its own page](a-usercontrols-own-mouse-events.md).

- **The focus goes to the first control inside, and typing reaches it.** Shift+Tab goes to the first one too, not the last. The UserControl itself has the focus only when it holds
  nothing that can take it.
- **A click on its own area,** with the focus in it already, leaves it where it is.
- **The form's `ActiveControl` is the UserControl,** whichever control in it has the focus.
- **The order:** EnterFocus for each control entered, from the innermost out. Then, going out from the control that had the focus: its LostFocus, and for each UserControl left its
  ExitFocus, then its LostFocus on what holds it. Then the GotFocus events, going in.
- **`UserControl_GotFocus` and `UserControl_LostFocus` are only for one that has the focus itself.** EnterFocus and ExitFocus come for every one.
- **Moving about inside a UserControl** raises only its own controls' events, and nothing on the form.
- **A windowless UserControl** clicked with the focus in a TextBox on the form raised the TextBox's LostFocus, the control's GotFocus on the form, EnterFocus, then
  UserControl_GotFocus, in another probe the same day.

**What's left out:** Right from CommandC went to TextA. `m2.Visible = False` with the focus in it raised UserControl_LostFocus, UserControl_ExitFocus, `m2_LostFocus`, Command9's GotFocus,
then TextA's LostFocus, in that order. Nothing here explains that one.

**In HexIDE before #8063** Tab and SetFocus left the focus on the UserControl itself, and what was typed was lost. A click on a control inside raised neither EnterFocus nor the
form's GotFocus, and `ActiveControl` was the control inside.
