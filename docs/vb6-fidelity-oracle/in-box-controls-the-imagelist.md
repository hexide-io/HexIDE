## In-box controls: the ImageList (2026-10-26, #1083)

**Why the ImageList.** The ListView, TreeView, Toolbar, TabStrip and ImageCombo all draw their icons from one. It lives
in MSCOMCTL.OCX with the ProgressBar, so its library record, its `Object=` line and the run of lines VB6 writes are
those of [In-box controls: the ProgressBar](in-box-controls-the-progressbar.md). This entry covers what is its own.

**The probes.** VB6 SP6 (6.00.9782), with MSCOMCTL.OCX 6.01.9782 registered in the oracle VM, its design-time licence
included.
- **Run time:** a Sub Main loads a form holding two ImageLists and an AutoRedraw PictureBox. It drives the ImageList
  late-bound under `On Error Resume Next`, logging each value with its `TypeName`, or the error number and its text.
  Pictures came from `LoadPicture` of four files made for the probe: 16×16 red and blue bitmaps, the red one with a
  4×4 magenta corner, a 32×32 green bitmap and a 16×16 icon. They are kept in `corpus/inbox-controls/input/imagelist/pictures`.
  It was built with `/make` as native code and as p-code in session 0. Both builds logged the same lines.
- **The designer:** the IDE on the console through the agent. Each MSCOMCTL tool was double-clicked onto an empty
  6000×4500 form, and the form saved.
- **The property pages:** the ImageList's (Custom) row opened its Property Pages. Pictures were inserted through
  its Insert Picture button and the file dialog, with a Key and a Tag typed for each, then OK, then Ctrl+S. VB6's saves
  are in `corpus/inbox-controls/saved/imagelist`. Each saved form was then built and run, and its images listed.

### The control

- **No events.** Its event interface, `ImageListEvents`, declares none.
- **Its members,** from the type library:
  - `ImageWidth`, `ImageHeight` (Integer);
  - `MaskColor`, `BackColor` (OLE_COLOR);
  - `UseMaskColor` (Boolean);
  - `ListImages`;
  - `hImageList` (a handle);
  - the method `Overlay(Key1, Key2)`.

  `ListImages` has `Count`, `Item(Index)`, `Add([Index], [Key], [Picture])`, `Remove(Index)` and `Clear`. A
  `ListImage` has `Index`, `Key`, `Tag`, `Picture`, `Draw(hDC, [x], [y], [Style])` and `ExtractIcon`.
- **`TypeName`:**
  - `ImageList1` is `ImageList`, and `TypeOf ImageList1 Is MSComctlLib.ImageList` is True.
  - `ImageList1.ListImages` is **`IImages`**, and what `Add` returns is **`IImage`**: the interfaces' names, not
    ListImages and ListImage.
- **The extender** is an invisible-at-run-time control's, as for a UserControl with InvisibleAtRuntime ([A
  UserControl's own properties at run time](a-usercontrols-own-properties-at-run-time.md)):
  - Name, Tag, Parent and Object;
  - Index, which is 343;
  - Left and Top, which are 393;
  - Visible, Width, Height, Container, Enabled, TabIndex and hWnd, each 438.

### Defaults

| Read | Logged |
|---|---|
| ImageWidth, ImageHeight | `0`, `0`, Integers |
| MaskColor | `&HC0C0C0`, a Long |
| BackColor | `&H80000005`, a Long: the window colour |
| UseMaskColor | `True` |
| hImageList | `0`, while the list is empty |
| ListImages.Count | `0`, an Integer |

### ListImages

Each row follows the ones above it on the same list.

| Call | Logged |
|---|---|
| `Add(, "r", red)` | returns Index 1, Key `r`. **ImageWidth and ImageHeight become 16**, the first picture's size. hImageList is nonzero |
| `Add(, "r", blue)`, a key already used | **35602**, "Key is not unique in collection" |
| `Add(, "", blue)` | no error; Key empty |
| `Add(, "5", blue)`, `Add(, 7, blue)` | **35603**, "Invalid key": a key that reads as a number is refused |
| `Add(, "7x", blue)` | no error |
| `Add(1, "first", blue)` | no error; it goes in at 1 and the rest move up |
| `Add(99, …)`, `Add(0, …)` | **35600**, "Index out of bounds" |
| `Add(Count + 1, …)` | no error; at the end |
| `Add(, "big", green32)`, a 32×32 picture in a 16×16 list | no error |
| `Add(, "ico", icon)` | no error |
| `Add(, "nopic")`, no picture | **35607**, "Required argument is missing" |
| `Add(, , Nothing)` | **481**, "Invalid picture" |
| `Add(, , "abc")` | **13** |
| `Add(, , blue)`, no key | no error; Key empty |

| Lookup | Logged |
|---|---|
| `ListImages(1)`, `(2)` | Index 1 and 2 |
| `ListImages("r")`, `ListImages.Item("r")`, `ListImages!r` | Index 2 |
| `ListImages("5")`, `("missing")`, `("1")`, `(Empty)` | **35601**, "Element not found". A String is always a key |
| `ListImages("")`, `(Null)` | **35603**, "Invalid key" |
| `ListImages(0)`, `(-1)`, `(99)`, `(True)` | **35600**, "Index out of bounds". True is -1 |
| `ListImages(1.5)`, `(2.5)` | Index 2: each rounds half to even |
| `v = ListImages(1)`, with no Set | **438**: a ListImage has no default member |

| Remove and Clear | Logged |
|---|---|
| `Remove "first"`, then `Remove 1` | no error; the rest move down |
| `Remove 99`, `Remove 0` | 35600 |
| `Remove "missing"` | 35601 |
| `Clear` | Count 0, and **ImageWidth and ImageHeight go back to 0**, hImageList to 0 |

`For Each li In ImageList1.ListImages` walks them in Index order.

### A ListImage

| Call | Logged |
|---|---|
| `Picture` | a `Picture`, Type 1 for a bitmap and 3 for an icon, 423×423 HIMETRIC for 16 px. The 32×32 one stays 847×847 |
| `Key = "first"`, another's key | 35602 |
| `Key = "r2"`, then `Key = ""` | no error, each |
| `Index = 1` | **383**, "Property is read-only" |
| `Tag = 42` | no error; `42`, an Integer |
| `Set Tag = ImageList1`, its own ImageList | **35700**, "Circular object referencing is not allowed" |
| `Set Tag = Picture1` | no error; a PictureBox |
| `Set Picture = …`, `= Nothing` | 383: a ListImage's picture can't be replaced |
| `ExtractIcon`, of a bitmap | a Picture, Type 3, 423×423 |
| `Overlay("r", "first")` | a Picture, Type 1, 423×423. `Overlay(1, 99)` is 35600 |

### The ImageList's properties, with images in it

| Assignment | Logged |
|---|---|
| `ImageWidth = 32` | **35611**, "Property is read-only if image list contains images" |
| `ImageHeight = 16`, its own value | no error |
| `MaskColor = &HFF00FF`, `UseMaskColor = False`, `BackColor = vbRed` | no error, each |
| `ListImages.Count = 3`, `Set ListImages = …`, `hImageList = 0` | 383 |
| `ImageWidth = 32`, `= 0` once empty | no error |
| `ImageWidth = -1` | 380 |
| `ImageWidth = 40000` | 6, Overflow: an Integer |

### Drawing

`ListImage.Draw hDC, x, y, Style` drew into an AutoRedraw PictureBox, whose pixels were read back with `Point`:
- **x and y are twips,** whatever the target's ScaleMode. `Draw hDC, 150, 150` put the image's corner at pixel 10, 10
  on a twips PictureBox, and on a pixels one too. Both default to 0.
- **The image is drawn at the list's size.** A 16×16 picture in a 32×32 list filled pixels 0 to 31. A 32×32 one in a
  16×16 list filled 0 to 15.
- **Style 0, normal, draws the masked pixels in the ImageList's BackColor.** It's the window colour by default, and
  blue once BackColor was blue.
- **Style 1, transparent, leaves them showing what was there.**
- **Styles 2 and 3, selected and focus, cover the image in a checkerboard of the highlight colour,** `&HD77800` here.
  Every pixel whose x + y is even is the highlight, and the others are the image.
- **Re-run on the console** (2026-11-18, #4768), the IDE, p-code and native agreeing, beside session 0. Style 0
  drew a masked pixel in the window colour, `&HFFFFFF`, and Style 2's even pixels were `&HD77800`, as above, in both
  sessions. That image's left half was masked, and there Style 2 left an even pixel and an odd one both at the
  window colour: **the checkerboard covers only the image's unmasked pixels.** Style 3 wasn't drawn.
- **The mask follows MaskColor and UseMaskColor as they are when the image is drawn,** for every image, whenever it was
  added:
  - With MaskColor magenta and UseMaskColor True, the magenta corner was masked.
  - Setting MaskColor to grey, with no new Add, unmasked it.
  - An image added while UseMaskColor was False was masked once it was True again.

### Where Draw draws: the hDC (2026-11-19, #4849)

**The probe.** A 16×16 image, its left half masked, drawn into a PictureBox whose BackColor is yellow; each object's
`hDC` read before and after each change. vb6.exe SP6 on the Win10 guest: the console, native and p-code, the IDE with
`/runexit`, and session 0, all agreeing on every row below.

**`hDC` values.** A program reads one as a `Long`, and can rely only on these:

| Read | Result |
|---|---|
| a form loaded and never shown | nonzero, the same on a second read |
| that form after `Show`, read twice, then after `Hide` and `Show` again | the same value throughout |
| a PictureBox on the form | its own value, not the form's; the same on a second read |
| `AutoRedraw = True`, on the PictureBox or the form | a **new** value, stable across reads |
| then `Cls`, or a resize, with `AutoRedraw` still True | a **new** value each time |
| `AutoRedraw = False` again | **the first value** back |

**Draw into a handle:**

| Statement | Result |
|---|---|
| `Draw 0, 0, 0, 0`; `Draw 12345, 0, 0, 0` | no error, and nothing to be seen |
| `Draw h, 0, 0, 0`, `h` read before a `Cls` (`AutoRedraw` True) | no error; nothing drawn, and `Point` reads the background |
| `Draw P.hDC, 0, 0, 0` with `AutoRedraw` False | no error; drawn on the window, where the console's `Point` reads red. Session 0's reads -1 |
| Style 2 at x 15 twips, 1 pixel | pixel 1 highlight, 2 red, 3 highlight: **the checkerboard counts from the image's corner**, not the target's |
| Style 3 at 0 | the same checkerboard as Style 2 |

- **A stale handle is not an error.** VB6 doesn't check the value it is given: the GDI call fails and nothing is drawn.
  That is reasoned from these rows, not checked against GDI.
- **HexIDE:** #4849 gives a form and a PictureBox an `hDC` from a table of its own, with these identity rules, and draws
  into the surface the handle names.

### Double-clicked onto a form

```
   Begin MSComctlLib.ImageList ImageList1 
      Left            =   2715
      Top             =   1965
      _ExtentX        =   1005
      _ExtentY        =   1005
      BackColor       =   -2147483643
      MaskColor       =   12632256
      _Version        =   393216
   End
```

- **It is 38×38 pixels**, which the toolbar showed as `570 x 570`, with extents of 1005.
- **It is centred by its own size, in pixels, and not put on the grid.** The 6000×4500 form is 400×300 pixels, and
  (400 − 38) / 2 is 181, which is 2715 twips. (300 − 38) / 2 is 131, which is 1965.
- **ImageWidth, ImageHeight and UseMaskColor are not written at their defaults.** BackColor and MaskColor are written
  even at theirs.
- **The other MSCOMCTL controls,** double-clicked onto the same form, were centred the same way, by sizes of their own
  in pixels and off the grid. A TabStrip, ListView, TreeView or ProgressBar is 100×50 pixels, at Left 2250 and Top 1875.
  The aligned Toolbar went to Top 0, but the Align Bottom StatusBar stayed at Top 2055, mid-form, in the designer. VB6's
  save of all nine is `corpus/inbox-controls/pending/defaults`. In it the ImageCombo is named `s`, because one of the
  rig's keystrokes landed in its (Name) row, so don't read that name as VB6's.

### What the designer draws (2026-10-27, #2266)

**The probe.** The ImageList block VB6 wrote in `corpus/inbox-controls/pending/defaults`, moved to Left 600 and Top 600,
and a Timer at 1800, 600, beside it.
- **The software:** VB6's IDE, SP6 (6.00.9782), on Windows 10 at 96 dpi, without visual styles, under the default
  system colours.
- **The method:** the form was opened in the designer, deselected and screenshotted. Each box's pixels were then read
  one by one.

**The ImageList is a 38 × 38 box with a two-pixel raised edge.** It is not etched, and it differs from the Timer's edge:

| Pixels | Colour | The system colour it is |
|---|---|---|
| the outer top row and left column | 227, 227, 227 | 3D light |
| the inner top row and left column | 255, 255, 255 | 3D highlight |
| the inner bottom row and right column | 160, 160, 160 | 3D shadow |
| the outer bottom row and right column | 105, 105, 105 | 3D dark shadow |
| the inside | 240, 240, 240 | 3D face, the form's colour |

That is Windows' raised edge, both halves raised. **The picture inside** takes columns 4 to 33 and rows 10 to 33 of
the box's 0 to 37. It is three stacked white cards outlined in black, offset by 4 pixels, the front one bearing an
hourglass in green, navy, silver and grey. It has one teal pixel at column 26, row 32. Its right and bottom edges
land where a 32 × 32 picture drawn at 2, 2, just inside the edge, would end. That fits the picture being such an image
with transparent margins on its left and top, though the image itself wasn't seen.

**The Timer is a 28 × 28 box with a different edge:**
- the outer top row and left column are 3D light, and the outer bottom row and right column 3D dark shadow;
- the inner top row and left column are 3D dark shadow, and the inner bottom row and right column 3D light.

The outer half is raised and the inner half sunken, which is Windows' bump edge. A stopwatch is drawn inside.

<details><summary>The ImageList's 38 × 38 pixels</summary>

`l` 227 grey, `w` white, `s` 160 grey, `d` 105 grey, `.` 240 face, `k` black, `g` green 0,128,0, `n` navy 0,0,128,
`c` silver 192,192,192, `m` grey 128,128,128, `t` teal 0,128,128.

```
llllllllllllllllllllllllllllllllllllld
lwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwwsd
lw..................................sd
lw..................................sd
lw..................................sd
lw..................................sd
lw..................................sd
lw..................................sd
lw..................................sd
lw..................................sd
lw..........kkkkkkkkkkkkkkkkkkkkkk..sd
lw..........kwwwwwwwwwwwwwwwwwwwwk..sd
lw..........kwwwwwwwwwwwwwwwwwwwwk..sd
lw..........kwwwwwwwwwwwwwwwwwwwwk..sd
lw......kkkkkkkkkkkkkkkkkkkkkkwwwk..sd
lw......kwwwwwwwwwwwwwwwwwwwwkwwwk..sd
lw......kwwwwwwwwwwwwwwwwwwwwkwwwk..sd
lw......kwwwwwwwwwwwwwwwwwwwwkwwwk..sd
lw..kkkkkkkkkkkkkkkkkkkkkkwwwkwwwk..sd
lw..kwwwwwwwwwwwwwwwwwwwwkwwwkwwwk..sd
lw..kwwwwgggggggnnnnnwwwwkwwwkwwwk..sd
lw..kwwwwwccccccccccwwwwwkwwwkwwwk..sd
lw..kwwwwwccccccccccwwwwwkwwwkwwwk..sd
lw..kwwwwwwmmmmmmmmwwwwwwkwwwkwwwk..sd
lw..kwwwwwwwwmmmmwwwwwwwwkwwwkwwwk..sd
lw..kwwwwwwwwwccwwwwwwwwwkwwwkkkkk..sd
lw..kwwwwwwwwwccwwwwwwwwwkwwwk......sd
lw..kwwwwwwwwccccwwwwwwwwkwwwk......sd
lw..kwwwwwwccccccccwwwwwwkwwwk......sd
lw..kwwwwwccccmmccccwwwwwkkkkk......sd
lw..kwwwwwcccmmmmcccwwwwwk..........sd
lw..kwwwwgggggggnnnnnwwwwk..........sd
lw..kwwwwwwwwwwwwwwwwwwwwkt.........sd
lw..kkkkkkkkkkkkkkkkkkkkkk..........sd
lw..................................sd
lw..................................sd
lssssssssssssssssssssssssssssssssssssd
dddddddddddddddddddddddddddddddddddddd
```

</details>

**Unmeasured:** the box under a non-default colour scheme or a dark one; the CommonDialog's and the other
no-run-time-appearance controls' boxes.

### The Properties window and the property pages

- **The Properties window lists 12 rows.** Read on the console: (About), (Custom), (Name), BackColor, ImageHeight,
  ImageWidth, Index, Left and MaskColor. The other three weren't captured. By the type library and the extender they
  are Tag, Top and UseMaskColor.
- **The (Custom) row opens Property Pages with three tabs:**
  - **General:** options 16 x 16, 32 x 32, 48 x 48 and Custom, with Height and Width boxes, and a UseMaskColor box.
    A new list showed Custom, with 0 and 0.
  - **Images:** a Current Image group holding Index, Key and Tag, the Images list, Insert Picture..., Remove Picture,
    and an Image Count.
  - **Color:** not opened.
- **The file dialog** Insert Picture opens is captioned "Select picture".
- **A 32×32 picture went into a 24×20 list with no message.**

### The `.frm` and the `.frx`

Three pictures inserted with 16 x 16 chosen: the red bitmap with Key `red` and Tag `t1`, the blue one with Key `blue`
and no Tag, and the icon with Key `ico` and Tag `t3`:

```
   Begin MSComctlLib.ImageList ImageList1 
      Left            =   2715
      Top             =   1965
      _ExtentX        =   1005
      _ExtentY        =   1005
      BackColor       =   -2147483643
      ImageWidth      =   16
      ImageHeight     =   16
      MaskColor       =   12632256
      _Version        =   393216
      BeginProperty Images {2C247F25-8591-11D1-B16A-00C0F0283628} 
         NumListImages   =   3
         BeginProperty ListImage1 {2C247F27-8591-11D1-B16A-00C0F0283628} 
            Picture         =   "Form1.frx":0000
            Key             =   "red"
            Object.Tag             =   "t1"
         EndProperty
         BeginProperty ListImage2 {2C247F27-8591-11D1-B16A-00C0F0283628} 
            Picture         =   "Form1.frx":0352
            Key             =   "blue"
         EndProperty
         BeginProperty ListImage3 {2C247F27-8591-11D1-B16A-00C0F0283628} 
            Picture         =   "Form1.frx":06A4
            Key             =   "ico"
            Object.Tag             =   "t3"
         EndProperty
      EndProperty
   End
```

- **The run is not the ProgressBar's.** After the extents come the control's own properties, then `_Version`, then the
  `Images` group. The ProgressBar writes `_Version` straight after the extents.
- **The own properties come in this order:** BackColor, ImageWidth, ImageHeight, MaskColor, UseMaskColor.
  - A Custom size of 24 by 20 wrote `ImageWidth = 24` and `ImageHeight = 20`.
  - UseMaskColor unticked wrote `UseMaskColor = 0 'False` after MaskColor.
- **`Object.Tag`** is the Tag, and its name is padded as though it were `Tag`, so `=` sits seven columns further right
  than in the lines around it.
- **An empty Key writes `Key = ""`, and an empty Tag writes no line.** A second save had four images: no Key and no Tag;
  Key `k2` and no Tag; Key `k3` and Tag `t3`; and no Key with Tag `t4`. Every one wrote its `Key` line, straight after
  `Picture`, the empty ones as `Key             =   ""`. Only the two with a Tag wrote `Object.Tag`, after the Key:

  ```
         BeginProperty ListImage1 {2C247F27-8591-11D1-B16A-00C0F0283628} 
            Picture         =   "Form1.frx":0000
            Key             =   ""
         EndProperty
         ...
         BeginProperty ListImage4 {2C247F27-8591-11D1-B16A-00C0F0283628} 
            Picture         =   "Form1.frx":087E
            Key             =   ""
            Object.Tag             =   "t4"
         EndProperty
  ```
- **The `.frx` holds each picture as an object record:**
  - a 4-byte length of what follows;
  - StdPicture's CLSID, `{0BE35204-8F91-11CE-9DE3-00AA004BB851}`, 16 bytes;
  - `lt\0\0`;
  - a 4-byte size;
  - **the picture file itself, byte for byte as inserted**: each BMP and the ICO were identical to the file chosen.

  So a record is 24 bytes longer than its file, and the records follow one another with nothing between. A form's
  `Picture` record has no CLSID: it's the length, `lt\0\0`, the size and the data.
- **VB6's save is what a run loads.** Both saved forms, built and run, listed every image with its Key, its Tag (as a
  String, empty where none was set) and its picture's type and size. They also listed the list's ImageWidth, ImageHeight
  and UseMaskColor.

### In HexIDE

MSComctlLib.ImageList is modelled (#1083): collection operations, properties, BMP/ICO pictures and byte-for-byte
round trips of the three saved forms above. Draw, Overlay, hImageList and ExtractIcon are members marked not
implemented, per the supervisor decisions on #1083; HexIDE has no device contexts or native handles.
The original probe pictures remain under `input/imagelist/pictures`; the forms and companions are under
`saved/imagelist` and walked by the round-trip lane. No new VB6 measurements were made in that implementation.

### Conversions into the ImageList's properties, and keys that differ only in case (2026-12-22, #7588, SP6)

**The question.** What do the ImageList's size, colour and mask properties do with a String, a fractional number, a
Boolean or a Currency? Is a `ListImages` key found when its case differs?

**The probe.**
- **The control:** an empty MSComctlLib 6 `ImageList1` on `Form1`. Each property was set, then read back with `TypeName`
  and its value.
- **The keys:** a second ImageList, `ImageList2`, took `ListImages.Add , "Key1", Form1.Icon`, then the reads and the
  second `Add` below.
- **The run:** hexide-docs specified it, and hexide-frm built it with `/make` as native code and as p-code and ran it
  unelevated on the Win10 guest's console. The two builds logged the same lines.

| Stored | `ImageWidth`, `ImageHeight` | `MaskColor` | `UseMaskColor` |
|---|---|---|---|
| `"16"`, `"255"` | Integer 16 | Long 255 | |
| `16.6`, `255.5` | Integer 17 | Long 256 | |
| `True` | **380**, unchanged | Long -1 | |
| `CCur(20)` | Integer 20 | | |
| `1`, `"True"`, `"1"`, `0.5` | | | True, each |

`BackColor = "&HFF&"` raised 13, and `BackColor` stayed `&H80000005&` (-2147483643).

**Keys.** `ListImages("key1")` and `ListImages("KEY1")` each raised 35601, element not found.
`ListImages.Add , "KEY1", Form1.Icon` then succeeded, and `Count` was 2.

**What it shows.**
- **The sizes convert as an Integer does and then meet their own check,** as the FlatScrollBar's do. `True` is -1, which
  they refuse with 380. 16.6 rounds to 17.
- **`MaskColor` takes any number as a Long,** `True` as -1 included, and 255.5 rounds to 256. A colour String in `&H…&`
  form isn't converted: it's 13.
- **`UseMaskColor` takes any nonzero number, or `"True"`, as True.**
- **ListImages keys are case-sensitive.** `"Key1"` and `"KEY1"` are two keys.

### Strings, objects, sizes and pictures given to the ImageList, and the members it hasn't got (2026-12-22, #7700, SP6)

**The probe.** i7700, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. Each value was assigned from a Variant under `On Error Resume Next` and the
property then read. A bare number in a cell is what the property then read; 5, 6, 13, 380 and 438 beside a value that
isn't one of them are errors.

| Assigned | `BackColor` | `MaskColor` | `ImageWidth`, `ImageHeight` | `UseMaskColor` |
|---|---|---|---|---|
| "255" | 255 | 255 | 255 | True |
| "&HFF" | 255 | 255 | 255 | True |
| " 255 " | 255 | 255 | 255 | True |
| "1.5" | 2 | 2 | 2 | True |
| "abc", "" | 13 | 13 | 13 | 13 |
| "-1" | 6 | 6 | 380 | True |
| 20 as Byte, Integer, Currency, Decimal or Date | 20 | 20 | 20 | True |
| 20.5 as Single or Double | 20 | 20 | 20 | True |
| 21.5 | 22 | 22 | 22 | True |
| `True` | 380 | 4294967295 | 380 | True |
| `False`, `Empty` | 0 | 0 | 0 | False |
| `Null`, `CVErr(5)`, `Array(1)` | 13 | 13 | 13 | 13 |
| 70000 | 70000 | 70000 | 6 | True |
| -1 | 6 | 6 | 380 | True |
| 3E9 | 380 | 3000000000 | 6 | True |
| `Form1` | 13 | 13 | 13 | 13 |
| an Object variable holding Nothing | 438 | 438 | 438 | 438 |

**Every value here went through an Object variable.** Early-bound differs: `Form1.ImageList1.MaskColor = True` reads -1, in
the section on #7588's conversions above. (Added 2026-12-22 from the probe's source.)

**`ListImages.Add`'s picture:**

| Given | Result |
|---|---|
| `Nothing`, `LoadPicture()`, `New StdPicture`, `Form1` | 481, "Invalid picture" |
| 5, "x" | 13 |
| nothing | 35607, "Required argument is missing" |
| a 16 by 12 bitmap, first | accepted; `ImageWidth` and `ImageHeight` read 16 and 12, and its `Picture` 423 by 318 HIMETRIC |
| a 24 by 24 bitmap, then `Form1.Icon` | both accepted, and the size stays 16 by 12 |
| `ImageHeight = 16`, `ImageWidth = 16` on an empty list, then `Form1.Icon` first (2026-12-25) | `ImageWidth` stays 16. The first picture gives the size only where none was set |
| `ImageWidth = 32` with images in the list | 35611 |
| `ListImages.Clear` | the size reads 0 by 0 |

**Other members, through an Object variable:**

| Statement | Result |
|---|---|
| `Tag = 5` | reads the String "5" |
| `Tag = Form1`; `Set Tag = Form1` | 13; 438 |
| `Name = "x"`, `Index = 1`, `Left = 5`, `Top = 5` | 382, can't be set at run time |
| reading `Left`; reading `Index` | 393; 343 |
| `Parent = Form1`; `Set Parent = Form1`; `Set Object = ...` | 13; 383; 383 |
| `Width`, `Visible`, `Enabled`, `Container`, `ToolTipText`, `TabIndex`, `hWnd` | 438 |

**Not measured:** an ImageList's saved `Images` group.

### One of ImageWidth and ImageHeight set before the first picture (2026-12-26, SP6)

**The question.** The first picture gives an empty list its size, and a size set before stays. What if only one of the two is set?

**The probe.** VB6 SP6 `/make`, native code and p-code alike, on the oracle guest at 96 dpi: six icon files and a 20 by 20 bitmap from `LoadPicture`, each added first to a list with
no size, with one of the two, and with both. Each image of an icon has its own colour, so that what was drawn says which was taken.

| Set before the first `Add` | An icon with 16, 32 and 48 | An icon with 16 and 48 | A 20 by 20 bitmap |
|---|---|---|---|
| nothing | 32 x 32 | 16 x 16 | 20 x 20 |
| `ImageWidth = 16` | **16 x 32** | 16 x 16 | **16 x 20** |
| `ImageHeight = 16` | **32 x 16** | 16 x 16 | **20 x 16** |
| both 16 | 16 x 16 | 16 x 16 | 16 x 16 |
| both 48 | 48 x 48 | 48 x 48 | 48 x 48 |

- **Each of the two stands on its own:** what's set stays, and what's 0 comes from the picture.
- **Which image of an icon is taken doesn't depend on the list's size** (discriminating: with both at 16 it's still the 32 by 32 one of three; rules out the nearest size). It's the first 32 by 32, or else the first.
- **`ListImages(1).Picture` keeps its own size,** 32 x 32 in a list of 16 x 16. `Draw`, a ListView's `Icons` and `SmallIcons` and a Toolbar all draw it stretched to the list's size.
- **A Toolbar's button** is 7 pixels wider and 6 higher than the list's size.

### Which pictures an ImageList takes in code, and where they can go (2026-12-26, #8962, `/make`, native and p-code, SP6)

**The question.** `ListImages.Add , , LoadPicture("open.bmp")` is how a program fills an ImageList in code. Which kinds of picture does it take, what does it make of them, and
what can be done with an entry's `Picture`?

**The probe.** sitting 25, VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on the Win10 guest's console at 96 dpi on 2026-12-26 (hexide-docs).
Each picture went into an empty list, then a 24 by 24 bitmap behind it. The bitmaps, the GIF and the JPEG are red on the left and blue on the right, with a 2 by 2 corner of
`&HC0C0C0`, the list's `MaskColor`. Both builds logged the same 161 lines.

| Given | `Add` | The list's size | The entry's `Picture` |
|---|---|---|---|
| a `.bmp` of 16 by 12; of 24 by 24 | taken | 16 by 12; 24 by 24 | Type 1, 423 by 318; 635 by 635 |
| a `.gif`, a `.jpg`, 20 by 10 | taken | 20 by 10 | **Type 1, a bitmap,** 529 by 265 |
| an `.ico` of 16 by 16; of 48 by 48 | taken | 16 by 16; **48 by 48** | Type 3 |
| an `.ico` with 32 by 32 and 16 by 16 | taken | 32 by 32 | Type 3, 847 by 847 |
| a `.cur` of 32 by 32 | taken | 32 by 32 | Type 3 |
| **a `.wmf`** | **481,** "Invalid picture" | 0 by 0 | |
| `Image1.Picture`, `Picture1.Picture` | taken | the bitmap's | Type 1 |
| `Picture1.Image`, a box of 100 by 100 pixels | taken | 100 by 100 | Type 1 |
| `Form1.Icon` | taken | the icon's | Type 3 |
| an entry's `Picture` | taken | | the same size again |
| `Nothing`, `LoadPicture()`, `New StdPicture`, a form, the list itself, **one of its entries** | 481 | | |
| 5, `"x"`, `Null`, `Empty` | 13 | | |

- **The size comes from the first picture, and a later one doesn't change it.** A program's own size stays: with 16 by 16 set first, the 24 by 24 bitmap is drawn at 16 by 16 and its
  `Picture` still reads 635 by 635. **With only `ImageWidth = 16` set, the list becomes 16 by 24.** (discriminating: 16 by 24; rules out one size for both)
- **`Draw` with Style 0 fills the corner in `MaskColor` with the list's `BackColor`, white here. Style 1 leaves what's behind it, and `UseMaskColor = False` draws it as it is.** A GIF's
  and a JPEG's corner stayed in both, as neither kept the exact colour here: `&HCCAACC` and `&HA2C9C1`.
- **An entry's `Picture` goes to an `Image` and to `PaintPicture`,** at its own size. **`Set Form1.Icon` takes an icon's, and 380 for a bitmap's.**
- **`ExtractIcon` makes an icon of any entry,** Type 3 and square: 16 by 12 gives 423 by 423 and 20 by 10 gives 529 by 529. A form's `Icon` and an `Image` take it.
- **`Picture` is the same object each time:** `ListImages(1).Picture Is ListImages(1).Picture` is True. `Set ListImages(1).Picture` is 383.
- `SavePicture` of an entry wrote 446 bytes for the bitmap of 16 by 12, whose file had 630, so it isn't the file again. What the bytes are wasn't looked at.

**Not measured:** an `.emf`; a transparent GIF; a picture given in the Properties window.

### A cursor that inverts, in an ImageList (2026-12-26, #8962, `/make`, native and p-code, SP6)

A cursor of one bit whose pixels are black, white, clear and inverting, on a green PictureBox (`&HFF00`), with the list's `BackColor` as it comes (`&HF0F0F0`):

| Drawn by | black | white | clear | inverting |
|---|---|---|---|---|
| `PaintPicture` of the cursor itself | 0 | FFFFFF | FF00 | FF00FF |
| `ListImages(1).Draw`, Style 0 | 0 | FFFFFF | F0F0F0 | F0F0F |
| Style 1 | 0 | FFFFFF | FF00 | FF00 |
| Styles 2 and 3 | 0 | FFFFFF | F0F0F0 | F0F0F0 |
| `PaintPicture` of the entry's `Picture` | 0 | FFFFFF | FF00 | FF00FF |
| `PaintPicture` of its `ExtractIcon` | 0 | FFFFFF | FF00 | FF00 |

**An entry keeps the picture it was given.** `ListImages.Add , , Picture1.Image` while Picture1 was red still draws red after Picture1 was painted blue.
