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

### A handler that moves the focus on, shows another form, or unloads its own (2026-12-23, #8063, `/make`, native and p-code, SP6)

**The question.** A focus event's handler calls `SetFocus`, shows a form, runs `DoEvents` or unloads its own form. What becomes of the rest of the first move's events?

**The probe.** Form1's tab order is Text1, m1 (Um: TextA, TextB, CommandC), Text2, c1 (Uk: an editable Combo1, TextZ), Opt1, e1 (Ue, which holds nothing), Command9. Every focus event,
Validate, Activate and Deactivate logs. One event at a time acts, once, and logs "done" after it, with `ActiveControl`, `Screen.ActiveControl` and the control whose window has the
focus. "=" is the same, once idle. A text box on the form has no name of its own in the window column ("window e1" is any without one). Real Tab keys. 56 steps, and native and p-code
logged the same.

**Nothing is cut short.** The new move takes the focus at once, and `ActiveControl` with it, but its events wait until every event of the first move has run:

| Step | Logged |
|---|---|
| Tab into m1, Um EnterFocus does Text2.SetFocus | Text1 Validate ⏎ Um EnterFocus ⏎ done, active Text2, screen Text2, window e1 ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ = active Text2, screen Text2, window e1 |
| Tab into m1, Text1 LostFocus does Text2.SetFocus | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ done, active Text2, screen Text2, window e1 ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ = active Text2, screen Text2, window e1 |
| Tab into m1, m1 GotFocus does Text2.SetFocus | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ done, active Text2, screen Text2, window e1 ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ = active Text2, screen Text2, window e1 |
| Tab into m1, Um.TextA GotFocus does Text2.SetFocus | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ done, active Text2, screen Text2, window e1 ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ = active Text2, screen Text2, window e1 |
| Tab into m1, Um EnterFocus does Text1.SetFocus | Text1 Validate ⏎ Um EnterFocus ⏎ done, active Text1, screen Text1, window e1 ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text1 GotFocus ⏎ = active Text1, screen Text1, window e1 |
| Tab into m1, Text1 LostFocus does Text1.SetFocus | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ done, active Text1, screen Text1, window e1 ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text1 GotFocus ⏎ = active Text1, screen Text1, window e1 |
| Tab into m1, m1 GotFocus does Text1.SetFocus | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ done, active Text1, screen Text1, window e1 ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text1 GotFocus ⏎ = active Text1, screen Text1, window e1 |
| Tab into m1, Um.TextA GotFocus does Text1.SetFocus | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ done, active Text1, screen Text1, window e1 ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text1 GotFocus ⏎ = active Text1, screen Text1, window e1 |
| Tab into m1, Um EnterFocus does TextB.SetFocus | Text1 Validate ⏎ Um EnterFocus ⏎ done, active m1, screen m1, window m1.TextB ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um.TextB GotFocus ⏎ = active m1, screen m1, window m1.TextB |
| Tab into m1, Text1 LostFocus does TextB.SetFocus | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ done, active m1, screen m1, window m1.TextB ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um.TextB GotFocus ⏎ = active m1, screen m1, window m1.TextB |
| Tab into m1, m1 GotFocus does TextB.SetFocus | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ done, active m1, screen m1, window m1.TextB ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um.TextB GotFocus ⏎ = active m1, screen m1, window m1.TextB |
| Tab into m1, Um.TextA GotFocus does TextB.SetFocus | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ done, active m1, screen m1, window m1.TextB ⏎ Um.TextA LostFocus ⏎ Um.TextB GotFocus ⏎ = active m1, screen m1, window m1.TextB |
| Tab into m1, Um EnterFocus does Form2.Show | Text1 Validate ⏎ Um EnterFocus ⏎ done, active m1, screen Other1, window Form2.Other1 ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ = active m1, screen Other1, window Form2.Other1 |
| Tab into m1, Text1 LostFocus does Form2.Show | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ done, active m1, screen Other1, window Form2.Other1 ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ = active m1, screen Other1, window Form2.Other1 |
| Tab into m1, m1 GotFocus does Form2.Show | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ done, active m1, screen Other1, window Form2.Other1 ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ = active m1, screen Other1, window Form2.Other1 |
| Tab into m1, Um.TextA GotFocus does Form2.Show | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ done, active m1, screen Other1, window Form2.Other1 ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ = active m1, screen Other1, window Form2.Other1 |
| Tab into m1, Um EnterFocus does DoEvents | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ done, active m1, screen m1, window m1.TextA ⏎ = active m1, screen m1, window m1.TextA |
| Tab into m1, Text1 LostFocus does DoEvents | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ done, active m1, screen m1, window m1.TextA ⏎ = active m1, screen m1, window m1.TextA |
| Tab into m1, m1 GotFocus does DoEvents | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ done, active m1, screen m1, window m1.TextA ⏎ = active m1, screen m1, window m1.TextA |
| Tab into m1, Um.TextA GotFocus does DoEvents | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ done, active m1, screen m1, window m1.TextA ⏎ = active m1, screen m1, window m1.TextA |
| m1.SetFocus, Um EnterFocus does Text2.SetFocus | Um EnterFocus ⏎ done, active Text2, screen Text2, window e1 ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ = active Text2, screen Text2, window e1 |
| m1.SetFocus, Text1 LostFocus does Text2.SetFocus | Um EnterFocus ⏎ Text1 LostFocus ⏎ done, active Text2, screen Text2, window e1 ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ = active Text2, screen Text2, window e1 |
| m1.SetFocus, m1 GotFocus does Text2.SetFocus | Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ done, active Text2, screen Text2, window e1 ⏎ Um.TextA GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ = active Text2, screen Text2, window e1 |
| m1.SetFocus, Um.TextA GotFocus does Text2.SetFocus | Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ done, active Text2, screen Text2, window e1 ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ = active Text2, screen Text2, window e1 |
| Tab out of m1, Um.CommandC LostFocus does Text1.SetFocus | m1 Validate ⏎ Um.CommandC LostFocus ⏎ done, active Text1, screen Text1, window e1 ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ Text2 LostFocus ⏎ Text1 GotFocus ⏎ = active Text1, screen Text1, window e1 |
| Tab out of m1, Um ExitFocus does Text1.SetFocus | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Um ExitFocus ⏎ done, active Text1, screen Text1, window e1 ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ Text2 LostFocus ⏎ Text1 GotFocus ⏎ = active Text1, screen Text1, window e1 |
| Tab out of m1, m1 LostFocus does Text1.SetFocus | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ done, active Text1, screen Text1, window e1 ⏎ Text2 GotFocus ⏎ Text2 LostFocus ⏎ Text1 GotFocus ⏎ = active Text1, screen Text1, window e1 |
| Tab out of m1, Text2 GotFocus does Text1.SetFocus | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ done, active Text1, screen Text1, window e1 ⏎ Text2 LostFocus ⏎ Text1 GotFocus ⏎ = active Text1, screen Text1, window e1 |
| Tab out of m1, Um.CommandC LostFocus does Command9.SetFocus | m1 Validate ⏎ Um.CommandC LostFocus ⏎ done, active Command9, screen Command9, window Command9 ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ Text2 LostFocus ⏎ Command9 GotFocus ⏎ = active Command9, screen Command9, window Command9 |
| Tab out of m1, Um ExitFocus does Command9.SetFocus | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Um ExitFocus ⏎ done, active Command9, screen Command9, window Command9 ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ Text2 LostFocus ⏎ Command9 GotFocus ⏎ = active Command9, screen Command9, window Command9 |
| Tab out of m1, m1 LostFocus does Command9.SetFocus | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ done, active Command9, screen Command9, window Command9 ⏎ Text2 GotFocus ⏎ Text2 LostFocus ⏎ Command9 GotFocus ⏎ = active Command9, screen Command9, window Command9 |
| Tab out of m1, Text2 GotFocus does Command9.SetFocus | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ done, active Command9, screen Command9, window Command9 ⏎ Text2 LostFocus ⏎ Command9 GotFocus ⏎ = active Command9, screen Command9, window Command9 |
| Tab out of m1, Um.CommandC LostFocus does Form2.Show | m1 Validate ⏎ Um.CommandC LostFocus ⏎ done, active Text2, screen Other1, window Form2.Other1 ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ Text2 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ = active Text2, screen Other1, window Form2.Other1 |
| Tab out of m1, Um ExitFocus does Form2.Show | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Um ExitFocus ⏎ done, active Text2, screen Other1, window Form2.Other1 ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ Text2 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ = active Text2, screen Other1, window Form2.Other1 |
| Tab out of m1, m1 LostFocus does Form2.Show | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ done, active Text2, screen Other1, window Form2.Other1 ⏎ Text2 GotFocus ⏎ Text2 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ = active Text2, screen Other1, window Form2.Other1 |
| Tab out of m1, Text2 GotFocus does Form2.Show | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ done, active Text2, screen Other1, window Form2.Other1 ⏎ Text2 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ = active Text2, screen Other1, window Form2.Other1 |

**A `DoEvents` in a handler runs the rest of the move's events there,** before the handler goes on.

**Another form, and back.** Going to one of the program's own forms raises the whole way out, and coming back the whole way in. EnterFocus comes first of all, before the other form's
LostFocus and Deactivate:

| Step | Logged |
|---|---|
| Tab into c1, whose first control is an editable ComboBox | Text2 Validate ⏎ Uk EnterFocus ⏎ Text2 LostFocus ⏎ c1 GotFocus ⏎ Uk.Combo1 GotFocus ⏎ = active c1, screen c1, window e1 |
| Tab from c1 to Opt1, which is off | Uk.TextZ Validate ⏎ c1 Validate ⏎ Ue EnterFocus ⏎ Uk.TextZ LostFocus ⏎ Uk ExitFocus ⏎ c1 LostFocus ⏎ e1 GotFocus ⏎ Ue GotFocus ⏎ = active e1, screen e1, window e1.itself |
| Shift+Tab from c1's TextZ | Uk.TextZ Validate ⏎ Uk.TextZ LostFocus ⏎ Uk.Combo1 GotFocus ⏎ = active c1, screen c1, window e1 |
| Form2.Show then Form2.Hide, the focus in Text1 | Text1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ shown, active Text1, screen Other1, window Form2.Other1 ⏎ Other1 LostFocus ⏎ Form2 Deactivate ⏎ Form1 Activate ⏎ Text1 GotFocus ⏎ = active Text1, screen Text1, window e1 |
| Form2.Show then Form1.SetFocus, the focus in Text1 | Text1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ shown, active Text1, screen Other1, window Form2.Other1 ⏎ Other1 LostFocus ⏎ Form2 Deactivate ⏎ Form1 Activate ⏎ Text1 GotFocus ⏎ = active Text1, screen Text1, window e1 |
| Form2.Show then Form2.Hide, the focus in m1's TextB | Um.TextB LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ shown, active m1, screen Other1, window Form2.Other1 ⏎ Um EnterFocus ⏎ Other1 LostFocus ⏎ Form2 Deactivate ⏎ Form1 Activate ⏎ m1 GotFocus ⏎ Um.TextB GotFocus ⏎ = active m1, screen m1, window m1.TextB |
| Form2.Show then Form1.SetFocus, the focus in m1's TextB | Um.TextB LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ shown, active m1, screen Other1, window Form2.Other1 ⏎ Um EnterFocus ⏎ Other1 LostFocus ⏎ Form2 Deactivate ⏎ Form1 Activate ⏎ m1 GotFocus ⏎ Um.TextB GotFocus ⏎ = active m1, screen m1, window m1.TextB |
| Form2.Show then Form2.Hide, the focus in e1 | Ue LostFocus ⏎ Ue ExitFocus ⏎ e1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ shown, active e1, screen Other1, window Form2.Other1 ⏎ Ue EnterFocus ⏎ Other1 LostFocus ⏎ Form2 Deactivate ⏎ Form1 Activate ⏎ e1 GotFocus ⏎ Ue GotFocus ⏎ = active e1, screen e1, window e1.itself |
| Form2.Show then Form1.SetFocus, the focus in e1 | Ue LostFocus ⏎ Ue ExitFocus ⏎ e1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ shown, active e1, screen Other1, window Form2.Other1 ⏎ Ue EnterFocus ⏎ Other1 LostFocus ⏎ Form2 Deactivate ⏎ Form1 Activate ⏎ e1 GotFocus ⏎ Ue GotFocus ⏎ = active e1, screen e1, window e1.itself |
| Form2.Show vbModal, the focus in Text1 | Text1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ modal, active Text1, screen Other1, window Form2.Other1 ⏎ Form1 Activate ⏎ Text1 GotFocus ⏎ = active Text1, screen Text1, window e1 |
| Form2.Show vbModal, the focus in m1's TextB | Um.TextB LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ modal, active m1, screen Other1, window Form2.Other1 ⏎ Um EnterFocus ⏎ Form1 Activate ⏎ m1 GotFocus ⏎ Um.TextB GotFocus ⏎ = active m1, screen m1, window m1.TextB |
| Form2.Show vbModal, the focus in e1 | Ue LostFocus ⏎ Ue ExitFocus ⏎ e1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ modal, active e1, screen Other1, window Form2.Other1 ⏎ Ue EnterFocus ⏎ Form1 Activate ⏎ e1 GotFocus ⏎ Ue GotFocus ⏎ = active e1, screen e1, window e1.itself |

**From one MDI child to another** the form's own LostFocus for the UserControl comes before Deactivate, and what the UserControl raises inside it comes last, after the other child's
GotFocus. Coming back is as above. All 53 steps ran on an MDI child too, and these are the ones that differ:

| Step | Logged |
|---|---|
| Form2.Show then Form2.Hide, the focus in m1's TextB | m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ Um.TextB LostFocus ⏎ Um ExitFocus ⏎ shown, active m1, screen Other1, window Form2.Other1 ⏎ Um EnterFocus ⏎ Other1 LostFocus ⏎ Form2 Deactivate ⏎ Form1 Activate ⏎ m1 GotFocus ⏎ Um.TextB GotFocus ⏎ = active m1, screen m1, window m1.TextB |
| Form2.Show then Form1.SetFocus, the focus in m1's TextB | m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ Um.TextB LostFocus ⏎ Um ExitFocus ⏎ shown, active m1, screen Other1, window Form2.Other1 ⏎ Um EnterFocus ⏎ Other1 LostFocus ⏎ Form2 Deactivate ⏎ Form1 Activate ⏎ m1 GotFocus ⏎ Um.TextB GotFocus ⏎ = active m1, screen m1, window m1.TextB |
| Form2.Show then Form2.Hide, the focus in e1 | e1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ Ue LostFocus ⏎ Ue ExitFocus ⏎ shown, active e1, screen Other1, window Form2.Other1 ⏎ Ue EnterFocus ⏎ Other1 LostFocus ⏎ Form2 Deactivate ⏎ Form1 Activate ⏎ e1 GotFocus ⏎ Ue GotFocus ⏎ = active e1, screen e1, window e1.itself |
| Form2.Show then Form1.SetFocus, the focus in e1 | e1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ Ue LostFocus ⏎ Ue ExitFocus ⏎ shown, active e1, screen Other1, window Form2.Other1 ⏎ Ue EnterFocus ⏎ Other1 LostFocus ⏎ Form2 Deactivate ⏎ Form1 Activate ⏎ e1 GotFocus ⏎ Ue GotFocus ⏎ = active e1, screen e1, window e1.itself |
| Tab into m1, Um EnterFocus does Form2.Show | Text1 Validate ⏎ Um EnterFocus ⏎ done, active m1, screen Other1, window Form2.Other1 ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ = active m1, screen Other1, window Form2.Other1 |
| Tab into m1, Text1 LostFocus does Form2.Show | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ done, active m1, screen Other1, window Form2.Other1 ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ = active m1, screen Other1, window Form2.Other1 |
| Tab into m1, m1 GotFocus does Form2.Show | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ done, active m1, screen Other1, window Form2.Other1 ⏎ Um.TextA GotFocus ⏎ m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ = active m1, screen Other1, window Form2.Other1 |
| Tab into m1, Um.TextA GotFocus does Form2.Show | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ done, active m1, screen Other1, window Form2.Other1 ⏎ m1 LostFocus ⏎ Form1 Deactivate ⏎ Form2 Activate ⏎ Other1 GotFocus ⏎ Um.TextA LostFocus ⏎ Um ExitFocus ⏎ = active m1, screen Other1, window Form2.Other1 |

**The first Show.** With m1 first in the tab order: Um EnterFocus ⏎ Form1 Activate ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ = active m1, screen m1, window m1.TextA. With e1 first: Ue EnterFocus ⏎ Form1 Activate ⏎ e1 GotFocus ⏎ Ue GotFocus ⏎ = active e1, screen e1, window e1.itself. So EnterFocus comes before the form's Activate there too.

**Unload** takes the focus out of the UserControl it's in: `UserControl_LostFocus` and `UserControl_ExitFocus` run after `Form_Unload`, and nothing else does. No event of a move that was
under way comes after it.

| Step | With m1 first in the tab order | With e1 first |
|---|---|---|
| Unload Form1, the focus in m1's TextB | Form1 Unload ⏎ Um LostFocus ⏎ Um ExitFocus ⏎ = no Form1 | Form1 Unload ⏎ Um LostFocus ⏎ Um ExitFocus ⏎ = no Form1 |
| Unload Form1, the focus in e1 | Form1 Unload ⏎ Um LostFocus ⏎ Ue LostFocus ⏎ Ue ExitFocus ⏎ = no Form1 | Form1 Unload ⏎ Ue LostFocus ⏎ Ue ExitFocus ⏎ = no Form1 |
| Unload Form1, the focus in Text2 | Form1 Unload ⏎ Um LostFocus ⏎ = no Form1 | Form1 Unload ⏎ = no Form1 |
| m1.Visible = False, the focus in its TextB | Um LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text1 GotFocus ⏎ Um.TextB LostFocus ⏎ = active Text1, screen Text1, window e1 | Um LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ Um.TextB LostFocus ⏎ = active Text2, screen Text2, window e1 |
| e1.Visible = False, the focus in it | Ue LostFocus ⏎ Ue ExitFocus ⏎ e1 LostFocus ⏎ Command9 GotFocus ⏎ = active Command9, screen Command9, window Command9 | Ue LostFocus ⏎ Ue ExitFocus ⏎ e1 LostFocus ⏎ Text1 GotFocus ⏎ = active Text1, screen Text1, window e1 |

| Step | Logged |
|---|---|
| Tab into m1, Um EnterFocus does Unload Form1 | Text1 Validate ⏎ Um EnterFocus ⏎ Form1 Unload ⏎ Um LostFocus ⏎ Um ExitFocus ⏎ Uk LostFocus ⏎ done, no Form1 ⏎ = no Form1 |
| Tab into m1, Text1 LostFocus does Unload Form1 | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ Form1 Unload ⏎ Um LostFocus ⏎ Um ExitFocus ⏎ done, no Form1 ⏎ = no Form1 |
| Tab into m1, m1 GotFocus does Unload Form1 | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Form1 Unload ⏎ Um LostFocus ⏎ Um ExitFocus ⏎ done, no Form1 ⏎ = no Form1 |
| Tab into m1, Um.TextA GotFocus does Unload Form1 | Text1 Validate ⏎ Um EnterFocus ⏎ Text1 LostFocus ⏎ m1 GotFocus ⏎ Um.TextA GotFocus ⏎ Form1 Unload ⏎ Um LostFocus ⏎ Um ExitFocus ⏎ done, no Form1 ⏎ = no Form1 |
| Tab out of m1, Um.CommandC LostFocus does Unload Form1 | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Form1 Unload ⏎ Um LostFocus ⏎ Um ExitFocus ⏎ done, no Form1 ⏎ = no Form1 |
| Tab out of m1, Um ExitFocus does Unload Form1 | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Um ExitFocus ⏎ Form1 Unload ⏎ Um LostFocus ⏎ done, no Form1 ⏎ = no Form1 |
| Tab out of m1, m1 LostFocus does Unload Form1 | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Form1 Unload ⏎ Um LostFocus ⏎ done, no Form1 ⏎ = no Form1 |
| Tab out of m1, Text2 GotFocus does Unload Form1 | m1 Validate ⏎ Um.CommandC LostFocus ⏎ Um ExitFocus ⏎ m1 LostFocus ⏎ Text2 GotFocus ⏎ Form1 Unload ⏎ Um LostFocus ⏎ done, no Form1 ⏎ = no Form1 |

- **Some of these have a `UserControl_LostFocus` for a control without the focus,** m1's when it's early in the tab order, and c1's once. Nothing measured explains those.
- **Hiding the UserControl that has the focus** raises its own LostFocus and ExitFocus first, and the LostFocus of the text box inside it last, after the next control's GotFocus.
