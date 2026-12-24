## A text box's selection, and the focus (2026-12-23, SP6)

What happens to a text box's caret and selection as the focus leaves it and comes back? HexIDE's box selected all its text on Tab, and lost
its selection when the focus left.

**The probes.** Four `/make` projects, SP6, native and p-code, run on a console with real input: `SetCursorPos`, `mouse_event` and
`keybd_event`. Each logs `SelStart`, `SelLength` and `SelText` as a program reads them. **The two builds logged the same values at all
146 steps.**

### The rules

- **A TextBox, a RichTextBox and a MaskEdBox keep the caret and the selection** when the focus leaves, however it leaves, and when it comes back. A
  button's `Click` reads `SelText` as it was.
- **Tab doesn't select anything.** The next letter typed goes in at the caret, or replaces what was selected.
- **`HideSelection` is only about the look.** With it True, the default, the selection isn't drawn while another control has the focus. The values are
  the same either way.
- **A ComboBox with an edit box is different.** All its text is selected each time the focus comes to it: by Tab, by `SetFocus`, by a first click, and as a box or
  another form goes away. When the focus leaves, its selection is gone.
- **A GotFocus handler that selects all has the last word,** after a click as well as after Tab. A second click then puts the caret where it's made.
- **A Toolbar's button and a menu leave the focus where it is,** so `ActiveControl` is still the text box, and even a combo keeps its selection.
- **Setting `Text` from code puts the caret at the start,** with or without the focus.

### Each way the focus leaves and comes back

Each step starts with the box holding `abcdefgh` and the focus in another text box. "2, 2 `cd`" is `SelStart`, `SelLength` and `SelText`. `CmdV` is a CommandButton.

| Step | TextBox, RichTextBox, MaskEdBox | ComboBox, styles 0 and 1 |
|---|---|---|
| select 2 to 4 | selected: 2, 2 `cd` | the same |
| click CmdV, then SetFocus back | CmdV_Click: 2, 2 `cd`; after: 2, 2 `cd`; back: 2, 2 `cd` | CmdV_Click: 0, 0; after: 0, 0; back: 0, 8 `abcdefgh` |
| click the Toolbar's button | ButtonClick: 2, 2 `cd`; after: 2, 2 `cd` | the same |
| Alt+M, D, a menu | mnuDo_Click: 2, 2 `cd`; after: 2, 2 `cd` | the same |
| MsgBox | after: 2, 2 `cd` | after: 0, 8 `abcdefgh` |
| Form2 and back | while Form2 is up: 2, 2 `cd`; back: 2, 2 `cd` | while Form2 is up: 0, 0; back: 0, 8 `abcdefgh` |
| Tab in, caret at 3, then x | tabbed: 3, 0; typed: 4, 0, text `abcxdefgh` | tabbed: 0, 8 `abcdefgh`; typed: 1, 0, text `x` |
| Tab in, 2 to 4 selected before | tabbed: 2, 2 `cd` | tabbed: 0, 8 `abcdefgh` |
| text changed by code while away, caret was at 3, then Tab in | changed: 0, 0, text `new text`; tabbed: 0, 0, text `new text` | changed: 0, 0, text `new text`; tabbed: 0, 8 `new text`, text `new text` |
| 2 to 4 selected, text changed by code while away, then SetFocus | changed: 0, 0, text `new text`; back: 0, 0, text `new text` | changed: 0, 0, text `new text`; back: 0, 8 `new text`, text `new text` |
| SelStart = 0: SelLength = 8 from code while away, then Tab in | set: 0, 8 `abcdefgh`; tabbed: 0, 8 `abcdefgh` | the same |

The two RichTextBoxes have `HideSelection` True and False. The seven boxes in the first column logged the same at every step, and so did the two combos.

### What it looks like

The number of pixels in the system's highlight colour in the top 22 rows of the box, with 2 to 4 selected. 0 means no selection is drawn. The 13
pixels between 125 and 138 look like the blinking caret's (reasoned, not checked).

| Box | Selected | `CmdV_Click` | `ButtonClick` | A menu's Click | `Form2` up | Back from `Form2` |
|---|---|---|---|---|---|---|
| TextBox, `HideSelection` True | 125 | 0 | 125 | 125 | 0 | 125 |
| TextBox, `HideSelection` False | 125 | 138 | 125 | 125 | 138 | 125 |
| TextBox, `MultiLine` | 125 | 0 | 125 | 125 | 0 | 125 |
| TextBox, `PasswordChar` | 94 | 0 | 94 | 94 | 0 | 94 |
| MaskEdBox | 125 | 0 | 125 | 125 | 0 | 125 |
| ComboBox, style 0 | 125 | 0 | 125 | 125 | 0 | 455 |
| ComboBox, style 1 | 125 | 0 | 125 | 125 | 0 | 455 |

A RichTextBox draws its selection in another colour, so this count says nothing about one. The builds disagree at 1 of the steps, after a MsgBox, where one had not redrawn the box yet.

### While a menu is open

A text box and a combo, each with 2 to 4 selected. The menu holds `&Do`, and the form has a button captioned `&Do it`. A Timer reads the box while the menu is
open, then presses a letter.

- **The selection is still there and still drawn,** in the combo too.
- **D runs the menu's Click and never the button's,** with the menu opened by a click or by Alt+M.
- **Z, which nothing has,** does nothing.
- **No LostFocus or GotFocus,** as the menu opens or as it closes. When the menu's Click itself moves the focus, both events come after the Click.
- **`Screen.ActiveControl` and the form's own are still the box,** in the Click of the menu, of its item and of a submenu's item.
- **A submenu's letters work the same way:** Alt+M, S, E runs `&Each` in the submenu `&Sub`.
- **The top menu's Click runs as it opens. When it calls `SetFocus`, both events run while the menu is open,** and a letter is still the menu's.
- **Two Escapes leave everything as it was.** The next letter typed replaces the selection, in the combo too.
- **On the combo itself, `SetFocus` from that Click selects all its text,** though it has the focus already.

### A GotFocus that sends the focus back

`TextH`'s GotFocus calls `Text1.SetFocus`. Tab from `TextV` raises TextV LostFocus, TextH GotFocus, TextH LostFocus and Text1 GotFocus, and both `ActiveControl`s are `Text1`.

### Typing into it

Each cell has `SelStart` and `SelLength` once the focus is there, and the text after one more key: `x`, or `5` in a mask box.

| Box | Tab in, then type | SetFocus, then type | A click between its second and third characters, then type | A click past its text, then type | A second click between its second and third characters |
|---|---|---|---|---|---|
| MaskEdBox, `Mask` `##-##`, `12-34` | 3, 0; then `12-34` | 3, 0; then `12-34` | 3, 0; then `12-34` | 5, 0; then `12-34` | 3, 0 |
| The same, its GotFocus selecting all | 0, 5; then `5_-__` | 0, 5; then `5_-__` | 0, 5; then `5_-__` | 0, 5; then `5_-__` | 2, 0 |
| TextBox, its GotFocus selecting all | 0, 8; then `x` | 0, 8; then `x` | 0, 8; then `x` | 0, 8; then `x` | 2, 0 |
| ComboBox, its GotFocus selecting all | 0, 8; then `x` | 0, 8; then `x` | 0, 8; then `x` | 0, 8; then `x` | 2, 0 |
| ComboBox, style 0 | 0, 8; then `x` | 0, 8; then `x` | 0, 8; then `x` | 0, 8; then `x` | 2, 0 |
| ComboBox, style 1 | 0, 8; then `x` | 0, 8; then `x` | 0, 8; then `x` | 0, 8; then `x` | 2, 0 |

A mask box that's full takes no more digits, so `5` changes nothing until something is selected.

### Which controls Tab stops at

From `Text1`, on two forms of in-box controls, each in the order of its `TabIndex`:

- **MSComctlLib and TabDlg:** `TextV`, `ListView1`, `TreeView1`, `TabStrip1`, `SSTab1`, `Slider1`, `ImageCombo1`, `Text1`, and round again. Shift+Tab goes back through `ImageCombo1`, `Slider1`, `SSTab1`, `TabStrip1`.
- **MSComCtl2:** `TextV`, `UpDown1`, `DTPicker1`, `MonthView1`, `Text1`, and round again. Shift+Tab goes back through `MonthView1`, `DTPicker1`, `UpDown1`, `TextV`.

A Toolbar, a StatusBar, a ProgressBar and a FlatScrollBar are passed over, and `SetFocus` on one is error 438. An UpDown is stopped at, though a click on one leaves the focus
where it was (["Validate, and leaving a control"](validate-and-leaving-a-control.md)). `Alt` and the letter underlined in a Toolbar button's caption does nothing.

### In HexIDE

`TextBoxSelectionAndFocusTests` pins these for a TextBox and both combos. HexIDE differs in these:

- **`ComboBox.SelStart`, `SelLength` and `SelText`** are refused (#7123), so the combo's rows are pinned by what typing does.
- **`SetFocus` on a combo from the menu's opening Click** leaves its selection as it is.
- **A form with a MaskEdBox on it** is refused as it loads (#1098), so the box is tested on its own.

## Where in a combo box a click puts the caret down, and where it opens the list (2026-12-23, #8140, `/make`, native and p-code, SP6)

**The question.** Which part of a combo box is its edit box, and does a click above or below the text put the caret down or open the list?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-23 (hexide-int). The two builds logged the same lines. A left click at each pixel row of a Dropdown Combo and a Simple Combo, 100 by 21 pixels at MS Sans Serif 8, holding `abcdefgh`, and of a Dropdown Combo at MS Sans Serif 18, 160 by 37. The combo had the focus already, unless a row says so. `CB_GETDROPPEDSTATE` said whether the list was open.

| Clicked, 17 pixels in | Dropdown Combo | Simple Combo |
|---|---|---|
| rows 0 to 2 | nothing: all the text stays selected, and no list | the same |
| rows 3 to 17 | the caret goes down after `ab` | the same |
| rows 18 to 20 | nothing | the same |

| Clicked, row 10 of the Dropdown Combo | Result |
|---|---|
| 0 to 2 pixels in | nothing |
| 3 and 4 | the caret, at the start |
| 60 to 79 | the caret, at the end |
| 80 | nothing |
| 81 to 90 | the list opens |
| 99 | nothing |

- **The edit box is all of the combo but a border of 3 pixels and the button,** however little of it the line of text covers. At size 18, every third row from 3 to 33 of 37 put the caret down, and 0 and 36 did nothing.
- **Only the button opens the list.**
- **A first click, that brings the focus,** selects all the text wherever it lands, and opens nothing.
- **A drag** from 17 to 40 pixels in selected `cdefg` at rows 3, 4, 10, 16 and 17 alike, in both combos and in a TextBox.
