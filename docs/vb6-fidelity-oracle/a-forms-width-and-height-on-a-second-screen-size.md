## A form's Width and Height typed out of range on a second screen size (2026-12-07, #6140, design-time, IDE, SP6)

**Asked because** on a 1920 by 1200 screen, a form's Width and Height typed as `300000` became 28800 and 18000 twips,
the screen's size (`a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md`, *A form's own Left, Top,
Width and Height typed out of range*). One screen size couldn't show that the bound follows the screen (#6140).

**The probe.** The same cases as that section, on the same clone of the oracle guest (VB6.EXE 6.00.9782). The guest's
display was set from the host to 1280 by 1024 pixels, which the guest reported, and set back to 1920 by 1200 afterwards.
- **The form:** each case was a Standard EXE whose `Form1` was twips, `ClientWidth` 4560, `ClientHeight` 3015,
  `ClientLeft` 120, `ClientTop` 465 and `StartUpPosition` 3, loaded from disk in a fresh vb6.exe.
- **The keys:** Shift+F7 opened the designer with the form selected, and F4 the Properties window.
  - Ctrl+Shift+W three times reached Width, and Ctrl+Shift+H twice Height.
  - The value was typed and Enter pressed, then Esc, then Ctrl+S.
- **What was read:** the Properties window's edit box and any message box, by window text, and the saved `.frm`.

| Property | Typed | Message box | The row then read | Saved |
|---|---|---|---|---|
| Width | `6000` | none | `6000` | `ClientWidth` 5760 |
| Width | `300000` | none | `19200` | `ClientWidth` 18960 |
| Height | `4000` | none | `4000` | `ClientHeight` 3420 |
| Height | `300000` | none | `15360` | `ClientHeight` 14775 |

**What the rows settle:**
- **A form's Width and Height are bounded by the screen's size.** On this screen, 300000 twips became 19200 and 15360,
  which is 1280 and 1024 pixels at 15 twips a pixel. On 1920 by 1200 it was 28800 and 18000.
- **The saved client size** is the bounded size less the frame, 240 across and 585 down, as on the larger screen.
- **The in-range rows** saved what they did on the larger screen, so the keys reached the same rows.

**Not measured:** a screen at another DPI; more than one monitor; a form whose ScaleMode isn't twips.

**In HexIDE.** #6140.
