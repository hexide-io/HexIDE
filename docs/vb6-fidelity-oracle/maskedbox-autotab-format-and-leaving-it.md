## MaskEdBox: AutoTab, what it shows without the focus, leaving it, and its other members in code (2026-12-30, #1098, `/make`, native and p-code, SP6)

**The question.** What the pages on [the mask, its text and keystrokes](the-maskededbox-mask-text-and-keystrokes.md) and on [the box in code](maskedbox-in-code-any-mask-prompts-and-seltext.md) left open: when `AutoTab` moves on and how, what is on the screen once the focus has left, which events leaving raises, and what the members that had never been read answer.

**The probe.** 37 and 30 programs with real keys in Windows 10, and 107 rows in code, each once with the focus in another box and once in this one. A TextBox `T1`, the MaskEdBox `M`, a second one `N` and a CommandButton `C1`, in this tab order. Every event is written down, and what the box shows is read from its window with `WM_GETTEXT`. **Native code gave the same in every row.**

### The rules that the tables show

- **Without the focus the box shows `FormattedText`, and with it `Text`,** with the prompts. It changes over at each move. `Text` and the selection stay.
- **`Format` works on the whole text, prompts and literals included.** So a mask that isn't filled gives no number and no date, and the text shows as it is.
- **Leaving a box with an empty place raises `ValidationError`,** with the text and the first empty place. It comes after `Validate` and before `LostFocus`. A box that nothing was entered in raises it too, and `SetFocus` in code does as well. A `Validate` that cancels leaves no `ValidationError`.
- **A MsgBox raises it too,** and no `LostFocus`. Disabling the box raises neither, hiding it both.
- **`AutoTab` is a Tab key that the box sends itself.** It comes after the events of the typed character, asks `Validate`, passes over what a Tab passes over, and goes nowhere if the program has moved the focus meanwhile.
- **It comes when a typed character leaves no place empty,** whether one was empty before or not. Typing over the first character of a full box moves on, and so does the literal under the caret. It doesn't come for a box without a mask, for `SelText`, for `Text`, or for a character that's refused.
- **After a paste it depends on the keys that are still down.** With Ctrl+V the Tab arrives as Ctrl+Tab and stays in the box. With Shift+Insert it goes **backwards**. That is an accident of the way it's done and nothing to copy.
- **With nowhere to go the Tab is a character like any other:** `KeyDown` 9, `KeyPress` 9 and a `ValidationError`.

### Typed, with `Mask = "##-##"` and `AutoTab = True`

| Before | Typed | Text after | Where the focus is |
|---|---|---|---|
| empty | `1234` | `12-34` | `N` |
| `12-_4`, caret at 3 | `3` | `12-34` | `N` |
| `12-3_`, caret at 0 | `9` | `91-23` | `N` |
| `12-34`, the first character selected | `9` | `92-34` | `N` |
| `12-34`, caret at 0 | `5` | `12-34`, refused | `M` |
| `12-34`, caret at 2 | `-` | `12-34` | `N` |
| `12-34`, caret at 0 | Delete | `23-4_` | `M` |
| empty | `123`, Backspace, `34` | `12-34` | `N` |
| empty | Ctrl+V with `1234` | `12-34` | `M`, after `KeyDown` 9 |
| empty | Shift+Insert with `1234` | `12-34` | `T1` |
| empty | `SelText = "1234"` or `Text = "12-34"` | `12-34` | `M` |
| empty, `KeyAscii = 0` for the `4` | `1234` | `12-3_` | `M` |
| empty, `T1.SetFocus` in `Change` | `1234` | `12-34` | `T1`. `M` still hears `KeyDown` 9, `KeyPress` 9 and `ValidationError "12-34", 5` |
| empty, `T1.SetFocus` in `KeyPress` for the `4` | `1234` | `12-3_` | `T1`, after `ValidationError "41-23", 5` and `ValidationError "12-3_", 4` |

| Otherwise | Typed | Where the focus is |
|---|---|---|
| no mask, `MaxLength = 3` | `123` | `M` |
| `Mask = "(##)"` | `12` | `N` |
| `Mask = "&&"`, `AllowPrompt = True` | `1_` | `M` |
| `Mask = "##-"` | `12` | `N` |
| `M_Validate` cancels | `1234` | `M`, after `Validate` |
| `N` disabled, or its `TabStop` False | `1234` | `C1` |
| `N` hidden, `C1.TabStop` False | `1234` | `T1` |
| `M` last in the tab order | `1234` | `T1` |
| `M.TabStop` False | `1234` | `N` |
| all the others disabled | `1234` | `M`, after `KeyDown` 9, `KeyPress` 9, `ValidationError "12-34", 5` |
| `N.AutoTab` True with `Mask = "##"` | `123456` | `C1`, with `56` in `N` |

The events of the first row's last key: `M_KeyDown` 52, `M_KeyPress` 52, `M_Change`, `M_KeyUp` 52, `M_Validate`, `M_LostFocus`, `N_GotFocus`. With the keys pressed one over the other the `KeyUp` goes to `N`.

### What the box shows

| `Mask`, `Format` | `Text` | without the focus | with it |
|---|---|---|---|
| `##/##/####`, `dd-mmm-yy` | `03/04/2026` | `03-Apr-26` | `03/04/2026` |
| `##/##/####`, `dd-mmm-yy` | `03/04/____` | `03/04/____` | `03/04/____` |
| `##:##`, `hh:mm AMPM` | `13:45` | `01:45 PM` | `13:45` |
| none, `Currency` | `1234.5` | `£1,234.50` | `1234.5` |
| none, `>` | `abc` | `ABC` | `abc` |
| none, `0.00;(0.00);zip` | `0` | `zip` | |
| none, `Yes/No` | `1` | `Yes` | |
| none, `0.0` | `1`, a tab and `x` | the same | |
| `##`, `Yes/No` | `1_` | `1_` | |
| `##`, `0%`, `PromptInclude` False | `12` | `1200%` | `12` |
| `##`, `0.0`, `PromptInclude` False | `1` | `1_` | |
| `##`, `0.0`, `PromptChar = " "` | `1 ` | `1.0` | |
| `##-##`, none | `12-__` | `12-` and two spaces | `12-__` |

`Text = "77"` with `Format = "Currency"` shows `£77.00` at once in a box without the focus. **`Format = ""` leaves the old picture there:** `FormattedText` reads `1234.5` and the box still shows `£1,234.50`.

### Leaving it

| `Text` | How | Events |
|---|---|---|
| `__-__` | Tab | `Validate`, `ValidationError "__-__", 0`, `LostFocus` |
| `12-__` | Tab | `Validate`, `ValidationError "12-__", 3`, `LostFocus` |
| `1_-34` | Tab | `Validate`, `ValidationError "1_-34", 1`, `LostFocus` |
| `1 -__` with `&&-&&` | Tab | `Validate`, `ValidationError "1 -__", 3`, `LostFocus` |
| `12-**` with `PromptChar = "*"` | Tab | `Validate`, `ValidationError "12-**", 3`, `LostFocus` |
| `12-__`, `PromptInclude` False | Tab | `Validate`, `ValidationError "12-__", 3`, `LostFocus` |
| `12-34` | Tab | `Validate`, `LostFocus` |
| `12-__`, `Validate` cancels | Tab | `Validate` |
| `12-__`, the next one's `CausesValidation` False | Tab | `ValidationError "12-__", 3`, `LostFocus` |
| `12-__` | `T1.SetFocus` | `ValidationError "12-__", 3`, `LostFocus` |
| `12-__` | `M.Visible = False` | `ValidationError "12-__", 3`, `LostFocus` |
| `12-__` | `M.Enabled = False` | none, and it shows `FormattedText` |
| `12-__` | `MsgBox` | `ValidationError "12-__", 3` |
| `12-__` | Enter with a `Default` button, or `Hide: Show` | none |

### Members in code

| Statement, from `12-34` | Answer |
|---|---|
| `Text = "12-3"`, `"ab"`, `""` | error 380, `Change`, and **`Text` stays `12-34`** |
| `Text = "12-345"` | the same, and `MaxLength` is 6 |
| `Text = Null` | error 94 |
| `Text = 1234` with `####` | `1234` |
| `SelStart` or `SelLength` 32767 to 65535, 99 | the end of the text |
| `SelStart` or `SelLength` 65536, 70000, -1 | error 380 |
| `ClipMode` -1, 2, 3, 99 | error 380 |
| `MaxLength = 10` | 10, the text stays |
| `MaxLength` 0, 65 | error 380 |
| `Mask = ">"` | reads `>`, no places, `MaxLength` 64, and the box takes any text |
| `Mask = "#\"` | reads `#\`, one place |
| `Mask = "##"` again | no `Change` |
| `Mask = 5` | reads `5`, and the text is `5` |

**Two members go by whether the box has the focus:**

| | with the focus | without it |
|---|---|---|
| the selection after `SelText =`, and after a refused `Text =` | `SelStart` 0, `SelLength` 0 | as it was |
| `MaxLength = 3` | the text is cut: `12-` | `Text` stays `12-34`, and the box shows `12-` |

| Member | At first | Takes | Else |
|---|---|---|---|
| `BorderStyle`, `Appearance` | Long 1 | 0, 1 | error 380 |
| `MousePointer` | Long 0 | 0 to 15, 99 | error 380 |
| `OLEDragMode` | Long 0 | 0, 1 | error 380 |
| `OLEDropMode` | Long 0 | 0, 1, 2 | error 380 |
| `HideSelection` | Boolean True | | error 383, any value |
| `BackColor` | Long -2147483643 | `255`, `&H8000000F`, `&H1000000` | -5 is error 380 |
| `ForeColor` | Long -2147483640 | `255` | |
| `FontName`, `FontSize` | `MS Sans Serif`, Single 8.25 | `Arial`; 12; 9.1 is 8.25 | 0 is error 380 |
| `Font.Size`, `Font.Charset`, `Font.Weight` | Currency 8.25, Integer 0, 400 | | |
| `Format`, `PromptChar`, `MaxLength`, `ClipMode` | empty, `_`, Integer 64, Long 0 | | |
| `MouseIcon` | is not Nothing | | |

### How it looks

Pictures of ten boxes beside ten TextBoxes with the same properties, p-code, Windows 10 at 100%: `BorderStyle` 0 and 1, `Appearance` 0 and 1, colours, disabled with and without a back colour, and three fonts.

- **It's drawn as a TextBox is,** its edge, its back colour and a disabled one's grey text included, and the text stands in the same place.
- **With a TrueType font its text begins further right:** 4 pixels with Arial 12 bold, and 1 pixel with Courier New 9.75. In MS Sans Serif, also underlined and italic, there's no difference. I haven't looked for the rule.

### What was overturned

**The page on the box in code said that a refused `Text` empties the box.** It doesn't: the text stays as it was. The rows there each began with an empty box, and "the empty mask" after an error was only what had been there before. It also said that the caret and the selection stay after `SelText`. That goes for a box without the focus, which all of its rows were. Both sentences are corrected there.

**No rule for one row:** with `T1.SetFocus` in `KeyPress` the typed `4` is tried at the beginning of the box, not at the caret, and refused there.

**Not measured:** a box in a UserControl or an MDI child, leaving it for another program, and `AutoTab` with an input method.
