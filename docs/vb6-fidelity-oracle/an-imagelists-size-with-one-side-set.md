## An ImageList's size when only one side is set, or a picture is another size (2026-12-26, `/make`, native and p-code, SP6)

**The question.** An empty ImageList takes its `ImageWidth` and `ImageHeight` from the first picture added. What if one of them has been set, or both, and the picture is another size? Which image of an icon does it take then, and what's drawn?

**The probe.** 70 lists: ten settings, each with an icon of 16, 32 and 48 pixels, of 16 and 48, of 24 and 32, of one size only, and a 20 x 20 bitmap, from `LoadPicture`. Each image is one solid colour. What was drawn was read from the screen, for `Draw` on a PictureBox, a ListView's `Icons` and `SmallIcons`, and a Toolbar. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest's console, unelevated, 96 dpi, on 2026-12-26 (hexide-vb6). The two builds gave the same.

**A size that's set stays, and one left at 0 is taken from the picture:**

| Set before the first `Add` | The icon with 16, 32, 48 | The icon with 16, 48 | The 20 x 20 bitmap |
|---|---|---|---|
| nothing | 32 x 32 | 16 x 16 | 20 x 20 |
| `ImageWidth = 16` | **16 x 32** | 16 x 16 | **16 x 20** |
| `ImageHeight = 16` | **32 x 16** | 16 x 16 | **20 x 16** |
| `ImageWidth = 32` | 32 x 32 | **32 x 16** | 32 x 20 |
| `ImageHeight = 48` | 32 x 48 | 16 x 48 | 20 x 48 |
| both: 16 x 16, 24 x 24, 32 x 32, 48 x 48, 16 x 32 | as set | as set | as set |

- **Which image is taken doesn't depend on the list's size.** It's the first 32 x 32 one, or the first of all when there's none, as in [which image `ListImages.Add` takes](a-forms-window-icon-no-icon-line.md). (discriminating: the 16, 32, 48 icon in a 16 x 16 list gives the 32's colour)
- **`ListImages(1).Picture` keeps its own size,** 32 x 32 in a 16 x 16 list. Its `Type` is 3 for an icon and 1 for the bitmap.
- **What's drawn is that picture stretched to the list's size,** up or down, by all four.
- **A Toolbar's button** is 7 pixels wider and 6 higher than the list's size, with no caption.

**Not measured:** a second picture of another size; sizes saved in the form file; a masked or a 32-bit icon.
