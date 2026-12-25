## AutoSize on a Label and a PictureBox (2026-10-27, #922)

**The question.** HexIDE accepts AutoSize on a Label or PictureBox and does nothing with it. What does vb6.exe do?
- When does an AutoSize Label resize, and which edge moves for each Alignment?
- How does WordWrap change that?
- What does a PictureBox take its size from?
- Does an assignment to Width win?

**The probe.** A twips form at 15 twips a pixel holding:
- seven Labels in MS Sans Serif 8.25, each with a Caption in its .frm, and Width and Height of their own;
- a PictureBox with no border, which the program fills with red and saves as a 40 x 30 pixel bitmap;
- two AutoSize PictureBoxes, one with the default Fixed Single border and one with none, which load that bitmap.

The program logs Left, Top, Width and Height after each step. Built native and p-code, and run both in the guest's
console session and in the probe runner's session, and all four logs agreed line for line.

**A Label:**

| Step | Left, Top, Width, Height |
|---|---|
| Every Label as loaded, AutoSize or not: lA, AutoSize True, Caption "Hello", saved as 3000 x 1000 at Top 1400 | 600, 1400, **3000, 1000**: not resized at load |
| lA's Caption set to "Hello, world, a longer caption" | 600, **1395**, 2055, 195 |
| the same, with Alignment Right, from Left 600, Width 3000 | **1545**, 2505, 2055, 195: the right edge stays at 3600 |
| the same, with Alignment Center | **1065**, 3600, 2070, 195: the centre stays at 2100 |
| lA's Caption "Hi" | 600, 1395, 150, 195 |
| lA's Caption `"two" & vbCrLf & "lines"` | 600, 1395, 315, 390 |
| lA's Caption "Hello", then FontSize 18 | 600, 1395, 855, 435 |
| lA's Width set to 5000 | 600, 1395, **5000**, 435: the assignment wins |
| lE, Caption "" in the .frm, set to "x", then back to "" | 600, 5805, 75, 195; then **45**, 195 |
| lNo, AutoSize False, Caption "Hello", 3000 x 1000; AutoSize set True | 600, 300, 360, 195 |
| then AutoSize False, and a longer Caption | 600, 300, 360, 195: no resize |

**A Label with WordWrap True.** lW is 1000 x 300 at Top 4700:

| Step | Left, Top, Width, Height |
|---|---|
| Caption "The quick brown fox jumps over the lazy dog" | 600, 4695, **1005**, 780: the width kept, to the pixel, and four lines |
| Caption "Antidisestablishmentarianism" | 600, 4695, **1995**, 195: wider, to fit one word |
| Caption "Hi" | 600, 4695, **1995**, 195: it does not narrow again |
| Width set to 3000 | 600, 4695, 3000, 195 |

**A PictureBox:**

| Step | Left, Top, Width, Height |
|---|---|
| AutoSize, Fixed Single border, given the 40 x 30 pixel picture | 5000, 1500, **660, 510**: the picture and 2 pixels of border each side |
| AutoSize, no border, the same picture | 5000, 3500, **600, 450** |
| that picture cleared with `LoadPicture()` | 600, 450: no change |
| AutoSize set True with no picture, after Width 3000 | 3000, 510: no change |
| given the picture, then Width set to 3000 | 3000, 510: the assignment wins |

**What it says.**
- **AutoSize acts when the content changes, not when the form loads.** A Label resizes when its Caption or font
  changes, or when AutoSize becomes True. A PictureBox resizes when it is given a picture. The size the .frm saved is
  what loads, and an assignment to Width or Height holds until the next change.
- **The size is whole pixels,** and the edge that stays put is snapped to a pixel too: Top 1400 became 1395.
- **Alignment decides which edge stays:** the left for Left, the right for Right, and the centre for Center.
- **Without WordWrap,** the Label fits its text both ways. With it, the width stays as it is, widening only for a word
  that doesn't fit, and the height fits the lines.
- **An empty Caption is 45 wide,** three pixels, and one line high.
- **A PictureBox fits its picture plus its border.** Clearing the picture leaves the size as it was.

### What an AutoSize Label measures its caption by, and which edge stays (2026-11-19, #922, SP6)

**The question.** The rows above give an AutoSize Label's size but not the rule behind it.
- Is the width the caption's text width?
- What do an empty caption, a tab, a mnemonic, a border and a bold or italic font add?
- To the pixel, where does each Alignment put the Label?

**The probes.**
- **The software:** VB6 SP6 6.00.9782 and MSVBVM60 6.00.9848, at 15 twips a pixel.
- **The first two forms:** a twips form with seven AutoSize Labels, each `WordWrap` False and `Alignment` Left:
  - MS Sans Serif 8.25: plain, bold, with a 3-D Fixed Single border, and with a flat one;
  - MS Sans Serif 18, Arial 9.75 and Tahoma 8.25.

  For each caption, the program set the Label's Caption and gave the form the Label's font with `Set Form1.Font =
  lbl.Font`. It then logged the Label's Width and Height beside `Form1.TextWidth` and `TextHeight` of the same text.
- **The third form:** four AutoSize Labels in MS Sans Serif 8.25, Center and Right Justify, each with and without a 3-D
  border.
  - Before each caption, the program set the caption to `zz`, moved the Label to Left 600 and a Width of 3000, 3015
    or 2990, and then set the caption.
  - Two more rows used Left 607.
- **The fourth form:** one Label for each Alignment. They started from a Left of 610 or 615, a Top 10 twips off the
  pixel, and a Width of 600, 615 or 3000.
- **The fifth form:** four WordWrap Labels, and three plain ones in MS Sans Serif 8.25, Arial 9.75 and Tahoma 8.25 for
  line breaks and tabs.
- **The builds:** `/make` as native code and as p-code, in session 0. Each logged the same 202 rows.

**Without a border or an overhang, the Label is the text's size.** Width is `TextWidth` of the caption as drawn, and
Height is `TextHeight`:

| Caption, MS Sans Serif 8.25 | Width | `TextWidth` | Height |
|---|---|---|---|
| `x`, `i`, `l`, `W` | 75, 30, 30, 165 | the same | 195 |
| `Hi`, `Hello` | 150, 360 | the same | 195 |
| `Hello, world, a longer caption` | 2055 | 2055 | 195 |
| `a b`, `" lead"`, `"trail "`, `"two spaces  x"` | 225, 345, 285, 975 | the same | 195 |
| `MMMMMMMMMM`, `iiiiiiiiii` | 1350, 300 | the same | 195 |
| `"two" & vbCrLf & "lines"` | 315 | 315 | 390 |
| `"a" & vbLf & "b"`, `"a" & vbCr & "b"` | 90 | 90 | 390 |

Other fonts matched their own `TextWidth` and `TextHeight` the same way:
- Arial 9.75: `Hello` 435, the long caption 2505, Height 240;
- MS Sans Serif 18: `Hello` 855, Height 435;
- Tahoma 8.25: `Hello` 345, the long caption 2100;
- Arial bold: `Hello` 495, the long caption 2835;
- Arial italic: `Hello` 435, `Hf` 195;
- Tahoma bold: `Hello` 420.

Spaces count, leading and trailing alike. CR, LF and CRLF each end a line.

**An empty caption is one space wide.**

| Font | Empty caption's Width | `TextWidth(" ")` |
|---|---|---|
| MS Sans Serif 8.25 | 45 | 45 |
| Tahoma 8.25 | 45 | 45 |
| Arial 9.75 | 60 | 60 |
| MS Sans Serif 18 | 90 | 90 |

The height stays one line: 195, 195, 240 and 435.

**A tab isn't expanded.** `TextWidth` expands a tab to a tab stop. The Label measures the tab as one more character of
the font, which in MS Sans Serif is as wide as a space and in the TrueType fonts is not:

| Font | `"a" & vbTab & "b"`: Width / `TextWidth` | `"a b"` | So the tab is |
|---|---|---|---|
| MS Sans Serif 8.25 | 225 / 690 | 225 | 45, a space's width |
| Arial 9.75 | 360 / 825 | 270 | 150, where a space is 60 |
| Tahoma 8.25 | 345 / 690 | 225 | 165, where a space is 45 |

`vbTab` alone is 45 wide in MS Sans Serif (`TextWidth` 600) and 150 in Arial (`TextWidth` 720). In MS Sans Serif,
`"tab" & vbTab & "x"` is 345 wide, where `TextWidth` gives 675. That the tab's width is the font's own glyph for the
character is reasoned from these rows, not read from the font.

**Line breaks** each start a line, empty or not, and the widest line sets the width (MS Sans Serif 8.25):

| Caption | Width | Height | `TextWidth`, `TextHeight` |
|---|---|---|---|
| `"a" & vbCrLf` | 90 | 390 | 90, 390 |
| `vbCrLf & "a"` | 90 | 390 | 90, 390 |
| `"a" & vbCrLf & vbCrLf & "b"` | 90 | 585 | 90, 585 |
| `vbCrLf` alone | **15** | 390 | 0, 390 |

`vbCrLf` alone is one pixel wide, where an empty caption is a space wide. Nothing measured here joins the two, and I
have no rule for it.

**A mnemonic follows `UseMnemonic`.**
- **On:** `&File` is 240 wide, the width of `File`. `a&&b` is 270, which is `a&&b`'s 360 less one `&` of 90.
- **Off:** `&File` is 330 wide, its `TextWidth` with the `&` included.

**A border adds to the width and the height alike:**
- **3-D, Fixed Single:** 4 pixels to each, which is 2 on each side. `Hello` is 420 by 255, the long caption 2115 by 255,
  and an empty caption 105 by 255.
- **Flat, Fixed Single:** 2 pixels to each, 1 on each side. `Hello` is 390 by 225.

**MS Sans Serif's bold and italic add an overhang that `TextWidth` leaves out:**

| Caption | Bold: Width / `TextWidth` | Italic: Width / `TextWidth` |
|---|---|---|
| `Hello` | 450 / 435 | 450 / 360 |
| `Hello, world, a longer caption` | 2520 / 2505 | |
| `i` | 60 / 45 | |
| `" "`, and an empty caption | 75 / 60, and 75 | |

- **How much:** bold adds 15 twips, one pixel, and italic adds 90, six.
- **Why, reasoned rather than measured:** MS Sans Serif is a raster font. Windows makes its bold and italic by
  emboldening and slanting it, and reports the extra width as the font's overhang.
- **TrueType adds nothing:** Arial in bold and in italic, and Tahoma in bold, matched `TextWidth` exactly.

**Which edge stays, to the pixel.** The rows above say which edge stays for each Alignment. In these rows, *c* is the
new content's width in pixels: the text, then any overhang, then any border.
- **Positions round to the nearest pixel.**
  - A Label moved to Left 610 and Top 1510 (40⅔ and 100⅔ pixels) and then given a caption reads Left 615 and Top
    1515, with Left Justify.
  - The same Left on Right Justify and Center moved its edge by the same pixel.
- **Left Justify:** the left edge stays, and Width is *c*.
- **Right Justify:** the right edge stays, and Width is *c*. From Left 600 and Width 600, the long caption reads
  Left −855 and Width 2055.
- **Center:** take *L* and *W* as the old Left and Width in whole pixels.
  - The new Width is `2 × ceil(c / 2) + (W mod 2)`.
  - The new Left is `L + floor(W / 2) − ceil(c / 2)`.
  - So the width is *c* rounded up to even, plus one when the old width was odd. The Label grows or shrinks by the
    same amount on each side.

| Center Label, from Left 600 | Old Width (pixels) | *c* | Left, Width |
|---|---|---|---|
| `x` | 3000 (200) | 5 | 2055, **90** |
| `x` | 3015 (201) | 5 | 2055, **105** |
| `Hi` | 3000 (200) | 10 | 2025, 150 |
| `Hi` | 3015 (201) | 10 | 2025, **165** |
| `i` | 3000 (200) | 2 | 2085, 30 |
| An empty caption | 3000 (200) | 3 | 2070, **60** |
| An empty caption, 3-D border | 3000 (200) | 7 | 2040, **120** |
| The long caption | 600 (40) | 137 | **−135**, 2070 |
| The long caption | 615 (41) | 137 | −135, **2085** |

- **Every Center and Right Justify row fits these rules,** bordered or not, growing or shrinking, from Widths of 3000,
  3015 and 2990.
- **Assigning the caption it already has resizes nothing.** A Label moved back to Width 3000 and given its own caption
  `x` again kept Width 3000, for each Alignment.
- **What the rows don't separate:** rounding the right edge, against rounding Left and Width apart. Every row gave the
  same pixel either way.
- **When the size and place come out the same in pixels, nothing is re-read.**
  - With WordWrap, a Left Justify Label at Width 1000 (66⅔ pixels) given `Hi` kept Width 1000. The size it worked out
    was the 67 by 13 pixels it already had.
  - Given the four-line sentence, its height changed, and it read Width 1005.
  - Whenever the rectangle changes, all four values are read back from whole pixels, Top included.

**With WordWrap.** The earlier rows say the width stays, widens only for a word that doesn't fit, and never narrows.
Four WordWrap Labels, Left, Center and Right Justify and a Center one with a 3-D border, were moved to Left 600, Height
195 and a Width of 1000 or 990 (67 or 66 pixels) before each sequence. Center and Right Justify follow the rules above, with *c* in pixels taken as the larger of the Label's old width
and its widest word plus any border:

| Center, WordWrap, from Left 600 | Old Width (pixels) | *c* | Left, Width, Height |
|---|---|---|---|
| The sentence, four lines | 1000 (67) | 67 | **585, 1035**, 780 |
| then `Antidisestablishmentarianism` | 1035 (69) | 133 | 90, 2025, 195 |
| then `Hi` | 2025 (135) | 135 | **75, 2055**, 195 |
| The sentence, four lines | 990 (66) | 66 | 600, 990, 780 |
| then the long word | 990 (66) | 133 | 90, 2010, 195 |
| then `Hi` | 2010 (134) | 134 | 90, 2010, 195 |

| Right Justify, WordWrap, from Left 600 | Old Width (pixels) | *c* | Left, Width |
|---|---|---|---|
| The sentence | 1000 (67) | 67 | 600, 1005 |
| then the long word | 1005 (67) | 133 | −390, 1995 |
| then `Hi` | 1995 (133) | 133 | −390, 1995 |

- **A Center Label of odd width grows by two pixels on every caption change,** one on each side, because the width it
  works out from is already its own odd width. That is what the formula gives, and what vb6.exe did.
- **A 3-D border** adds its 4 pixels to *c*: Center from 1000 widened to 2085, then 2115.
- **All 32 WordWrap rows fit,** Left Justify's and the bordered Label's included.

**The rule these rows fit:**
- **Width:** `TextWidth` of the caption as drawn, plus the font's overhang, plus the border.
  - An empty caption measures as one space. A tab isn't expanded, and measures as the font's own character.
  - With `UseMnemonic` on, each lone `&` is dropped and `&&` measures as one `&`.
  - With WordWrap, the width is the larger of the old width and the widest word.
  - Center then rounds it, as above.
- **Height:** `TextHeight`, one line for each line break, plus the border.
- **Placing it:** round to the pixel, then keep the edge or the centre that Alignment names. If that leaves the
  rectangle as it was, nothing changes.

**Not measured:**
- other raster fonts, other sizes of MS Sans Serif in bold or italic, and bold italic together;
- a display other than 15 twips a pixel;
- which words go on which line with WordWrap. Only the line counts were read, not where each line broke;
- a caption of only line breaks other than `vbCrLf`, since measured in the next section;
- an AutoSize Label at design time, since measured in the next section.

### Which changes resize an AutoSize Label, captions of only line breaks, and AutoSize in the designer (2026-12-02, #922, SP6)

**The question.** The sections above measure a resize after a new caption, font or AutoSize. Which other property
changes resize an AutoSize Label: Alignment, BorderStyle, WordWrap, UseMnemonic, or a font, caption or AutoSize the
Label already has? What size does a caption made only of line breaks give, other than `vbCrLf` alone? And does VB6's
designer resize an AutoSize Label at all?

**The run-time probe.**
- **The software:** VB6 SP6 6.00.9782 in the Win10 oracle guest, building with `/make` as native code and as p-code.
- **The form:** a twips form at 15 twips a pixel holding 18 Labels. Each was AutoSize, MS Sans Serif 8.25, Caption
  `Hello` (L5: `&File`), saved at a stale 3000 × 1000.
- **The run:** `Form_Load` logged each Label's Left, Top, Width and Height before and after one change.
- **The builds** logged the same lines, and L0, the control, matches the first table above.

| Label | Change | Left, Top, Width, Height after (all from 3000 × 1000) |
|---|---|---|
| L0, the control | Caption `"Hello, world, a longer caption"` | 600, 105, **2055, 195** |
| L1 | Alignment 1, Right Justify | 4600, 100, 3000, 1000: **no resize** |
| L2 | Alignment 2, Center | 600, 1000, 3000, 1000: no resize |
| L3 | BorderStyle 1, Fixed Single | 4605, 1005, **420, 255** |
| L4 | WordWrap True | 600, 1905, **3000, 195** |
| L5 | UseMnemonic False, Caption `&File` | 4600, 1900, 3000, 1000: no resize |
| L6 | `FontName = FontName` | no resize |
| L7 | `FontSize = FontSize` | no resize |
| L8 | `FontBold = False`, already False | no resize |
| L9 | `AutoSize = True`, already True | 4605, 3705, **360, 195** |
| L17 | `Caption = "Hello"`, the caption it has | no resize |

| Label | Caption set to | Width, Height |
|---|---|---|
| L16, the control | `vbCrLf` | 15, 390 |
| L10, L11 | `vbLf`, `vbCr` | 15, 390 |
| L12, L13, L14 | `vbLf & vbLf`, `vbCr & vbCr`, `vbCrLf & vbCrLf` | 15, 585 |
| L15 | `vbLf & vbCr` | **15, 390** |

**What these say:**
- **A change that alters what's drawn resizes the Label.**
  - **BorderStyle:** the Fixed Single row is 420 × 255, the size *A border adds to the width and the height alike*
    gives for `Hello`.
  - **WordWrap on:** only the height changed. The width stayed 3000, since WordWrap keeps the width and never narrows
    it (*With WordWrap*, above).
- **Alignment doesn't resize the Label,** although it decides which edge stays when something else does.
- **UseMnemonic doesn't either,** though it changes the width a later resize would give (*A mnemonic follows
  `UseMnemonic`*).
- **Assigning the value a Label already has:**
  - **No resize** for the same font name, size or bold, or the same caption. The caption row repeats the one above.
  - **AutoSize is the exception:** `AutoSize = True` on a Label already AutoSize resizes it.
- **A caption of only line breaks is one pixel wide,** as `vbCrLf` alone is. Its height is a line for the caption and
  one more per break, 195 twips each.
  - CR LF counts as one break, and so does LF then CR.
  - A lone CR or a lone LF is a break of its own, so `vbCr & vbCr` is two.

**The design-time probe.** VB6 SP6's IDE in the same guest. Each case opened a form holding one Label, `Hello` in
MS Sans Serif 8.25 at Left 600, Top 600 and a stale 3000 × 1000, in a fresh vb6.exe. Then:
1. Shift+F7 opened the designer, Tab selected the Label, and F4 focused the Properties window.
2. Ctrl+Shift+C or Ctrl+Shift+A moved to the property's row, and the value was typed, then Enter.
3. Ctrl+S saved, and the saved `.frm` was read.

| Case | The designer | Saved |
|---|---|---|
| AutoSize True; opened, a code edit made the form dirty, saved | drew the Label at 3000 × 1000 | Width 3000, Height 1000: **not resized** |
| AutoSize True; Caption typed as `Hello, world, a longer caption` | | Width **2055**, Height **195** |
| AutoSize False; AutoSize set to True | | AutoSize True, Width **360**, Height **195** |

**So VB6's designer resizes an AutoSize Label when you change it,** as a running program does, to the same sizes, but
it never resizes one on opening a form. The stale size is kept and saved.

**Not measured:**
- the run-time changes above in the designer, other than Caption and AutoSize;
- Undo after a designer resize, since measured in the next section;
- a font changed through the designer's Font dialog;
- a PictureBox at design time.

**In HexIDE,** main `2a305dcc5`, read from the code, not run:
- **AutoSize:** `LabelAutoSize.Set` resizes only when AutoSize goes from False to True
  (`IDE/HexIDE.Runtime/BuiltinControls/LabelAutoSize.cs:18-24`). VB6 resizes on True assigned to True too.
- **BorderStyle and WordWrap** restyle the Label without resizing it (`IDE/HexIDE.Runtime/BuiltinControls/VBLabel.axaml.cs:106-108`). VB6 resizes on both.
- **The font:** it resizes only when the font differs (`IDE/HexIDE.Runtime/AvaloniaInterop/ControlFont.cs:136-144`), as VB6 does.
- **Line breaks:** a caption of only line breaks other than `vbCrLf` refuses as not implemented
  (`IDE/HexIDE.Runtime/BuiltinControls/LabelCaptionMetrics.cs:17-18`).
- **The designer:** AutoSize is runtime only (`LabelAutoSize.cs:10`). Its designer keeps the saved size on a Caption
  change, which `LabelAutoSizeDesignerTests` pins as unmeasured. VB6's designer resizes.

### Undo after VB6's designer resizes an AutoSize Label (2026-12-02, #922, IDE, SP6)

**The question.** The section above found that VB6's designer resizes an AutoSize Label when its Caption is typed or
AutoSize is set True. Does Edit > Undo take the resize back, the property change, or both?

**The probe.** The two designer cases above, repeated in a fresh vb6.exe each, with Undo before the save: after Enter in
the Properties window, Shift+F7 brought the designer forward, Alt+E opened the Edit menu for a screenshot, Esc closed it,
and Ctrl+Z was pressed. Then Ctrl+S saved and the `.frm` was read.

| Case | The Edit menu | Saved after Ctrl+Z |
|---|---|---|
| AutoSize True; Caption typed as `Hello, world, a longer caption` | **Can't Undo**, greyed | the new Caption, Width 2055, Height 195 |
| AutoSize False; AutoSize set to True | **Can't Undo**, greyed | AutoSize True, Width 360, Height 195 |

**What it says:** a change made in the Properties window leaves VB6's designer nothing to undo, and the resize it
brings is no exception. Ctrl+Z changed nothing in either case.

**In HexIDE,** main `ecb17dcaa`, read from the code, not run: a Properties-window change is an undo step of its own
(`PropertiesToolViewModel.UpdateValue` pushes it), which VB6 doesn't offer. The designer doesn't
resize an AutoSize Label yet (`LabelAutoSizeDesignerTests`).

### An AutoSize PictureBox at load, with a flat border, a GIF or a JPEG, and with AutoSize set True (2026-12-09, #922, SP6)

**The question.** The first section measured a PictureBox fitting a bitmap when it's given one, with a 3-D border or
none. What does VB6 do:
- with a flat border, or with a GIF or a JPEG;
- when AutoSize is set True on a box that already has a picture;
- when a form loads a box saved with AutoSize and a size that doesn't fit its picture;
- around those: clearing the picture, assigning a size, turning AutoSize off, a container in pixels, Align, a
  BorderStyle change, and the Resize events?

**The probe.**
- **The software:** VB6 SP6 (VB6.EXE 6.00.9782), in the Win10 oracle guest at 96 dpi, 15 twips a pixel.
- **The pictures:** 24-bit bitmaps of 32 × 16 and 100 × 50 pixels at 96 dpi, and the 32 × 16 one as a GIF and a JPEG.
- **The run:** a twips form of PictureBoxes, each saved at 1575 × 1215 twips.
  - `Form_Load` logged Width, Height, ScaleWidth, ScaleHeight and a count of each box's Resize events after each
    step, then ended.
  - Built with `/make` as native code and as p-code, and run in the guest's session 0. Both logged the same 50 lines.
- **The load:** three boxes saved with `AutoSize = -1`, the 32 × 16 bitmap as their `Picture` in `Form1.frx`, and
  1575 × 1215, their lines in VB6's own order.
  - Run as p-code.
  - Opened in VB6's IDE, which saved the form after a copy and paste of another control, answered No.
  - The first run's form held a fourth, with its lines in another order. It loaded the same way.

**Given a picture or AutoSize at run time,** read in twips:

| Step | Width × Height | ScaleWidth × ScaleHeight | Resize events |
|---|---|---|---|
| 3-D Fixed Single, the default: the 32 × 16 bitmap, then AutoSize True | **540 × 300** | 480 × 240 | 1 |
| the same, BorderStyle 0 | **480 × 240** | 480 × 240 | 1 |
| the same, flat Fixed Single (`Appearance = 0`) | **510 × 270** | 480 × 240 | 1 |
| the same, flat and BorderStyle 0 | 480 × 240 | 480 × 240 | 1 |
| 3-D, the 100 × 50 bitmap | 1560 × 810 | 1500 × 750 | 1 |
| 3-D, the 32 × 16 GIF | 540 × 300 | 480 × 240 | 1 |
| 3-D, the 32 × 16 JPEG, in the load's run | 540 × 300 | 480 × 240 | not counted |
| AutoSize True with no picture | 1575 × 1215, unchanged | 1515 × 1155 | 0 |
| then given the 32 × 16 bitmap | 540 × 300 | 480 × 240 | 1 |
| a fitted box: AutoSize set True again | unchanged | unchanged | none more |
| a fitted box: `Set Picture = Nothing`, with no error | unchanged | unchanged | none more |
| then the 100 × 50 bitmap | 1560 × 810 | 1500 × 750 | 1 more |
| then `Set Picture = LoadPicture()` | unchanged | unchanged | none more |
| a fitted box: `Width = 3000` | 3000 × 300 | 2940 × 240 | 1 more |
| then `Height = 2000` | 3000 × 2000 | 2940 × 1935 | 1 more |
| then `Move 9000, 6000, 2500, 1500` | 2500 × 1500 | 2445 × 1440 | 1 more |
| a fitted box: AutoSize False, then the 100 × 50 bitmap | 540 × 300, unchanged | unchanged | none more |
| then AutoSize True | 1560 × 810 | 1500 × 750 | 1 more |
| no AutoSize, the bitmap from the `.frx`, then AutoSize True | 540 × 300 | 480 × 240 | 1 |
| 3-D, its own `ScaleMode = 3` | 540 × 300 | **32 × 16** | 1 |
| 3-D, inside a `ScaleMode = 3` PictureBox, saved 101 × 61 twips | **36 × 20**, its container's pixels | 480 × 240 | 1 |
| 3-D, `Align = 1` (Top), loaded at 12015 × 1215 on a form 12000 wide | **12000 × 300** | 11940 × 240 | 2 |
| a fitted box: BorderStyle set 0, then 1 | 480 × 240, then 540 × 300 | 480 × 240 both | 2 each |

**Loaded with AutoSize and the 32 × 16 bitmap, saved at 1575 × 1215:**

| The box | `Form_Load` read | VB6's IDE saved |
|---|---|---|
| 3-D Fixed Single | 540 × 300 | `Width = 540`, `Height = 300` |
| BorderStyle 0 | 480 × 240 | `Width = 480`, `Height = 240` |
| flat Fixed Single | 510 × 270 | `Width = 510`, `Height = 270` |
| the same picture with no AutoSize line, for comparison | 1575 × 1215 | not in that form |

The loaded box's Resize count read 0 in `Form_Load`.

**What it says.**
- **A PictureBox fits its picture plus its border, whatever the border:** 2 pixels a side for 3-D Fixed Single, 1 for
  flat, and none without. A GIF and a JPEG fit as a bitmap does.
- **For a PictureBox, AutoSize acts at load too.** **Overturned:** the first section concluded that AutoSize acts when
  the content changes, not when the form loads, and that the size the `.frm` saved is what loads. That was measured on
  Labels. A PictureBox saved with AutoSize and a picture loads at the picture's size, in a run and in the IDE, and the
  IDE saves that size.
- **Setting AutoSize True fits the picture the box has.** Setting it again changes nothing. Turned off, it leaves the
  size, and a picture given then doesn't resize the box.
- **Clearing the picture leaves the size,** by `Set Picture = Nothing` as by `LoadPicture()`.
- **An assignment to Width, Height or `Move` holds** until the next picture.
- **A fit raised one Resize,** and none when the size didn't change. A BorderStyle change on an AutoSize box resized it
  with two.
- **An aligned box fits only its height:** with Align Top it kept the form's width.

**What resisted explanation:** the Align Top box loaded 12015 twips wide on a form whose ScaleWidth was 12000, and was
12000 wide after AutoSize. Not looked into.

**Not measured:**
- icons, metafiles and cursors;
- Align 2, 3 and 4;
- a box on a UserControl or a PropertyPage;
- what VB6's designer does when given a picture in the Properties window;
- a form whose own ScaleMode isn't twips, other dpi settings, and the Resize events on a shown form;
- what the Picture property holds after `Set Picture = Nothing`.

**In HexIDE,** main `b621f05b1`, read from the code, not run:
- `PictureBoxComponentClass.AutoSizePixels` refuses a flat border and any picture but a bitmap as unmeasured
  (`IDE/HexIDE.Runtime/Components/PictureBoxComponentClass.cs:103-111`).
- Setting AutoSize True on a box with a picture refuses (`IDE/HexIDE.Runtime/AvaloniaInterop/AvaloniaInteroperability.cs:334-337`).
- A loaded box keeps its saved size: the control is given its picture before AutoSize (`PictureBoxComponentClass.cs:54-57`,
  `IDE/HexIDE.Runtime/BuiltinControls/VBPictureBox.cs:79`), and nothing fits it in the model.
- `Set Picture = Nothing` on a PictureBox refuses (`AvaloniaInteroperability.cs:347-348`).
- A PictureBox raises Resize for each of Width and Height, and only once its form is shown (`VBPictureBox.cs:118-121`).

### A size assigned while AutoSize is True, and what the next change does (2026-12-22, #922, `/make`, native and p-code, SP6)

**The question.** `Width = 3000` on an AutoSize Label: is it refused, ignored, or taken until something else changes? (hexide-docs, sitting
9. Loaded and shown agreed on all 28 steps. The Label has a short caption, at 900, 100, in the default font.)

| Label, `AutoSize = True` | Left, Top, Width, Height after |
|---|---|
| `AutoSize = True` | 900, **105**, 285, 195 |
| `FontSize = 18`, then `BorderStyle = 1` | 900, 105, 660, 435; then 720, 495 |
| **`Width = 3000`; `Height = 3000`** | **taken, no error:** 3000 x 495; then 3000 x 3000 |
| `Move 50, 60, 700, 800` | taken: 50, 60, 700, 800 |
| `Caption =` another short text | fitted again: **45**, 60, 810, 495 |
| `WordWrap = True`, then a longer caption | 810 x 495; then 1320 x 2235, as wide as its longest word |
| `Width = 3000` with `WordWrap` | 3000 x **930**: fitted to the new width at once |
| `Alignment = 1`, then `WordWrap = False` | 45 to **2325**: the right edge stays |
| `AutoSize = False`, `Width = 3000` | 3000, and stays |

| PictureBox, `AutoSize = True` | Width, Height after |
|---|---|
| with no picture | 705 x 600, as it was |
| a 40 x 20 picture | 660 x 360 |
| **`Width = 3000`** | **taken:** 3000 x 360 |
| `BorderStyle = 0` | fitted again: 600 x 300 |
| an empty picture | 600 x 300, as it was |

- **A size assigned to an AutoSize control stands until something refits it.** With `WordWrap` on, a Label's Width is itself such a change.
- **A refit puts a Label's Left and Top on whole pixels:** 100 became 105, and 50 became 45.

### An aligned AutoSize PictureBox beside other aligned controls (2026-12-25, #7897, `/make`, native and p-code, SP6)

**The question.** The sections above have an AutoSize box with `Align = 1` alone on its form. What size does it take beside a StatusBar, a Toolbar or
another PictureBox, and with the other alignments?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 DPI. Each form is 9000 by 6000 twips inside, and holds a 3-D
PictureBox with a saved 24-bit BMP of 32 by 16 pixels, 480 by 240 twips. Beside it is nothing, a StatusBar 375 high, a Toolbar 420 high, or a second PictureBox
with `Align = 2`, 600 high. `AutoSize` was saved on, or saved off and turned on by code before the form was shown, or turned on again after it was.
Left, Top, then Width × Height:

| `Align` | Beside it | Shown | Form 1500 narrower, 900 shorter | Then a picture 64 × 40 pixels |
|---|---|---|---|---|
| 1 | nothing | 0,0 9000 × 300 | 0,0 7500 × 300 | 0,0 7500 × 660 |
| 1 | a Toolbar above it | 0,420 9000 × 300; bar 0,0 9000 × 420 | 0,420 7500 × 300; bar 0,0 7500 × 420 | 0,420 7500 × 660; bar 0,0 7500 × 420 |
| 1 | a Toolbar below it | 0,0 9000 × 300; bar 0,300 9000 × 420 | 0,0 7500 × 300; bar 0,300 7500 × 420 | 0,0 7500 × 660; bar 0,660 7500 × 420 |
| 1 | a StatusBar | 0,0 9000 × 300; bar 0,5625 9000 × 375 | 0,0 7500 × 300; bar 0,4725 7500 × 375 | 0,0 7500 × 660; bar 0,4725 7500 × 375 |
| 1 | a PictureBox with `Align = 2` | 0,0 9000 × 300; bar 0,5400 9000 × 600 | 0,0 7500 × 300; bar 0,4500 7500 × 600 | 0,0 7500 × 660; bar 0,4500 7500 × 600 |
| 2 | nothing | 0,5700 9000 × 300 | 0,4800 7500 × 300 | 0,4440 7500 × 660 |
| 2 | a StatusBar below it | 0,5325 9000 × 300; bar 0,5625 9000 × 375 | 0,4425 7500 × 300; bar 0,4725 7500 × 375 | 0,4065 7500 × 660; bar 0,4725 7500 × 375 |
| 2 | a Toolbar | 0,5700 9000 × 300; bar 0,0 9000 × 420 | 0,4800 7500 × 300; bar 0,0 7500 × 420 | 0,4440 7500 × 660; bar 0,0 7500 × 420 |
| 3 | nothing | 0,0 540 × 6000 | 0,0 540 × 5100 | 0,0 1020 × 5100 |
| 3 | a Toolbar | 0,420 540 × 5580; bar 0,0 9000 × 420 | 0,420 540 × 4680; bar 0,0 7500 × 420 | 0,420 1020 × 4680; bar 0,0 7500 × 420 |
| 3 | a StatusBar | 0,0 540 × 5625; bar 0,5625 9000 × 375 | 0,0 540 × 4725; bar 0,4725 7500 × 375 | 0,0 1020 × 4725; bar 0,4725 7500 × 375 |
| 3 | a PictureBox with `Align = 2` | 0,0 540 × 5400; bar 0,5400 9000 × 600 | 0,0 540 × 4500; bar 0,4500 7500 × 600 | 0,0 1020 × 4500; bar 0,4500 7500 × 600 |
| 4 | nothing | 8460,0 540 × 6000 | 6960,0 540 × 5100 | 6480,0 1020 × 5100 |
| 4 | a Toolbar | 8460,420 540 × 5580; bar 0,0 9000 × 420 | 6960,420 540 × 4680; bar 0,0 7500 × 420 | 6480,420 1020 × 4680; bar 0,0 7500 × 420 |
| 4 | a StatusBar | 8460,0 540 × 5625; bar 0,5625 9000 × 375 | 6960,0 540 × 4725; bar 0,4725 7500 × 375 | 6480,0 1020 × 4725; bar 0,4725 7500 × 375 |
| 4 | a PictureBox with `Align = 2` | 8460,0 540 × 5400; bar 0,5400 9000 × 600 | 6960,0 540 × 4500; bar 0,4500 7500 × 600 | 6480,0 1020 × 4500; bar 0,4500 7500 × 600 |

**What the rows say:**
- **An aligned AutoSize box fits the picture only across the edge it's on, whatever else is aligned.** At the top or bottom it fits its height and keeps
  the form's width. At the left or right it fits its width, and its height is the form's less the bars.
  (discriminating: 1, a StatusBar; rules out the picture's own 540 by 300)
- **The other bars move to fit it,** in the same statement: the Toolbar below it went from 300 to 660 with the larger picture.
- **How `AutoSize` came on doesn't matter.** Saved on, turned on before the form was shown and turned on after gave the same places and sizes, in every
  row. Neither did the order of the two controls in the file. (scope: the rows above, with one exception below)

**The one exception is VB6's order of the bars.** With a StatusBar below a box with `Align = 2`, `AutoSize` was turned off and the box made 2000 high with
`Move` at the same Top. That took its bottom edge past the StatusBar's, and the two changed places:

| | The box | The StatusBar |
|---|---|---|
| fitted | 0,5325 9000 × 300 | 0,5625 9000 × 375 |
| `AutoSize = False`, `Move Left, Top, 2000, 2000` | 0,4005 9000 × 2000 | **0,3630** 9000 × 375 |
| `AutoSize = True` | **0,5700** 9000 × 300 | **0,5325** 9000 × 375 |

They stayed that way for the rest of the run. The second PictureBox, in the StatusBar's place, changed places with the box too. At the top, with a Toolbar above or below the box, the same steps changed no order.

**`Form_Load` reads a box one pixel longer than the form.** With `AutoSize` saved on, the box was already fitted there, 300 high, but 9015 wide on a form 9000
wide, and 6015 high at the left or right. Bars beside it read 9000. It was 9000 once shown, or once code turned `AutoSize` on. That's the 12015 on 12000 of the
section before last, in every alignment. What makes it isn't known.

**When a Toolbar and a box with `Align = 1` are both saved at Top 0,** as a file edited by hand can have them: with `AutoSize` saved off, the one
later in the file went on top. With it saved on, the box was on top either way. Measured, but no rule I would defend.

**Not measured:** two AutoSize boxes on one edge; an MDI form; a flat box or one with no border; a picture larger than the form; a form in another `ScaleMode`; a
Toolbar whose buttons wrap.

**In HexIDE,** by #7897, on main at `61e695645` on 2026-12-23: beside a StatusBar, turning `AutoSize` on by code gave the box the picture's 540 by 300, and one
saved on kept its saved height.
