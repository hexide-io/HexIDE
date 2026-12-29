## StatusBar panels: indexes, `Panels.Add`, values and a removed panel (2026-12-28, #4882, `/make`, native and p-code, SP6)

**The question.** What do `Panels(…)`, `Panels.Add` and a Panel's properties do with an index, a type or a value they weren't made for?

**The probe.** Three panels, `p1` to `p3`, on a new form for each of 420 rows. **The native build gave the same in every row.**

### The rules that the tables show

- **A text is always a key, and keys depend on case:** `Panels("P2")` and `Panels("2")` are 35601, and `P2` can stand beside `p2`. Fractions are rounded to even.
- **`Panels.Add` takes its place only as a number:** a key there is error 13. A key that is a number, or a text that starts as one, is 35603.
- **`Style`, `Alignment`, `Bevel` and `AutoSize`** round what they get, and are 380 outside their values, negative ones too. `True` is -1, and so 380.
- **`Width` and `MinWidth` are kept in whole pixels of another unit:** 1 reads 1.133858 and 99 reads 99.2126. 0 and negative numbers are 380.
- **`Panel.Picture` takes a picture with `Set` and without,** and a PictureBox for its picture. A number, a text and Null are 424, another object 13.
- **A removed Panel still knows `Text`, `Key`, `Tag`, `Style` and `Bevel`,** and takes a new `Key`. Its `Index`, `Width` and `Left`, and every other new value, are 35605.

### The tables

On the left what VB6 reads after the statement, with the error before it if there was one. `Pc(1)` is an icon and `Pc(2)` a bitmap.

**Panels(index)**

| VB6 | |
|---|---|
| "one" | `1` |
| error 35600 | `0`, `4`, `-1`, `True` |
| "three" | `3` |
| "two" | `2.5`, `"p2"`, `CDbl(2)`, `CByte(2)` |
| error 35601 | `"P2"`, `"nope"`, `"2"`, `Empty`, `CVErr(5)` |
| error 35603 | `""`, `Null`, `Array(1)`, `1E+10` |

**Panels.Remove**

| VB6 | |
|---|---|
| 2 | `SB.Panels.Remove 1`, `SB.Panels.Remove 3`, `SB.Panels.Remove 2.5`, `SB.Panels.Remove "p2"`, `SB.Panels.Remove CDbl(2)`, `SB.Panels.Remove CByte(2)` |
| error 35600, 3 | `SB.Panels.Remove 0`, `SB.Panels.Remove 4`, `SB.Panels.Remove -1`, `SB.Panels.Remove True` |
| error 35601, 3 | `SB.Panels.Remove "P2"`, `SB.Panels.Remove "nope"`, `SB.Panels.Remove "2"`, `SB.Panels.Remove Empty`, `SB.Panels.Remove CVErr(5)` |
| error 35603, 3 | `SB.Panels.Remove ""`, `SB.Panels.Remove Null`, `SB.Panels.Remove Array(1)`, `SB.Panels.Remove 1E+10` |

**Panels, counts, late-bound**

| VB6 | |
|---|---|
| error 450 | `Set o = SB.Panels : r = o.Item()`, `Set o = SB.Panels : r = o.Item(1, 2)`, `Set o = SB.Panels : r = o(1, 2)`, `Set o = SB.Panels : r = o()`, `Set o = SB.Panels : o.Remove : r = o.Count`, `Set o = SB.Panels : o.Remove 1, 2 : r = o.Count`, `Set o = SB.Panels : o.Clear 1 : r = o.Count` |
| error 451 | `Set o = SB.Panels : r = o.Count(1)` |
| 0 | `Set o = SB.Panels : o.Clear : r = o.Count` |
| 4 | `Set o = SB.Panels : o.Add : r = o.Count` |
| *Method or data member not found* | `Set o = SB.Panels : o.Add 1, "z", "a", 0, Ico, 1 : r = o.Count` |
| "IPanels" | `Set o = SB.Panels : r = TypeName(o)` |
| "IPanel" | `Set o = SB.Panels : r = TypeName(o.Add())` |
| error 438 | `Set o = SB.Panels : r = o.Nope` |
| "123" | `Set o = SB.Panels : For Each e In o: r = r & e.Index: Next` |

**Panels.Add**

| VB6 | |
|---|---|
| "4 z p3 0 Nothing" | `SB.Panels.Add 1, "z", "a"` |
| error 35600, "3 p1 p3 0 Nothing" | `SB.Panels.Add 0, "z"`, `SB.Panels.Add 5, "z"` |
| "4 p1 z 0 Nothing" | `SB.Panels.Add 4, "z"`, `SB.Panels.Add , "z", 5`, `SB.Panels.Add , "z", "a", 0`, `SB.Panels.Add , "z", "a", 0, Nothing` |
| error 13, "3 p1 p3 0 Nothing" | `SB.Panels.Add "p2", "z"`, `SB.Panels.Add "nope", "z"`, `SB.Panels.Add , Null`, `SB.Panels.Add , "z", Null`, `SB.Panels.Add , "z", "a", Null`, `SB.Panels.Add , "z", "a", 0, 5`, `SB.Panels.Add , "z", "a", 0, 0`, `SB.Panels.Add , "z", "a", 0, Empty`, `SB.Panels.Add , "z", "a", 0, Null`, `SB.Panels.Add , "z", "a", 0, ""` |
| error 35602, "3 p1 p3 0 Nothing" | `SB.Panels.Add , "p2"` |
| "4 p1 P2 0 Nothing" | `SB.Panels.Add , "P2"` |
| "4 p1  0 Nothing" | `SB.Panels.Add , ""` |
| error 35603, "3 p1 p3 0 Nothing" | `SB.Panels.Add , 5`, `SB.Panels.Add , "5"` |
| "4 p1 z 7 Nothing" | `SB.Panels.Add , "z", "a", 7` |
| error 380, "3 p1 p3 0 Nothing" | `SB.Panels.Add , "z", "a", 8`, `SB.Panels.Add , "z", "a", -1`, `SB.Panels.Add , "z", "a", 99` |
| "4 p1 z 1 Nothing" | `SB.Panels.Add , "z", "a", "1"` |
| "4 p1 z 0 Picture" | `SB.Panels.Add , "z", "a", 0, Pc(1)`, `SB.Panels.Add , "z", "a", 0, Pic1`, `SB.Panels.Add , "z", "a", 0, Pc(2)` |
| error 430, "3 p1 p3 0 Nothing" | `SB.Panels.Add , "z", "a", 0, Text1`, `SB.Panels.Add , "z", "a", 0, New Collection` |

**Panel.Style =**

| VB6 | |
|---|---|
| 0 | `0`, `Empty` |
| 1 | `1`, `"1"` |
| 2 | `2`, `2.5` |
| 3 | `3` |
| 7 | `7` |
| error 380, 0 | `8`, `9`, `99`, `-1`, `True` |
| error 13, 0 | `"x"`, `CVErr(5)` |
| error 94, 0 | `Null` |
| error 6, 0 | `1E+10` |

**Panel.Alignment =**

| VB6 | |
|---|---|
| 0 | `0`, `Empty` |
| 1 | `1`, `"1"` |
| 2 | `2`, `2.5` |
| error 380, 0 | `3`, `7`, `8`, `9`, `99`, `-1`, `True` |
| error 13, 0 | `"x"`, `CVErr(5)` |
| error 94, 0 | `Null` |
| error 6, 0 | `1E+10` |

**Panel.Bevel =**

| VB6 | |
|---|---|
| 0 | `0`, `Empty` |
| 1 | `1`, `"1"` |
| 2 | `2`, `2.5` |
| error 380, 1 | `3`, `7`, `8`, `9`, `99`, `-1`, `True` |
| error 13, 1 | `"x"`, `CVErr(5)` |
| error 94, 1 | `Null` |
| error 6, 1 | `1E+10` |

**Panel.AutoSize =**

| VB6 | |
|---|---|
| 0 | `0`, `Empty` |
| 1 | `1`, `"1"` |
| 2 | `2`, `2.5` |
| error 380, 0 | `3`, `7`, `8`, `9`, `99`, `-1`, `True` |
| error 13, 0 | `"x"`, `CVErr(5)` |
| error 94, 0 | `Null` |
| error 6, 0 | `1E+10` |

**Panel.Width =**

| VB6 | |
|---|---|
| error 380, 1440 | `0`, `-1`, `Empty`, `True`, `1E+10` |
| 1.133858 | `1`, `"1"` |
| 2.267717 | `2`, `2.5` |
| 2.834646 | `3` |
| 6.80315 | `7` |
| 7.937008 | `8` |
| 9.070867 | `9` |
| 99.2126 | `99` |
| error 13, 1440 | `"x"`, `CVErr(5)` |
| error 94, 1440 | `Null` |

**Panel.MinWidth =**

| VB6 | |
|---|---|
| error 380, 1440 | `0`, `-1`, `Empty`, `True`, `1E+10` |
| 1.133858 | `1`, `"1"` |
| 2.267717 | `2`, `2.5` |
| 2.834646 | `3` |
| 6.80315 | `7` |
| 7.937008 | `8` |
| 9.070867 | `9` |
| 99.2126 | `99` |
| error 13, 1440 | `"x"`, `CVErr(5)` |
| error 94, 1440 | `Null` |

**Panel.Key =**

| VB6 | |
|---|---|
| error 35603, "p2" | `0`, `1`, `2`, `3`, `7`, `8`, `9`, `99`, `-1`, `2.5`, `"1"` |
| "x" | `"x"` |
| error 94, "p2" | `Null` |
| "" | `Empty` |
| "True" | `True` |
| "10000000000" | `1E+10` |
| error 13, "p2" | `CVErr(5)` |

**Panel.Index =**

| VB6 | |
|---|---|
| error 383, 2 | `0`, `1`, `2`, `3`, `7`, `8`, `9`, `99`, `-1`, `2.5`, `"1"`, `Empty`, `True` |
| error 13, 2 | `"x"`, `CVErr(5)` |
| error 94, 2 | `Null` |
| error 6, 2 | `1E+10` |

**Panel.Left =**

| VB6 | |
|---|---|
| error 383, 1470.047 | `0`, `1`, `2`, `3`, `7`, `8`, `9`, `99`, `-1`, `2.5`, `"1"`, `Empty`, `True`, `1E+10` |
| error 13, 1470.047 | `"x"`, `CVErr(5)` |
| error 94, 1470.047 | `Null` |

**Panel.Picture**

| VB6 | |
|---|---|
| error 424, "Nothing" | `5`, `""`, `Null`, `Empty`, `0` |
| "Picture" | `Set SB.Panels(2).Picture = Pc(1)`, `Set SB.Panels(2).Picture = Pc(2)`, `Set SB.Panels(2).Picture = Pic1`, `Set SB.Panels(2).Picture = I1.ListImages(1).Picture`, `SB.Panels(2).Picture = Pc(1)`, `SB.Panels(2).Picture = Pc(2)`, `SB.Panels(2).Picture = Pic1`, `SB.Panels(2).Picture = Pic1.Picture` |
| "Nothing" | `Set SB.Panels(2).Picture = Nothing`, `SB.Panels(2).Picture = Nothing` |
| error 13, "Nothing" | `Set SB.Panels(2).Picture = Text1`, `Set SB.Panels(2).Picture = New Collection`, `SB.Panels(2).Picture = Text1` |

**StatusBar.Style =**

| VB6 | |
|---|---|
| 0 | `0`, `Empty` |
| 1 | `1`, `"1"` |
| error 380, 0 | `2`, `3`, `7`, `8`, `9`, `99`, `-1`, `2.5`, `True` |
| error 13, 0 | `"x"`, `CVErr(5)` |
| error 94, 0 | `Null` |
| error 6, 0 | `1E+10` |

**StatusBar.ShowTips =**

| VB6 | |
|---|---|
| error 383, True | `0`, `1`, `2`, `3`, `7`, `8`, `9`, `99`, `-1`, `2.5`, `"1"`, `Empty`, `True`, `1E+10` |
| error 13, True | `"x"`, `CVErr(5)` |
| error 94, True | `Null` |

**a removed Panel**

| VB6 | |
|---|---|
| "two" | `Set o = SB.Panels(2) : SB.Panels.Remove 2 : r = o.Text` |
| "p2" | `Set o = SB.Panels(2) : SB.Panels.Remove 2 : r = o.Key` |
| error 35605 | `Set o = SB.Panels(2) : SB.Panels.Remove 2 : r = o.Index`, `Set o = SB.Panels(2) : SB.Panels.Remove 2 : r = o.Width`, `Set o = SB.Panels(2) : SB.Panels.Remove 2 : r = o.Left`, `Set o = SB.Panels(2) : SB.Panels.Remove 2 : o.Text = "z": r = o.Text`, `Set o = SB.Panels(2) : SB.Panels.Remove 2 : o.Width = 500: r = o.Width` |
| 0 | `Set o = SB.Panels(2) : SB.Panels.Remove 2 : r = o.Style` |
| "p1" | `Set o = SB.Panels(2) : SB.Panels.Remove 2 : o.Key = "p1": r = o.Key` |
| "" | `Set o = SB.Panels(2) : SB.Panels.Remove 2 : r = o.Tag` |
| 1 | `Set o = SB.Panels(2) : SB.Panels.Remove 2 : r = o.Bevel` |

**The errors' texts**

| | |
|---|---|
| 6 | Overflow |
| 13 | Type mismatch |
| 94 | Invalid use of Null |
| 380 | Invalid property value |
| 383 | Property is read-only |
| 424 | Object required |
| 430 | Class does not support Automation or does not support expected interface |
| 438 | Object doesn't support this property or method |
| 450 | Wrong number of arguments or invalid property assignment |
| 451 | Property let procedure not defined and property get procedure did not return an object |
| 35600 | Index out of bounds |
| 35601 | Element not found |
| 35602 | Key is not unique in collection |
| 35603 | Invalid key |
| 35605 | This item's control has been deleted |
