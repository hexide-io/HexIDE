## How a RichTextBox reads and writes RTF, word by word (2026-12-27, #9089, `/make`, native and p-code, SP6)

**The question.** A form's saved text can come from Word, from another program or from an older VB6. HexIDE stopped at the first word it didn't know. What does each word do in VB6, and how does `TextRTF` write it back?

**The probe.** Five programs with about 2,700 texts and 200 statements. Each text is one word alone, or two words together, or one of the shapes in which programs write their header, fonts, colours, lists and tables. Every row logged `Text` and `TextRTF`. Most rows that have to do with
fonts had a freshly loaded box, and 91 were asked both ways: in a box that had held other texts, and in a fresh one. Native and p-code gave the same lines. Windows 10, code page 1252.

A second page has whole texts, 146 of them, and what a save in VB6's IDE makes of them: `what-a-richtextbox-keeps-of-rtf-from-word-and-others.md`.

### In short

- **No word is an error.** What the box doesn't know, or knows and can't show, is passed over with its number.
- **What it keeps, it writes in its own order,** whatever the order was in the text.
- **A line has one format: the one that holds where its `\par` stands.** `\pard{\qc a}\par` isn't centred, and `\pard a\qc\par` is.
- **A font without a character set stays without one, until a letter above 127 comes.** See [the fonts](#fonts-without-a-character-set).

### The order in which it writes

For letters, whatever changes there, one behind the other:

`\cf` `\highlight` `\lang` `\expndtw` `\animtext` `\kerning`, the underline, `\super` or `\sub`, `\b` `\i` `\strike` `\protect` `\scaps` `\caps` `\v` `\outl` `\shad` `\embo` `\impr` `\disabled` `\revised` `\deleted`, `\up` or `\dn`, `\f` `\fs`

For a paragraph, behind `\pard`:

the borders, `\cbpat`, the list's group, `\ltrpar` or `\rtlpar`, `\keep` `\keepn` `\pagebb` `\noline` `\nowidctlpar` `\hyphpar0`, `\s`, `\fi` `\li` `\ri` `\sb` `\sa` `\sl` with `\slmult`, `\qc` `\qr` `\qj`, the tab stops

- **A word that ends is written as its own end:** `\b0`, `\ulnone`, `\nosupersub`, `\animtext0`, `\up0`, `\cf0`, `\highlight0`.
- **`\sl0` is nothing, and `\sl0\slmult1` is kept.** `\sl-300` gets a `\slmult0`.
- **Behind a word stands a space where a letter or a digit follows, and none before another word.** So it's `\fs20\'e9` and `\fs20\tab`, but `\fs20 a`. (discriminating: `\tab a` and `\tab\b`)
- **`\'7f` is written as the byte itself.**

### A last line without `\par`

**Its format isn't its own. It's the one of the line before,** but for the list and the tab stops, and with no line before it's the usual one.

| Text | `TextRTF` |
|---|---|
| `\pard\qc a` | `\pard … a` |
| `\pard\qc a\par\qr b` | `\pard\qc … a`, and `b` centred as well |
| `\pard a\par\pard\qc b` | neither is centred |
| `\pard a\par\pard\tx500 b` | `b` has its tab stop |
| `\pard a\par\qc\par` | the second line, an empty one, is centred |

A text without any letter, `\pard\qc}`, is empty in the box's own font.

### Fonts without a character set

An older box writes `{\f0\fswiss MS Sans Serif;}`, without `\fcharset`.

- **Letters up to 127 leave the font as it is,** and it's written without a character set again.
- **A letter above 127 gets a font of its own with one:** `\'e9t\'e9` gives `{\f0\fswiss\fcharset0 Arial;}{\f1\fswiss Arial;}`, with the line's end in the second.
- **The letters are those of 1252, also where the header says `\ansicpg1251` or `\ansicpg936`.** (discriminating: `\'e9` reads `é` with all three)
- **Which character set, is the font's:** 2 for Symbol, Wingdings, Webdings and Marlett; 255 for Script, Modern, Roman and Terminal, where `\'e9` reads `Ú`; otherwise 0.
- `\u1046?` in such a font gets 204, and the font is written `{\f0\fnil\fcharset204{\*\fname Arial;}Arial CYR;}`. In MS Sans Serif it becomes Tahoma. **Not followed:** HexIDE names what it can't write there.
- **`\fcharset1` is written as none,** and stays one font for all its letters. A character set that there isn't is 0.
- **With `\cpg1251` in the font's entry it's 204.**
- **In a form's saved text it's different after a save:** the box has read, written and read it again. So a header without `\ansicpg` has 1252 then, if there was a letter above 127.

`Arial (Body)`, Word's name for a text's font, is `Arial`. A name is cut at 31 letters.

**A font table counts wherever it stands** (2026-12-28, 36 rows): behind spaces that only indent the source, a letter, a `\par` or a colour table. The text before it is in the box's own font and size, and what follows starts in the
table's default font at 12 points. HexIDE took such a table for nothing, and read all of the text in the box's font.

### Letters of another character set, and `SelFontName`

In `x\'e8y` with a Russian font:

- **`SelFontName = "Arial"` keeps the character set** in a font that has it: `\fcharset204{\*\fname Arial;}Arial CYR`.
- **With a font that hasn't, only the other letters change.** `Arial CYR` isn't a font of this Windows, so `x` and `y` get it, and the Russian letter stays in its own.

### Lists

The older kind, `{\*\pn …}`, is the one that the box knows.

- **`{\pntext …}` is what a reader sees that doesn't know lists.** The box drops it where the line is in a list, and counts for itself: a list that says `1.` and three times `9.` is written `1.` to `4.`, with `\pnstart8` it's `8.` to `11.`
- **Without a list its text is shown,** `1.` and a tab.
- **`\pndec` `\pnucltr` `\pnlcltr` `\pnucrm` `\pnlcrm` are kept,** and `\pndecd` becomes `\pndec`.
- **Text that's put into a list by `SelText`, with a line's end, makes lines of the list.** They're counted anew.
- **`SelRTF` of a part of a list starts at the list's first number,** also when it's its second line.
- The bullet's font stands in the table behind those of the letters.

### Groups

- **Without `\*` a group that it doesn't know shows its text,** and with `\*` it's gone.
- **Gone in either case:** `\info`, `\header` and `\footer` in all their kinds, `\footnote`, `\ftnsep`, `\ftnsepc`, `\ftncn`, `\xe`, `\tc`, `\pntxta` and `\pntxtb` outside a list, `\fname` outside the font table.
- `\object` shows its text and its `\result`, but not its class, name and data.
- `\objdata`, `\objclass`, `\objname` or `\result` outside an object makes the whole text one that can't be read.

### Right to left

- **`\rtlpar` or `\fbidis` once, and the box writes `\fbidis` for good, with `\ltrpar` or `\rtlpar` in every paragraph,** also for later texts. Only a new box is without.
- **A font without a character set is written with `\fcharset0` in such a box,** `{\f0\fnil Arial;}` as `{\f0\fnil\fcharset0 Arial;}`. Of the 91 rows asked both ways 79 differ, all of them behind an `\rtlpar`, and for this reason alone. The first guess, that a
  box remembers its fonts' character sets, was wrong.
- **`SelIndent` in such a paragraph is written as `\ri`.**

### Saving a form

- VB6 writes the text anew at every save, and only what the box holds: `what-a-richtextbox-keeps-of-rtf-from-word-and-others.md` has 146 texts before and after. **HexIDE writes the record back byte for byte instead, on purpose:** a header from Word, a comment or a
  link that the box doesn't show would be gone, and VB6 doesn't say so. It's in the [specification](../../openspec/specs/interpreter-core/spec.md).

### Measured, and not followed

- `a{\b{\pntext\f0 1.\tab}}b` without a list: VB6 shows the number without the bold. HexIDE has it bold.
- **HexIDE doesn't write everything it reads.** For a table, a picture, a pattern behind a paragraph (`\shading`, `\bghoriz`, `\cfpat`), a border's colour or shadow and one between paragraphs, `\collapsed`, `\sbys`, `\revauth`, a line's end in `\rtlch`, and for letters that go
  from right to left, `TextRTF` and `SelRTF` stop with the word named. The text can be read, shown and saved with the form.
- **HexIDE doesn't draw everything it keeps:** see the RichTextBox rows in [the language table](../MISSING_LANGUAGE.md).
- `\u233` and `\u8217` with a character set that hasn't got the letter: VB6 changes the font, HexIDE names it.

### Not measured

- Whether it's the same with another version of Windows' rich edit control, and on a Windows with another code page.
- A picture's bytes, and `\*\objdata` with something in it.
