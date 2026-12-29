## A UserControl's saved fonts, pictures and long texts (2026-12-28, #9147, #4741, SP6)

**The question.** What does `PropBag.ReadProperty` give in `UserControl_ReadProperties` when the form's file holds a font block, a citation of the `.frx`, or one with a `$`?

**The probe.** A form with one UserControl and 45 saved lines, the `.frx` written by hand. VB6 runs `ReadProperties` with a form's lines while it makes the program, so the answers were logged during `/make`. A made program doesn't show this: there `ReadProperties` gets what the UserControl's own `WriteProperties` wrote at build time ([its own PropertyBag](a-usercontrols-own-propertybag.md)).

### Fonts

`BeginProperty HeaderFont {0BE35203-8F91-11CE-9DE3-00AA004BB851}`, seven lines, `EndProperty`. **Any name does, not only `Font`.**

| In the block | The font |
|---|---|
| all seven lines: Times New Roman, 14.25, 700, italic | as saved |
| Wingdings, 9.75, charset 2 | as saved |
| `Name = "No Such Face"`, 8 | Arial, 8.25 |
| Courier New, 8.3, weight 550, underline, strikethrough | Courier New, 8.25, **weight 400**, both |
| `Name` alone | Arial, 8.25, charset 0, 400 |
| `Name` and `Size` | those two, the rest as above |
| in another order, one line more, keywords in capitals | the same |
| nothing in the block | MS Sans Serif, 8.25 |
| no `Name`, or `Name = ""` | Arial, 12 |
| `Size = 0` | error -2147467259 |
| no class behind the name, or another one | error 713, `Class not registered.` with the class it looked for |

### Pictures

`Picture = "Form1.frx":0000`. The record is a length in four bytes, the class {0BE35204-8F91-11CE-9DE3-00AA004BB851} in 16, `6C 74 00 00`, a length again, and the file. **The class isn't there in an ordinary control's record.** A record without it is error 713.

| The file | `Type` | `Width`, `Height` |
|---|---|---|
| a bitmap of 4 by 4; 50 by 20 | 1 | 106, 106; 1323, 529 |
| a GIF of 1 by 1 | 1 | 26, 26 |
| a metafile | 2 | 2646, 2646 |
| an icon of 16; 32; 48 | 3 | 423; 847; 1270 |
| an icon file with 16, 32 and 48 | 3 | **847** |
| a cursor of 32 | 3 | 847 |
| **nothing, a length of 0** | **0** | 0, 0, `Handle` 0. It isn't Nothing |
| something else | error 50003, `Unexpected error` | |

The first length may count the class (24 more than the file) or not (8 more): both were read. The file's name in the citation doesn't depend on case.

### Texts

`Note = $"Form1.frx":0000`: a length in four bytes, and the text in the ANSI code page. Empty, 14, 254, 255, 300 and 40,000 characters came back whole, with line breaks, tabs and quotes. **A `Chr$(0)` ends the text:** `a`, `Chr$(0)`, `b` reads `a`. A text's record cited without the `$` is error 713.

**65,535 is no limit here** (a second probe, one UserControl with eight texts, compared letter by letter, made native and p-code):

| The text's length | a record written by hand | saved by VB6's IDE, then read again |
|---|---|---|
| 40,000; 65,534; 65,535; 65,536; 65,537; 131,072; 200,000 | whole | whole, cited with the `$`, the length in four bytes |
| 1,000,000 | whole | not saved: error 28, `Out of stack space`, in the last of the UserControl's eight `WriteProperty` lines, and the form's file had no line for it |

The made programs got all eight whole, the million too: there it's the UserControl's own `WriteProperties` during `/make` that wrote them. Whether error 28 belongs to the length or to the eight texts together wasn't measured.

### All of them

- **Every read makes a new object.** `Is` between two reads is False, and a font changed after one read is as saved in the next.
- `Set UserControl.Font =` and `Set UserControl.Picture =` take them.
- **A default doesn't help against an error:** `ReadProperty("Picture", Nothing)` raises 713 and 50003 too.
- **The form doesn't open at all** when the companion file isn't there, the offset is past its end, or a text's length runs past it: "had an invalid file reference" or "Input past end of file" in the log.
