## A PictureBox's and an Image's Picture and DragIcon, and a form's Picture (2026-12-08, #6531, #6562, `/make`, native and p-code, SP6)

**The question.** When a program sets a PictureBox's or an Image's Picture or DragIcon, or a form's Picture, does the
property keep the picture object it was given? Which kinds of picture does each take? #6531 found HexIDE keeping
neither, and reading a DragIcon back as 91. A second project answers #6562: does a placed UserControl's extender have
MousePointer, KeyPreview or RightToLeft?

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code. Each EXE ran on the guest's console.
  **Native and p-code logged the same lines.**
- **The pictures,** each from `LoadPicture`:

  | Name | File | Bytes | The picture |
  |---|---|---:|---|
  | bmp | `BALLOON.BMP`, VB6's sample | 382 | Type 1, 635 by 582 HiMetric |
  | ico | `ARW01UP.ICO`, VB6's sample | 1078 | Type 3, 847 by 847 |
  | cur1 | `4WAY04.CUR`, VB6's sample, one 32-by-32 image at 1 bit | 326 | Type 3, 847 by 847 |
  | jpg | `RED16.JPG`, 16 by 16, made on the guest with .NET's `System.Drawing` | 633 | Type 1, 423 by 423 |
  | empty | `LoadPicture()` | | Type 0, 0 by 0, Handle 0 |

- **Form1** holds a PictureBox `Picture1` and an Image `Image1`. `Sub Main` loads it without showing it and runs the rows in
  it, under `On Error Resume Next`.
- **Each row** runs `Set X = p` and logs `Err.Number`. It then reads `X` back: its `TypeName`, `Type`, `Width`,
  `Height` and whether its `Handle` is 0, then `X Is p`, and `X Is X`, which reads the property twice. The rows run in
  the order of the table below, the five pictures for each property in turn. So a refused row reads whatever the row
  before it left.

**What happened: before any Set.** `Picture1.DragIcon`, `Image1.DragIcon` and the form's `Picture` each read as a
Picture of Type 0, 0 by 0, Handle 0, with no error.

**What happened: each Set.** Every read had `Err.Number` 0, and every `X Is X` was True.

| Property | bmp | ico | cur1 | jpg | empty |
|---|---|---|---|---|---|
| `Picture1.Picture` | taken, `Is p` True | taken, `Is p` True | taken, `Is p` True | taken, `Is p` True | taken, `Is p` True |
| `Image1.Picture` | taken, `Is p` True | taken | taken | taken | taken |
| `Picture1.DragIcon` | **380**: still the empty picture | taken, `Is p` True | taken, `Is p` True | **380**: still cur1's, Type 3 | taken, `Is p` True |
| `Image1.DragIcon` | **380**: still the empty picture | taken | taken | **380**: still cur1's | taken |
| the form's `Picture` (`Set Me.Picture`) | taken, `Is p` True | taken | taken | taken | taken |

"Taken" means no error: the property read back with `p`'s Type, Width and Height, and `Is p` True.

**What the rows show:**
- **Each of these properties keeps the object it's given,** and gives the same object on every read.
- **A Picture takes all five kinds:** a PictureBox's, an Image's and a form's alike.
- **A DragIcon takes an icon, a 1-bit cursor or an empty picture, and refuses a bitmap or a JPEG with 380,** keeping
  what it had. That's what a form's MouseIcon does with the same kinds (#6401's and #6489's pages).
- **An untouched DragIcon, and an untouched form Picture, read as an empty picture,** not as Nothing and not as an error.

### A placed UserControl's extender: MousePointer, KeyPreview and RightToLeft

A second project places `Dial`, a UserControl with no code and no properties of its own, on a form as `uc1`. The form
holds `uc1` in `o As Object`. It reads each name with `CallByName(o, name, VbGet)` and again as `o.Name`, logging
`Err.Number`. Each name was then read early-bound, `w = uc1.Name`, in a project of its own, since a member VB6 lacks
fails the build.

| Name | Through `Object` | Early-bound |
|---|---|---|
| `MousePointer` | 438, "Object doesn't support this property or method" | **`/make` fails:** "Compile Error in File 'Form1.frm', Line 5 : Method or data member not found" |
| `KeyPreview` | 438 | the same compile error |
| `RightToLeft` | 438 | the same compile error |
| `Tag`, a control | no error, "" | |
| `Visible`, a control | no error, True | |

**The extender has none of the three.** A program reaches them only through the control's own members, when it declares
them.

**Not measured:**
- a Let without Set on any of these properties;
- a DragIcon drawn during a drag, and what a form draws for a Picture of each kind;
- a DragIcon or Picture set to a control, a class instance or a Variant;
- a GIF or a metafile picture;
- `Image1.Stretch`.

**HexIDE, on main at `6f34358b6` (2026-12-08):**
- **Picture:** `Picture1.Picture` and `Image1.Picture` take an icon picture, but `Is p` reads False (#6531).
- **DragIcon:** after a Set, `Picture1.DragIcon` reads back as 91.
- **The form's Picture:** `Set` on it is refused as not implemented.
- **The three names:** on a placed UserControl with none of its own, `uc1.MousePointer` reads 0, and `uc1.KeyPreview` and `uc1.RightToLeft` read False (#6562).
