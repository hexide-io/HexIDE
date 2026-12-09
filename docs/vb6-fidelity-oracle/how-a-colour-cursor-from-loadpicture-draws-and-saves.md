## How a colour cursor from LoadPicture draws and saves (2026-12-09, #6525, `/make`, native and p-code, SP6)

**The question.** [LoadPicture of a cursor file](loadpicture-of-a-cursor-file-and-the-rest-of-a-forms-mouseicon.md)
measured that VB6 loads a cursor whose image has more than two colours, and draws it differently from the same image
saved as an icon. A 4-bit cursor's coloured pixels drew black, and every pixel of a 32-bit one drew black, its white ones
too. Two files were too few to state a rule. What rule does VB6 follow? What does `SavePicture` write for a cursor
picture? What does `LoadPicture` do with a cursor file cut short?

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code. Each EXE ran on the guest's console, at 15 twips per pixel and
  32 bits per pixel. **Native and p-code logged the same lines.**
- **The files were generated for the probe from the spec below.** No sample cursor is needed to repeat it.
  - Each is a 32-by-32 cursor with one image and its hotspot at 0, 0.
  - The image is an 8-by-8 grid of 4-by-4 swatches. Swatch `s` covers x `4 * (s Mod 8)` and y `4 * (s \ 8)`, top-down.
  - Swatches 0 to 55 and 62 to 63 have AND 0. Swatches 56 to 61 have AND 1, with a black, white, grey, red, blue or
    yellow XOR colour (palette indexes for the indexed files).
  - Each cursor has a twin `.ICO` with the same image bytes, type 1 in place of 2, and planes 1 and its bit count in
    the directory entry.
  - Windows' own `LoadImage` loaded every file on the host.
- **Drawing:** each file was given to the `Picture` of a borderless AutoRedraw PictureBox with BackColor `&HC0C0C0`
  and ScaleMode pixels. `Point` was read at each swatch's (1, 1) pixel. No pixel of any swatch differed from that one.
- **The control:** #6524's row D4 (`4WAY01.CUR` against its icon twin) gave 92 of 1024 pixels different again, in
  both runs.

| File | Image | Palette or colours |
|---|---|---|
| C1INV | 1 bit | 0 black, 1 white |
| C1W | 1 bit | 0 white, 1 black |
| C1PAL | 1 bit | 0 red `FF0000`, 1 yellow `FFFF00` |
| C4A | 4 bits | Windows' 16 colours, white at 15 |
| C4B | 4 bits | white at 0 and again at 12, `FEFEFE` at 1, and 13 others |
| C4N | 4 bits | no white: `FEFEFE` at 1, `FFFFFE` at 5, and 14 others |
| C8 | 8 bits | 56 colours (whites, near-whites, greys, primaries, pastels) at 0 to 55, white at 1 and again at 56, `282828` at 255 |
| C8N | 8 bits | C8 with no white: `FEFEFE` at 1, `FFFFFE` at 3 and 56, `FEFFFF` at 53, `FFFEFF` at 54 |
| C24 | 24 bits | C8's 56 colours |
| C32Z | 32 bits | C8's 56 colours, fourth byte 0 everywhere |
| C32FF | 32 bits | C8's 56 colours, fourth byte `FF` where AND is 0 |
| C32MIX | 32 bits | white with fourth byte 0, 1, `7F`, `80`, `FE` and `FF`; black with 0 and `FF`; `FEFEFE` and red with 0; then white with 0 |

Colours are RGB.

### What happened

**VB6 draws a cursor picture as a monochrome cursor, whatever the depth of its image.** It reads one value of the image
as white and every other value as black. Then the AND mask works as it does on a monochrome cursor:

| AND | Image value | Draws |
|---|---|---|
| 0 | the white one | white |
| 0 | any other | black |
| 1 | the white one | the background inverted: `C0C0C0` drew as `3F3F3F` |
| 1 | any other | the background: grey, red, blue and yellow XOR colours all left it |

**Which value is the white one:**

| Image | The white value | Rows |
|---|---|---|
| 1, 4 or 8 bits | **the palette index nearest white.** Where two are equally near, the first. | below |
| 24 bits | exactly `FFFFFF` | C24: `FEFEFE`, `FFFFFE`, `FDFDFD` and `FAFAFA` drew black |
| 32 bits | exactly `FFFFFF` with the fourth byte 0 | C32Z: white drew white. C32FF: white drew black. C32MIX: white with 0 drew white, and with 1, `7F`, `80`, `FE` or `FF` drew black. Each pixel is judged alone. |

The indexed rows:
- **C1INV:** index 1 (white) drew white. **C1W:** index 0 (white) drew white. Both drew exactly as their icon twins, in
  all 1024 pixels.
  - So a 1-bit image isn't read bit by bit: in C1W the 1 bits drew black.
- **C1PAL:** yellow drew white and red black. All 1024 pixels differed from the icon twin.
- **C4A:** only white (15) drew white. Its other 15 entries drew black, `C0C0C0` and `808080` included.
- **C4B:** index 0 drew white, and index 12, also white, drew black. `FEFEFE` drew black.
- **C4N:** `FFFFFE` (5) drew white, and `FEFEFE` (1) black.
- **C8:** index 1 drew white, and index 56, also white, drew black.
- **C8N:** index 3 (`FFFFFE`) drew white. Index 56 (`FFFFFE` again), `FEFFFF` and `FEFEFE` drew black.

**The obvious guess, and what it met.** A colour cursor might be expected to draw its colours, as its icon twin does.
Or it might be converted by brightness, so that light colours draw white. Neither: one value draws white, and
`FEFEFE` draws black beside it. #6524's 32-bit cursor drew its white black because its white pixels carry `FF` in the
fourth byte.

**What resisted explanation.** "Nearest" is measured only between exact and near whites (`FFFFFE`, `FEFEFE`, `FEFFFF`)
and between red and yellow. How VB6 measures distance between colours farther from white is unmeasured.

### SavePicture of a cursor picture

| Row | Picture | `SavePicture` wrote |
|---|---|---|
| P1 | C1INV.CUR | 766 bytes |
| P2 | C4A.CUR | 766 bytes |
| P3 | C32FF.CUR, 4286 bytes | 766 bytes |
| P6 | TC4A.ICO, a 4-bit icon (control) | 766 bytes |

- **Each file is an icon, type 1, not a cursor:**
  - one 32-by-32 image at 4 bits;
  - directory entry colour count 16, planes 0, bit count 0;
  - `biSizeImage` 640;
  - Windows' 16 colours in this order: `000000`, `800000`, `008000`, `808000`, `000080`, `800080`, `008080`, `808080`,
    `C0C0C0`, `FF0000`, `00FF00`, `FFFF00`, `0000FF`, `FF00FF`, `00FFFF`, `FFFFFF`.
- **The cursors' saved images hold the monochrome cursor as it draws:** black (index 0) and white (15), with the AND
  mask. All 64 swatches matched the drawing for P1, P2 and P3.
- **The icon kept its colours,** re-indexed into that palette.
- **Native and p-code wrote the same bytes.**

**The bytes**, so a test can pin them. The inputs are the generated files. The outputs are VB6's, the same from native
code and p-code.

<details><summary>C1INV.CUR, the input, 326 bytes</summary>

```
00 00 02 00 01 00 20 20 02 00 00 00 00 00 30 01 00 00 16 00 00 00 28 00 00 00 20 00 00 00 40 00
00 00 01 00 01 00 00 00 00 00 00 01 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 ff ff ff 00 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f
0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f
0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f
0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f 0f
0f 0f 0f 0f 0f 0f 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff
00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff
00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff
00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff
00 ff 00 ff 00 ff
```

</details>
<details><summary>P1, what SavePicture wrote for it, 766 bytes</summary>

```
00 00 01 00 01 00 20 20 10 00 00 00 00 00 e8 02 00 00 16 00 00 00 28 00 00 00 20 00 00 00 40 00
00 00 01 00 04 00 00 00 00 00 80 02 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 80 00 00 80 00 00 00 80 80 00 80 00 00 00 80 00 80 00 80 80 00 00 80 80 80 00 c0 c0
c0 00 00 00 ff 00 00 ff 00 00 00 ff ff 00 ff 00 00 00 ff 00 ff 00 ff ff 00 00 ff ff ff 00 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00
ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 00 ff ff 00 ff
00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff
00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff
00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff
00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff 00 ff
```

</details>
<details><summary>C4A.CUR, the input, 766 bytes</summary>

```
00 00 02 00 01 00 20 20 10 00 00 00 00 00 e8 02 00 00 16 00 00 00 28 00 00 00 20 00 00 00 40 00
00 00 01 00 04 00 00 00 00 00 80 02 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 80 00 00 80 00 00 00 80 80 00 80 00 00 00 80 00 80 00 80 80 00 00 c0 c0 c0 00 80 80
80 00 00 00 ff 00 00 ff 00 00 00 ff ff 00 ff 00 00 00 ff 00 ff 00 ff ff 00 00 ff ff ff 00 00 00
ff ff 88 88 99 99 cc cc bb bb ff ff 00 00 00 00 ff ff 88 88 99 99 cc cc bb bb ff ff 00 00 00 00
ff ff 88 88 99 99 cc cc bb bb ff ff 00 00 00 00 ff ff 88 88 99 99 cc cc bb bb ff ff 00 00 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 88 88
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 88 88
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 88 88
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 ff ff
ff 00 ff ff ff 00 ff ff ff 00 ff ff ff 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
```

</details>
<details><summary>P2, what SavePicture wrote for it, 766 bytes</summary>

```
00 00 01 00 01 00 20 20 10 00 00 00 00 00 e8 02 00 00 16 00 00 00 28 00 00 00 20 00 00 00 40 00
00 00 01 00 04 00 00 00 00 00 80 02 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 80 00 00 80 00 00 00 80 80 00 80 00 00 00 80 00 80 00 80 80 00 00 80 80 80 00 c0 c0
c0 00 00 00 ff 00 00 ff 00 00 00 ff ff 00 ff 00 00 00 ff 00 ff 00 ff ff 00 00 ff ff ff 00 00 00
ff ff 00 00 00 00 00 00 00 00 ff ff 00 00 00 00 ff ff 00 00 00 00 00 00 00 00 ff ff 00 00 00 00
ff ff 00 00 00 00 00 00 00 00 ff ff 00 00 00 00 ff ff 00 00 00 00 00 00 00 00 ff ff 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 ff ff 00 00 00 00 00 00 00 00 00 00 00 00 00 00 ff ff 00 00
00 00 00 00 00 00 00 00 00 00 00 00 ff ff 00 00 00 00 00 00 00 00 00 00 00 00 00 00 ff ff 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 ff ff 00 00 00 00 00 00 00 00 00 00 00 00 00 00 ff ff 00 00
00 00 00 00 00 00 00 00 00 00 00 00 ff ff 00 00 00 00 00 00 00 00 00 00 00 00 00 00 ff ff 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 ff ff 00 00 00 00 00 00 00 00 00 00 00 00 00 00 ff ff 00 00
00 00 00 00 00 00 00 00 00 00 00 00 ff ff 00 00 00 00 00 00 00 00 00 00 00 00 00 00 ff ff 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 ff ff
ff 00 ff ff ff 00 ff ff ff 00 ff ff ff 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
```

</details>
<details><summary>TC4A.ICO, the input, 766 bytes</summary>

```
00 00 01 00 01 00 20 20 10 00 01 00 04 00 e8 02 00 00 16 00 00 00 28 00 00 00 20 00 00 00 40 00
00 00 01 00 04 00 00 00 00 00 80 02 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 80 00 00 80 00 00 00 80 80 00 80 00 00 00 80 00 80 00 80 80 00 00 c0 c0 c0 00 80 80
80 00 00 00 ff 00 00 ff 00 00 00 ff ff 00 ff 00 00 00 ff 00 ff 00 ff ff 00 00 ff ff ff 00 00 00
ff ff 88 88 99 99 cc cc bb bb ff ff 00 00 00 00 ff ff 88 88 99 99 cc cc bb bb ff ff 00 00 00 00
ff ff 88 88 99 99 cc cc bb bb ff ff 00 00 00 00 ff ff 88 88 99 99 cc cc bb bb ff ff 00 00 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 88 88
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 88 88
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 88 88
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 88 88 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00
11 11 22 22 33 33 44 44 55 55 66 66 77 77 00 00 11 11 22 22 33 33 44 44 55 55 66 66 77 77 ff ff
ff 00 ff ff ff 00 ff ff ff 00 ff ff ff 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
```

</details>
<details><summary>P6, what SavePicture wrote for it, 766 bytes</summary>

```
00 00 01 00 01 00 20 20 10 00 00 00 00 00 e8 02 00 00 16 00 00 00 28 00 00 00 20 00 00 00 40 00
00 00 01 00 04 00 00 00 00 00 80 02 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 80 00 00 80 00 00 00 80 80 00 80 00 00 00 80 00 80 00 80 80 00 00 80 80 80 00 c0 c0
c0 00 00 00 ff 00 00 ff 00 00 00 ff ff 00 ff 00 00 00 ff 00 ff 00 ff ff 00 00 ff ff ff 00 00 00
ff ff 77 77 99 99 cc cc bb bb ff ff 00 00 00 00 ff ff 77 77 99 99 cc cc bb bb ff ff 00 00 00 00
ff ff 77 77 99 99 cc cc bb bb ff ff 00 00 00 00 ff ff 77 77 99 99 cc cc bb bb ff ff 00 00 00 00
11 11 22 22 33 33 44 44 55 55 66 66 88 88 00 00 11 11 22 22 33 33 44 44 55 55 66 66 88 88 00 00
11 11 22 22 33 33 44 44 55 55 66 66 88 88 00 00 11 11 22 22 33 33 44 44 55 55 66 66 88 88 77 77
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 77 77 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 77 77
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 77 77 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 00 00
11 11 22 22 33 33 44 44 55 55 66 66 88 88 00 00 11 11 22 22 33 33 44 44 55 55 66 66 88 88 00 00
11 11 22 22 33 33 44 44 55 55 66 66 88 88 00 00 11 11 22 22 33 33 44 44 55 55 66 66 88 88 77 77
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 77 77 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 77 77
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 77 77 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 00 00
11 11 22 22 33 33 44 44 55 55 66 66 88 88 00 00 11 11 22 22 33 33 44 44 55 55 66 66 88 88 00 00
11 11 22 22 33 33 44 44 55 55 66 66 88 88 00 00 11 11 22 22 33 33 44 44 55 55 66 66 88 88 77 77
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 77 77 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 77 77
99 99 aa aa bb bb cc cc dd dd ee ee ff ff 77 77 99 99 aa aa bb bb cc cc dd dd ee ee ff ff 00 00
11 11 22 22 33 33 44 44 55 55 66 66 88 88 00 00 11 11 22 22 33 33 44 44 55 55 66 66 88 88 00 00
11 11 22 22 33 33 44 44 55 55 66 66 88 88 00 00 11 11 22 22 33 33 44 44 55 55 66 66 88 88 ff ff
ff 00 ff ff ff 00 ff ff ff 00 ff ff ff 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
```

</details>

### A cursor file cut short

| Row | File | `LoadPicture` |
|---|---|---|
| X1 | C1INV.CUR with the last 64 bytes (half its AND mask) removed | error 50003, "Unexpected error" |
| X2 | C1INV.CUR with only the first 64 of its 128 XOR bitmap bytes | error 50003, "Unexpected error" |

Windows' `LoadImage` refused both on the host.

### Not measured

- The hotspot, and a display at other than 96 dpi.
- A cursor picture drawn in an Image control, as a form's Picture or Icon, or as a DragIcon or MouseIcon.
- A cursor file whose image is PNG-compressed, an animated cursor, and images other than 32 by 32.
- How VB6 measures "nearest white" between colours far from white.
- A cursor in a saved `.frx` picture record.
