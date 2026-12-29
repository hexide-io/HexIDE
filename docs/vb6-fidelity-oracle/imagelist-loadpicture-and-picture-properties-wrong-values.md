## ImageList, `LoadPicture`, `SavePicture` and the picture properties: wrong values and files (2026-12-28, #7700, #4915, #4882, #992, #4603, #6489, `/make`, native and p-code, SP6)

**The question.** What do an ImageList's members do with odd values, and which error does each kind of bad picture file give?

**The probe.** 436 rows, each on a new form. `I1` is an ImageList with two icons of 32 by 32, `k1` and `k2`, `I0` an empty one. `Pc(1)` is an icon, `Pc(2)` a bitmap, `Pc(3)` Nothing. **The native build gave the same in every row** but for its own folder in a path.

### The rules that the tables show

- **`ListImages.Add` wants a picture:** Nothing, an empty picture and a TextBox are 481, a number or a text is 13. The first picture sets `ImageWidth` and `ImageHeight` where they're 0.
- **`ImageWidth` and `ImageHeight` with images in the list** are 35611, unless the value is the one it has.
- **An ImageList that a ListView uses can't lose pictures** (35617), but it takes new ones.
- **`Draw`** takes the styles 0 to 3, else 380. A handle of 0 does nothing, without an error.
- **`LoadPicture`: 53 for a missing file, 76 for a missing folder or drive, 75 for a name that Windows doesn't allow, 70 for a file that's locked for reading.** The name is in the text of each: `File not found: 'C:\x.bmp'`.
- **A file that isn't a picture is 481,** an empty one and a PNG too. **One that starts as a bitmap or an icon and is cut short is 50003,** `Unexpected error`. The ending of the name doesn't matter.
- **`LoadPicture()` and `LoadPicture("")`** give an empty picture, of type 0.
- **`SavePicture` of Nothing or of an empty picture is 380,** before it looks at the file name. A name of `""` is 53.
- **A picture property takes a picture with `Set` and without, a PictureBox for its picture, and Nothing.** A number, a text, Null and Empty are 424, any other object 13. `Icon`, `MouseIcon` and `DragIcon` take only icons: a bitmap is 380, and they keep what they had.

### The tables

On the left what VB6 reads after the statement, with the error before it if there was one.

**ListImages(index)**

| VB6 | |
|---|---|
| 1 | `1` |
| error 35600 | `0`, `3`, `4`, `-1`, `True` |
| 2 | `2.5`, `"k2"`, `CDbl(2)`, `CByte(2)` |
| error 35601 | `"K2"`, `"nope"`, `"2"`, `Empty`, `CVErr(5)` |
| error 35603 | `""`, `Null`, `Array(1)`, `1E+10` |

**ListImages.Remove**

| VB6 | |
|---|---|
| 1 | `I1.ListImages.Remove 1`, `I1.ListImages.Remove "k2"`, `I1.ListImages.Remove 2.5` |
| error 35600, 2 | `I1.ListImages.Remove 0`, `I1.ListImages.Remove 9` |
| error 35601, 2 | `I1.ListImages.Remove "nope"`, `I1.ListImages.Remove "2"` |
| error 35603, 2 | `I1.ListImages.Remove Null` |

**ListImages, counts, late-bound**

| VB6 | |
|---|---|
| error 450 | `Set o = I1.ListImages : r = o.Item()`, `Set o = I1.ListImages : r = o(1, 2)`, `Set o = I1.ListImages : o.Remove : r = o.Count`, `Set o = I1.ListImages : o.Clear 1 : r = o.Count`, `Set o = I1.ListImages : o.Add 1, "z", Pc(1), 5 : r = o.Count` |
| error 451 | `Set o = I1.ListImages : r = o.Count(1)` |
| 0 | `Set o = I1.ListImages : o.Clear : r = o.Count` |
| error 35607 | `Set o = I1.ListImages : o.Add : r = o.Count` |
| "IImages" | `Set o = I1.ListImages : r = TypeName(o)` |
| "IImage" | `Set o = I1.ListImages : r = TypeName(o.Add(, , Pc(1)))` |
| error 438 | `Set o = I1.ListImages : r = o.Nope` |

**ListImages.Add**

| VB6 | |
|---|---|
| "3 z k2 type 3 32" | `I1.ListImages.Add 1, "z", Pc(1)` |
| error 35600, "2 k1 k2 type 3 32" | `I1.ListImages.Add 0, , Pc(1)`, `I1.ListImages.Add 4, , Pc(1)` |
| "3 k1  type 3 32" | `I1.ListImages.Add 3, , Pc(1)`, `I1.ListImages.Add , "", Pc(1)` |
| error 13, "2 k1 k2 type 3 32" | `I1.ListImages.Add "k2", "z", Pc(1)`, `I1.ListImages.Add "nope", , Pc(1)`, `I1.ListImages.Add , Null, Pc(1)`, `I1.ListImages.Add , , 5`, `I1.ListImages.Add , , ""` |
| error 35602, "2 k1 k2 type 3 32" | `I1.ListImages.Add , "k2", Pc(1)` |
| "3 k1 K2 type 3 32" | `I1.ListImages.Add , "K2", Pc(1)` |
| error 35603, "2 k1 k2 type 3 32" | `I1.ListImages.Add , 5, Pc(1)`, `I1.ListImages.Add , "5", Pc(1)` |
| error 481, "2 k1 k2 type 3 32" | `I1.ListImages.Add , , Nothing`, `I1.ListImages.Add , , Text1`, `I1.ListImages.Add , , Pic1`, `I1.ListImages.Add , , Pc(3)`, `I1.ListImages.Add , , LoadPicture()`, `I1.ListImages.Add , , Pic1.Picture` |
| "3 k1  type 1 32" | `I1.ListImages.Add , , Pc(2)` |

**ImageList.ImageHeight =, with images**

| VB6 | |
|---|---|
| error 35611, 32 | `16`, `0`, `2.5`, `"16"`, `Empty` |
| 32 | `32` |
| error 380, 32 | `-1`, `True` |
| error 13, 32 | `"x"` |
| error 94, 32 | `Null` |
| error 6, 32 | `70000`, `1E+10` |

**ImageList.ImageHeight =, empty**

| VB6 | |
|---|---|
| 16 | `16`, `"16"` |
| 32 | `32` |
| 0 | `0` |
| error 380, 0 | `-1` |
| 2 | `2.5` |
| error 94, 0 | `Null` |
| error 6, 0 | `70000` |

**ImageList.ImageWidth =, with images**

| VB6 | |
|---|---|
| error 35611, 32 | `16`, `0`, `2.5`, `"16"`, `Empty` |
| 32 | `32` |
| error 380, 32 | `-1`, `True` |
| error 13, 32 | `"x"` |
| error 94, 32 | `Null` |
| error 6, 32 | `70000`, `1E+10` |

**ImageList.ImageWidth =, empty**

| VB6 | |
|---|---|
| 16 | `16`, `"16"` |
| 32 | `32` |
| 0 | `0` |
| error 380, 0 | `-1` |
| 2 | `2.5` |
| error 94, 0 | `Null` |
| error 6, 0 | `70000` |

**ImageList.MaskColor =, with images**

| VB6 | |
|---|---|
| 16 | `16`, `"16"` |
| 32 | `32` |
| 0 | `0`, `Empty` |
| -1 | `-1`, `True` |
| 2 | `2.5` |
| error 13, 0 | `"x"` |
| error 94, 0 | `Null` |
| 70000 | `70000` |
| error 6, 0 | `1E+10` |

**ImageList.UseMaskColor =, with images**

| VB6 | |
|---|---|
| True | `16`, `32`, `-1`, `2.5`, `"16"`, `True`, `70000`, `1E+10` |
| False | `0`, `Empty` |
| error 13, True | `"x"` |
| error 94, True | `Null` |

**ImageList.BackColor =, with images**

| VB6 | |
|---|---|
| 16 | `16`, `"16"` |
| 32 | `32` |
| 0 | `0`, `Empty` |
| error 380, -2147483633 | `-1`, `True` |
| 2 | `2.5` |
| error 13, -2147483633 | `"x"` |
| error 94, -2147483633 | `Null` |
| 70000 | `70000` |
| error 6, -2147483633 | `1E+10` |

**ImageList.hImageList =, with images**

| VB6 | |
|---|---|
| error 383, True | `16`, `32`, `0`, `-1`, `2.5`, `"16"`, `Empty`, `True`, `70000` |
| error 13, True | `"x"` |
| error 94, True | `Null` |
| error 6, True | `1E+10` |

**ImageList, members it lacks**

| VB6 | |
|---|---|
| error 393 | `Set o = I1 : r = Sh(o.Left)`, `Set o = I1 : r = Sh(o.Top)` |
| error 382, 0 | `Set o = I1 : o.Left = 5`, `Set o = I1 : o.Top = 5`, `Set o = I1 : o.Name = 5`, `Set o = I1 : o.Index = 5` |
| error 438 | `Set o = I1 : r = Sh(o.Visible)`, `Set o = I1 : r = Sh(o.Enabled)`, `Set o = I1 : r = Sh(o.ToolTipText)`, `Set o = I1 : r = Sh(o.TabIndex)`, `Set o = I1 : r = Sh(o.Width)`, `Set o = I1 : r = Sh(o.Container)` |
| error 438, 0 | `Set o = I1 : o.Visible = 5`, `Set o = I1 : o.Enabled = 5`, `Set o = I1 : o.ToolTipText = 5`, `Set o = I1 : o.TabIndex = 5`, `Set o = I1 : o.Width = 5`, `Set o = I1 : o.Container = 5` |
| "String I1" | `Set o = I1 : r = Sh(o.Name)` |
| error 343 | `Set o = I1 : r = Sh(o.Index)` |
| "{Form1}" | `Set o = I1 : r = Sh(o.Parent)` |
| error 5, 0 | `Set o = I1 : o.Parent = 5` |

**Overlay, ExtractIcon, Draw**

| VB6 | |
|---|---|
| 1 | `r = I1.Overlay(1, 2).Type`, `r = I1.Overlay("k1", "k2").Type`, `I1.ListImages(1).Draw Pic1.hDC : r = 1`, `I1.ListImages(1).Draw Pic1.hDC, 10, 10 : r = 1`, `I1.ListImages(1).Draw Pic1.hDC, 10, 10, 1 : r = 1`, `I1.ListImages(1).Draw Pic1.hDC, 10, 10, 2 : r = 1`, `I1.ListImages(1).Draw Pic1.hDC, 10, 10, 3 : r = 1`, `I1.ListImages(1).Draw 0 : r = 1`, `I1.ListImages(1).Draw 0, 10, 10, 1 : r = 1`, `I1.ListImages(1).Draw Pic1.hDC, "10", 2.5 : r = 1`, `I1.ListImages(1).Draw Pic1.hDC, 1E+10 : r = 1` |
| error 35600 | `r = I1.Overlay(1, 9).Type`, `r = I1.Overlay(0, 1).Type` |
| 3 | `r = I1.ListImages(1).ExtractIcon.Type`, `r = I1.ListImages(1).Picture.Type`, `Set o = I1.ListImages(1) : I1.ListImages.Remove 1 : r = o.Picture.Type`, `Set LV.Icons = I1 : I1.ListImages.Add , , Pc(1) : r = I1.ListImages.Count` |
| 847 | `r = I1.ListImages(1).Picture.Width` |
| error 380 | `I1.ListImages(1).Draw Pic1.hDC, 10, 10, 4 : r = 1`, `I1.ListImages(1).Draw Pic1.hDC, 10, 10, -1 : r = 1` |
| error 13 | `I1.ListImages(1).Draw Pic1.hDC, "x" : r = 1`, `I1.ListImages(1).Draw Pic1.hDC, Null : r = 1`, `I1.ListImages(1).Draw Pic1.hDC, 10, 10, "x" : r = 1` |
| error 450 | `Set o = I1.ListImages(1) : o.Draw : r = 1`, `Set o = I1.ListImages(1) : o.Draw 1, 2, 3, 0, 5 : r = 1` |
| Empty | `Set o = I1.ListImages(1) : r = o.Draw(Pic1.hDC)` |
| error 35605 | `Set o = I1.ListImages(1) : I1.ListImages.Remove 1 : r = o.Index` |
| "k1" | `Set o = I1.ListImages(1) : I1.ListImages.Clear : r = o.Key` |
| error 35617 | `Set LV.Icons = I1 : I1.ListImages.Remove 1 : r = I1.ListImages.Count`, `Set LV.Icons = I1 : I1.ListImages.Clear : r = I1.ListImages.Count` |
| False | `Set LV.Icons = I1 : I1.UseMaskColor = False : r = I1.UseMaskColor` |
| 32 | `Set LV.Icons = I1 : I1.ImageWidth = 32 : r = I1.ImageWidth` |

**LoadPicture, no file**

| VB6 | |
|---|---|
| error 53 | `r = LoadPicture("nofile.bmp").Type`, `Set Pic1.Picture = LoadPicture("nofile.bmp") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("nofile.bmp") : r = Pic1.Picture.Type` |

**LoadPicture, no folder**

| VB6 | |
|---|---|
| error 76 | `r = LoadPicture("no\x.bmp").Type`, `Set Pic1.Picture = LoadPicture("no\x.bmp") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("no\x.bmp") : r = Pic1.Picture.Type` |

**LoadPicture, a folder**

| VB6 | |
|---|---|
| error 76 | `r = LoadPicture("").Type`, `Set Pic1.Picture = LoadPicture("") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("") : r = Pic1.Picture.Type` |

**LoadPicture, empty file**

| VB6 | |
|---|---|
| error 481 | `r = LoadPicture("e.bmp").Type`, `Set Pic1.Picture = LoadPicture("e.bmp") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("e.bmp") : r = Pic1.Picture.Type` |

**LoadPicture, text in it**

| VB6 | |
|---|---|
| error 481 | `r = LoadPicture("t.bmp").Type`, `Set Pic1.Picture = LoadPicture("t.bmp") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("t.bmp") : r = Pic1.Picture.Type` |

**LoadPicture, half a bitmap**

| VB6 | |
|---|---|
| error 50003 | `r = LoadPicture("h.bmp").Type`, `Set Pic1.Picture = LoadPicture("h.bmp") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("h.bmp") : r = Pic1.Picture.Type` |

**LoadPicture, a bad icon**

| VB6 | |
|---|---|
| error 50003 | `r = LoadPicture("i.ico").Type`, `Set Pic1.Picture = LoadPicture("i.ico") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("i.ico") : r = Pic1.Picture.Type` |

**LoadPicture, a good bitmap**

| VB6 | |
|---|---|
| 1 | `r = LoadPicture("b.bmp").Type`, `Set Pic1.Picture = LoadPicture("b.bmp") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("b.bmp") : r = Pic1.Picture.Type` |

**LoadPicture, a good icon**

| VB6 | |
|---|---|
| 3 | `r = LoadPicture("a.ico").Type`, `Set Pic1.Picture = LoadPicture("a.ico") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("a.ico") : r = Pic1.Picture.Type` |

**LoadPicture, bitmap as .txt**

| VB6 | |
|---|---|
| 1 | `r = LoadPicture("b.txt").Type`, `Set Pic1.Picture = LoadPicture("b.txt") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("b.txt") : r = Pic1.Picture.Type` |

**LoadPicture, icon as .bmp**

| VB6 | |
|---|---|
| 3 | `r = LoadPicture("ai.bmp").Type`, `Set Pic1.Picture = LoadPicture("ai.bmp") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("ai.bmp") : r = Pic1.Picture.Type` |

**LoadPicture, wildcard**

| VB6 | |
|---|---|
| error 75 | `r = LoadPicture("*.bmp").Type`, `Set Pic1.Picture = LoadPicture("*.bmp") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("*.bmp") : r = Pic1.Picture.Type` |

**LoadPicture, a name it can't have**

| VB6 | |
|---|---|
| error 75 | `r = LoadPicture("a?b.bmp").Type`, `Set Pic1.Picture = LoadPicture("a?b.bmp") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("a?b.bmp") : r = Pic1.Picture.Type` |

**LoadPicture, a png**

| VB6 | |
|---|---|
| error 481 | `r = LoadPicture("p.png").Type`, `Set Pic1.Picture = LoadPicture("p.png") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("p.png") : r = Pic1.Picture.Type` |

**LoadPicture, a gif**

| VB6 | |
|---|---|
| 1 | `r = LoadPicture("g.gif").Type`, `Set Pic1.Picture = LoadPicture("g.gif") : r = Pic1.Picture.Type`, `Pic1.Picture = LoadPicture("g.gif") : r = Pic1.Picture.Type` |

**LoadPicture, the argument**

| VB6 | |
|---|---|
| 0 | `r = LoadPicture().Type`, `r = LoadPicture("").Type`, `r = LoadPicture(Empty).Type` |
| error 53 | `r = LoadPicture(5).Type` |
| error 13 | `r = LoadPicture(Null).Type`, `r = LoadPicture(CVErr(5)).Type` |
| error 76 | `r = LoadPicture("q:\x.bmp").Type` |
| 3 | `r = LoadPicture("a.ico", 0).Type`, `r = LoadPicture("a.ico", 1).Type`, `r = LoadPicture("a.ico", 3, 0, 16, 16).Type`, `r = LoadPicture("a.ico", , 3).Type`, `r = LoadPicture("a.ico", vbLPCustom, , 32, 32).Type` |
| error 5 | `r = LoadPicture("a.ico", 9).Type` |
| 1 | `r = LoadPicture("b.bmp", 0, 0).Type` |

**LoadPicture, a file in use**

| VB6 | |
|---|---|
| error 70, Empty | `Open "b.bmp" For Binary Lock Read Write As #1 : r = LoadPicture("b.bmp").Type : Close #1`, `Open "b.bmp" For Binary Lock Read As #1 : r = LoadPicture("b.bmp").Type : Close #1` |
| 1 | `Open "b.bmp" For Binary Lock Write As #1 : r = LoadPicture("b.bmp").Type : Close #1`, `Open "b.bmp" For Binary Shared As #1 : r = LoadPicture("b.bmp").Type : Close #1` |

**SavePicture**

| VB6 | |
|---|---|
| 766 | `SavePicture Pc(1), "s.bmp"` |
| error 76, error 76 | `SavePicture Pc(1), "no\s.bmp"`, `SavePicture Pc(2), "no\s.bmp"`, `SavePicture Pic1.Image, "no\s.bmp"` |
| error 53, error 53 | `SavePicture Pc(1), ""`, `SavePicture Pc(2), ""`, `SavePicture Pic1.Image, ""` |
| error 75, error 52 | `SavePicture Pc(1), "a?b.bmp"`, `SavePicture Pc(2), "a?b.bmp"`, `SavePicture Pic1.Image, "a?b.bmp"` |
| 822 | `SavePicture Pc(2), "s.bmp"` |
| error 380, error 53 | `SavePicture Nothing, "s.bmp"`, `SavePicture Nothing, ""`, `SavePicture LoadPicture(), "s.bmp"`, `SavePicture LoadPicture(), ""` |
| error 380, error 76 | `SavePicture Nothing, "no\s.bmp"`, `SavePicture LoadPicture(), "no\s.bmp"` |
| error 380, error 52 | `SavePicture Nothing, "a?b.bmp"`, `SavePicture LoadPicture(), "a?b.bmp"` |
| 10422 | `SavePicture Pic1.Image, "s.bmp"` |

**Icon**

| VB6 | |
|---|---|
| error 424, "Picture type 3" | `5`, `"x"`, `Null`, `Empty`, `0` |
| "Picture type 3" | `Set Icon = Pc(1)`, `Icon = Pc(1)`, `Icon = Icon` |
| error 380, "Picture type 3" | `Set Icon = Pc(2)`, `Icon = Pc(2)` |
| "Picture type 0" | `Set Icon = Pc(3)`, `Set Icon = Nothing`, `Set Icon = Pic1`, `Set Icon = LoadPicture()`, `Icon = Pc(3)`, `Icon = Pic1`, `Icon = Nothing`, `Icon = LoadPicture()` |
| error 13, "Picture type 3" | `Set Icon = Text1`, `Set Icon = New Collection` |

**MouseIcon**

| VB6 | |
|---|---|
| error 424, "Picture type 0" | `5`, `"x"`, `Null`, `Empty`, `0` |
| "Picture type 3" | `Set MouseIcon = Pc(1)`, `MouseIcon = Pc(1)`, `MouseIcon = Icon` |
| error 380, "Picture type 0" | `Set MouseIcon = Pc(2)`, `MouseIcon = Pc(2)` |
| "Picture type 0" | `Set MouseIcon = Pc(3)`, `Set MouseIcon = Nothing`, `Set MouseIcon = Pic1`, `Set MouseIcon = LoadPicture()`, `MouseIcon = Pc(3)`, `MouseIcon = Pic1`, `MouseIcon = Nothing`, `MouseIcon = LoadPicture()` |
| error 13, "Picture type 0" | `Set MouseIcon = Text1`, `Set MouseIcon = New Collection` |

**Picture**

| VB6 | |
|---|---|
| error 424, "Picture type 0" | `5`, `"x"`, `Null`, `Empty`, `0` |
| "Picture type 3" | `Set Picture = Pc(1)`, `Picture = Pc(1)`, `Picture = Icon` |
| "Picture type 1" | `Set Picture = Pc(2)`, `Picture = Pc(2)` |
| "Picture type 0" | `Set Picture = Pc(3)`, `Set Picture = Nothing`, `Set Picture = Pic1`, `Set Picture = LoadPicture()`, `Picture = Pc(3)`, `Picture = Pic1`, `Picture = Nothing`, `Picture = LoadPicture()` |
| error 13, "Picture type 0" | `Set Picture = Text1`, `Set Picture = New Collection` |

`MouseIcon` and `DragIcon` of a control answer as the form's `MouseIcon`, and `Picture` of an Image and a graphical CommandButton as the form's `Picture`, in all 20 rows each.

**The errors' texts**

| | |
|---|---|
| 5 | Invalid procedure call or argument |
| 6 | Overflow |
| 13 | Type mismatch |
| 53 | File not found: 'C:\nofile.bmp' |
| 75 | Path/File access error: 'C:\*.bmp' |
| 76 | Path not found: 'C:\no\x.bmp' |
| 94 | Invalid use of Null |
| 343 | Object not an array |
| 380 | Invalid property value |
| 382 | 'Left' property cannot be set at run time |
| 383 | Property is read-only |
| 393 | 'Left' property cannot be read at run time |
| 424 | Object required |
| 438 | Object doesn't support this property or method |
| 450 | Wrong number of arguments or invalid property assignment |
| 451 | Property let procedure not defined and property get procedure did not return an object |
| 481 | Invalid picture |
| 35600 | Index out of bounds |
| 35601 | Element not found |
| 35602 | Key is not unique in collection |
| 35603 | Invalid key |
| 35605 | This item's control has been deleted |
| 35607 | Required argument is missing |
| 35611 | Property is read-only if image list contains images |
| 35617 | ImageList cannot be modified while another control is bound to it |
| 50003 | Unexpected error |
