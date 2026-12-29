## What a RichTextBox keeps of RTF from Word and others (2026-12-27, native and p-code, SP6)

**The question.** A program sets `TextRTF` to a text that Word wrote, or has one in its form's `.frx`. What does the box show, and what do `TextRTF`, `SelRTF` and `SaveFile` give back? What becomes of a word that it doesn't know?

**The probe.** 146 texts, written for this, with the groups and words that Word, WordPad and other programs write. Each was
- given to one box by `TextRTF =`, and then `Text`, `TextRTF`, `SelRTF` of a part and of everything, `SaveFile` and `LoadFile` were read;
- put into another box's text by `SelRTF =`;
- stored in a form's `.frx`, a box for each.

A fourth way, a save in VB6's IDE, is in the last section. Native and p-code alike, on Windows 10 (the box draws and reads through Windows' own rich edit control), code page 1252.

### In short

- **A word it doesn't know is passed over,** with its number: `a\nosuch5 b` is `ab`. So is one that it knows and can't show.
- **A group with `\*` and an unknown word is dropped with everything in it. Without the `\*` its text is shown:** `a{\nosuch inside}b` is `ainsideb`. The word has to stand right behind the `\*`; with a space between them the text is shown too.
- **A text it can't read isn't refused by `TextRTF =`: the box shows the source,** `{\rtf1\ansi…`, as plain text, and there's no error. `LoadFile` raises 321, "Invalid file format", for the same text.
- **What comes back is written anew:** only what the box shows, in its own words and order, with the fonts and colours that are in use.
- **For anyone working in VB6: a RichTextBox doesn't hold a text from Word whole, and the form's file gets only what the box holds.** VB6 doesn't say so. More in [the section on the save](#what-a-save-in-vb6s-ide-does-to-the-text-in-the-frx).
- `SelRTF` of the whole selection is `TextRTF`. `SaveFile` writes `TextRTF` and a zero byte. `LoadFile` of that gives the same again but for the typographic signs below.

### What is dropped

Gone, and without a trace in `Text`: `\info` with title and author, `\*\generator`, `\header`, `\footer`, `\footnote` with its text, `\*\bkmkstart`, comments (`\*\annotation`), `\*\listtable`, `\*\rsidtbl`, `\*\themedata`, `\*\latentstyles`, `\mmathPr`, `\upr`, shapes with the text in them, a picture as PNG or without data, page size, margins, columns, `\sect`.

Dropped as formatting only: `\striked1`, `\cb`, `\chcbpat`, `\expnd`, `\charscalex`, cell borders and shading (`\clbrdrt`, `\clcbpat`), `\widctlpar`, `\insrsid`, `\af`, `\noproof`, `\ls`, `\ilvl`.

### What is kept, and how

| In the text | `Text` | `TextRTF` after |
|---|---|---|
| bold, `\ul` and six other underlines, `\strike`, `\super`, `\sub`, `\up`, `\dn`, `\scaps`, `\caps`, `\outl`, `\shad`, `\embo`, `\highlight`, `\expndtw`, `\kerning`, `\protect`, `\deleted`, `\revised`, `\lang` | the letters | kept |
| `\v` | **the hidden text is in `Text`** | `\v` |
| `\qc` `\qr` `\qj`, indents, `\sb` `\sa` `\sl`, tabs of every kind, `\box`, `\cbpat`, `\keep`, `\keepn`, `\pagebb` | | kept |
| a style sheet | nothing | only the styles in use, cut to `{\s1 heading 1;}`, with `\s1` on the paragraph; the formatting stands beside it |
| a table | **a tab after each cell, a line break after each row:** `One⇥Two⇥↵` | the rows with `\trowd`, `\cellx`, `\intbl`, `\cell`, `\row` |
| `\cell` without a row | nothing | dropped |
| a list, Word 97 (`\listtext`) | **the bullet and a tab as ordinary text,** in Symbol | text |
| a list, older (`\pntext`, `\*\pn`) | without the bullet | kept, `\pntext` for each paragraph |
| a picture, `\wmetafile8` | a space | kept, in groups of 78 digits |
| a picture, `\dibitmap0` | a space | as a metafile |
| `\*\shppict` with PNG and `\nonshppict` with a metafile | a space | the metafile |
| `\object` with a `\result` | the result's text, and any bare text in the group before it: `a{\object{\*\objclass X}in{\result out}}b` is `ainoutb` | text |
| a field, `PAGE` | its result, `3` | text |

**A link gets its address into the text:**

| Field | `Text` |
|---|---|
| `HYPERLINK "http://example.com/"`, result `this page` | `this page <http://example.com/>` |
| the result is the address itself | `<http://example.com/>` |
| no result | `"http://example.com/"`, with the quotes |
| without quotes round the address, or `HYPERLINK \l "mark"` | only the result |

`TextRTF` then has no field any more, but this text.

### Signs

| Word or sign | `Text` |
|---|---|
| `\par`, `\line`, `\page`, `\'0d`, `\'0a`, a backslash before a line break | a line break |
| `\sect`, `\column`, `\softline`, `\:`, `\|` | nothing |
| `\tab`, `\'09`, a tab in the source | a tab |
| a line break in the source | nothing |
| `\bullet` | `•` |
| `\emspace`, `\enspace` | a space |
| `\-` | the soft hyphen, 173 |
| **`\lquote`, `\rquote`, `\ldblquote`, `\rdblquote`** | **straight quotes, `'` and `"`** |
| **`\emdash`, `\endash`, `\_`** | **`-`** |
| **`\~`** | **an ordinary space** |
| `\'91` to `\'97`, `\'a0`, or the same by `\u` | the real sign, `‘` `’` `“` `”` `–` `—`, a no-break space |
| `\'00` | **the text ends there** |

**So typographic signs don't survive a save and a load.** The box writes `’` as `\rquote` and reads `\rquote` as `'`. **From a form's `.frx` they are straight at once,** though the file has `\'92`: the box behaves as if it read the text, wrote it and read it again. (discriminating: the same text by `TextRTF =`, where `’` stays)

`\u` is passed on as a letter of its own: on code page 1252 `Text` has `?` for `Ж` and for an emoji's two halves, and `TextRTF` keeps `\u1046?`. `\uc0` and `\uc2` are followed. In `a\u1046b` the b stands for a machine without the letter and is swallowed; in `a\u8217{b}` it isn't. `\mac` and `\pc` are not: `\'8e` is `Ž` there as well.

### Fonts, sizes, colours

- Without `\fs` the text is 12 points, `\fs24`, if there's a font table. **Without a font table the box's own font and size count.**
- `\f9`, a font that isn't in the table, gives the first one. `\cf9`, a colour that isn't in the table, changes nothing. A colour table behind the text counts from there on.
- `\fs` without a number is `\fs0`, and `\b2` is bold.
- Words may be in capitals: `\B` is bold, `\Par` a paragraph.
- **`\pard\rtlpar` switches the box over for good:** `\fbidis` and `\ltrpar` stand in every `TextRTF` after that, also for other texts, and a font without a character set in its source gets `\fcharset0`. One box took all 146 texts by code here, so 82 of those answers carry the first two and four of them the third. The answers from a `.frx` don't: each had a box of its own.
- Without `\rtlpar` the character set isn't kept: after a text with `\fcharset0` or `\fcharset204`, the same font without one is written without one (four orders, a box for each, 2026-12-27).

### Texts it can't read

The source shows as plain text for:
- a group that isn't closed at the end;
- `\'zz` and `\'4z`, a code that isn't hexadecimal;
- **a word of more than 32 letters,** also in a group with `\*`, and a number of 12 digits or more. 11 are taken, and too large a size becomes `\fs409`;
- `\bin` in the text, whatever its bytes are. In a picture or in a group that's dropped it's fine.
- a space in front of `{\rtf1`. **A line break in front is taken by `TextRTF =`, and refused by `LoadFile`.**
- only `{\rtf1`, or no RTF at all.

`SelRTF =` puts in what was read up to the bad place, and the source behind it.

Taken without complaint: a brace too many, which ends the text; anything behind the last brace; `{\rtf` and `{\rtf2`; no `\par` at the end; 60 groups within each other.

**One `\par` at the end is swallowed by `TextRTF =` and kept by `SelRTF =`:** `Body.\par}` put between `xx` and `yy` gives `xxBody.↵yy`.

### What a save in VB6's IDE does to the text in the `.frx`

**A letter with a letterhead from Word doesn't keep its letterhead in a form.** The box drops it as the text goes in, and the form's file gets only what the box holds. If the text came into the `.frx` by another tool, it's whole until the next save of the form, and moving a button is enough for that. To keep such a text, leave it out of the form: keep it in a file or a resource, and give it to the box with `LoadFile` or `TextRTF =` when the program starts. The file stays as it is, though the box still shows only what it can.

The three forms with the 146 texts were opened in the IDE, only the form's `Caption` was changed, and the form was saved. **Not one text came back as it was.** The IDE writes what the box holds, as `TextRTF` gives it, also when nobody touched the box or opened the form's window. A second save changes nothing more.

- **So a save in VB6 loses what the box doesn't show:** headers, footers, footnotes, comments, PNG pictures, shapes, links, list definitions, the title and author. The text with a header and a footer shrinks from 360 to 122 characters.
- **A text that can't be read is saved as text,** `\{\\rtf1\\ansi…`. All 23 of these kept every character of their source. But from then on it is a readable text that shows its own source, and no RTF any more.
- Typographic signs are written as `\rquote` and so on by this save. The next time the form is read they are straight.

**So a `.frx` saved by VB6 holds only words that the box writes itself.** In what it wrote for these texts there were 109: `\ansi`, `\ansicpg`, `\b`, `\blue`, `\box`, `\brdrs`, `\brdrw`, `\bullet`, `\caps`, `\cbpat`, `\cell`, `\cellx`, `\cf`, `\colortbl`, `\deff`, `\deflang`, `\deleted`, `\dn`, `\embo`, `\emdash`, `\endash`, `\expndtw`, `\f`, `\fbidis`, `\fcharset`, `\fi`, `\fnil`, `\fonttbl`, `\fprq`, `\froman`, `\fs`, `\fswiss`, `\green`, `\highlight`, `\intbl`, `\keep`, `\keepn`, `\kerning`, `\lang`, `\ldblquote`, `\li`, `\lquote`, `\ltrpar`, `\nosupersub`, `\outl`, `\pagebb`, `\par`, `\pard`, `\pich`, `\pichgoal`, `\pict`, `\picw`, `\picwgoal`, `\pn`, `\pndec`, `\pnf`, `\pnindent`, `\pnlvlblt`, `\pnlvlbody`, `\pnstart`, `\pntext`, `\pntxta`, `\pntxtb`, `\protect`, `\qc`, `\qj`, `\qr`, `\rdblquote`, `\red`, `\revised`, `\ri`, `\row`, `\rquote`, `\rtf`, `\rtlpar`, `\s`, `\sa`, `\sb`, `\scaps`, `\shad`, `\sl`, `\slmult`, `\strike`, `\stylesheet`, `\sub`, `\super`, `\tab`, `\tldot`, `\tqc`, `\tqr`, `\trbrdrt`, `\trgaph`, `\trleft`, `\trowd`, `\tx`, `\u`, `\uc`, `\ul`, `\uld`, `\uldash`, `\uldb`, `\ulnone`, `\ulth`, `\ulw`, `\ulwave`, `\up`, `\v`, `\viewkind`, `\wmetafile`. `\i` comes on top: these texts didn't use it, and the [RichTextBox page](in-box-controls-the-richtextbox.md) has it. Other versions of Windows' rich edit control may write others.

**Decided for HexIDE:** this isn't copied. The record goes back byte for byte as long as nobody changes that box.

### Not measured

What it looks like, printing, objects with data, East Asian text (see the page on Russian and Japanese Windows).
