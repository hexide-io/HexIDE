## What a control looks like when its container or its form is disabled (2026-12-25, #7788, `/make`, native and p-code, SP6)

**The question.** VB6 doesn't grey a control whose Frame is disabled. That was seen for some kinds. Is it so for a RichTextBox, a MaskEdBox and an SSTab, and does a disabled form do the same? PR #8061 took both as following from Windows.

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi. 15 kinds of control, most of them with the text "abc", stood in a
Frame, and in a second program in a PictureBox. Each control's rectangle was copied from the screen as it first looked, and compared pixel by pixel with the same rectangle after each step. Windows doesn't repaint a control when its parent is disabled, so a comparison alone could miss a difference. So each step was compared twice: as it stood, and after `RedrawWindow` had made the form
and every control on it paint again. Native and p-code logged the same lines.

| Step | Pixels that changed |
|---|---|
| nothing changed, read again | 0 in all 15, before and after the repaint |
| `Fr.Enabled = False`, the Frame; and the PictureBox | **0 in all 15, before and after the repaint** |
| a Frame saved with `Enabled = 0`, then enabled, then disabled | **0 in all 15, before and after each repaint** |
| `Me.Enabled = False`, the form | **0 in all 15, before and after the repaint** |
| each control's own `Enabled = False` | TextBox 47, CommandButton 86, Label 47, CheckBox 167, ListBox 47, ComboBox 70, RichTextBox 5151, MaskEdBox 47, SSTab 206, ImageCombo 70, HScrollBar 945, Frame 86; 0 for the MSFlexGrid, the ListView and the TreeView |
| each enabled again | 0 in all 15, before and after the repaint |

The repaint didn't change the counts for a control's own `Enabled` either. They are the Frame's program's. The PictureBox's gave the same but for the RichTextBox, 5050, and the scroll bar, 912.

- **A control looks the same whether or not its Frame, its PictureBox or its form is enabled.** That includes the RichTextBox, the MaskEdBox and the SSTab.
- **The comparison can see a disabled control:** twelve kinds do change by their own `Enabled`. The other three look the same even then, on this look, so their zero in the first rows says little.

**Not measured:** a control given its text while the container is disabled; one in an SSTab's page or a UserControl; a form saved with `Enabled = 0`; visual styles, which these programs don't use.
