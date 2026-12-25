## Refresh on each control: whose Paint it raises, and when the screen changes (2026-12-24, #8259)

**The question.** Does `Refresh` on a control raise any event? Is the control drawn again before the next statement? And what does it do on a control that isn't showing?

**The probe.** A console-logged program, VB6 SP6, native and p-code, on Win10-C. The two builds gave the same rows throughout. Form1 has `AutoRedraw` False and holds one of each control below, with
handlers for their clicks, changes, focus and mouse events, and for the form's `Paint`. A PictureBox and a Frame hold a few more. For the screen, `GetPixel` read the pixel at the control's right
end before and after its `BackColor` was set to red (`BorderColor` for the Line), and again after `Refresh`, with nothing pumped in between.

| Control, showing | Events before the next statement | The pixel: before, after the property, after `Refresh` |
|---|---|---|
| Label, `BackStyle` 1 | none | F0F0F0, F0F0F0, **FF** |
| Label, `BackStyle` 0 | **the form's `Paint`** | not read |
| TextBox | none | FFFFFF, FFFFFF, **FF** |
| CommandButton | none | not read |
| CheckBox, OptionButton, Frame | none | F0F0F0, F0F0F0, **FF** |
| ListBox | none | FFFFFF, FFFFFF, **FF** |
| ComboBox | none | F0F0F0 all three times: that end is where its arrow is, so this one says nothing |
| HScrollBar, VScrollBar | none | not read |
| Image | **the form's `Paint`** | not read |
| Shape | **the form's `Paint`** | FFFFFF, FFFFFF, **FF** |
| Line | **the form's `Paint`** | 0, 0, **FF** |

**Inside a container:**

| Control | In a PictureBox | In a Frame |
|---|---|---|
| Label, `BackStyle` 1 | none | not asked |
| Label, `BackStyle` 0 | **the PictureBox's `Paint`** | none |
| Image, Shape | **the PictureBox's `Paint`** | none |
| Line | **the PictureBox's `Paint`** | not asked |
| CommandButton | none | not asked |

**When there's nothing to draw.** In every one of these, `Err.Number` was 0 and no `Paint` came:

- the control's own `Visible` is False (all 13 kinds, and the ones in the containers);
- its PictureBox or Frame is hidden (Label, Image, Shape and Line);
- its form is hidden (Label, Image, Shape and Line);
- the form isn't shown yet, in `Form_Load` (Label and CommandButton).

With `AutoRedraw` True on the form and the PictureBox, no `Paint` came either.

**A `Paint` handler that calls `Image1.Refresh` itself,** up to a limit it checks. Both builds, and `On Error Resume Next` in the handler:

| The handler's limit | Deepest `Paint` | `Err.Number` |
|---|---|---|
| 3 | 3 | 0 |
| 100 | **31** | 0 |
| 100,000 | **31** | 0 |

The obvious guess was error 28, "Out of stack space". Instead, the `Refresh` in the 31st `Paint` raises nothing, and the program goes on.

**Late bound,** on a Label held `As Object`:

| Statement | `Err.Number` |
|---|---|
| `o.Refresh` | 0 |
| `o.Refresh 1` | 450 |
| `v = o.Refresh` | 438, and `v` stays Empty |

- **A property doesn't change the screen; `Refresh` does,** before the next statement. That's why old programs call it on a progress label.
- **A control with no window and no background of its own is part of its container's picture.** Drawing it again means painting the container, so the container's `Paint` handler runs, to its end,
  inside the `Refresh`.
- **Not asked:** DriveListBox, DirListBox and FileListBox, which read the disk again as well; a Timer; a control inside a UserControl; `CallByName`.

**In HexIDE** (#8259) the events and the errors follow these rows. The screen changes when the program next gives up the thread, which its debugger does many times a second, and not
inside the statement. `v = o.Refresh` is still refused by name.
