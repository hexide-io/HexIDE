## What Change sees while somebody types (2026-12-26, #9038, #9028, `/make`, native and p-code, SP6)

**The question.** A program that corrects or completes what's typed does it in `Change`: it reads `SelStart`, sets `Text`, and puts `SelStart` back. What does
it find there, and does what it sets stay?

**The probes.** All ran on the Win10 guest's own desktop, with keys from `keybd_event`:
- 30 key steps for a program that completes "second", from `Change`, from `KeyUp` or from `KeyPress`, 250 ms apart;
- eight programs of the usual kinds, below, 200 ms apart;
- 22 programs of a few keys each, for a TextBox, one with `MultiLine`, a Dropdown Combo and a Simple Combo. Each was typed twice: 150 ms apart, and without a
  pause.

Every program logged the text, `SelStart` and `SelLength` in each `Change` and `KeyPress`. **The four controls gave the same answers,** but where the table
says so, and typing quickly changed nothing. p-code gave native code's answers in every program, for the 22 with the keys 150 ms apart.

### In Change, the caret stands behind the letter already

| Keys | in `KeyPress` | in `Change` |
|---|---|---|
| `s` in an empty box | "", 0 | "s", **1** |
| `x` between "s" and "e" | "se", 1 | "sxe", 2 |
| Backspace behind "sxe"'s `x` | 8, "sxe", 2 | "se", 1 |
| `q` over the selected "e" of "se" | "se", 1, 1 | "sq", 2, once |
| `x` over the selected "bcd" of "abcdef", in a `MultiLine` TextBox | "abcdef", 1, 3 | **twice**: "aef", 1, then "axef", 2 |
| Ctrl+V, Ctrl+X, Ctrl+Z in a TextBox | 22, 24, 26 | the caret behind what was pasted |

Setting `Text` inside `Change` runs `Change` again, inside that line, with `SelStart` 0. What the program sets there stays: the next key goes in at its caret.

| `Change` | Keys | Text after them |
|---|---|---|
| `p = SelStart: Text = UCase$(Text): SelStart = p` | a b Left c Backspace d | `ADB`, the caret behind the D |
| the same | `a` to `t` without a pause | `ABCDEFGHIJKLMNOPQRST` |
| at three characters, `Text = Text & "-": SelStart = 4` | 1 2 3 4 5 | `123-45` |
| `If Not IsNumeric(Text) Then Text = old: SelStart = Len(old)` | 1 x 2 Left y 3 | `123` |
| `Text = Format$(…, "#,##0"): SelStart = Len(Text)` | 1 to 7 | `1,234,567` |
| `Text = Left$(Text, 3): SelStart = 3` | a b c d e | `abc` |
| finds a "y" with SelStart and SelLength, then `SelText = "zz"` | a y b | `azzb` |
| completes to "second", the rest selected | s e c Backspace x | `secx`: Backspace completes it once more |

Ctrl+V with an empty clipboard raises `KeyPress` 22 and a `Change` too, with the text as it was.

### KeyPress that changes the text itself

| `KeyPress` | Keys | Text after them |
|---|---|---|
| `KeyAscii = KeyAscii - 32` | a b Backspace c | `AC` |
| `If KeyAscii = 120 Then KeyAscii = 0` | a x b | no `x`, no `Change` for it |
| at `b`: `Text = "x"` | a b c | `bcx`: `Change` for the "x", then the letter goes in at 0 |
| at `b`: `Text = "xyz": SelStart = 3` | a b c | `xyzbc` |
| at `b`: `SelStart = 0: SelLength = 1` | a a b c | `bca`: the letter takes the selection's place |

### KeyDown that lets other keys in

`KeyDown` logs, and calls `DoEvents`: `a` to `e`, slowly or without a pause, still give each letter its `Change` in turn, and `ABCDE` with the capitals above. (The
letter is in the message queue behind its own `KeyDown`.) For the same reason a `MsgBox` in `KeyDown` doesn't keep the letter back: at `b` the box opens, and "Ab" is
in the TextBox before the box is closed.

**In HexIDE (#9038):** Avalonia's text box sets the text, which raised `Change`, and only then sets the typed text again and moves the caret. So `SelStart` was the
old one in `Change`, `Change` came twice when the program set the text, and the program's caret was lost: `secxond`, `1,235,674`. HexIDE now raises `Change`
when the key's work is done, and every row is as measured but these: a `MultiLine` box raises one `Change` over a selection (#9029), a TextBox raises no `KeyPress`
for Ctrl+V, Ctrl+X and Ctrl+Z and no `Change` for an empty paste, a letter whose `KeyDown` shows a `MsgBox` is lost, Ctrl+Z takes back one letter where VB6 takes back all that was typed, and a combo box's missing key events are #9045.

## The text that's there already (2026-12-26, #9038, `/make`, native and p-code, SP6)

**`Text = ` with the text the box has already does nothing.** The caret and the selection stay, and `Change` isn't raised. Any other text puts the
caret at 0 and raises it, `"ABCDEF"` over `"abcdef"` included. A TextBox with one line and with several, a Dropdown Combo and a Simple Combo agree.

| The box before: text, `SelStart`, `SelLength` | The line | Afterwards | `Change` |
|---|---|---|---|
| `abcdef`, 2, 3 | `Text = "abcdef"`, `Text = B.Text` or `B = "abcdef"` | 2, 3 | 0 |
| `abcdef`, 2, 3 | `Text = "ABCDEF"` | 0, 0 | 1 |
| `abcdef`, 2, 0 | `Text = "abcdef "` | 0, 0 | 1 |
| `12`, 1, 0 | `Text = 12` | 1, 0 | 0 |
| `abc`, 2, 0, `MaxLength` 3 | `Text = "abcdef"` | `abc`, 2, 0 | 0 |
| `abcdef`, 5, 0, `MaxLength` set to 3 since | `Text = "abcdef"` | `abc`, 0, 0 | 1 |

So a TextBox compares what's left of the text once `MaxLength` has cut it.

**What that means for typing.** A `Change` handler that writes the text back, as `Text1.Text = UCase$(Text1.Text)` does, leaves the caret alone as long
as the text is right already. `123` and `ABC` arrive as typed, and `abc` as `CBA`: after each small letter the text is another one, and the caret goes to 0.

| Handler in `Change` | `123` | `ABC` | `abc` | `a1b2` | `1234567` |
|---|---|---|---|---|---|
| `Text = UCase$(Text)` | `123` | `ABC` | `CBA` | `21BA` | `1234567` |
| `Text = Trim$(Text)` | `123` | `ABC` | `abc` | `a1b2` | `1234567` |
| `Text = Left$(Text, 5)` | `123` | `ABC` | `abc` | `a1b2` | `71234` |
| the digits only | `123` | empty | empty | `21` | `1234567` |

**Probes:** `s211`, 13 handlers with nine texts each, the letters put in with `SelText`, and 16 of them again with real keys; `sw24`, the lines above.
