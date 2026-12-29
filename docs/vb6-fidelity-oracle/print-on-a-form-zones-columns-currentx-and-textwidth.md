## Print on a form and a PictureBox: zones, columns, CurrentX and CurrentY, TextWidth and TextHeight (2026-11-21, #989, SP6)

**The question.** #989 owed the oracle four things:
- the width of a `,` print zone in the default font;
- where CurrentX and CurrentY end after `Print "a"`, `Print "a";` and `Print "a",`, and after a list that runs past the right edge;
- `TextWidth` and `TextHeight` of `""`, of `"abc"` and of a string holding `vbCrLf`, with their types;
- FontTransparent's default.

**The probe:**
- **The form:** 9600 by 7200 twips with `AutoRedraw` True, shown in session 0, holding a borderless 4000 by 3000 PictureBox. Both were in MS Sans Serif 8.25, the default.
- **Each case:** it set ScaleMode 1 and the font, ran `Cls`, printed, and logged CurrentX and CurrentY.
- **A second project** read each font's `TEXTMETRIC` with `GetTextMetrics` on `Form1.hDC`.
- **The builds:** `/make` on vb6.exe SP6, as native code and as p-code. The two logged the same lines.

**FontTransparent** read True on the form, as [the drawing methods page](the-drawing-methods-line-pset-circle-cls-and-point.md) has it for a form and a PictureBox.

### Where CurrentX and CurrentY end

In MS Sans Serif 8.25, `TextWidth("a")` is 90, `TextHeight` 195, a column 75 and a zone 1050 twips.

| After `Cls`, then | CurrentX, CurrentY |
|---|---|
| `Print "a"` | 0, 195 |
| `Print "a";` | 90, 0 |
| `Print "a",` | **1050**, 0 |
| `Print "a", "b",` | 2100, 0 |
| `Print ,` and `Print , ,` | 1050 and 2100, 0 |
| `Print "abcdefghijklmnopqrstuvwxyz",`, wider than a zone | 2100, 0: the next zone after the text |
| `Print "a"; "b"` | 0, 195 |
| `Print` | 0, 195 |
| `Print "";` | 0, 0 |
| `Print Tab(10); "x";` | 750, 0: column 10 is at 675, and `x` is 75 wide |
| `Print Tab(1); "x";` and `Print Tab(0); "x";` | 75, 0: both are column 1 |
| `Print Tab; "x";` | 1125, 0: the next zone |
| `Print Spc(10); "x";` | 825, 0: **ten columns of 75**, not ten spaces of 45 |
| `Print Spc(0); "x";` | 75, 0 |
| `Print "abc"; Tab(2); "x";` | 150, **195**: column 2 is behind the text, so `Tab` moves to the next line |
| `Print 1; 2;` | 360, 0 |
| `Print -1; "x";` | 255, 0 |
| `Print "a" & vbCrLf & "bb";` | 180, 195 |
| `Print "a" & vbCr & "bb";` and `Print "a" & vbLf & "bb";` | 180, 195: **a lone CR or LF starts a new line too** |
| `Print String$(400, "W");` | 66000, 0: **no wrap** at the right edge, 9600 |
| twelve items, each followed by `,` | 12600, 0: the zones go on past the edge |

`Print 1; 2;` fits each number printed with a space before and after it, as `Str$` gives the sign's space: a digit is 90 wide and a space 45. That's reasoned from the widths, not read.

**Starting from CurrentX 1000 and CurrentY 500:**

| Statement | CurrentX, CurrentY |
|---|---|
| `Print "a"` | 0, 690 |
| `Print "a",` | 2100, 495 |
| `Print "a";` | 1095, 495 |
| `Print Tab(10); "x";` | 750, 690 |

- **A new line starts at x 0,** not at the x the line started from.
- **Print works in whole pixels.**
  - 1000 twips is 66.67 pixels and became 67. 500 is 33.33 and became 33.
  - So `Print "a";` ended at 67 + 6 = 73 pixels, 1095 twips, and CurrentY read 495 with no new line.
  - A new line added 13 pixels to 33, which is 690, not 500 + 195.

**A PictureBox prints the same way:** `Picture1.Print "a",` ended at 1050, 0, and a following `Print "b"` at 0, 195.

### The column, the zone and the font

`Print Tab(2);` reads one column after `Cls`, and `Print ,` one zone:

| Font, as set, and as read | `tmAveCharWidth` | Column | Zone | `tmHeight` | TextHeight |
|---|---|---|---|---|---|
| MS Sans Serif 8.25 | 5 pixels | 75 | 1050 | 13 | 195 |
| MS Sans Serif 10, read 9.75 | 7 | 105 | 1470 | 16 | 240 |
| MS Sans Serif 12 | 8 | 120 | 1680 | 20 | 300 |
| Arial 10, read 9.75 | 6 | 90 | 1260 | 16 | 240 |
| Arial 14, read 14.25 | 8 | 120 | 1680 | 22 | 330 |
| Courier New 10, read 9.75 | 8 | 120 | 1680 | 16 | 240 |
| Times New Roman 12 | 6 | 90 | 1260 | 19 | 285 |
| Tahoma 8, read 8.25 | 5 | 75 | 1050 | 13 | 195 |

- **A column is the font's `tmAveCharWidth`, and a zone is 14 columns,** in all eight fonts.
- **A column isn't any character's TextWidth.** In MS Sans Serif 8.25, `TextWidth("0")` is 90, and the mean over a to z and A to Z is 93.17, against a column of 75.
- **TextHeight is `tmHeight`, with no external leading.** Arial 14.25 and Times New Roman 12 have a pixel of it, and TextHeight leaves it out.
- **In ScaleMode 3,** a zone was 70 pixels and a column 5.

### TextWidth and TextHeight

In MS Sans Serif 8.25, in twips:

| Argument | TextWidth | TextHeight |
|---|---|---|
| `""` | 0 | **195**: an empty string is one line high |
| `"abc"` | 270 | 195 |
| `"a" & vbCrLf & "bbb"` | 270, the widest line | 390 |
| `"a" & vbCr & "bbb"` and `"a" & vbLf & "bbb"` | 270 | 390: a lone CR or LF breaks the line too |
| `vbCrLf` | 0 | 390 |
| `vbCrLf & vbCrLf` | 0 | 585 |
| `"a" & vbCrLf` and `vbCrLf & "a"` | 90 | 390 |
| `vbTab` | 600, eight columns | 195 |
| `" "` | 45 | 195 |
| `123`, a number | 270 | not read |
| `Empty` | 0 | not read |
| `Null` | **94** | **94** |

- **Every value was a Single.**
- **In other ScaleModes** `"abc"` was 18 by 13 in ScaleMode 3, and 0.1875 by 0.1354167 inches in ScaleMode 5: 270 and 195 twips, converted.

**Not measured:**
- a font changed partway along a line;
- a user scale;
- the Printer object;
- the console session.

## Print on a form, second sitting: columns, scales, mixed fonts and where the ink lands (2026-12-25, #989, `/make`, native and p-code, SP6, Windows 10)

**The question.** Before building `Print`, #989 needed what the first sitting left out: a list with fonts mixed, a scale of the program's own,
`Spc`, `Tab` and a tab character from anywhere on the line, `FontTransparent`, and which pixels a letter covers.

**The probe.** 41 form programs, each built both ways, on a form of 6000 by 4500 twips with `AutoRedraw` True and a white `BackColor`, in
session 0. Each case starts with `Cls` in MS Sans Serif 8.25 and logs `CurrentX, CurrentY`, or finds the ink with `Point`. The two builds
logged the same.

### Columns, zones and tabs

MS Sans Serif 8.25 has a column of 5 pixels, so a zone is 70 and a tab stop 40. `a` is 6 pixels wide and `x` 5.

| Statement | CurrentX, CurrentY |
|---|---|
| `Print "a"; Spc(2); "x";` | 375, 0: the 6 pixels of `a` count as two columns, and two more make 20 |
| `Print "a"; Spc(-1); "x";` | 225, 0: a negative count is 0, and the started column is still finished |
| `Print "ab"; Tab(4); "x";`; with `Tab(3)` | 300, 0; 225, 195: 10 pixels is behind the 12 of `ab` |
| `Print vbTab & "x";`; `Print "a" & vbTab & "x";`; nine `a` first | 675; 675; 1275: the next stop |
| from CurrentX 975, `Print , "a";`; from 990; from 1020 | 1140; **2190**; 2190 |
| from CurrentX 990, `Print Spc(0); "a";` | 1140 |
| from CurrentX -500 or -1500, `Print , "a";`; `Print Spc(1); "a";` from -500 | 1140; 165: short of 0 there are no columns |
| from CurrentX -1500, `Print vbTab & "a";` | -510: the stop at -40, not at -80 |
| `Print Tab(300); "a";`; `Tab(40000)`; `Spc(Null)` | 22515, 0; error 6; error 94 |

- **Everything counts whole columns, a started one as one.** From 990 twips, 66 pixels, the 14th column has begun, so `,` goes to the third zone.
- **A tab stop goes by pixels,** and rounds towards 0.

### A scale of the program's own

**A new line puts `CurrentX` at 0 in the program's units, wherever `ScaleLeft` has that,** and columns, zones and tab stops count from there.

| Scale, and statement | CurrentX, CurrentY |
|---|---|
| `Scale (100, 100)-(200, 300)`, `Print "a";`, then `Print` | 101.5, 100, then **0**, 108.6667: a line below, and off the form to the left |
| `ScaleLeft = -500: ScaleTop = 200`, `Print "a"` | **-5**, 395: 0 is at 500 twips, which is 33 whole pixels |
| `ScaleLeft = -500`, `Print Tab(3); "a";`; `Print , "a";` | 235; 1135 |
| `ScaleLeft = -500: CurrentX = 200`, `Print Tab(2); "a";` | 160, 195: behind |
| `Scale (0, 1000)-(1000, 0)`, from 500, 500, `Print "a";`; `TextHeight("abc")` | 515, 500; -43.3333 |
| `Scale (1000, 0)-(0, 1000)`, from 500, 500, `Print "a";`; `TextWidth("abc")` | 485, 500; -45: text runs to the right all the same |
| the same, `CurrentX = 0`, `Print "a", "b";` | -190 |

- **Print moves in whole pixels from the nearest one:** from 7, 8 twips `Print "a";` ends at 90, 15. `Print "";` leaves 7, 8 as they are.

### Fonts

| Case | Result |
|---|---|
| `FontSize = 24`, `Print "a";`, `FontSize = 8.25`, `Print` | 0, 195: a new line is as high as the font in use then. The other way round it's 555 |
| bold 8.25: `TextWidth("Hello")`; italic; both | 435; 360; 435. Printing it goes as far |
| `Print ,` in bold | 1260: bold's own column of 6 pixels |
| Arial 24: `TextWidth("AVAVAV")`; `"A"`; `"V"` | **1740**; 315; 315: the pairs are kerned |
| Arial 12: `"Hello, World"`; Times New Roman 14 italic: `"fjord"`; Courier New 10: `"iiiWWW"` | 1260; 525; 720 |
| `TextWidth(String$(2978, "W"))`, 32,758 pixels; of 2979; of 5957 | 491370; error 6; error 6 |
| of 5958, 65,538 pixels | **30**: the width is an Integer that starts again at 0. A wrong number, so HexIDE raises 6 |
| `Print String$(2979, "W");`; `TextHeight(String$(3000, vbCr))` | 491535, 0; 585195: neither has that limit |
| Arial 24, the ink of `AVAVAV`; of the six letters printed one by one | 0,6 to 116,28; to 126,28: it's drawn kerned too |
| Arial 24: `"To"`, `"T"`, `"o"`; `"11"`, `"1"` | 480, 285, 255; 510, 270 |
| `TextWidth(True)`; `1.5`; `-1`; `Chr$(1)` | 330; 225; 135; 45 |

### Which pixels

| Case | The ink, left, top to right, bottom, in pixels |
|---|---|
| `H` in 8.25; bold; italic | 1,2 to 6,10; to 7,10; 2,2 to 11,10 |
| `HH` underlined; two spaces underlined; `H`, a tab, `H` underlined | 0,2 to 15,12; 0,12 to 5,12; 0,2 to 47,12: the line runs through the tab |
| `H`, `,`, `H` underlined | the gap between zones has no line |
| `HH` struck through | the line is row 8 |
| `DrawMode = 7`, `DrawWidth = 5`, `DrawStyle = 2` | as without them |

- **With `FontTransparent` False,** `BackColor` fills each text's cell: its width by `TextHeight`. In bold it's one pixel wider, and in italic six. A tab
  inside the text is filled, and the gap of a `,` or a `Spc` isn't.
- **Arial's edges were in ClearType's colours,** as Windows was set.

### The whole list first

**An error in a list prints none of it.** `Print "a"; 1 / 0; "b";` under `On Error Resume Next` leaves `CurrentX` at 0 and the form empty.

`Print ("a"); ("b");` prints both. `Print ;` does nothing. `o.Print "a"; "b";` with `o As Object` prints as `Print` does, and `o.TextWidth()` is error 450.
**`.Print` inside a `With` doesn't compile:** "Method or data member not found", for `.Print`, `.Print "a"` and `.Print ("a")`, and "Syntax error" for a
list with separators. With an Object it's error 438. `Picture1.Print` inside the same `With` is fine.

### In HexIDE (#989)

**Beside VB6's window at 100%,** a page with six fonts stands on the same pixels, and its table in MS Sans Serif is the same in every pixel. On a scaled display
Windows enlarges VB6's picture. HexIDE draws the letters at the screen's own scale, and `Point` still reads the pixels above.

All of the above but: the edges are grey and not in ClearType's colours, off Windows a font is measured as the one that takes its place, and `.Print` inside
a `With` prints. `Print` on an MDI form is refused, unmeasured.

## Print on a form, third sitting: 3,120 random cases, `Cls` after a scale, and the function Windows measures with (2026-12-26, #989, `/make`, native code, SP6, Windows 10 and Server 2025)

**The question.** Does HexIDE's `Print` go where VB6's goes, for lines that nobody chose? The first two sittings had about 200, all of them made to answer something.

**The probe.** A generator wrote 52 programs of 60 cases each. A case has one of nine fonts in one of eight sizes, plain, bold or italic; a `ScaleMode` or a `Scale` of its
own; and one to three `Print`, `TextWidth` or `TextHeight` lines of texts, numbers, dates, `Null`, errors, `Tab`, `Spc`, `,` and `;`. In 40 of the programs something changes between
the lines: the font, the scale, `CurrentX`, an underline, or a line drawn. After each line it logged `Err`, `CurrentX` and `CurrentY`. VB6 and HexIDE ran on the same Windows 10.

**The first run differed in 111 of 1,418 rows, for four causes,** which the rest of this page has. With them mended, **one of 6,244 rows differs,** by a pixel: a
`Chr$(7)` in the middle of a text in Segoe UI. 85 more have another last digit, all in a scale of the program's own.

### Where the pen is after `Cls`, and when a form opens

**`Cls` goes to 0, 0 in the program's own units, and not to the corner.** After `Scale (0, 1000)-(1000, 0)` that's the bottom left, and what's printed there can't be seen.

| Scale, from 500, 300 in twips | then | after `Cls` | after `Print "a"` |
|---|---|---|---|
| `ScaleLeft = -500` | 0, 300 | 0, 0 | -5, 195 |
| `ScaleTop = 200` | 500, 500 | 0, 0 | 0, 200 |
| `ScaleLeft = 33.3` | 533.3, 300 | 0.3, 0 | 3.3, 195 |
| `Scale (0, 10)-(100, 0)` | 6.2539, 9.3994 | 0, 0 | 0, -0.3904 |
| `Scale (100, 50)-(640, 480)` | 133.7711, 75.8258 | -0.03, -0.016 | -0.3002, 16.4264 |

- **It's the nearest whole twip,** so 0 can read back as -0.03.
- **A form and a PictureBox that were saved with a scale begin there too,** before any `Cls`: with `ScaleLeft` -500 and `ScaleTop` 200 in the file, `CurrentX` and `CurrentY` were 0.0125 and 0.
- **Where 0 is too far away for a Long of twips, nothing is raised.** That's so in a chart over an hour with days for a unit, `Scale (46382.5, 0)-(46382.5417, 100)`. `Cls` puts the pen at the
  smallest Long, -2147483648 twips, on either side, and `CurrentX` reads 34840.95. A new line's place is reckoned in 32 bits and starts again at the other end: after `Print "a"` it's
  `-4.024653E+07` twips, and in `Scale (1000000, 0)-(1000001, 1)` `5.949346E+08`. A form that was saved with such a scale begins the same way. `CurrentX = 0`, `PSet (0, 0)` and
  `Line -(0, 0)` raise error 6 there and move nothing. Twelve scales with 13 statements each were tried on a form and a PictureBox.
- **These don't move the pen:** `Refresh`, `BackColor =`, `Set Picture =`, `AutoRedraw =`, `FontSize =`, `ForeColor =`, a new `Width`. All were tried on a form and a PictureBox, in twips and in a scale of its own.

### A `Print` without a text leaves `CurrentY` alone

From 107, 62 in twips, which is no whole pixel:

| Statement | CurrentX, CurrentY |
|---|---|
| `Print ;` and `Print "";` | 107, 62 |
| `Print Spc(3);`; `Print Tab(5);`; `Print ,` | 375, 62; 300, 62; 1050, 62 |
| `Print "a";`; `Print vbTab;` | 195, 60; 600, 60 |
| `Print`; `Print Tab(1);`; `Print vbCrLf;` | 0, 255 |

So only a text and a new line go by whole pixels from top to bottom.

### Every width is `GetTabbedTextExtent`'s

`TextWidth` was read for 13 words and each character, in ten fonts, eight sizes, plain and bold, and compared with what Windows' own functions say on the same machine:

| Function | 2,054 widths of words | 4,740 of the characters 0 to 31 and 127 |
|---|---|---|
| `GetTabbedTextExtentA` and `W` | **all** | **all** |
| `GetCharacterPlacementW`, the sum of its `lpDx` | all | 662 |
| `DrawText` with `DT_CALCRECT` | 1,963 | 4,530 |
| `GetTextExtentPoint32`, with the font's `GetKerningPairs` added up | 1,951 | not counted |

The 20,224 widths of the characters 128 to 255 are `GetTabbedTextExtent`'s too.

- **A font's kerning pairs aren't the kerning.** Tahoma has a pair for `To` that is a whole pixel in 9.75 points, and Windows draws them no closer. `Total:` is 510 there, and 495 by the pairs. The second
  sitting's rule, "the pairs are kerned", fitted Arial and was one off in Tahoma, Segoe UI and Calibri.
- **Kanji, kana and hangul aren't kerned,** and the plain `GetTextExtentPoint32` has their widths too: 4,000 random pairs of each in twelve fonts, MS UI Gothic, SimSun and Malgun Gothic
  among them, at 11 and 16 pixels. Only two codes that no letter has, U+3097 and U+3098, differ, in Yu Gothic.
- **A control character's width belongs to the version of Windows.** The same VB6 program ran on both:

| MS Sans Serif 8.25, in pixels | `Chr$(0)` | `Chr$(1)` | `Chr$(2)` | 3 to 8, 11, 14 to 27 | `Chr$(12)` | 28 to 31 |
|---|---|---|---|---|---|---|
| Windows 10 | 3 | 3 | 4 | 3 | 6 | 0 |
| Server 2025 | 5 | 10 | 5 | 5 | 5 | 0 |

  On both, all 27,018 widths of words and of the characters 0 to 31 and 127 to 255 were `GetTabbedTextExtent`'s.
- **What's drawn for one** on Windows 10, in 12 points: a box for most, 8 pixels wide though the pen moves by 4 or 5; nothing for 0, 2 and 28 to 31.
- **Segoe UI** has other kerning in the two versions, `Total:` in 8.25 points for one. The other nine fonts gave the same words.

**In HexIDE:** all of this on Windows. Elsewhere the widths come from the font that's there.
