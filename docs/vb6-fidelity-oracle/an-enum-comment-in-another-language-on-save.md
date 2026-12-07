## What an English VB6 saves for an enum value's comment in another language (2026-12-07, #6385, design-time, IDE, SP6)

**Asked because** forms saved by a German VB6 carry German comments after enum values, such as
`BorderStyle = 1 'Fest Einfach`. HexIDE saves them in English. Whether an English VB6 keeps such a comment or rewrites
it wasn't measured (#6385).

**The probe.** VB6 SP6's IDE (VB6.EXE 6.00.9782, English), a fresh vb6.exe for each case, the project loaded from disk.
- **The form:** a Standard EXE whose `Form1` was the issue's form:
  - `BorderStyle = 1 'Fest Einfach` and `StartUpPosition = 3 'Windows-Standard`;
  - `Caption`, `ClientHeight`, `ClientLeft`, `ClientTop`, `ClientWidth`, `LinkTopic`, `ScaleHeight` and `ScaleWidth`;
  - only the `VB_Name` attribute, and no space after `Form1` on its `Begin` line.

  VB6 writes both of those last two when it saves a form, so the file shows whether a save wrote it.
- **The changes:** Shift+F7 opened the designer, F4 the Properties window, and Ctrl+Shift with the row's letter reached
  the row. A Caption was typed; a BorderStyle was chosen with Alt+Down, Down and Enter.
- **The save:** Ctrl+S, then the saved `.frm` was read back.

| Case | What was changed | The saved `BorderStyle` line | The saved `StartUpPosition` line |
|---|---|---|---|
| 1 | nothing | `BorderStyle     =   1  'Fixed Single` | `StartUpPosition =   3  'Windows Default` |
| 2 | Caption to `Form2` | `BorderStyle     =   1  'Fixed Single` | `StartUpPosition =   3  'Windows Default` |
| 3 | BorderStyle to `3 - Fixed Dialog` | `BorderStyle     =   3  'Fixed Dialog` | `StartUpPosition =   3  'Windows Default` |
| 4 | BorderStyle to `2 - Sizable` | none | `StartUpPosition =   3  'Windows Default` |

In every case the saved `Begin` line was `Begin VB.Form Form1 `, with its trailing space. The four attributes
`VB_GlobalNameSpace`, `VB_Creatable`, `VB_PredeclaredId` and `VB_Exposed` were added after `VB_Name`.

**What the rows settle:**
- **An English VB6 saves an unchanged form,** and rewrites every enum comment in English as it does (case 1). It keeps
  no comment from the file.
- **Nothing about a line's own value matters:** an unchanged line (cases 2 and 3) and a changed one (case 3) both get
  VB6's English comment.
- **Case 4's line is gone** because 2, Sizable, is BorderStyle's default. That save also moved `ClientLeft` from 60 to
  135 and `ClientTop` from 360 to 435, the sizable frame's.
- **Case 3** also saved `MaxButton`, `MinButton` and `ShowInTaskbar` as `0 'False`. VB6's designer sets them on a change of
  BorderStyle (#1596).

**Not measured:** a localized VB6. That a German VB6 writes German comments rests on forms it saved, not on a
measurement here.

**In HexIDE.** #6385.
