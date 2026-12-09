## LoadPicture of a metafile: its Type, its size, where it goes and what SavePicture writes (2026-12-09, #6526, `/make`, native and p-code, SP6)

**The question.** [LoadPicture of a cursor file](loadpicture-of-a-cursor-file-and-the-rest-of-a-forms-mouseicon.md)
measured that VB6 loads VB6's sample `2DARROW1.WMF` as a Type 2 picture, 14661 by 8573. It couldn't say how that size
follows from the file. This page asks:
- How does a metafile's size follow from its header?
- Which metafiles load?
- Where can a metafile picture be assigned?
- What does `SavePicture` write for one?

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code. Each EXE ran on the guest's console, at 15 twips per pixel.
  **Native and p-code logged the same lines.**
- **Every metafile that ships with VB6:** `LoadPicture` of each of the 86 files under `Common\Graphics\Metafile`
  (30 in `Arrows`, 56 in `Business`). Their placeable headers were read in the guest. All are placeable, with inch 575
  or 576.
- **Files generated for the probe from the spec below.** GDI+ read every one on the host.
  - **Placeable WMFs.** A placeable header with the bounding box and inch given. Then a standard header and these
    records: `SetWindowOrg` and `SetWindowExt` matching the box, a solid red brush, a null pen, a `Rectangle` over the
    box, and EOF.
  - **N1 and N2:** the same metafile with no placeable header, of type 1 (memory) and 2 (disk).
  - **EMFs.** An 88-byte `EMR_HEADER` with `rclBounds` 0, 0, 80, 40, a reference device of 1024 by 768 pixels and 320
    by 240 mm, and the `rclFrame` given. Then a solid red brush, the stock null pen, `Rectangle` 0, 0, 81, 41, and EOF.
    Only the frame varies.
  - **E0:** a metafile GDI+ recorded itself on the host, `EmfOnly`, a red rectangle 100 by 50 pixels. It's the control.

### What happened

**Every one of the 86 sample files loaded, as Type 2, Handle not 0.** `2DARROW1.WMF` gave 14661 by 8573 again.

**A placeable WMF's size.** The bounding box's width and height go to whole twips first, then to HIMETRIC:

```
twips    = extent * 1440 \ inch                (truncated; an inch of 0 counts as 1440)
HIMETRIC = twips * 2540 / 1440, rounded, a half away from zero
```

**This fits all 190 widths and heights:** the 86 sample files' and the 9 generated files' that loaded.

| Row | Bounding box | Inch | VB6 | Straight `extent * 2540 / inch` |
|---|---|---|---|---|
| W1 | 0, 0, 1000, 500 | 1000 | 2540 by 1270 | 2540 by 1270 |
| W2 | 0, 0, 1440, 720 | 1440 | 2540 by 1270 | 2540 by 1270 |
| W3 | 0, 0, 100, 33 | 96 | 2646 by 873 | 2645.8 by 873.1 |
| W4 | 50, 20, 150, 53 | 96 | 2646 by 873: the offset doesn't count | the same |
| W5 | 0, 0, 1001, 3 | 1000 | **2542 by 7** | 2542.5 by 7.6 |
| W6 | 0, 0, 7, 7 | 3 | 5927 by 5927 | 5926.7 |
| W9 | 0, 0, 100, 50 | **0** | 176 by 88, as for inch 1440 | none |
| W10 | W1 with a wrong checksum | 1000 | 2540 by 1270: the checksum isn't checked | |
| `2DARROW1.WMF` | 40, 20, 3365, 1964 | 576 | **14661** by 8573 | **14662.7** by 8572.5 |

- **The obvious guess, and what it met.** `extent * 2540 / inch`, rounded, gives 14663 for `2DARROW1.WMF` and 2543 for
  W5. Truncated, it gives 2645 for W3 and 5926 for W6. Going through whole twips gives all four. 2DARROW1's 8572.5
  rounds up to 8573.
- **These didn't load:**

| Row | File | `LoadPicture` |
|---|---|---|
| W7 | bounding box 0, 0, 1, 3, inch 5080: 0 twips each way | error 481, "Invalid picture" |
| W8 | bounding box 100, 50, 0, 0: right less than left, bottom less than top | error 481 |
| N1 | no placeable header, type 1 | error 481 |
| N2 | no placeable header, type 2 | error 481 |

**An EMF is Type 4, Handle not 0, and its size is `rclFrame`'s, right minus left and bottom minus top.**

| Row | `rclFrame` | Width by Height |
|---|---|---|
| E1 | 0, 0, 2540, 1270 | 2540 by 1270 |
| E2 | 100, 200, 2640, 1470 | 2540 by 1270 |
| E3 | 0, 0, 1000, 333 | 1000 by 333 |
| E4 | 0, 0, 2539, 1269 | 2539 by 1269: no inclusive +1 |
| E5 | 0, 0, 0, 0 | 0 by 0, and it loads |
| E6 | 2540, 1270, 0, 0 | -2540 by -1270, and it loads |
| E0 (GDI+) | 0, 0, 2390, 1184 | 2390 by 1184 |

Every generated EMF has the same bounds and reference device, so the size follows the frame alone. E5 shows the bounds
aren't used in place of an empty frame.

### Where a metafile picture goes

A WMF (W1) and an EMF (E1) were each assigned over an icon picture.

| Property | WMF | EMF |
|---|---|---|
| A PictureBox's `Picture` | no error, holds it | no error, holds it |
| An Image's `Picture` | no error, holds it | no error, holds it |
| A form's `Picture` | no error, holds it | no error, holds it |
| A PictureBox's `DragIcon` | 380, keeps the icon | 380, keeps the icon |
| A form's `Icon` | 380, keeps the icon | 380, keeps the icon |
| A form's `MouseIcon` | 380, keeps the icon, MousePointer 0 | 380, keeps the icon, MousePointer 0 |

### SavePicture

| Row | Picture | `SavePicture` wrote |
|---|---|---|
| P4 | W1.WMF, 126 bytes | 126 bytes. Only the placeable header changed: bounding box 0, 0, 1440, 720, inch 1440, and the checksum to match. The records are the same bytes. |
| P5 | E1.EMF, 180 bytes | the same 180 bytes |
| P7 | `2DARROW1.WMF`, 1750 bytes | 1738 bytes, not the same. Only the lengths were compared. |

So a saved WMF's header carries its size in twips, the intermediate the size rule uses.

**The bytes**, so a test can pin them. VB6's output was the same from native code and p-code.

<details><summary>W1.WMF, the input, 126 bytes</summary>

```
d7 cd c6 9a 00 00 00 00 00 00 e8 03 f4 01 e8 03 00 00 00 00 e5 56 01 00 09 00 00 03 34 00 00 00
02 00 08 00 00 00 00 00 05 00 00 00 0b 02 00 00 00 00 05 00 00 00 0c 02 f4 01 e8 03 07 00 00 00
fc 02 00 00 ff 00 00 00 00 00 08 00 00 00 fa 02 05 00 00 00 00 00 00 00 00 00 04 00 00 00 2d 01
00 00 04 00 00 00 2d 01 01 00 07 00 00 00 1b 04 f4 01 e8 03 00 00 00 00 03 00 00 00 00 00
```

</details>
<details><summary>P4, what SavePicture wrote for it, 126 bytes</summary>

```
d7 cd c6 9a 00 00 00 00 00 00 a0 05 d0 02 a0 05 00 00 00 00 c1 55 01 00 09 00 00 03 34 00 00 00
02 00 08 00 00 00 00 00 05 00 00 00 0b 02 00 00 00 00 05 00 00 00 0c 02 f4 01 e8 03 07 00 00 00
fc 02 00 00 ff 00 00 00 00 00 08 00 00 00 fa 02 05 00 00 00 00 00 00 00 00 00 04 00 00 00 2d 01
00 00 04 00 00 00 2d 01 01 00 07 00 00 00 1b 04 f4 01 e8 03 00 00 00 00 03 00 00 00 00 00
```

</details>
<details><summary>E1.EMF, the input, which SavePicture wrote back unchanged, 180 bytes</summary>

```
01 00 00 00 58 00 00 00 00 00 00 00 00 00 00 00 50 00 00 00 28 00 00 00 00 00 00 00 00 00 00 00
ec 09 00 00 f6 04 00 00 20 45 4d 46 00 00 01 00 b4 00 00 00 06 00 00 00 02 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 04 00 00 00 03 00 00 40 01 00 00 f0 00 00 00 27 00 00 00 18 00 00 00
01 00 00 00 00 00 00 00 ff 00 00 00 00 00 00 00 25 00 00 00 0c 00 00 00 01 00 00 00 25 00 00 00
0c 00 00 00 08 00 00 80 2b 00 00 00 18 00 00 00 00 00 00 00 00 00 00 00 51 00 00 00 29 00 00 00
0e 00 00 00 14 00 00 00 00 00 00 00 10 00 00 00 14 00 00 00
```

</details>

### What a metafile picture draws: measured, not explained

Each picture was given to the `Picture` of a borderless 200-by-200-pixel AutoRedraw PictureBox, white, ScaleMode
pixels. The pixels that weren't white were counted, and every one was the file's red.

| Row | Picture size (HIMETRIC) | Red pixels |
|---|---|---|
| W1, W2, W3, W4, W6, W10 | 2540 by 1270 to 5927 by 5927 | x 0 to 198, y 0 to 198 |
| W5 | 2542 by 7 | x 0 to 198, y 0 to 169 |
| W9 | 176 by 88 | x 0 to 198, y 0 to 196 |
| E1, E3, E4 | 2540 by 1270, 1000 by 333, 2539 by 1269 | x 0 to 199, y 0 to 199 |
| E2 | 2540 by 1270 | x 0 to 191, y 0 to 170 |
| E5, E6 | 0 by 0, -2540 by -1270 | none |
| E0 | 2390 by 1184 | x 0 to 134, y 0 to 136 |

**These don't follow the picture's size:** 2540 HIMETRIC is 96 pixels at this resolution. Neither do they follow the
records in device units. No rule here would be defended. Drawing needs its own measurements: a metafile whose records
set a mapping mode, against known pixel grids.

### Not measured

- How a metafile draws, as above, and in an Image, on a form, or with `PaintPicture`.
- A metafile with one dimension 0 twips and the other not.
- An EMF with an `EMR_HEADER` longer than 88 bytes, or a description string.
- What changed in `2DARROW1.WMF`'s 12 bytes.
- A metafile in a saved `.frx` picture record.
