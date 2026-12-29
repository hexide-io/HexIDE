## A form that Windows places: `StartUpPosition` 3 (2026-12-28, #9139, `/make`, native and p-code, SP6)

**The question.** Every new VB6 form has `StartUpPosition = 3 'Windows Default`. Where does it come up, what do `Left` and `Top` say on the way, and what does a program change by setting one of them in `Form_Load`?

**The probe.** 23 forms of 4920 by 3780 twips outside, shown one after another by `Sub Main` on Windows 10, 1920 by 1200 pixels at 96 dpi. Each logs `Left`, `Top`, `Width`, `Height` and `GetWindowRect` in Load, Resize and Activate, after `Load`, after `Show` and 300 ms later. The native build gave the same sizes and rules, each form from another place in the row.

**The place is there before `Form_Load` begins.** `Left` and `Top` in Load are where the window is, and nothing moves it later: Resize, Activate and a second later say the same. A form that's only loaded has its place too.

**The places go down a diagonal,** `Left` equal to `Top`, in steps of 26 pixels, and start again at the top left: 26, 52, 78 … up to 260 pixels, 390 to 3900 twips.

| | The next form comes |
|---|---|
| after one that was loaded and shown | two steps on: 780, 1560, 2340, 3120, 3900, 390, 1170 … |
| after one that was only loaded | one step on: 390 and 780 |
| ten forms at once | the same row: no. 5 starts again at the top, and no. 10 lies on no. 4 |

(Why a shown form takes two steps wasn't asked. The page on a form's file without the line has three starts of one program, one step apart.)

**What a program sets counts, and the rest stays as Windows gave it.** Windows gave 1560, 1560 or another place of the row:

| In `Form_Load` | Where it comes up |
|---|---|
| `Me.Left = 3000` | 3000, and `Top` as given |
| `Me.Top = 3000` | `Left` as given, 3000 |
| `Me.Move 3000, 2000` | 3000, 2000 |
| `Me.Move (Screen.Width - Me.Width) / 2, …` | the middle |
| `Me.Width = 6000`, `Me.Height = 5000`, `Me.Move Me.Left, Me.Top, 6000, 4000` | as given, in the new size. Resize runs inside Load |
| `Me.Left = Me.Left` | as given |
| `Me.Show` or `Me.Visible = True` | as given |
| `Me.Left = 3000` in `Form_Initialize` | 3000, and `Top` as given. The line loads the form |
| `Left = 4000` or `Width = 7000` after `Load Form2`, before `Show` | taken, the rest as given |

| The form | |
|---|---|
| hidden and shown again | stays where it was, also where a program had moved it |
| unloaded and loaded again | a new place in the row |
| `WindowState` 2 in the file | in Load its place in the row and its own size. Shown, -120, -120, 29040 by 17640. `WindowState = 0` puts it on the place that Load had |
| `WindowState` 1 in the file | the same, with -480000, -480000, 2400 by 420 while it's an icon |
| **larger than the screen**, 40000 by 30000 | **0, 0 and 29100 by 18300:** cut to a little more than the screen |
| `BorderStyle` 0, 1, 3 or 5 | a place in the row, like the others |
| `StartUpPosition` 0, or no such line; `ClientLeft` 60, `ClientTop` 345 | -60, -120: the file's |
| `StartUpPosition` 1 or 2 | in Load the file's place, -60, -120; the middle when it's shown |

(scope: one screen at 96 dpi, and a taskbar at the bottom. The steps are Windows', so another Windows or another scale may have others.)
