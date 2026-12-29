## A RichTextBox's text from code: events, the look of what's written, and its RTF (2026-12-26, #9004, `/make`, native and p-code, SP6)

**The question.** `Text = "abc"` raised SelChange and then Change on [the control's page](in-box-controls-the-richtextbox.md#change-and-selchange-from-code), and #9004 found that SelChange doesn't always come. When does it? And which format does a
text get that's written from code?

**The probe.** Nineteen programs with about 1,600 rows, for the text and its RTF each in a freshly loaded form. One box as it comes from the toolbox, sixteen with a `Font` of their own, four of them with a saved text. Every row logged the events, the selection, the format at the caret and that of
every letter, or `TextRTF`. Native and p-code gave the same lines.

### Events

- **SelChange comes when the selection is another one afterwards, and only then.** `Text =` and `TextRTF =` put it at 0,0, so with the caret at 0 there's Change alone. (discriminating: `Text = "abc"` with the caret at 0 and at 2)
- **Change comes with every write,** the same text again included, but for one case: **a box that was empty and still is raises nothing,** whether by `Text = ""`, `TextRTF = ""` or `SelText = ""`.
- **`SelText = ""` with nothing selected raises nothing.** With something selected it's SelChange, then Change.
- **`SelBold`, `SelItalic`, `SelColor`, `SelFontSize`, `SelFontName` and `SelProtected` with nothing selected raise nothing.** With a selection they raise Change, the value it has already included.
- **`SelAlignment` always raises Change,** with nothing selected, in an empty box, and for the same value again.

### Which format a text gets

| Written | It looks like |
|---|---|
| `Text = "new"` over a text | **the first letter of the old text,** wherever the caret is and whatever was set there. The whole new text, its end included |
| `Text = "new"` after `Text = ""` or `TextRTF = ""`, or in a new box | **the box's own `Font`,** black. A `SelBold = True` in between counts for nothing |
| `SelText = "x"` with nothing selected | the letter **before** the caret. At the start of the text or of a line, the one after it |
| ... after `SelBold = True` at that place | as set there. `SelStart` to the same place or `SelLength = 0` keeps it, going away and back loses it |
| `SelText = "x"` over a selection | the first letter selected |
| ... after `SelText = ""` had removed something there | the first letter removed, until the caret moves |

- **After `Text = ""` the caret still has the old format,** and `SelText = "typed"` uses it, but `Text = "new"` doesn't. A second `Text = ""` ends that too.
- **`Text =` takes the alignment away:** a centred text is left-aligned afterwards.
- **The end of the text has a format of its own.** `SelLength = 99` reaches past the last letter and formats it as well, `SelLength = 3` on `abc` doesn't.
  - A line written at the end in red, `SelColor = 255: SelText = "one" & vbCrLf`, leaves it black. **So the next line is black,** at once or after `SelStart = Len(Text)`. Without the line's end, `SelText = "one"`, the next text is red.
  - Emptied by `SelText = ""`, the box gives a new `Text` the end's format: bold after `SelLength = 99`, plain after `SelLength = 3`. (discriminating: both rows; rules out "the caret's format")
  - Emptied from past the end, `SelLength = 99: SelText = ""`, the box gives it the first letter's format too.
  - After `TextRTF =` the end is as the RTF leaves it: plain for `{\b two}\par`, bold for `\b two\par`.
- **Half a line's end counts as the caret before it.** In `ab`, CR LF, `cd` with `ab` bold, `SelStart = 2: SelLength = 1` reads bold, and with `cd` bold plain.
- **The selection can't begin or end inside a line's end.** `SelStart = 3` there reads 2 again, and `SelStart = 0: SelLength = 3` reads 0,2. The text's own end counts as one: in `abc`, 0,4 reads 0,3 and 0,5 stays 0,5.

**Overturned:** the control's page says "Setting Text keeps the formatting at the insertion point". It's the first letter's. The caret was at 0 in that probe.

### `SelColor`

**A Long, VarType 3, early and late,** and Null over two colours. It isn't among the colours that a late-bound read gives as VarType 19.

### The RTF

- **What's set at the caret isn't in `TextRTF`,** and neither is what the caret keeps after `Text = ""` or `SelText = ""`.
- **The end's format is:** `abc` in red reads `\pard\cf1\lang1033\f0\fs17 abc\cf0`, a space, and the closing `\par`.
- **The colour comes before `\lang1033`,** the alignment before both.
- **The font and colour tables hold what the text uses, in its order,** not in the order of assigning. A font that nothing uses any more is gone.
- **A black that was chosen after red has an entry of its own:** `\red0\green0\blue0` in the table and `\cf1`. HexIDE writes no colour. It looks the same.
- **Every font is `{\f0\fnil\fcharset0 Name;}`,** by the box's `Font` and by `SelFontName`. A symbol font is `\fcharset2`, and a `Font` with a Charset has that, `\fcharset238`.
- **A read font keeps its words,** `\fswiss\fprq2\fcharset0 Arial`, or none for `{\f0 Arial;}`, after `Text =` too.
- **A text that starts in `\fnil\fcharset0 Arial` doesn't name it:** `\pard\lang1033\fs18 abc`. Any other font has its `\f0`, Arial as `\fswiss` or without a charset included.
- **The size is written again where the points differ,** though both are `\fs17`: 8.25, the usual box's, and 8.5, what `\fs17` is after reading.
- **A paragraph with another alignment is preceded by `\pard`:** `ab\par \pard\qc cd`.
- **The box's `Font` in whole pixels:** Courier New 10 reads 9.75. A font that the machine hasn't got becomes Arial. HexIDE keeps the name.

### The first line: code page and languages

| The document | Begins | Language of the text |
|---|---|---|
| a new box, also after `SelText =`, or emptied | `{\rtf1\ansi\ansicpg1252\deff0\deflang1033` | not written |
| after `Text = "abc"`, or `TextRTF = "abc"` | `{\rtf1\ansi\deff0` | `\lang1033` |
| after `TextRTF =`, and as a form loads | `{\rtf1\ansi\ansicpg1252\deff0`, and the `\deflang1031` it had | `\lang` where it isn't the `\deflang` |

- **The code page is the header's or, without one, the first font's that has a character set:** 1252, 1250 for 238, 1251 for 204, and none if there's no such font. 255 gave 850, the machine's.
- **The language belongs to the letters.** Without a `\lang` it's the `\deflang`, or else 1033. `\lang1031 ab\lang1033 cd` is written so again, and a new `Text` takes the first letter's.
- **`SelRTF` begins as `TextRTF` does.** With nothing selected, or half a line's end, it's that line and `\uc1 }`.

### Reading

- **Without `\fonttbl` the text looks as the box does,** and a `\f0` in it means nothing: `{\rtf1\ansi Hello \b World\b0 !}`. In `SelRTF` it's as the text it replaces.
- **With a table and without `\fs` it's 12 points.** `\plain` goes back to that and to the first font.
- **`\line` and `\page` are read as a line's end, `\~` as a space, `\_` as `-`,** and the dashes and quotes, `\endash`, `\emdash`, `\lquote`, `\rquote`, `\ldblquote`, `\rdblquote`, as `-`, `'` and `"`. `\bullet` stays Chr$(149).
- **They're written, too:** a single `vbCr` or `vbLf` is a `\par` and comes back as `vbCrLf`, Chr$(11) is `\line`, Chr$(12) `\page`, Chr$(7) `\'07`, Chr$(160) `\~`, Chr$(173) `\-`, and Chr$(145) to Chr$(151) have those words.
  **So a text with a real dash loses it when its RTF is read back.** HexIDE writes them as `\'97`, which doesn't.
- **Measured, but no rule:** `vbCr & vbCrLf` within a text is written as one space, and a `vbCr` at the end as a space without the closing `\par`. HexIDE writes two line ends, and one.

- **A letter above 127 is one of its font's character set,** written as `\'e9` or as itself: `\'e8` in a `\fcharset238` font. Where there's no font table, it's the header's `\ansicpg` that counts. (discriminating: `\ansicpg1251` with a
  `\fcharset0` font reads Chr$(207) and Chr$(240), without a font table two Russian letters) A font without a set reads Windows-1252's letters, and [a letter above 127 gives it `\fcharset0`](how-a-richtextbox-reads-and-writes-rtf-word-by-word.md#fonts-without-a-character-set). This page said before that the
  header's code page does that. That was one text with such letters in it, and 108 others say no.
- **A box with `MultiLine` False keeps the first line,** up to the first `\line`, `\page` or `\par`, from its form and from `TextRTF =`.
- **A font's name outside ASCII** is written with `\'e9` in the font's own character set, and read so or as it is.

**HexIDE refuses** a letter of another character set that Windows-1252 hasn't got, `\'e8` in `\fcharset238`, where VB6 gives a `c`.

### SelRTF

226 selections over several looks, lines and alignments, and 366 rows that put one text's RTF into another, at its start, within it, at its end and over a selection. The test's file has 555 of them.

- **It's written as the whole text is, with the fonts and colours that it uses.** Where it ends inside a line there's no `\par` at the end, and without any line's end in it no `\viewkind4` either: `{...}` and `\uc1\pard\cf1\lang1033\f0\fs17 ab}`.
- **A selection that ends with a line's end has that line's `\par`,** and the end's own look. The text's hidden end counts the same.
- **A line that's put in has its own alignment, and so has what stood before it on its first line.** What comes after the last line's end that's put in is in the paragraph it's put into. So `\qc first\par second` in a text that's on the left
  centres `first` and not `second`. (discriminating: the rows with a text before and behind)
- **Such a line keeps its `\pard`,** though the next one is aligned the same.
- **A last line that's empty has an alignment of its own,** which stays when text is put before it.

- **A selection that ends with an empty line gives that line its own paragraph** (2026-12-28, 24 rows). `Title` centred and an empty line on the left, with both ends selected, are `\pard\qc ... Title`, `\par \pard`, `\par }`. HexIDE wrote the
  empty line in the title's paragraph, so a pasted heading centred the line behind it.
- **A text that isn't RTF goes in as it stands, and takes the place's looks and paragraph,** as `SelText` does (2026-12-28, 44 rows). `SelRTF = "x" & vbCrLf & "y"` within a centred `abcd` leaves two centred lines, and within a list two with a dot.
  Over a selection VB6 takes that out first, with a SelChange and a Change of its own, and then puts the text in, with another of each.

### A letter with the number 0 (2026-12-28, `/make`, native and p-code, SP6)

Such as a buffer from a Windows call has them. 18 rows.

| Written | What comes of it |
|---|---|
| `Text = "ab" & Chr$(0) & "cd"` | five letters. `TextRTF` writes `\'00` for it |
| `TextRTF` or `SelRTF` with a text that isn't RTF, `LoadFile` of a text | all of it, too |
| `SelText = "x" & Chr$(0) & "y"`, or a paste | **only `x`** |
| RTF with one in it, not as `\'00` | a space |
| `Text = Chr$(0) & "ab"` | **error 7, "Out of memory", and the box is empty** |

HexIDE does the same but for the last row, where it keeps the three letters.

### Find, Span, UpTo and GetLineFromChar

The text was `Cat cat concat CAT`, CR LF, `second cat line`, and 302 calls were asked, with different starts, ends, options and selections.

- **`Find` returns where it found the text, counted from 0, or -1, and selects it there.** With -1 the selection stays.
- **Without a start it looks within the selection,** or in the whole text with nothing selected, wherever the caret is. (discriminating: from 5,0 it finds `cat` at 0, from 4,3 only at 4)
- **With a start it looks from there on,** the start included, and with an end up to it. An end of -1 is the text's end. A start below 0 finds nothing.
- **Options:** 2 whole words, 4 the same capitals, 8 no selecting. Without 4, capitals make no difference, `É` and `é` included. For 2 an underscore ends a word, and an apostrophe doesn't.
- **An empty text is never found.** `Null` as the text is error 94, and as the start, or a text that's no number, 380.
- **`Span` selects from the caret on, or up to it, while the letters are in the set,** or while they aren't. **`UpTo` puts the caret there** instead, and to the end of the text where nothing stops it. Capitals count, and `a-z` is three letters.
- **`GetLineFromChar`** counts from 0, lines on the screen where the text is wrapped. Past the end it's the last line, and below 0 error 32000.
- **Measured, but not followed:** `UpTo` backwards that comes to the start of the text moves the caret and raises no `SelChange`. Every other move raises one, and HexIDE raises it there too. `Find(vbCr)` selects nothing, and `Find(vbLf)` the whole line end.

### Protected text

- **Code can't format it:** `SelBold`, `SelItalic`, `SelUnderline`, `SelStrikeThru`, `SelColor`, `SelFontName`, `SelFontSize`, `SelAlignment` and `SelRTF` are error 32011, "The operation cannot be preformed on protected text", spelled so. So it is with only a part of the selection
  protected, and with the caret inside. `SelText`, `Text`, `TextRTF` and `SelProtected` are taken.
- **`SelProtected = True` with nothing selected** makes the caret a protected place until it moves: `SelColor`, `SelBold`, `SelAlignment` and `SelRTF` are error 32011 there, a letter isn't taken, and `SelText` goes in and is protected (2026-12-28, 42 rows).
- **Typing is refused inside it,** and at its start only where it begins a line. Right behind its last letter and right before its first, a letter goes in, and isn't protected. The caret there reads `SelProtected` False behind the text and True in it.
- **Backspace and Delete** that would take a protected letter do nothing, and neither does a key over a selection that has one.

### A box for one line

102 rows with `MultiLine` False: `SelText`, `SelRTF`, `Text` and `TextRTF` with lines in them, at five selections in `abc`, and pastes.

- **It takes the first line and drops the rest, without an error.** A `vbCr`, a `vbLf`, Chr$(11) and `\line` end it as CR LF and `\par` do, and so does a paste.
- **`SelText = vbCrLf` alone puts the line's end in:** `a`, CR LF, `bc`. `SelText = vbCrLf & "y"` puts in nothing, and raises nothing where nothing was selected.
- **Not followed:** `SelRTF` with an empty first line raises Change, though the text stays as it was.

### Keys over a selected line's end

376 rows: five texts, every selection up to a line's end, and eight keys and pastes. 30 more with the selection made by Shift gave the same.

| Key | `bc` and the line's end, selected in `abc`, CR LF, `de` | the whole line | the line's end alone |
|---|---|---|---|
| a letter `x` | `ax`, CR LF, `de` | `x`, CR LF, `de` | `abcx`, CR LF, `de` |
| Delete, Ctrl+X, Ctrl+V | **`a`, CR LF, `de`** | `de` | `abcde` |
| Backspace | `ade` | `de` | `abcde` |
| Enter | the selection makes way for a line's end | the same | the same |

- **A letter always leaves the line's end,** so the next line doesn't move up.
- **Delete, a cut and a paste leave it where the selection begins within a line and has more in it.** What the cut puts on the clipboard is without it, too, while Ctrl+C copies the line's end along. (discriminating: the selection from 1 and from 0)
- Past the text's hidden end it's all the same: it goes.
- **Not followed:** Ctrl+X with only the hidden end selected empties the clipboard of its text. HexIDE leaves the clipboard alone.

The arrows, Home and End: [the keys that move the caret](in-box-controls-the-richtextbox.md#the-keys-that-move-the-caret-2026-12-27-9077-make-native-and-p-code-sp6).

**Not measured:** `Undo` afterwards; `Find` over a line's end that's written as a single `vbCr`; the pointer over protected text; Ctrl+I over a line that's selected with its end, for which HexIDE does as for a letter.

### Copying and pasting with the looks

453 rows (2026-12-27): six texts with bold and centred lines, copied or cut from sixteen selections and pasted at the start, inside, over the selection and at the end; Ctrl+A with nine things after it; ten texts in another program's RTF; and a letter typed or written behind a
paste. Keys were pressed on the desktop. Native and p-code alike.

- **A paste of RTF is a `SelRTF =`.** The ten texts gave the same text, caret and `TextRTF` both ways. So a line that's copied with its end comes back with it, and with its own alignment. (discriminating: `two` and its end, bold and centred, pasted at 0)
- **A letter behind a paste looks as the last one pasted,** or as the line it's put into where the paste ended with a line's end. The same with a key, with `SelText` and after `SelRTF =`.
- **Ctrl+A takes the text's hidden end along:** `SelLength` is 5 for `one` and 2 for an empty box. An older row on [the control's page](in-box-controls-the-richtextbox.md#events-with-real-input) has 0,16 for `alpha beta gamma`. Asked
  again, with the caret at 0 and at 1, it's 0,18, in the event and after it. What was different then isn't known.
- **So everything copied and pasted over itself has a line's end more:** `one`, Ctrl+A, Ctrl+C, Ctrl+V is `one`, CR LF. As plain text the clipboard has `one` alone. A letter over it leaves only the letter, also where the text ends with a line's end.
- **A cut that begins within the last line and goes past its end leaves the end off the clipboard as well,** where Ctrl+C has it: `one` from 1, cut and pasted, is `one` again, and copied and pasted over it's `one`, CR LF.
- In `TextRTF` a line that came with RTF or was aligned has a `\pard` before it where one made by `Text` comes before, and so has the last paragraph, unless everything with the hidden end was taken out before.
- **Not followed:** with only the hidden end selected, Ctrl+C copies a line's end. HexIDE copies nothing.
