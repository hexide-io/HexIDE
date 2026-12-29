## An empty ListBox, an empty Image and a Label narrower than its caption, in VB6's designer and a run (2026-11-21, #927, #860, #921, SP6)

**The probe.** One form, built with `/make` as native code, run on the guest's console, and opened in VB6's designer
(VB6.EXE 6.00.9782, SP6, 96 dpi). Screens came through the host's framebuffer. It held:
- List1, an empty ListBox, 1935 × 1035;
- List2, the same size, saved with one item, `item`;
- Image1, an empty Image (no Picture), 1215 × 975;
- three Labels, each 1500 × 615 (100 × 41 pixels), with BorderStyle 1 to show their edges, AutoSize False, and
  WordWrap False, the default:
  - Label2: caption `This caption is wider than its label`, Alignment 0;
  - Label3: the same caption, Alignment 2 (Center);
  - Label4: caption `abc`, Alignment 2.

A second form, built the same way and opened by the mouse, added Label5: Label2's caption and size, but with WordWrap True.

**An empty ListBox (#927):**
- **The designer draws the list's name inside it.** It reads `List1` at the top-left, where the first item would be.
- **A list with an item draws the item, and no name.** List2 showed `item`.
- **A run draws nothing in the empty list,** apart from the focus rectangle, since List1 was first in the tab order.

**An empty Image (#860):**
- **The designer draws a dashed outline round the Image's rectangle,** and nothing inside it. The dashes are 3 pixels
  on and 3 off, in a grey read as `636563` through the framebuffer's RGB565, which fits `646464`. The designer's grid
  dots show through the gaps.
- **A run draws nothing** where the Image is.

**A Label narrower than its caption (#921):**
- **The caption wraps with WordWrap False,** in a run and in the designer alike. It breaks between words:
  `This caption is wider` on the first line and `than its label` on the second.
- **With Alignment 2, each line is centred on its own,** and `abc` is centred in Label4.
- **WordWrap True wraps the same:** Label5 broke at the same place, in a run and in the designer.

So WordWrap doesn't decide whether a Label of fixed size wraps. Without AutoSize it wrapped at its width with
WordWrap False and with True, and
[AutoSize on a Label](autosize-on-a-label-and-a-picturebox.md) records what WordWrap does once AutoSize is on.
#921 gave VB6's documentation as saying this, unmeasured; this is the measurement.

### Not measured

- **A single word wider than the Label:** whether it breaks inside the word or is cut off.
- **A Label too short for the lines it wraps to.**
- **A DPI other than 96.**

## Where a Label of fixed size breaks its lines (2026-12-22, #5017, `/make`, native and p-code, and IDE, SP6)

**The question.** The section above showed that a fixed-size Label wraps whatever its `WordWrap`. What does it do with a
word too long for the line, a hyphen, or a line that only just fits?

**The probe.** Twelve captions in MS Sans Serif 8.25, each in a Label with `WordWrap` False and one with it True, both
with no border and no AutoSize, run on the Win10 guest's console on 2026-12-22 (hexide-docs), as native code, as p-code
and in the VB6 IDE. The program counted the rows and columns each Label had drawn in, with `GetPixel`. "Hello" is 24
pixels wide in that font, and the long sentence 211.

| Caption | Label, in pixels | Lines drawn | Ink |
|---|---|---|---|
| `Antidisestablishmentarianism` | 40 by 52 | 1 | to the edge |
| `a Antidisestablishmentarianism b` | 40 by 78 | 3 | to the edge |
| `Hello` | 24 by 26 | 1 | to the edge |
| `Hello` | 23 by 26 | 1 | to the edge |
| `Hello` | 22 by 26 | 1 | to the edge |
| `Hello Hello` | 24 by 52 | 2 | to the edge |
| `Hello-Hello` | 24 by 52 | 1 | to the edge |
| `The quick brown fox jumps over the lazy dog` | 211 by 26 | 1 | to the edge |
| `The quick brown fox jumps over the lazy dog` | 210 by 26 | 2 | to column 189 |
| `The quick brown fox jumps over the lazy dog` | 66 by 52 | 4 | to column 56 |
| `The quick  brown` | 46 by 52 | 3 | to column 28 |
| `ab/cd\ef.gh,ij;kl` | 24 by 78 | 1 | to column 22 |

- **A word is never split.** One too long for the line has a line to itself and is cut off at the Label's edge.
- **Only a space breaks a line.** A hyphen, a slash, a backslash, a comma, a full stop and a semicolon don't.
- **The widths are GDI's whole pixels:** the sentence fits in 211 pixels and not in 210.
- **`WordWrap` changed nothing** in any row, and the three builds drew the same.

## Where a Label's lines and letters are, and how it breaks Japanese (2026-12-26, #5017, `/make`, SP6)

**The question.** On which row of pixels do a Label's letters stand, in the usual fonts? What shows of a line that has only half its height? And where does
a caption without spaces break?

**The probe.** Two forms of Labels, built with `/make` as native code and pictured on the Win10 guest's screen at 96 DPI. The first has 36 Labels in MS Sans Serif, Arial,
Tahoma, Verdana and Segoe UI: on one line and on several, with both kinds of border, at the right and centred, and with `AutoSize`. The second has 58 Japanese ones and ran on the
same Windows switched to Japanese (`GetACP` 932, user locale 1041), in MS P Gothic 9 and MS Sans Serif 8.25 with `Charset` 128. Letters in 24 more sizes of six fonts are on
[another page](the-edge-the-rows-and-the-heights-of-list-and-combo-boxes.md#in-other-fonts-the-same-day).

**The lines:**
- **The first line begins at the very top** of the Label, or of the room inside its border. Each line is as high as Windows has it for the font (`tmHeight`), and the letters
  stand on Windows' line (`tmAscent`).
- **A line that has only a part of its height shows that part.** "Right or centred lines of a longer text" is on three lines in a box of 96 by 38 pixels inside its border,
  Arial 8.25. The third one shows the upper 10 of its 14 rows.
- **The space where a line was broken stays on that line** if it fits there, and counts when the line is centred or put at the right: "Right or centred" ends 3 pixels before the
  others' edge. Where the space doesn't fit, the line ends at the edge.
- **Bold letters in MS Sans Serif** are the plain ones, each a pixel wider: "AutoSize bold" is 79 pixels wide.

**On a Japanese Windows** a line breaks after any full-width letter, and at a space as elsewhere. The breaks, with `|`:

| Caption | 110 pixels | 75 pixels | 50 pixels |
|---|---|---|---|
| `日本語の文章は空白なしで続きます` | `日本語の文章は空白`, `なしで続きます` | `日本語の文章`, `は空白なしで`, `続きます` | `日本語の`, `文章は空`, `白なしで`, `続きます` |
| `ファイルを保存しますか。はい、いいえ` | `ファイルを保存します`, `か。はい、いいえ` | `ファイルを保存`, `しますか。はい`, `、いいえ` | `ファイル`, `を保存し`, `ますか。`, and the rest cut off |
| `「開く」を押してください（必須）` | `「開く」を押してくださ`, `い（必須）` | `「開く」を押して`, `ください（必須）` | `「開く」を`, `押してくだ`, `さい（必須`, `）` |
| `ABCDEF日本語XYZ` | one line | `ABCDEF日本`, `語XYZ` | `ABCDEF日`, `本語XYZ` |
| `保存 Save ファイル File` | `保存 Save ファイル`, `File` | `保存 Save フ`, `ァイル File` | `保存`, `Save ファ`, `イル File` |
| `ｶﾀｶﾅﾊﾝｶｸﾓｼﾞ` | one line | one line | one line, cut off |
| `ab-cd/ef.gh` | one line | one line | one line, cut off |

- **Punctuation is like any other letter.** A line can begin with a comma, and in MS Sans Serif one began with the full stop of the sentence before.
- **It doesn't break before a full-width letter that follows a Latin one.** `ABCDEF日` stayed whole at 50 pixels and was cut off.
- **`AutoSize` with `WordWrap` breaks there too,** and doesn't widen the box: five captions kept their 900 twips, and the first grew to 720 high.

Not run: Chinese, Korean and Thai. A plain `DrawText` outside VB6, on an English Windows 11, broke Chinese and Korean in the same way, and Thai between its words.

**In HexIDE:** all of this, except these:
- **A drawn letter can be wider or narrower than VB6's,** because the fonts are drawn by outlines and without VB6's whole-pixel widths. A line that wouldn't fit any more has its letters
  drawn closer, up to a fifth of their width.
- **A centred line that was broken** stands a pixel or two further to the right.
- **Thai** breaks between any two letters.
