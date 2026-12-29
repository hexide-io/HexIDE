## `New StdPicture`, an ImageList's `ExtractIcon`, and the file of a saved icon (2026-12-28, #7121, #1081, #992, `/make`, native and p-code, SP6)

**The question.** What a picture made with `New` is and what takes it, what `ListImage.ExtractIcon` gives and leaves behind, and what `SavePicture` writes for an icon.

**The probe.** 153 statements, 29 and 8 more, each in a procedure of its own on a new form with an ImageList from MSCOMCTL.OCX. `icon` is one of 32 by 32 in two colours, `bitmap` one of 16 by 16. Native and p-code gave the same.

### `New StdPicture`

It compiles as `Dim p As New StdPicture`, `Set p = New StdPicture`, `New stdole.StdPicture`, in an array, a Type's field, a `With` and as an argument, and into a variable `As StdPicture`, `Picture`, `IPictureDisp`, `Object` or Variant. `New Picture` and `New IPictureDisp` are "Invalid use of New keyword". `CreateObject("StdPicture")` gives one, too.

**It's a picture with nothing in it, and not what `LoadPicture()` gives:**

| | `New StdPicture` | `LoadPicture()` |
|---|---|---|
| `Type` | **-1** | 0 |

| | |
|---|---|
| `Handle`, `Width`, `Height` | 0 |
| `hPal` | error -2147467259, "Method '~' of object '~' failed" |
| `TypeName` | `Picture` |
| `p Is Nothing` | False |
| `p = 0`, `p & ""`, `VarType(p)`, `IsNumeric(p)` | True, `0`, 3, True: its default member is the Handle |
| `TypeOf p Is StdPicture`, `IPicture`, `IPictureDisp` | True |
| `p.Type = 1`, `p.Handle = 1` | error 438 |

| What takes it | |
|---|---|
| the `Picture` of a form, a PictureBox, an Image, a CommandButton | taken, and reads `Type` 0 afterwards. With `Set` and without |
| `Icon`, `MouseIcon` | error 380 |
| `ListImages.Add`, a Panel's `Picture`, `PaintPicture` | error 481 |
| `SavePicture` | no error, a file of 0 bytes |

`Dim p As StdPicture` alone is Nothing, and each of its members error 91.

### `ExtractIcon`

| | |
|---|---|
| `Type` | 3, from an icon and from a bitmap |
| `Width`, `Height` | the ImageList's size: 847 with 32 pixels, 635 with 24, 423 with 16 |
| `Handle` | not 0. `h = ListImages(1).ExtractIcon` gives it as well |
| `hPal` | error -2147467259 |
| Two calls | two different icons with two handles |
| Used as `Icon`, `MouseIcon`, `DragIcon`, `Screen.MouseIcon`, `Picture`, a Panel's `Picture`, in `PaintPicture`, in another ImageList | taken, with `Set` and without |
| `ExtractIcon(1)`, late-bound | error 450 |
| `Set l.ExtractIcon = p` | error 438 |
| On a ListImage that was removed | error 35605. An icon taken before stays good after `Clear` |

- **It changes the ListImage. Its `Picture` is the new icon from then on:** a bitmap's `Type` was 1 and is 3. `x Is ListImages(1).Picture` is True for the last icon made and False for an earlier one, and a picture held from before is no longer the ListImage's. Without `ExtractIcon`, `ListImages(1).Picture` is the very picture that was given to `Add`. `Overlay` changes nothing.
- A ListView over the ImageList keeps its picture numbers.
- **The ImageList's `MaskColor` becomes transparent,** with `UseMaskColor` True, also when it's set after `Add`. With False every pixel is drawn. Drawn on a form, the icon keeps colours that aren't among the 16.

### The file `SavePicture` writes for an icon

**Always 16 colours, 4 bits a pixel, with the standard palette,** whatever the icon had. An orange, `&H4080FF`, became the palette's 3, olive.

| | bytes |
|---|---|
| 32 by 32 | 766 |
| 24 by 24 | 606 |
| 16 by 16 | 446 |

**The smaller ones are written wrongly.** The mask of a 16 by 16 icon is 128 bytes further back than the header says, and there are zeros between the pixels and it. In a 24 by 24 one there are 96 bytes too many. A program that reads the file finds no transparent pixels. With 32 by 32 everything is in its place. That's a fault, not a design, and a file with the mask where it belongs is 318 and 510 bytes.
