## A form's Width and Height typed out of range when its ScaleMode is Pixel or User (2026-12-07, #6434, design-time, IDE, SP6)

**Asked because** a form's typed Width and Height were measured only on twips forms
(`a-forms-width-and-height-on-a-second-screen-size.md`). A form's own size is in twips whatever its ScaleMode, so the
same bound was expected, but it wasn't measured (#6434).

**The probe.** The keys and readings of that page, on a 1920 by 1200 screen (VB6.EXE 6.00.9782).
- **The form:** each case was a Standard EXE whose `Form1` had `ClientWidth` 4560, `ClientHeight` 3015, `ClientLeft` 120,
  `ClientTop` 465 and `StartUpPosition` 3, loaded from disk in a fresh vb6.exe.
  - **Pixel:** `ScaleMode = 3`, `ScaleWidth` 304, `ScaleHeight` 201.
  - **User:** `ScaleMode = 0`, `ScaleWidth` 100, `ScaleHeight` 100.
- **What was read:** the Properties window's edit box and any message box, by window text, and the saved `.frm`.

| ScaleMode | Property | Typed | Message box | The row then read | Saved |
|---|---|---|---|---|---|
| Pixel | Width | `300000` | none | `28800` | `ClientWidth` 28560, `ScaleWidth` 1904 |
| Pixel | Height | `4000` | none | `4000` | `ClientHeight` 3420, `ScaleHeight` 228 |
| Pixel | Height | `300000` | none | `18000` | `ClientHeight` 17415, `ScaleHeight` 1161 |
| User | Width | `300000` | none | `28800` | `ClientWidth` 28560, `ScaleWidth` 626.316 |
| User | Height | `4000` | none | `4000` | `ClientHeight` 3420, `ScaleHeight` 113.433 |
| User | Height | `300000` | none | `18000` | `ClientHeight` 17415, `ScaleHeight` 577.612 |

In every case the other dimension's three lines were saved as they were read, and so was `StartUpPosition = 3`.

**What the rows settle:**
- **The bound doesn't follow ScaleMode.** Pixel and User forms take the screen's size, 28800 by 18000 twips here, and
  save the client size less the frame, as a twips form does.
- **A Pixel form's ScaleWidth and ScaleHeight are the client size in pixels:** 28560 twips is 1904 pixels, and 3420 is 228.
- **A User form's ScaleWidth and ScaleHeight grow with the client,** keeping their units' size:
  - 100 across 4560 twips became 626.316 across 28560, which is 100 × 28560 ÷ 4560 = 626.3158.
  - 100 down 3015 twips became 113.433 down 3420, and 577.612 down 17415.

**What resisted explanation.** Each User value was saved with six significant digits. VB6's own About Dialog
template, a User form, keeps `ScaleWidth = 5380.766`, seven, as `RootScaleTests` quotes it. Whether VB6 writes a value
it computed differently from one a person typed wasn't measured.

**Not measured:** a User form resized in the designer rather than typed; a ScaleMode other than twips, Pixel and User.

**In HexIDE.** #6434.
