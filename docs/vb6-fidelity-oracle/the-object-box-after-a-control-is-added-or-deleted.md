## The Object box after a control is added or deleted while the code window is open (2026-12-07, #6406, design-time, IDE, SP6)

**Asked because** HexIDE fills a code window's Object box once, when the window opens, so a control added to the
designer while the code window is open doesn't appear in it (#6406). Does VB6's?

**The probe.** A clone of the oracle guest (VB6.EXE 6.00.9782), one fresh vb6.exe per case. Each case was a Standard
EXE loaded from disk, whose `Form1` held `Text1` and `Command1` and no code, with the form's code window open.
- **The steps:**
  1. Read the Object box: Ctrl+F2 and Alt+Down opened it, Home went to its first entry, and Down moved through it, with
     both boxes read after each key. Escape closed it.
  2. Shift+F7 went to the designer, and Tab selected a control.
  3. The change, below.
  4. F7 went back to the same code window, and the Object box was read again the same way.
- **What was read:** each box's entries with `CB_GETCURSEL` and `CB_GETLBTEXT`, any message box, and the code window's
  text at the end.

| Case | The change | The Object box before | The Object box after |
|---|---|---|---|
| Paste | Ctrl+C, Ctrl+V, then N to the message box "You already have a control named 'Text1'. Do you want to create a control array?" | `(General)`, `Command1`, `Form`, `Text1` | `(General)`, `Command1`, `Form`, `Text1`, `Text2` |
| Delete | Delete | `(General)`, `Command1`, `Form`, `Text1` | `(General)`, `Command1`, `Form` |

**What the rows settle:**
- **The open code window's Object box follows the designer:**
  - a control added there is listed, in the box's sorted order, as `Text2` was after a paste answered No;
  - a control deleted there is dropped, as `Text1` was.
- **Answering No to the control-array question** gave the pasted TextBox the next free name, `Text2`.

**What resisted explanation.** Each case ended with a stub the first read hadn't written:
- the paste case's code held `Private Sub Text2_Change()`;
- the delete case's held `Private Sub Command1_Click()`.

In both, the Object box showed that control after the second read's Escape, where the first read's Escape went back
to `(General)` and wrote nothing. The control is the one the designer selected after the change. These steps didn't
separate whether F7 from the designer or that Escape wrote it.

**Not measured:** a control added from the Toolbox, a rename, and a paste answered Yes, making a control array.

**In HexIDE.** #6406.
