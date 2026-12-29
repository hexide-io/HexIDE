## In-box controls: the 5.0 common controls beside the 6.0 ones (2026-12-27, #9059, native and p-code, SP6)

**The question.** A program with `ComctlLib`, the 5.0 controls, meets almost the same objects as one with `MSComctlLib`. Where does it not?

**How it was measured.**
- **Members:** both type libraries, read member by member, with parameters, types and constants.
- **The saved form:** an add-in put the eight controls on a form in VB6's own IDE, filled them the same way with each library, and had the IDE save it.
- **Run time:** one program for each library, the same but for the names: every property that the 5.0 library lets one read, on fresh controls and fresh items, and 38 things done to them. 321 rows each. Then real mouse clicks. Both builds gave the same, window handles and picture handles aside.

### Members

**5.0 has no property, method or event that 6.0 lacks.** Three constant names are only in 5.0: `sldHorizontal`, `sldVertical` (6.0: `ccOrientationHorizontal`, `ccOrientationVertical`, also 0 and 1) and the hidden `ccOverlayParamTooLarge`, 35618.

What 6.0 has and 5.0 lacks:

| | Not in 5.0 |
|---|---|
| TabStrip | `HotTracking`, `MultiSelect`, `Placement`, `Separators`, `TabMinWidth`, `TabStyle`, `DeselectAll`; `tabFlatButtons` |
| Tab | `HighLighted` |
| Toolbar | `DisabledImageList`, `HotImageList`, `Style`, `TextAlignment`; events `ButtonMenuClick`, `ButtonDropDown`; `tbrDropdown` |
| Button | `ButtonMenus`, and with it ButtonMenu |
| ProgressBar | `Orientation`, `Scrolling`, `Refresh` |
| TreeView | `Checkboxes`, `FullRowSelect`, `HotTracking`, `Scroll`, `SingleSel`; event `NodeCheck` |
| Node | `BackColor`, `Bold`, `Checked`, `ForeColor` |
| ListView | `AllowColumnReorder`, `Checkboxes`, `ColumnHeaderIcons`, `FlatScrollBar`, `FullRowSelect`, `GridLines`, `HotTracking`, `HoverSelection`, `Picture`, `PictureAlignment`, `TextBackground`; event `ItemCheck` |
| ListItem | `Bold`, `Checked`, `ForeColor`, `ToolTipText`, `ListSubItems`, and with it ListSubItem |
| ColumnHeader | `Icon`, `Position`; and `ColumnHeaders.Add` has no `Icon` parameter |
| Slider | `Text`, `TextPosition` |
| StatusBar, Panel, ImageList | nothing |
| The library | no ImageCombo |

**`Tag` of an item takes no object in 5.0.** `Set Button.Tag = Me` is run-time error 424 there, and works in 6.0. The library says the same of Tab, Panel, Node, ListItem, ColumnHeader and ListImage; only Button was run.

### What the compiler says to a member that 5.0 lacks

92 small programs, native and p-code alike:

| With `ComctlLib` | Typed | `As Object` |
|---|---|---|
| `x = LV.FullRowSelect`, `PB.Refresh`, `ListItem.Bold = True`, `Button.ButtonMenus` | "Method or data member not found" | 438 |
| **`TS.HotTracking = True`** | **compiles, 438 at run time** | 438 |
| `ColumnHeaders.Add , , "a", , , 1`, the `Icon` | "Wrong number of arguments or invalid property assignment" | 450 |
| `tbrDropdown` under `Option Explicit` | "Variable not defined" | |
| `Dim n As ListSubItem` | "User-defined type not defined" | |
| `Set Button.Tag = F` | compiles, 424 at run time | |
| `Private Sub LV_ItemCheck(ByVal Item As ListItem)` | compiles, an ordinary procedure | |

**TabStrip and Tab of 5.0 let every unknown name through the compiler, even `TS.Zzz`.** It's 438 when it runs, whether it's read, set or called, from the form or from a module. The other controls, their items and their collections don't, and in 6.0 none does. The type libraries say why: the flag for "no other members" (`TYPEFLAG_FNONEXTENSIBLE`) is missing on `ITabStrip` and `ITab` in 5.0, and there on no other. (discriminating: `.Zzz` read on 21 kinds of object in each library)

**With both libraries in a project, a bare `ListItem` is that of the library whose `Object` line comes first,** in the `.vbp` and the form alike here:

| `Object` lines | `LV_ItemClick(ByVal Item As ListItem)`, LV of 5.0 | The same, LV of 6.0 |
|---|---|---|
| only its own | compiles | compiles |
| 5.0, then 6.0 | compiles | **"Procedure declaration does not match description of event or procedure having the same name"** |
| 6.0, then 5.0 | **the same error** | compiles |

`ComctlLib.ListItem` and `MSComctlLib.ListItem` compile in every order.

### The saved form

The forms are in `corpus/inbox-controls`, `common-controls-five` and `common-controls-six`: `items.frm` with everything filled in, `fresh.frm` as the controls came. The names of the properties, their order and the `.frx` are the same; the two `.frx` files, with two pictures, are identical byte for byte. These differ:

| | 5.0 | 6.0 |
|---|---|---|
| `Object =` | `{6B7E6392-850A-101B-AFC0-4210102A8DA7}#1.3#0`, COMCTL32.OCX | `{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0`, MSCOMCTL.OCX |
| `_Version` | 327682, all eight | 393217 for ListView and TreeView, 393216 for the others |
| An empty `Object.Tag` of an item | written, `""`, except in a ListImage | left out |
| An empty `Caption` of a Button or Tab, an empty `Key` of a ColumnHeader | written, `""` | left out |
| An empty `SimpleText` | written, `""` | left out |

An empty `Key` of a Tab or a Panel is left out in both. A Button without a key wasn't saved here.

The groups are named by other GUIDs:

| | 5.0 | 6.0 |
|---|---|---|
| Buttons, Button | `{0713E452-850A-101B-AFC0-4210102A8DA7}`, `{0713F354-…}` | `{66833FE8-8583-11D1-B16A-00C0F0283628}`, `{66833FEA-…}` |
| Panels, Panel | `{0713E89E-…}`, `{0713E89F-…}` | `{8E3867A5-8586-11D1-B16A-00C0F0283628}`, `{8E3867AB-…}` |
| Tabs, Tab | `{0713E432-…}`, `{0713F341-…}` | `{1EFB6598-857C-11D1-B16A-00C0F0283628}`, `{1EFB659A-…}` |
| ColumnHeader | `{0713E8C7-…}` | `{BDD1F052-858B-11D1-B16A-00C0F0283628}` |
| Images, ListImage | `{0713E8C2-…}`, `{0713E8C3-…}` | `{2C247F25-8591-11D1-B16A-00C0F0283628}`, `{2C247F27-…}` |

The rest of a shortened GUID is that of the first one in its cell, and for 5.0 always `-850A-101B-AFC0-4210102A8DA7`.

### Values at the start

Of all the values read, these differ:

| | 5.0 | 6.0 |
|---|---|---|
| `Toolbar.ButtonWidth`, `ButtonHeight`, no buttons | 0.0005 | 345.2604, 569.7643 |
| `Button.MixedState` of a separator | **True** | False |
| `ListItem.Selected` of the first item added | False | **True** |
| `ListItem.Height`, not in report view | 285.1654 | 315.2126 |
| `Tab.Width`, captions `Cap` and empty | 629.8583 | 569.7638 |
| `Tab.Left` of the second | 764.7874 | 705.2599 |
| `TabStrip.ClientHeight`, of 1000 | 599.811 | 615.1182 |

Of the 38 things done, four came out otherwise: `Set Button.Tag` as above, and `Button.Style = 5`, `Buttons.Add` with style 5 and `TabStrip.Style = 2`, which are run-time error 380 in 5.0. The errors for a key used twice, an index too high, a `ProgressBar.Value` over `Max` and so on have the same numbers in both.

### With the mouse

The same in both: a plain button, a check button pressed and released, a button group (**no ButtonClick on the button that's already down**), a list item (`ItemClick`, then `Click`), a column header, a tab, and a Slider. Two things differ:

- **A click into the empty part of a ListView** in report view takes the selection away in 5.0: `Selected` is False for every item. In 6.0 the item stays selected.
- **6.0 releases a check button that stands directly before a button group.** Pressing any button of the group, by a click or by `Value = 1`, sets the `Value` of the check button to its left to 0. 5.0 leaves it alone.

| Buttons, `chk` pressed, then | 5.0: `chk` | 6.0: `chk` |
|---|---|---|
| chk **g1** g2 | 1 | **0** |
| chk g1 **g2** | 1 | **0** |
| chk, separator, **g1** g2 | 1 | 1 |
| chk, plain button, **g1** g2 | 1 | 1 |
| g1 **g2** chk | 1 | 1 |
| **g1** chk g2 | 1 | 1 |
| g1 chk **g2** | 1 | **0** |
| chk1 chk2 **g1** g2, both pressed | 1, 1 | 1, **0** |

The bold button is the one pressed. **Only one button is released, the one directly to the left of the group.** (discriminating: the row with two check buttons, and the ones with something in between) No ButtonClick tells of it. It looks like a slip of 6.0's own, one button too far, and a program for 5.0 doesn't know it.

### Not measured

OLE drag and drop, a label edited by the user, printing, and the controls bound to data. The rows of other measurements, `ListItem.Width` and `ColumnHeader.Left` in report view and the Toolbar's `Height` without an ImageList, weren't repeated here.
