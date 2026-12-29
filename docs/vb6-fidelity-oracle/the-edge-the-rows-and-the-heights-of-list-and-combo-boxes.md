## The edge, the rows and the heights of list and combo boxes (2026-12-26, #8908)

**The question.** What do a ListBox, a ComboBox and the drive, folder and file lists look like in VB6: their edge, where a row's text begins,
the button, the disabled ones, the open list? And how high is a combo box in a font of its own?

**The probes:**
- **Drawn:** four forms with 112 controls, made with `/make` and run on the Windows 10 guest's console at 96 DPI. The window's picture was
  read pixel by pixel. For the held buttons and the open lists the real mouse button was down, and then let go, before the picture was taken.
- **`Height` in code:** ten combo boxes, read and set in `Form_Load`, as native code and as p-code. Both gave the same.

All numbers are pixels, and a row or a column counts from 0 at the control's own corner.

**The edge:**

| | `Appearance` 1 | `Appearance` 0 |
|---|---|---|
| ListBox, DirListBox | sunken, 2 pixels: A0A0A0 and 696969 at the left and the top, FFFFFF and E3E3E3 at the right and the bottom | one line, 646464 |
| FileListBox | a line of 646464, and the sunken edge inside it: 3 pixels | one line, 646464 |
| ComboBox of any `Style`, DriveListBox | sunken | sunken as well |

**The rows of a list** begin at the edge, at its top and at both its sides. A row is as high as a line of the font.

| | The text begins at column | A row's height, in MS Sans Serif 8.25 |
|---|---|---|
| ListBox, FileListBox | 4, or 3 when it's flat: 2 from the edge | 13 |
| ListBox with `Columns` 1 or more | 2, so at the edge | 13 |
| ListBox with `Style` 1 | 18 | 15 |
| DirListBox | 23, and 3 more for each folder that a folder is in | 15 |

- **A check box** is 11 by 11, with an A0A0A0 line, and begins 2 from the edge and in the middle of its row. It's white whatever the list's
  `BackColor` is, and its tick is black whatever the `ForeColor` is. The bar of a chosen row begins at column 17.
- **An item that's too wide is cut off.** There's no horizontal scroll bar.
- **A folder's picture** is 16 wide with this font and grows with it. The folders above the current one and the current one are open.
- **A folder's or a drive's row** is 2 pixels higher than a line in every font: 13 for Small Fonts 6.75, 15, 18 for 9.75 and 22 for 12 points.
- **`RightToLeft` True** changes nothing on this Windows, which is English.

**A disabled one** keeps its `BackColor`, and its bar keeps the highlight's colour. Its text is 6D6D6D, on the bar too. Its check boxes have
the button's face, F0F0F0, and an A0A0A0 tick. The scroll bar looks as before. A disabled DirListBox's names stay black.

**A combo box:**
- **Its button** is 17 wide and stands inside the edge, from the top to the bottom of it. It's drawn like a scroll bar's button, arrow
  included: see [the page on scroll bars](hscrollbar-and-vscrollbar-the-arrows-the-track-and-the-thumb.md). Held, it has one A0A0A0 line and
  its arrow is a pixel further right and down. It's raised again as soon as the mouse is let go, while the list is still open.
- **The text** begins at column 3 and its line at row 3 with `Style` 0 and 1, and at column 4 and row 4 with `Style` 2.
- **With `Style` 2 and the focus** there's a bar behind the text, from column and row 3 to 2 pixels before the button and 3 before the lower
  side. A dotted line goes round it, in the highlight's colour inverted, FF8728, with black between the dots. While the list is open the bar
  is gone.
- **A drive's picture** begins at column 6 and the text at 25.

**An open list:**
- It stands right under the box and is as wide as the box. One 646464 line goes round it.
- **It has 8 rows,** or fewer for fewer items. A row's text begins 3 from the left, and a longer one is cut off.
- **The chosen item is the first row,** or as near to that as the end of the list allows.
- The box's `BackColor` and `ForeColor` count for it too.
- With `Style` 2 the chosen row has a dotted line. With `Style` 0 it hasn't.

**A Simple Combo** has two sunken edges, one round the edit box and one round the list. After `ListIndex = 1` in `Form_Load`, item 1 is the
first row of the list, though items 0 to 2 would have had room.

**How high a drop-down is.** It's the height of a line and 8 more, for both styles, whatever `Height` the form's file has:

| Font | Height | | Font | Height |
|---|---|---|---|---|
| MS Sans Serif 8.25, bold too | 21 | | Arial 9.75 | 24 |
| MS Sans Serif 9.75 | 24 | | Tahoma 8.25 | 21 |
| MS Sans Serif 12 | 28 | | Courier New 9.75 | 24 |
| MS Sans Serif 13.5 | 32 | | Times New Roman 12 | 27 |
| Arial 8.25 | 22 | | | |

**`Height` reads what the file has,** 100 or 900 twips for a box that's 21 pixels high. Only once code sets the font does it read the real
height: 360 after `Set Combo1.Font` with Arial 9.75, and 390 after `FontSize = 12`. Setting it is error 383, and so is a `Move` with a height;
`Move` with three arguments works.

**In VB6's own designer** (6.00.9782) a form with such heights keeps them: it was loaded, changed in another place and saved, and 315 with a
font of 12 points was 315 again. Setting the font there writes the real height: `Height = 420` for 12 points, for a ComboBox and for a
DriveListBox. A `Height` typed into the Properties window is refused with a message: "'Height' property is read-only".
A Simple Combo takes one, and rounds it: 900 became 765. HexIDE's designer takes both as they're typed.

### In other fonts (the same day)

**The probe.** Two forms with 163 controls, and two more for the margin below, pictured from VB6's own program at 96 DPI and read pixel by pixel: a button, a check box, an option button, a frame,
a Label and a combo box in ten fonts, and a Label, a TextBox and both drop-downs in six fonts at 8.25, 12, 18 and 24 points.

**Letters stand on Windows' line for the font.** The last row of a capital is `ascent - 1` from the top of the text, where the ascent is what Windows' own
`GetTextMetrics` gives. The text begins at the very top of a Label, 3 pixels down in a TextBox and in a Dropdown Combo, and 4 in a Dropdown List. A drop-down's height is
Windows' line and 8 more in every font read. (At 24 points Tahoma, Verdana and Microsoft Sans Serif were covered by the next control.)

**A Dropdown Combo's text has a margin at the left** with most fonts. A TextBox's never has one, and a Dropdown List's begins at 4 always.

| Where the text begins, in a box 66 pixels wide | 8.25 | 12 | 18 | 24 |
|---|---|---|---|---|
| MS Sans Serif, Microsoft Sans Serif | 3 | 3 | 3 | 3 |
| Arial | 6 | 7 | 10 | 3 |
| Tahoma, Times New Roman | 6 | 7 | 9 | 3 |
| Verdana | 6 | 8 | 3 | 3 |
| Courier New | 4 | 5 | 6 | 3 |

It's the margin Windows gives an edit box for its font. A plain edit box outside VB6 was asked for it (`EM_GETMARGINS`, Windows 11) with 12 fonts at up to 59 sizes, and has the
same numbers:
- The margin is half a mean letter. The mean letter is the width of a to z and A to Z together, divided by 52 and rounded.
- It's less where the font's smallest side bearing is smaller, which a font file has in its `hhea` table: in Courier New and Georgia.
- Microsoft Sans Serif, Tahoma Bold and the fonts made of pixels get none.
- A box narrower than both margins and two mean letters gets none either. That's why the text goes back to 3 at 24 points.

**The margin is settled when the box is made,** from the font and the width in the form's file. Two more pages with 84 boxes show it:

| Arial 8.25 in the form's file, `Style = 0` | The text begins at |
|---|---|
| 66 pixels wide, enabled or not; a Simple Combo too | 6 |
| 30 pixels wide, and widened to 76 in `Form_Load` | 3 |
| 66 pixels wide, and narrowed to 36 | 6 |
| given the font it has already | 6 |
| given another size or another font | 3 |

A box with MS Sans Serif in the file that's given Arial at run time has no margin, whether by `FontName` and `FontSize` or by `Set Combo1.Font`, and neither has one made with
`Controls.Add`. What happens when the old font is set again wasn't measured.

**In HexIDE:** all of this except these:
- **The pictures of a folder and a drive are drawings of its own,** of the same size in the same places.
- **In a list with check boxes, 12 points:** VB6's text is a pixel higher than in a list without them.
- **A combo box that's less than 21 wide:** VB6 cuts its edge off, and at 19 it draws no button.
- **The scroll bars inside a list** are the theme's. VB6 has Windows 10's flat ones there.
- **`RightToLeft` True** mirrors the control, as Windows does it for Arabic and Hebrew.
- **A Label's text** stands a pixel lower than VB6's in MS Sans Serif, and one higher in Arial and Courier New. A TextBox's is up to two off in some fonts.
- **In the designer** the drive, folder and file lists are empty (#164).

### The margin by font and character set (2026-12-26, #8908, `/make`, native code, SP6)

**The probe.** A form's Dropdown Combos in 40 fonts and character sets, at four sizes and in four widths each, 640 in all. The program asked the text part of each for its margins
(`EM_GETMARGINS`) in `Form_Load`. Left and right, in pixels, in a box 110 pixels wide:

| Font | `Charset` | 8.25 | 9 | 12 | 18 |
|---|---|---|---|---|---|
| Arial | 0 | 3 and 3 | 3 and 3 | 4 and 4 | 7 and 7 |
| Arial Black | 0 | 2 and 2 | 2 and 2 | 3 and 3 | 5 and 5 |
| Consolas | 0 | 3 and 2 | 3 and 3 | 4 and 3 | 6 and 5 |
| Segoe Print | 0 | 2 and 2 | 2 and 3 | 3 and 3 | 4 and 5 |
| Bahnschrift | 0 | 3 and 1 | 3 and 1 | 4 and 1 | 6 and 1 |
| Lucida Console | 0 | 0 and 0 | 0 and 0 | 0 and 0 | 0 and 1 |
| Symbol | 0 | 2 and 3 | 2 and 3 | 3 and 5 | 4 and 7 |
| MS PGothic | 0 | 3 and 1 | 3 and 1 | 4 and 2 | 6 and 3 |
| MS PGothic | 128 | 1 and 0 | 1 and 0 | 1 and 0 | 2 and 3 |
| MS Gothic | 128 | 1 and 0 | 1 and 0 | 1 and 0 | 1 and 0 |
| Arial | 128 | 1 and 0 | 1 and 0 | 1 and 0 | 2 and 3 |
| MS Sans Serif | 128 | 1 and 0 | 1 and 0 | 1 and 0 | 2 and 3 |
| Yu Gothic | 128 | 0 and 0 | 0 and 0 | 0 and 0 | 0 and 0 |
| SimSun | 134 | 0 and 1 | 0 and 1 | 1 and 0 | 0 and 0 |
| Microsoft YaHei | 134 | 1 and 2 | 1 and 2 | 1 and 2 | 1 and 3 |
| Malgun Gothic | 129 | 1 and 1 | 1 and 2 | 1 and 2 | 1 and 3 |
| Microsoft JhengHei | 136 | 1 and 1 | 1 and 2 | 1 and 2 | 1 and 3 |

- **In a Japanese (128), Korean (129) or Chinese (134, 136) character set the margin is 0 to 3 pixels,** whatever the font is called, and a narrow box keeps it. With `Charset = 0`
  the same MS PGothic has the usual margin, and none in a narrow box.
- **A font that isn't installed** has Arial's, which Windows takes for it.
- **The rule with half a mean letter** is right for the fonts of the section above, and not in general: Arial Black has 2 where half a letter is 4.
- **From which width there's a margin,** at every width round it, in the text part's own pixels, for six fonts: Arial 8.25 from 18, Arial 9 from 20, Tahoma 12 from 26, Verdana 12 from
  30, Arial 18 from 42, Verdana 18 from 44. The first letter stood at the margin from the same width on, when loaded and when shown.
- **The text part is 23 pixels narrower than the box** on a desktop at 96 DPI: 4 for the edge, 17 for the button and 2 round the text. These programs ran in a session without a
  desktop, where a scroll bar is 16 wide, and so had 22. That's why Verdana 18 in a box 66 pixels wide has a margin here and none in the pictures above.

**Windows gives the same numbers to anyone who asks an ANSI edit box of its own** with the same font, character set and width: 628 of the 640 on another Windows (Server 2025). The other 12 are
Wingdings, whose `Charset = 0` VB6 makes 2. A Unicode edit box gives 512 of the 640, and differs in the Japanese, Chinese and Korean fonts.

**In HexIDE:** on Windows it asks such a box. On a Mac and on Linux it goes by the rule of the section above, and takes 1 and 1 in the four character sets.
