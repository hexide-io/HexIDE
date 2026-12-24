## A picture assigned without Set (2026-12-23, #7928)

**The question.** `Picture1.Picture = LoadPicture("x.bmp")` has no `Set`, and a picture's default member is its `Handle`, a
Long. HexIDE stopped the program there. Does VB6 take the picture, and does it matter how the control is named or where the picture
comes from?

**The probe.** VB6 SP6, `/make`, each row a project of its own, built as native code and as p-code. The two gave the same answer
on every row. The statement ran in `Form_Load` under `On Error Resume Next`, and the row then wrote `Err.Number` and the property's
`Type`, `Width`, `Height` and whether its `Handle` is 0. The pictures were a 40 × 20 24-bit bitmap and a 16 × 16 icon, given to
`LoadPicture` by path.

**Without `Set`, every one of these properties takes the picture, with no error:**

| Assigned | How it was written | Read back |
|---|---|---|
| a bitmap to `Picture` of a PictureBox, an Image and a CommandButton whose `Style` is 1 | `Picture1.Picture = …`, `Me.Picture1.Picture = …` | `Type` 1, 1058 × 529 |
| a bitmap to a PictureBox's or an Image's `Picture` | through `Me.Controls("Image1")`, `With Picture1`, `As Control`, `As Object`, and `Form1.Picture1` from a module | the same |
| a bitmap to the form's own `Picture` | `Me.Picture = …`, and `Picture = …` alone | the same |
| an icon to `DragIcon` and to `MouseIcon` of a PictureBox, an Image, a CommandButton, a Label and a TextBox | `Picture1.DragIcon = …` | `Type` 3, 423 × 423 |
| an icon to the form's `Icon` and `MouseIcon` | `Me.Icon = …` | the same |

**It is the same object.** After `Dim p As StdPicture`, `Set p = LoadPicture(…)` and `Image1.Picture = p`, `Image1.Picture Is p` is True.

**Where the picture comes from makes no difference:**

| Statement | Read back |
|---|---|
| `Image1.Picture = Picture1.Picture` | the bitmap |
| `Picture2.Picture = Picture1`, the control itself | the bitmap |
| `Picture2.Picture = Picture1.Image` | `Type` 1, 2672 × 2037: what the box shows, at the box's size |
| `Picture1.Picture = p`, with `p As StdPicture` or a Variant that holds a picture | the bitmap |
| `Picture1.Picture = LoadPicture()` over a bitmap, and the same on an Image | `Type` 0, `Handle` 0 |
| `Picture1.Picture = Nothing` over a bitmap, and the same on an Image and a CommandButton | `Type` 0, `Handle` 0, no error |
| `Picture1.Picture = p`, with `p As StdPicture` holding `Nothing` | `Type` 0, `Handle` 0, no error |
| a second bitmap over the first | the second, 635 × 318 |

So `Nothing` isn't 91 here, as it is where a Let reads the object's default member.

**It fits the control as `Set` does.** An Image whose `Stretch` is False became 600 × 300 twips, and a PictureBox with `AutoSize`
True 660 × 360.

**What it refuses:**

| Statement | |
|---|---|
| `Picture1.DragIcon = ` a bitmap | 380, and the icon stays empty |
| `Me.Icon = ` a bitmap | 380, and the form keeps its icon |
| `Picture1.Picture = Label1.Font` | 13, and the picture stays |
| `Picture1.Picture = v`, with `v` a Variant holding 5 | 424, and the picture stays |
| `Picture1.Picture = 5` | the compile error "Type mismatch" |

**In HexIDE** a PictureBox's and an Image's `Picture` and `DragIcon` take a picture without `Set` where plain names lead to the
control: its own name, `Me.Picture1`, `Form1.Picture1`, a variable that holds it, or `.Picture` in a `With`. So do a form's `Icon` and
`MouseIcon`. The rest still stops the program by name: a control reached with an argument, as in `Controls("Picture1")`
(#8096), and what isn't implemented with `Set` either: a CommandButton's `Picture` and a control's `MouseIcon` (#7123), another
control's `DragIcon`, and a form's own `Picture` (#992). `Nothing` for a
PictureBox's `Picture` is #922's.

**Not measured:** a `MouseIcon` given a bitmap, a CommandButton whose `Style` is 0, and a control that isn't VB6's own.
