## `RightToLeft` on a Hebrew or Arabic Windows: forms, controls and `Ambient` (2026-12-26, native and p-code, SP6)

**The question.** On an English Windows a form saved with `RightToLeft = -1  'True` reads False, and so does `Ambient.RightToLeft` (#7589). What does it do where the language is written from right to left, and which of Windows' settings decides?

**The probe.** Four forms with the same 18 controls and two UserControls: the form's setting on or off, the controls' on or off. Then two forms with a UserControl in each kind of container. Every program ran again after the language settings were changed and Windows restarted.

| Windows' settings | ANSI code page | `GetSystemMetrics(74)`, SM_MIDEASTENABLED | A form saved with True reads | `Ambient.RightToLeft` on it |
|---|---|---|---|---|
| Hebrew throughout | 1255 | 1 | True | True |
| Arabic (Saudi Arabia) throughout | 1256 | 1 | True | True |
| **system locale Hebrew,** user and keyboard British | 1255 | 1 | True | True |
| system locale British, **user and keyboard Hebrew** | 1252 | 0 | False | False |
| system locale Persian (2026-12-29) | 1256 | 1 | True | |
| **system locale Arabic (World), `ar-001`:** `GetSystemDefaultLCID` says 1033 | 1256 | 1 | **True** | |
| **system locale Pashto,** written from right to left, no ANSI code page of its own | 65001 | 0 | **False** | |
| system locale English (Germany), `en-DE`: 1033 as well | 65001 | 0 | False | |
| British, with Hebrew added as a second language | 1252 | 0 | False | False |
| British throughout | 1252 | 0 | False | False |

**What decides is the ANSI code page, `GetACP()`: 1255 or 1256.** (discriminating: Arabic (World), whose number is that of US English, and Pashto.) The obvious guess was the locale's number. Windows has none for `ar-001` and `en-DE`, and goes on giving the one it had, 1033 here.

**Only the system locale sets it,** "Language for non-Unicode programs". (discriminating: the third and fourth rows.) Without it every form and control reads False and is drawn from left to right, whatever the file says. Setting True in code raises nothing and changes nothing, except on a scroll bar, where it's error 7, "Out of memory".

### What has the property

- **Form, Label, TextBox, CommandButton, CheckBox, OptionButton, Frame, ListBox, ComboBox and PictureBox** keep a saved True and take both values at run time. An MDIForm keeps a saved True too.
- **HScrollBar and VScrollBar** take it in code. Their windows' styles stay as they were.
- **DriveListBox, DirListBox, FileListBox, Shape and Image** don't have it: 438 in code. For the first three, the line in a form's file stops the build with "The property name RightToLeft in Drv is invalid."
- **The controls don't follow the form.** On a form set to True, a control saved without the line reads False and looks as it always does.

### What it changes on the screen

The captions were `Label (1).` and the like, so the reading order shows: right to left it reads `.(1) Label`.

| | With `RightToLeft = True` |
|---|---|
| Form | the title reads from the right but stays at the left. **The menus start at the right-hand edge.** Icon, buttons and the controls' places don't move |
| Label, TextBox | the reading order only. The text stays at the left, as `Alignment = 0` says |
| TextBox with a vertical scroll bar | the bar is at the left |
| CommandButton | the reading order |
| CheckBox, OptionButton | the box or circle stays at the left, and **the caption moves to the right-hand edge** |
| Frame | the caption is at the right |
| ListBox | the items are at the right, the scroll bar at the left |
| ComboBox, both styles | the text is at the right, the arrow at the left |
| PictureBox | `Print` writes from the right-hand edge |

The windows carry the extended styles for it: RTLREADING and LEFTSCROLLBAR on a TextBox, those two and RIGHT on a ListBox and a ComboBox, RTLREADING on the buttons, RIGHT and RTLREADING on a Frame and on the form, none on a PictureBox. A Label has no window. **No form or control was mirrored** (no LAYOUTRTL).

**A Frame changes its style only when it's made.** After `Frame1.RightToLeft = False` in code it reads False, and its window keeps both styles. All the others change at once.

### `Ambient.RightToLeft`

- **It's the form's setting,** on the form, in a PictureBox, in a Frame, on an MDI form's PictureBox and in a UserControl that's a ControlContainer. The PictureBox's or Frame's own `RightToLeft` makes no difference.
- **For a control drawn inside another UserControl it's that UserControl's own `RightToLeft`,** not the form's.
- **It follows a change at once, and `AmbientChanged` isn't raised.** (discriminating: `Form1.BackColor = vbRed` in the same run raised it in all ten UserControls.)
- **A UserControl's own `RightToLeft` starts from what its `.ctl` says,** and doesn't follow `Ambient`. Saved with True it reads True here, and False on the British settings.

(scope: the reading order was read from pictures of the running forms. An SSTab's page, a Toolbar, MsgBox and the design window weren't tried, nor a form with `Alignment` set.)
