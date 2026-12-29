## A Change handler that writes the text back (2026-12-26, native code with real keys, both builds by SelText, SP6)

**The question.** Many programs hold a TextBox to a form by writing it back in its own `Change`: `Text1.Text = UCase$(Text1.Text)`. Where's the caret afterwards, and in which order does the text come out?

**The probe.** Ten handlers. Real keys came from outside, through Windows, into a compiled program that had the focus. Each case was typed three times at once and three times with 120 ms between the keys: **all six gave the same.** The text in `[ ]` is what the box holds at the end, with `SelStart` behind it.

| Handler | Typed `abcd` | Typed `ABCD` | Typed `1234` |
|---|---|---|---|
| `Text1.Text = UCase$(Text1.Text)` | **[DCBA] 0** | [ABCD] 4 | [1234] 4 |
| `Text1.Text = LCase$(Text1.Text)` | [abcd] 4 | **[dcba] 0** | [1234] 4 |
| `Text1.Text = Trim$(Text1.Text)` | [abcd] 4 | [ABCD] 4 | [1234] 4 |
| `Text1.Text = Left$(Text1.Text, 10)` | [abcd] 4 | [ABCD] 4 | [1234] 4 |
| `Text1.Text = Left$(Text1.Text, 3)` | [abc] 0 | [ABC] 0 | [123] 0 |
| digits only, gathered by a loop | [] 0 | [] 0 | [1234] 4 |
| `Text1.Text = Format$(Text1.Text, "#,##0")` | [abcd] 4 | [ABCD] 4 | [1,234] 0 |
| `Text1.Text = Format$(Text1.Text, ">")` | **[DCBA] 0** | [ABCD] 4 | [1234] 4 |
| `UCase$`, then `Text1.SelStart = Len(Text1.Text)` | [ABCD] 4 | [ABCD] 4 | [1234] 4 |
| none | [abcd] 4 | [ABCD] 4 | [1234] 4 |

**Setting `Text` to the text that's already there does nothing: no `Change`, and the caret and the selection stay.** Setting it to any other text puts the caret at 0. (discriminating: `abcd` and `ABCD` into `UCase$`)

**So `UCase$` types small letters backwards in VB6 itself,** and digits and capitals forwards. Programs that do this set `SelStart` afterwards, or change `KeyAscii` in `KeyPress`.

### The same, one character at a time by `SelText`

`SelText` puts a character in at the caret, as a key does. Here both builds ran, with 14 handlers and nine texts, and gave the same 126 rows. The rows that show more than the table above:

| Handler | Put in | At the end | `SelStart` after each |
|---|---|---|---|
| `UCase$` | `a1b2` | `21BA` | 0 1 0 1 |
| `UCase$` | `12x3` | `312X` | 1 2 0 1 |
| `Trim$` | `ab cd` | `cdab` | 1 2 0 1 2 |
| `Left$(…, 5)` | `1234567` | `71234` | 1 2 3 4 5 0 0 |
| `Text1.Text = Val(Text1.Text)` | `1.5` | `51` | 1 0 1 |
| `Text1.Text = Val(Text1.Text)` | `-12` | `120` | 0 1 2 |
| `Text2.Text = Text1.Text`, and Text2's `Change` writes it into Text1 | `a1b2` | `a1b2` | 1 2 3 4 |

- **Two boxes that copy each other come to rest,** since the second one's write is of the text that's there.
- `Left$(…, 5)` doesn't refuse the sixth character. It throws the caret to the front, and the seventh goes in there.
- `Trim$` loses the space of `ab cd` and the caret with it, so `cd` lands in front of `ab`.

**Not measured here:** a box with `MultiLine`, and one with `MaxLength`.
