## In-box controls: the ListView (2026-10-26, #1085)

**The probes.** VB6 SP6 (6.00.9782), with MSCOMCTL.OCX 6.01.9782, the library and `Object=` line of [In-box controls: the
ProgressBar](in-box-controls-the-progressbar.md).
- **The object-model program:** a Sub Main showing a 6000×4500-twip form holding a 5000×3000-twip ListView with VB6's
  double-clicked property lines, a PictureBox, and the three-picture ImageList saved in [In-box controls: the
  ImageList](in-box-controls-the-imagelist.md). It drives the ListView late-bound under `On Error Resume Next`, logging
  each value with its `TypeName`, or the error.
- **The events program:** the same form with a TextBox, KeyPreview on, and a report-view ListView with MultiSelect and
  Checkboxes, three columns and five items with small icons. A driver on the console clicked with real mouse input and
  typed with real keystrokes, and marked each action in the log. Each event handler logged itself, with the selection.
- **The drawing program:** the same form, setting up states in turn and asking the driver for a screenshot of each. It
  logged each item's Left, Top, Width and Height in pixels. The guest runs at 96 dpi, and a VB6 EXE has no manifest, so
  the control draws without visual styles.
- **The builds:** `/make` as native code and as p-code, both run on the guest's console. The two logged the same lines
  throughout.
- **Session 0 can't be used for this control.** Run there, adding a column header raised automation error
  -2147417848, "The object invoked has disconnected from its clients", and returned a stale object, though the column
  was added. On the console the same program ran clean. Every row below is from the console.

### The object model

- **Its members,** from the type library:
  - View, Arrange, LabelEdit, LabelWrap, HideSelection, HideColumnHeaders, MultiSelect, FullRowSelect, GridLines,
    Checkboxes;
  - Sorted, SortKey, SortOrder, AllowColumnReorder, FlatScrollBar, HotTracking, HoverSelection, TextBackground;
  - Picture, PictureAlignment, BorderStyle, Appearance, BackColor, ForeColor, Font, Enabled, MousePointer, MouseIcon,
    OLEDragMode, OLEDropMode, hWnd;
  - ListItems, ColumnHeaders, Icons, SmallIcons, ColumnHeaderIcons, SelectedItem, DropHighlight;
  - the methods FindItem, GetFirstVisible, HitTest, StartLabelEdit, Refresh and OLEDrag.
- **Its events:** ItemClick, ItemCheck, ColumnClick, BeforeLabelEdit, AfterLabelEdit, Click, DblClick, the key and
  mouse events, and the OLE drag events.
- **ListItems** has Count, `Add([Index], [Key], [Text], [Icon], [SmallIcon])`, Item, Remove and Clear.
- **A ListItem** has Text, Key, Tag, Index, Icon, SmallIcon, Selected, Checked, Ghosted, Bold, ForeColor, ToolTipText,
  Left, Top, Width, Height, `SubItems(Index)`, ListSubItems, EnsureVisible and CreateDragImage.
- **ListSubItems** has `Add([Index], [Key], [Text], [ReportIcon], [ToolTipText])` and the rest.
- **A ListSubItem** has Text, Key, Tag, Index, ReportIcon, ForeColor, Bold and ToolTipText.
- **ColumnHeaders** has `Add([Index], [Key], [Text], [Width], [Alignment], [Icon])` and the rest.
- **A ColumnHeader** has Text, Key, Tag, Index, Width, Alignment, Position, SubItemIndex, Icon and Left.
- **`TypeName`:** the collections are `IListItems` and `IColumnHeaders`, and a member is `IListItem`, `IListSubItem` or
  `IColumnHeader`.
- **Each object's default member is its Text.** `v = ListItems(1)` reads the Text, as `v = ColumnHeaders(1)` and
  `v = ListSubItems(1)` do.
- **The counts and indexes are Longs:** `ListItems.Count`, `ColumnHeaders.Count`, and a ListItem's, ListSubItem's or
  ColumnHeader's Index. A ColumnHeader's Position and SubItemIndex are Integers, and so is SortKey.

### Defaults

| Read | Logged |
|---|---|
| View, Arrange, LabelEdit, SortOrder, TextBackground, PictureAlignment | `0` each, Longs: icons, no arrangement, automatic, ascending |
| SortKey | `0`, an Integer |
| LabelWrap, HideSelection, Enabled | `True` |
| HideColumnHeaders, MultiSelect, FullRowSelect, GridLines, Checkboxes, Sorted | `False` |
| AllowColumnReorder, FlatScrollBar, HotTracking, HoverSelection | `False` |
| BorderStyle, Appearance | `1`, `1` |
| BackColor, ForeColor | `&H80000005`, `&H80000008` |
| OLEDragMode, OLEDropMode, MousePointer | `0` |
| Font | MS Sans Serif 8.25 |
| Icons, SmallIcons, ColumnHeaderIcons, Picture | `Nothing` |
| SelectedItem, DropHighlight, GetFirstVisible | `Nothing` |
| ListItems.Count, ColumnHeaders.Count | `0` |
| TabStop | `True` |
| Index | 343 |

**What each property takes:**
- View is 0 to 3, Arrange 0 to 2, LabelEdit 0 and 1, SortOrder 0 and 1, TextBackground 0 and 1, and PictureAlignment
  0 to 5. One past the last of each is **380**, and the property is left as it was.
- **SortKey must name a column that exists:** with no columns only 0 is taken, and with three, 3 is 380. So are -1 and
  32767.

### ColumnHeaders

- **`ColumnHeaders.Add()` gives:**
  - Index 1, an empty Key, Text and Tag;
  - **Width 1440**, Alignment 0, Position 1, SubItemIndex 0, Left 0;
  - Icon 0, an Integer, where an item's unset Icon is Empty.
- **Widths and positions:**
  - Columns added as Name 2000, Size with no width, and Kind 1200 read back Widths 2000.126, 1440 and 1200.189. Their
    Lefts were 0, 2000.126 and 3440.126.
  - Each later column's SubItemIndex is one more than the last: 0, 1, 2.

| Call | Logged |
|---|---|
| `Add(, "name")`, a key already used | **35602** |
| `Add(, "5")` | **35603** |
| `Add(99)` | **35600** |
| `Add(, , , , 3)`, an Alignment past 2 | **380** |
| `Add(, , , , , 1)`, an Icon with no ColumnHeaderIcons | **35613**, "ImageList must be initialized before it can be used" |
| the first column's `Alignment = 1` | **35604**, "The first column in a ListView control must be left aligned" |
| `Width = -5` | 380. `Width = 0` is taken |
| `Index =`, `Left =`, `ColumnHeaders.Count =` | 383 |
| `SubItemIndex =` | **382**, "Property cannot be set at runtime" |
| `Position = 1` for the third column | taken. The Positions became 2, 3 and 1, while Index, SubItemIndex and the Lefts read back unchanged |
| `Position = 0`, `= 4` with three columns | 380 |

- **A column added at Index 1 becomes the items' own text column.** `Add(1, "front")` came in at Index 1, SubItemIndex
  0 and Position 1, and Name moved to Index 2, SubItemIndex 1 and Position 2. Removing Front gave every column its
  old SubItemIndex back.
- **A removed column can still be read:** its Text was "Front". A removed ListItem raises 35605 instead.

### Column widths (2026-12-23, #8071, `/make`, native and p-code, SP6)

A `Width` is kept in whole hundredths of a millimetre, 2540 to the inch, so it rarely reads back as the number that was given: 1500 is 2645.8 of them, kept as 2646, and reads as 1500.095
(hexide-docs, on the Win10 guest). `ColumnHeaders.Add` and
an assignment to `Width` agree, except on Null:

| Width | `ColumnHeaders.Add , , "x", w` | `ColumnHeaders(1).Width = w` |
|---|---|---|
| `1` | 1.133858 | 1.133858 |
| `10` | 10.20473 | 10.20473 |
| `100` | 99.77953 | 99.77953 |
| `500` | 500.0315 | 500.0315 |
| `1000` | 1000.063 | 1000.063 |
| `1500` | 1500.095 | 1500.095 |
| `2500` | 2500.158 | 2500.158 |
| `2500.5` | 2500.725 | 2500.725 |
| `3000` | 3000.189 | 3000.189 |
| `10000` | 10000.06 | 10000.06 |
| `32000` | 31999.75 | 31999.75 |
| `32767` | 32766.8 | 32766.8 |
| `100000` | 100000.1 | 100000.1 |
| `"1500"` | 1500.095 | 1500.095 |
| `True` | 380, no column | 380, still 1440 |
| `Null` | 13, no column | 94, still 1440 |
| `"abc"` | 13, no column | 13, still 1440 |
| `0` | 0 | 0 |
| `-1` | 380, no column | 380, still 1440 |
| `-5` | 380, no column | 380, still 1440 |
| `0.4` | 0.5669292 | 0.5669292 |
| `15` | 14.74016 | 14.74016 |
| `1200` | 1200.189 | 1200.189 |
| `1440` | 1440 | 1440 |
| `2000` | 2000.126 | 2000.126 |
| `7` | 6.80315 | 6.80315 |
| `8` | 7.937008 | 7.937008 |

### ListItems

**A new item,** `Add(, "a", "Alpha")` in report view:

| Property | Value |
|---|---|
| Index | 1, a Long |
| Key, Text | as given |
| Tag, ToolTipText | empty |
| Icon, SmallIcon | `Empty` |
| Selected | **True for the first item added**, and False for the rest |
| Checked | **True**, see below |
| Ghosted, Bold | False |
| ForeColor | `&H80000008` |
| Left, Top, Width, Height | 30.04725, 255.1181, 524.9764 and 209.7638 |
| ListSubItems.Count | 0, with `SubItems(1)` reading `""` while a second column exists |

| Call | Logged |
|---|---|
| `Add(, "a")`, a key already used | **35602** |
| `Add(, "5")` | **35603** |
| `Add(, "")` | no error |
| `Add(1, "first")` | inserted at 1 |
| `Add(99)`, `Add(0)` | **35600** |
| `Add(, , , 1)`, `Add(, , , , 1)`, an Icon or SmallIcon with no ImageList | **35613** |
| `Add(, , 42)` | Text `42`, a String |
| `ListItems("missing")`, `("5")` | 35601 |
| `ListItems("")` | 35603 |
| `ListItems(0)`, `(99)` | 35600 |
| `ListItems(1.5)`, `(2.5)` | both item 2 |

**An item's properties:**

| Assignment | Logged |
|---|---|
| `Index =`, `Width =` | **383** |
| `Left = 5` | no error, and no effect: Left still read 30.04725 |
| `Key =` another's key | 35602. `Key = ""` is taken |
| `Text = 42` | `42`, a String |
| `Checked`, `Ghosted`, `Bold = True`, `ForeColor = vbRed` | taken, each |
| `Set Tag = ListView1` | **35700** |
| `EnsureVisible` | returns `True`, a Boolean |
| `CreateDragImage` | returns a `Picture` |

**Checked is True for an item with no unchecked box:**
- Three items added while Checkboxes was False all read Checked True.
- After `Checked = False` on the second, they read True, False, True.
- Turned on, Checkboxes drew **no box at all on the first and third items** and an empty box on the second. Their
  Checked values were unchanged.
- An item added while Checkboxes was True read False and drew an empty box.
- Turning Checkboxes off and on again changed no item's Checked.

### `For Each` while the list changes, and TreeView's Nodes (2026-12-23, #8071, `/make`, native and p-code, SP6)

**The question.** What does a loop over `ListItems` or `Nodes` do when its body changes the list? (hexide-docs, on the Win10 guest.) Each list starts as `kd`, `kb`, `ka`, `kc`, added in that order;
the number after a key is the item's `Index`. "Settled" means a DoEvents after the items were added, which paints a list that's on screen and does nothing on a form that's only loaded. The rows
are for a form on screen, and say where one that was only loaded differed.

| In the loop | Result | Visited | The list afterwards |
|---|---|---|---|
| added out of order, Sorted already True, at once | no error | kd(1) kb(2) ka(3) kc(4) | ka kb kc kd |
| the same, DoEvents in the loop | no error | kd(1); only loaded, kd(1) kb(2) ka(3) kc(4) | ka kb kc kd |
| added out of order, then Sorted = True, at once, DoEvents | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| settled unsorted, Sorted = True on item 1 | no error | kd(1) | ka kb kc kd |
| settled sorted, SortOrder = 1 on item 1 | no error | ka(1); only loaded, kd(1) kb(2) ka(3) kc(4) | kd kc kb ka |
| settled sorted, SortOrder = 1 on item 1, DoEvents | no error | ka(1); only loaded, kd(1) kb(2) ka(3) kc(4) | kd kc kb ka |
| settled unsorted, Sorted = True on item 2 | no error | kd(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| settled sorted, SortOrder = 1 on item 2 | no error | ka(1) kb(2) ka(4); only loaded, kd(1) kb(2) ka(3) kc(4) | kd kc kb ka |
| settled sorted, SortOrder = 1 on item 2, DoEvents | no error | ka(1) kb(2) ka(4); only loaded, kd(1) kb(2) ka(3) kc(4) | kd kc kb ka |
| settled sorted, Sorted = False on item 2 | no error | ka(1) kb(2) kc(3) kd(4); only loaded, kd(1) kb(2) ka(3) kc(4) | ka kb kc kd; only loaded, kd kb ka kc |
| Clear then Add one, on item 1 | 35606 | kd(1) | new |
| Clear then Add one, on item 2 | 35606 | kd(1) kb(2) | new |
| Clear then Add four, on item 1 | 35606 | kd(1) | n1 n2 n3 n4 |
| Clear then Add four, on item 2 | 35606 | kd(1) kb(2) | n1 n2 n3 n4 |
| Clear alone, on item 1 | no error | kd(1) | empty |
| Clear alone, on the last | no error | kd(1) kb(2) ka(3) kc(4) | empty |
| an Add then its Remove, on item 1 | 35606 | kd(1) | kd kb ka kc |
| a Remove on the last | 35606 | kd(1) kb(2) ka(3) kc(4) | kb ka kc |
| an Add on the last | 35606 | kd(1) kb(2) ka(3) kc(4) | kd kb ka kc new |
| Text = zz on item 1, unsorted | no error | kd(1) kb(2) ka(3) kc(4) | kd kb ka kc |
| Text = zz on item 1, unsorted, DoEvents | no error | kd(1) kb(2) ka(3) kc(4) | kd kb ka kc |
| Text = x on every item, unsorted | no error | kd(1) kb(2) ka(3) kc(4) | kd kb ka kc |
| a SubItem, a Tag and Checked on every item, unsorted | no error | kd(1) kb(2) ka(3) kc(4) | kd kb ka kc |
| Text = zz on item 1, sorted | no error | kd(1) kb(2) ka(3) kc(4) | ka kb kc kd |
| Text = zz on item 1, sorted, DoEvents | no error | kd(1); only loaded, kd(1) kb(2) ka(3) kc(4) | ka kb kc kd |
| Text = x on every item, sorted | no error | kd(1) kb(2) ka(3) kc(4) | kd kb ka kc |
| a SubItem, a Tag and Checked on every item, sorted | no error | kd(1) kb(2) ka(3) kc(4) | ka kb kc kd |
| Remove on item 2, Resume Next in a handler | handled: after Next; tries 1 | kd(1) kb(2) {35606} | kb ka kc |
| Remove on item 2, Resume in a handler | handled: gave up after 3 | kd(1) kb(2) {35606} {92} {92} | kb ka kc |
| Remove on item 1, Resume Next in a handler | handled: after Next; tries 1 | kd(1) {35606} | kb ka kc |
| Add on item 1, Resume in a handler | handled: gave up after 3 | kd(1) {35606} {92} {92} | kd kb ka kc new |
| Nodes.Add at the end on node 1 | 35606 | r1(1) | r1 r2 r1c new |
| Nodes.Add a child on node 1 | 35606 | r1(1) | r1 r2 r1c new |
| Nodes.Clear on node 1 | no error | r1(1) | empty |
| Nodes.Clear then Add on node 1 | 35606 | r1(1) | new |
| Nodes.Remove on the last | 35606 | r1(1) r2(2) r1c(3) | r1 r1c |
| a node's Text and Expanded | no error | r1(1) r2(2) r1c(3) | r1 r2 r1c |
| settled sorted, Text = zz on item 1 | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| settled sorted, Text = zz on item 2 | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| settled sorted, Text = a0 on item 3 | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| settled unsorted, Text = zz on item 1 | no error | kd(1) kb(2) ka(3) kc(4) | kd kb ka kc |
| settled sorted, Text = zz on item 1: DoEvents | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| settled sorted, Text = zz on item 2: DoEvents | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| settled sorted, Text = a0 on item 3: DoEvents | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| settled unsorted, Text = zz on item 1: DoEvents | no error | kd(1) kb(2) ka(3) kc(4) | kd kb ka kc |
| settled sorted, nothing changed | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| settled sorted, Sorted = True again on item 2 | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| settled sorted, Text = zz then Sorted = True on item 1 | no error | ka(1) | kb kc kd ka |
| added out of order to a sorted list, nothing read, then the loop | no error | kd(1) kb(2) ka(3) kc(4) | ka kb kc kd |
| added out of order to a sorted list, Count read, then the loop | no error | kd(1) kb(2) ka(3) kc(4) | ka kb kc kd |
| added out of order to a sorted list, ListItems(1).Index read, then the loop | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| added out of order to a sorted list, an item read by its key, then the loop | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| added out of order to a sorted list, DoEvents, then the loop | no error | ka(1) kb(2) kc(3) kd(4); only loaded, kd(1) kb(2) ka(3) kc(4) | ka kb kc kd |
| added out of order to a sorted list, Refresh, then the loop | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| added out of order to a sorted list, Sorted = True again, then the loop | no error | ka(1) kb(2) kc(3) kd(4) | ka kb kc kd |
| ListItems: one, removed | 35606 | k1(1) | empty |
| ListItems: three, all removed on the first | 35606 | k1(1) | empty |
| ListItems: three, one removed and then Clear, on the first | 35606 | k1(1) | empty |
| ListItems: three, one added and then Clear, on the first | 35606 | k1(1) | empty |
| ListItems: three, all removed on the last | 35606 | k1(1) k2(2) k3(3) | empty |
| ListItems: three, Clear on the first | no error | k1(1) | empty |
| Nodes: one, removed | 35606 | n1(1) | empty |
| Nodes: three, all removed on the first | 35606 | n1(1) | empty |
| Nodes: three, one removed and then Clear, on the first | 35606 | n1(1) | empty |
| Nodes: three, one added and then Clear, on the first | 35606 | n1(1) | empty |
| Nodes: three, all removed on the last | 35606 | n1(1) n2(2) n3(3) | empty |
| Nodes: three, Clear on the first | no error | n1(1) | empty |

- **An Add or a Remove ends the loop with 35606,** "Control's collection has been modified", at the next step, even when the two cancel out, and even on the last item.
- **`Clear` alone isn't counted.** The loop ends quietly. A `Clear` together with an Add or a Remove is 35606.
- **A sort isn't counted as a change, but it moves the loop.** The loop goes on from the current item's new place: with `ka kb kc kd` turned round while it's on `kb`, now third, the next
  one is the fourth, `ka`, again. On `ka`, now last, it ends.
- **`Resume` after the 35606 raises 92,** "For loop not initialized". `Resume Next` goes on after the `Next`.
- **`For Each` doesn't sort,** so a sorted list with items waiting is walked in the order they were added.
- **`ColumnHeaders`, `ListSubItems` and an empty list** are walked in Index order too. A loop variable of another class is 13.

### SubItems and ListSubItems

- **`SubItems(n)` takes n from 1 to one less than the number of columns.** `SubItems(0)`, and an n past the columns,
  raise **380** on reading and on assigning. With no columns, `SubItems(1) =` is 380.
- **Assigning `SubItems(2)` of an item with no sub-items creates two:** ListSubItems.Count became 2, and `SubItems(1)`
  read `""`.
- `SubItems(1) = 42` reads `42`, a String.
- **A new ListSubItem:** Index 1, an empty Key and Tag, ReportIcon `Empty`, Bold False, and an empty ToolTipText.
- **ListSubItems can outnumber the columns.** `ListSubItems.Add(, "k3", "Three")` on an item holding two made a third
  with two columns after the first. `SubItems(3)` still raised 380.
- `ListSubItems.Remove 1` moved the rest down: SubItems(1) and (2) became the old second and third.
- A duplicate key is 35602, `Add(99)` is 35600, and a ReportIcon with no SmallIcons is 35613.

### Icons

| Call | Logged |
|---|---|
| `Set Icons = ImageList1`, and so for SmallIcons and ColumnHeaderIcons | no error |
| `Icons = ImageList1`, a Let | no error: bound |
| `Set Icons = Picture1` | **35610**, "Invalid object" |
| `Icon = 1`, `Icon = "blue"` | read back as given, `1` an Integer and `blue` a String |
| `Icon = 99` | 35600, and Icon is left as it was |
| `SmallIcon = "red"`, a sub-item's `ReportIcon = 2`, a column's `Icon = "ico"` | taken |
| `ImageList1.ListImages.Remove 3` while bound | **35617** |
| `Set Icons = Nothing` | every item's **Icon becomes 0**. SmallIcon is kept, `red` |

### Selection

| Step | Selected items, and SelectedItem |
|---|---|
| five items added | 1, and 1 |
| `ListItems(3).Selected = True` | 3, and 3: **one is unselected when another is selected** |
| `ListItems(4).Selected = True` | 4, and 4 |
| `ListItems(4).Selected = False` | none, **and SelectedItem still 4** |
| `Set SelectedItem = ListItems(2)` | 2, and 2 |
| `Set SelectedItem = Nothing` | **still 2**, and `Nothing` |
| `MultiSelect = True`, then 1 and 5 Selected | 1, 2 and 5, and 5 |
| `MultiSelect = False` | **still 1, 2 and 5**, and 5 |
| `ListItems.Remove 2` | 1 and 4, which were 1 and 5, and 4 |

### Removing items

- **A held ListItem's Index follows the shift.** Item k4, held in a variable, read Index 3 once item 2 was removed.
- **A removed item raises 35605,** "This item's control has been deleted", on any read.
- `Remove 99` is 35600, and `Remove "missing"` is 35601.
- `ListItems.Count =` is 383. `Set ListItems = Nothing` is **438**.
- `Clear` leaves the columns.

#### Removing the SelectedItem (2026-11-17)

**The question:** what is `SelectedItem` once the item it names is removed? The events program's line under
[Events](#events) saw the item that moved up into its Index, but there item 4 was selected while `SelectedItem` was
item 5. So which item was removed couldn't be read back from the log.

**The probe:** a form holding a report-view ListView with one column. Its Form_Load shows the form, then for each row
clears the list and adds five items, keyed `k1` to `k5`. It sets up the row in code and logs `SelectedItem`'s key,
`Index` and `Selected`, which items are selected, and `Count`. It logs again after a `DoEvents`, which changed nothing in
any row. Built as native code and as p-code, which gave the same log line for line.

| Row | Before | Then | SelectedItem | Selected items |
|---|---|---|---|---|
| R1 | `ListItems(3).Selected = True` | `Remove 3` | **k4, Index 3, Selected False** | none |
| R2 | `Set SelectedItem = ListItems(3)` | `Remove "k3"` | k4, Index 3, Selected False | none |
| R3 | `ListItems(5).Selected = True` | `Remove 5`, the last item | **k4, Index 4, Selected False** | none |
| R4 | 3 selected, then `Selected = False`, leaving SelectedItem k3 | `Remove 3` | k4, Index 3, Selected False | none |
| R5 | MultiSelect, 1 and 3 selected, SelectedItem k3 | `Remove 3` | k4, Index 3, Selected False | **k1, still** |
| R6 | `ListItems(4).Selected = True` | `Remove 2` | k4, Index 3, Selected True | k4 |
| R7 | `ListItems(3).Selected = True` | `Clear` | `Nothing` | none |
| R8 | `ListItems(1).Selected = True` | `Remove 1` | k2, Index 1, Selected False | none |
| R9 | items 5 to 2 removed, leaving k1 selected | `Remove 1`, the only item | **`Nothing`** | none |
| R10 | as R1 | `Remove 3`, then `Add , "k9"` | k4, Index 3, Selected False | none |

**The rule these rows give:**
- **Removing the SelectedItem moves it to the item now at the same Index**, or to the new last item when it was last.
  That item is **not selected**: the selection doesn't move with it.
- **Other selected items stay selected** (R5).
- **Whether the removed item was selected makes no difference** (R4 against R1).
- **No items left means `Nothing`:** after `Clear` (R7) or removing the only item (R9).
- **Removing an item before the SelectedItem only shifts its Index** (R6), as the [Selection](#selection) table's last row
  showed.
- **A later `Add` doesn't move it** (R10).

### Sorting

**The comparison,** with `Sorted = True`, ascending, on 26 items added in this order: `b B a10 a2 10 9 "" Zeta alpha _x
-y " space" a A ab AB ~t 1e3 co-op coop it's its eé ez Ole OLE`.

```
"" " space" _x ~t 10 1e3 9 a A a10 a2 ab AB alpha b B coop co-op eé ez its it's Ole OLE -y Zeta
```

- **Case is ignored.** Items that differ only by case kept the order they were added in, in both directions.
- **A hyphen or an apostrophe counts for nothing, except to break a tie.**
  - `-y` sorted among the y words.
  - `coop` came before `co-op` and `its` before `it's`, and descending reversed both pairs. So they aren't equal: the
    punctuation is the tiebreak.
- **Digits are compared as text:** `10`, `1e3`, `9`.
- **Spaces and symbols come before digits,** and the empty text first.
- **An accented letter sorts by its base letter:** `eé` came before `ez`.
- **SortOrder 1 is descending,** and SortKey n sorts by `SubItems(n)` as text, `"1"`, `"10"`, `"11"`, … `"2"`.

**When the list sorts:**
- **Setting Sorted to True sorts at once.**
- **An item added while Sorted is True waits at the end** until the list is painted, or until a program reads any item by index or key. "bravo",
  added to alpha, charlie, delta, had moved to second after a DoEvents.
- **A changed Text never re-sorts,** not even at a Refresh.
- **A changed SortOrder or SortKey sorts at once, unless something has been added since the last paint.** Two runs here had disagreed, and this page said
  "measured, but not narrowed to a rule". The rule is in [the section on when a sorted list sorts](#when-a-sorted-list-sorts-in-full-2026-12-23-8101-make-native-and-p-code-sp6).
- `Sorted = False` leaves the order as it is.

### When a sorted list sorts, in full (2026-12-23, #8101, `/make`, native and p-code, SP6)

**The question.** The rows under *Sorting* had one run that sorted at once and one that waited. What decides? Three probes, 382 rows in all, on a form that was only
loaded and on one that was shown (hexide-docs, on the Win10 guest; the rule was worked out with rdcore, who checked it against every row).

**The rule every row fits.**

The list keeps two facts:
- **waiting:** a sort is owed. An `Add` on a sorted list sets it. So does a changed `SortOrder` or `SortKey` that couldn't act at once.
- **added:** an item was added since the list was last painted. Any `Add` sets it, on a sorted list or not.

| What happens | Effect |
|---|---|
| an item is read by index or key, `ListItems(1)` or `ListItems("k")`, even when the read fails with 35600 or 35601 | if waiting, sort first and then answer. **added** stays set |
| the list is painted: `Refresh`, `DoEvents` with the form on screen, or a new value for `View` | if waiting, sort. **added** is cleared |
| on a form that's on screen, `Enabled` changed, or `Visible` set to False and then True | the same as a paint |
| `SortOrder` or `SortKey` given a new value, list sorted | sort at once if **added** is clear. Otherwise set waiting |
| the same, list not sorted | nothing moves |
| `SortOrder` given the value it has | nothing, even if an item's text has changed |
| `Sorted = True`, even if it was True | sort at once. **added** stays as it was |
| `Sorted = False` | the order stays as it is, and waiting is cleared |
| `Remove`, a changed `Text`, a changed SubItem | neither fact changes. A later sort uses the new texts |
| `DoEvents` on a form that's only loaded | nothing |

A sort always sorts the whole list.

**The rows.**

Start of each: two columns, `Sorted = True`, then `d`, `b`, `a`, `c` added in that order with keys `kd kb ka kc` and `1 2 3 4` in the second column. The order afterwards is read with `For Each`, which doesn't sort.

**1. One step, with the items still waiting:**

| Step | It gives | Order after |
|---|---|---|
| nothing | | d b a c |
| `ListItems(1).Text`; `.Key`; `ListItems.Item(1).Text`; `Set it = ListItems(1)`, then `it.Text` | a; ka; a; a | a b c d |
| `ListItems(4).Text`; `ListItems("kb").Index`; `ListItems("kb").Text` | d; 2; b | a b c d |
| `ListItems(ListItems.Count).SubItems(1) = "9"` | **written to d** | a b c d |
| `ListItems(1).Text = "z"` | **written to a** | z b c d |
| `ListItems(9)`; `ListItems("zz")` | 35600; 35601 | **a b c d** |
| through c, held since its `Add`: `.Text`; `.Index`; `.Selected = True`; `.EnsureVisible`; `.Text = "aa"` | c; **4**; ; ; | d b a c, with c renamed in the last |
| `Count`; `SelectedItem.Text`; `SelectedItem.Index`; `FindItem("b").Index`; `GetFirstVisible.Text` | 4; d; 1; **2**; d | d b a c |
| `Remove 1`; `Remove "kb"` | | b a c; d a c |
| `Add , "ke", "aa"`; **`Add 1, "ke", "bb"`** | | d b a c aa; **bb d b a c** |
| `Add 2, "ke", "bb"`, then `ListItems(1).Text` | a | a b bb c d |
| `Sorted = False`; the same, then `ListItems(1).Text` | ; d | d b a c |
| `Refresh`; `Sorted = True`; `View = 0`; `View = 2` | | a b c d |
| `View = 3`, which it is; `Sorted = False` and then `View = 0` | | d b a c |
| `DoEvents` | | a b c d on screen, d b a c only loaded |
| `Enabled` changed; `Visible` False, then True | | a b c d on screen, d b a c only loaded |
| `GridLines`, `FullRowSelect`, `MultiSelect`, `Checkboxes`, `HideColumnHeaders`, `Width`, `ColumnHeaders(1).Width`, `SetFocus` | | d b a c |
| `ListItems(1).Text`, `ListItems(1).Text = "x"`, then `ListItems(1).Text` | a, then x | x b c d |
| the same with `Add , , "bb"` before the last read | a, then b | b bb c d x |

**2. `SortOrder` and `SortKey`.** "P" is a paint: `Refresh`, or `DoEvents` on screen. "R" is a read, `ListItems(1).Text`:

| Before | Step | Order after |
|---|---|---|
| nothing | `SortOrder = 1`; `SortKey = 1` | d b a c |
| nothing | `SortOrder = 1`, then R (gives d) | d c b a |
| nothing | `SortKey = 1`, then R (gives d) | d b a c |
| nothing | `SortOrder = 1`, then `DoEvents` | d c b a on screen, d b a c only loaded |
| R, or `Sorted = True` | `SortOrder = 1`; `SortKey = 1`; both | a b c d |
| R | `SortOrder = 1`, then R (gives d) | d c b a |
| R | `SortKey = 1`, then `Sorted = True` | d b a c |
| R, or P | `SortOrder = 1`, then `0` | a b c d |
| P; P then R; R then P | `SortOrder = 1` | d c b a |
| P; P then R; R then P | `SortKey = 1` | d b a c |
| P; P then R; R then P | `SortKey = 1`, then `SortOrder = 1` | c a b d |
| R, or P | c renamed `0`, then `SortOrder = 0`, which it is | a b 0 d |
| P | `Add , "ke", "bb"` | a b c d bb |
| P, `Add bb` | `SortOrder = 1`; `SortKey = 1`; `SortOrder = 0`, which it is | a b c d bb |
| P, `Add bb` | `SortOrder = 1`, then R (gives d) | d c bb b a |
| P, `Add bb`, then R or `Sorted = True` | `SortOrder = 1` | a b bb c d |
| P, `Add bb`, `DoEvents` on screen | `SortOrder = 1` | d c bb b a |
| P, `Remove 1` | `SortOrder = 1` | d c b |
| P, c renamed `aa` | `SortOrder = 1` | d b aa a |
| P, a's second column set to 9 | `SortKey = 1` | d b c a |
| P, `Sorted = True`; P, `Sorted = False`, `Sorted = True` | `SortOrder = 1` | d c b a |
| P, `Sorted = False` | `SortOrder = 1`; then `Sorted = True` | a b c d; d c b a |
| P, `Clear`, `Add p`, `Add q` | `SortOrder = 1`; then R (gives q) | p q; q p |
| `Sorted = False`, P | `SortKey = 1`, `Sorted = True`, `SortOrder = 1` | c a b d |
| `View = 0`, `View = 3` | `SortOrder = 1` | d c b a |

**3. `SortOrder = 1` inside a `For Each`,** with the items visited:

| Before the loop | Set on the first item | Set on the second |
|---|---|---|
| P, with or without R | a | a b a |
| R, or `Sorted = True` | a b c d, and the order stays a b c d | the same |

### FindItem

Six items: Apple, apricot, Banana, app, Cherry, apple. Each had a SubItem `s` plus its text and a Tag `t` plus its
text.

| Call | Found |
|---|---|
| `FindItem("apple")`, `("APPLE")` | 1, Apple: **a whole match, ignoring case** |
| `FindItem("ap")`, `("Ban")`, `("")` | `Nothing` |
| `FindItem("ap", 0, , 1)`, partial | 1, Apple |
| `FindItem("ban", 0, , 1)` | 3, Banana: **a partial match is a prefix, ignoring case** |
| `FindItem("", 0, , 1)` | 1 |
| `FindItem("zzz", 0, , 1)` | `Nothing`, and no error |
| `FindItem("ap", 0, 3, 1)` | 4, app: the search starts at Index |
| `FindItem("app", 0, 5, 1)` | 6, apple |
| `FindItem("Cherry", 0, 6)` | `Nothing`: **no wrap past the end** |
| `FindItem("sBanana", 1)`, a sub-item | 3 |
| `FindItem("sban", 1, , 1)`, a sub-item, partial | `Nothing` |
| `FindItem("tCherry", 2)`, a Tag | 5 |
| a Where of 3, an Index of 99, an fPartial of 2 | **380** each |

### HitTest and GetFirstVisible

- **HitTest takes twips in the ListView.** Item 3's Left and Top plus 15 found item 3.
- `HitTest(-1, -1)` and `(100000, 100000)` returned `Nothing`.
- `GetFirstVisible` returned item 1, and `Nothing` with no items.

### Events

**The mouse,** on an item's label, with FullRowSelect False and LabelEdit automatic:

| Action | Events, in order |
|---|---|
| click an unselected item | MouseDown, **ItemClick**, MouseUp, Click |
| click the selected item again | MouseDown, ItemClick, MouseUp, Click, and a moment later BeforeLabelEdit |
| double-click an item | MouseDown, ItemClick, MouseUp, Click, DblClick, MouseUp: one ItemClick, and no second MouseDown |
| Ctrl+click item 4, with 3 selected | MouseDown with Shift 2, ItemClick 4, MouseUp, Click. Both stay selected |
| Shift+click item 5, after Ctrl+clicking 4 with 3 selected | MouseDown with Shift 1, **ItemClick 4, ItemClick 5, ItemClick 5**, MouseUp, Click. The selection became 4 and 5, the range from the last item clicked, and 3 was dropped |
| right-click item 2 | MouseDown with Button 2, ItemClick 2, MouseUp with Button 2, **Click**. It selects item 2 |
| click the empty area below the items, with 4 and 5 selected | MouseDown, MouseUp, Click, and no ItemClick. Item 5, which had the focus, stayed selected, and 4 did not |
| click 7 pixels right of the label, inside the first column | MouseDown, MouseUp, Click. Nothing was selected. Native run only |
| click an item's checkbox | MouseDown, **ItemCheck** with the new Checked, MouseUp, Click. No ItemClick, and the selection is unchanged |
| click a column header | **ColumnClick and nothing else**: no MouseDown, MouseUp or Click |
| double-click a column header | one ColumnClick |

- **MouseDown, MouseMove and MouseUp give X and Y in client-area twips, inside the edge.** The later console
  measurement (issue #1086, issuecomment-6449003235, native matching p-code; supervisor correction on #1085,
  2026-10-27) corrects the earlier claim that the origin was the outer top-left. With BorderStyle 1 and Appearance 1,
  the edge is 3 pixels: 21 pixels from the outer corner gives X 270, and (40, 30) gives (555, 405).
  Flat appearance gives X 315 and (600, 450), respectively. The earlier (50, 42) → (750, 630) observation remains
  recorded, but does not establish an outer-corner origin for the default edge.
- **ItemClick is raised for an item already selected,** on every click on it.
- **SelectedItem can be Nothing inside ItemClick.** It read Nothing in the Ctrl+click's ItemClick and in the
  Shift+click's last one, and named the clicked item by Click.

**The keyboard,** as the ListView's KeyDown and KeyUp logged it:

| Key | Events |
|---|---|
| Space | KeyDown, ItemCheck on the focused item, ItemClick on it, KeyUp |
| Down | KeyDown, ItemClick on the next item, KeyUp |
| Ctrl+Down | KeyDown, KeyUp. **The focus moved and the selection didn't** |
| Home | KeyDown, ItemClick 1, KeyUp |

**SelectedItem is the item with the focus, selected or not.** After Ctrl+Down, item 4 was the only item selected, and
SelectedItem was item 5. This is what the selection rows above showed: `Selected = False` left SelectedItem in place,
and `Set SelectedItem = Nothing` left the item selected. Removing the selected item in code left nothing selected, and
SelectedItem was the item that moved up into its Index.

**Editing a label:**
- **StartLabelEdit raises BeforeLabelEdit before it returns,** with LabelEdit automatic or manual. With no
  SelectedItem it raised nothing, and no error.
- With LabelEdit manual, clicking the selected item again started no edit.
- While the edit box is open, typed keys go to it and not to the ListView's KeyDown. Enter's KeyUp reaches the ListView
  once the edit has ended.
- **Enter after typing raises AfterLabelEdit** with Cancel 0 and the typed text in NewString, a String. **Inside the
  event, the item's Text is still the old one.**
- **Escape raises no AfterLabelEdit, and nor does Enter with the text unchanged.**
- Enter with the text deleted raised AfterLabelEdit with NewString `""`, and the item was left with no text.
- **`Cancel = True` in BeforeLabelEdit opens no edit box,** and the keys typed then went to the ListView.
  `Cancel = True` in AfterLabelEdit kept the old text.

**Code raises none of these, except through StartLabelEdit.** No ItemClick, ItemCheck or Click was raised by:
- setting Selected or SelectedItem;
- setting Checked to True or False, or setting Text;
- `ListItems.Add` or `Remove`, or setting Sorted;
- a column's Width, or EnsureVisible.

### Mouse coordinates: from the client area (2026-10-27)

**The probe:** a TreeView and a ListView with their default edges, and one of each with Appearance 0 and BorderStyle 0,
flat and borderless, each 2400 × 1500 twips. A driver on the guest's console clicked each at 21,21 and at 40,30
pixels from its outer top-left corner, from GetWindowRect. Native and p-code logged the same events, apart from where
the pointer rested when the program started.

| Control | Edge, each side, from GetClientRect | Click 21,21 px in: X, Y | Click 40,30 px in: X, Y |
|---|---|---|---|
| TreeView, Appearance 1, BorderStyle 0: the defaults | 2 px | **285, 285** | 570, 420 |
| TreeView, Appearance 0, BorderStyle 0 | none | **315, 315** | 600, 450 |
| ListView, Appearance 1, BorderStyle 1: its defaults | **3 px** | **270, 270** | 555, 405 |
| ListView, Appearance 0, BorderStyle 0 | none | 315, 315 | 600, 450 |

- **X and Y are measured from the client area, inside the edge,** in twips at 15 a pixel. A click 21 pixels in from
  the outer corner of a default TreeView is 19 pixels into its client, 285 twips. On a flat one it is 315.
- **MouseDown, MouseMove and MouseUp all report the same point** for a click.
- The ListView's default edge is 3 pixels, where the TreeView's is 2: the ListView's defaults are BorderStyle 1 with
  Appearance 1, the 3D edge and a line inside it.

#### The other two ListView edges (2026-10-28, #2730)

**The probe:** the one above, with the two TreeViews replaced by ListViews, so four ListViews, each 2400 × 1500 twips.
L3 had Appearance 1 and no BorderStyle line, which loads as 0, as "A block missing a line", under "The saved files" below, records. L4 had
Appearance 0 and BorderStyle 1. L1 and L2 were as before, measured again in the same run. Built native and as p-code,
which logged the same events. Each read back its own BorderStyle and Appearance as set; L3 read BorderStyle 0.

| ListView | Edge, each side, from GetClientRect | Click 21,21 px in: X, Y | Click 40,30 px in: X, Y |
|---|---|---|---|
| L3, Appearance 1, BorderStyle 0 | **2 px** | **285, 285** | 570, 420 |
| L4, Appearance 0, BorderStyle 1 | **1 px** | **300, 300** | 585, 435 |
| L1, Appearance 1, BorderStyle 1: its defaults | 3 px | 270, 270 | 555, 405 |
| L2, Appearance 0, BorderStyle 0 | none | 315, 315 | 600, 450 |

- **With Appearance 1 and BorderStyle 0 the edge is 2 pixels**, the TreeView's default edge, and a click lands where it
  does on a default TreeView. That is the combination both corpus ListView forms load as.
- **The edge adds up**: 2 pixels for Appearance 1's 3D edge, 1 for BorderStyle 1's line, so 3 with both, 1 with the
  line alone and none with neither.

### Label editing, in full (2026-10-27, #1085)

**The probe:**
- **The form:** ListView1 in Report view (columns `Name`, 1500 twips, and `Size`), with items `Item 1` to `Item 5`, and
  Text1 after it in tab order. A TreeView sat before it.
- **The input:** real clicks, double-clicks and keys from a driver on the guest's console. Each case set the list up
  afresh with item 2 selected and the focus on the list.
- **What was logged:** every event, with its time. A Timer logged the edit box from `LVM_GETEDITCONTROL` whenever it
  changed: its rectangle in the list's client coordinates, its text, the item's label rectangle from `LVM_GETITEMRECT`,
  the selected item's Text, and the active control.
- **The builds:** native and p-code logged the same lines, times and window handles aside. The TreeView behaved the
  same way throughout, as its own entry records.

**What starts an edit:**

| Action | Result |
|---|---|
| **Click the selected item's label**, LabelEdit 0 | MouseDown, ItemClick, MouseUp, then **BeforeLabelEdit 500 to 520 ms after MouseUp**. GetDoubleClickTime was 500 |
| Click an unselected item, then click it again | the first selects it, with no edit. The second edits it |
| **Double-click the selected label** | MouseDown, ItemClick, MouseUp, DblClick, MouseUp, and **no edit** |
| **Click the selected label, LabelEdit 1, manual** | MouseDown, ItemClick, MouseUp, and **no BeforeLabelEdit and no edit**, waited for 1.8 s. A key typed then raised the list's KeyDown |
| LabelEdit 1: click an unselected label, then click it again | the first selects it. The second raises ItemClick again, and no edit |
| LabelEdit 1: double-click the selected label | as with LabelEdit 0: DblClick, and no edit |
| **F2** | **nothing but KeyDown 113**, with LabelEdit 0 or 1 |
| StartLabelEdit, LabelEdit 0 or 1 | BeforeLabelEdit before StartLabelEdit returns, then the edit box |
| StartLabelEdit with no item selected | nothing, and no error |
| `Cancel = True` in BeforeLabelEdit | no edit box. A key typed then raised the list's KeyDown |

**In BeforeLabelEdit:**
- Cancel is an Integer, 0.
- **The edit box already exists, holding the label's text,** at 0,0 and 0 × 0. It is placed after the event returns.

**The edit box:**

| When | Edit box, in the list's client coordinates | The label |
|---|---|---|
| opened on `Item 2` | **1,30, 47 × 17**, with the text all selected | 2,31, 98 × 14: the first column, less its margins |
| after typing `abc` | **1,28, 36 × 21** | unchanged |
| after typing 30 characters | 1,28, **177 × 21**: **over the `Size` column**, not clipped to its own | unchanged |

- **The box starts 1 pixel left of the label and 1 above it,** sized to the text rather than the column, and is drawn
  with a single dark line.
- **After the first key it is 4 pixels taller and 2 pixels higher,** and from then on it follows the text's width.
  The widths, 36 and 177, were the TreeView's for the same text. That is measured, not explained.

**What Text reads during the edit: the old text.** The selected item's Text read `Item 2` while the box held `xyz`,
inside AfterLabelEdit too. It changed only after AfterLabelEdit returned.

**What ends an edit:**

| Action | AfterLabelEdit | Then |
|---|---|---|
| Enter, the text changed | yes, NewString the box's text, a String | the item takes NewString |
| Esc | **no** | the old text |
| **Click another item's label** | **yes, before that click's MouseDown** | the edit is kept, and the click goes on to select the item it hit |
| **Click Text1** | **yes**, before Text1's GotFocus | the edit is kept |
| **Tab** | yes | the edit is kept, and **the focus moves to the next control in tab order**, Text1 |
| Click Text1, the text unchanged | **no** | the focus moves |
| `NewString = "Changed"` in AfterLabelEdit | | **the item takes `Changed`**, not what was typed |
| `Cancel = True` in AfterLabelEdit | | the old text |

- **Leaving the edit keeps what was typed,** by any route but Esc.
- **NewString is the text the item will take.** A handler can change it.

### Drawing

**Report view:**
- **Row height and placement:**
  - With 16-pixel SmallIcons, rows are 17 pixels high. The first is at Top 17, under a header 17 pixels high, and at
    Left 2.
  - With no SmallIcons, rows were 14 pixels high.
  - With Checkboxes, Left is 18.
  - With HideColumnHeaders, the first row is at Top 0.
- **An item's Left and Width cover its icon and its label,** clipped to the first column. With FullRowSelect, Width is
  the whole row: 253 pixels, the three columns' widths together.
- **Text and alignment:**
  - Text too long for the first column is cut short with `...`.
  - Alignment 1 right-aligns a column's header and its cells, and 2 centres them.
  - A column's Icon is drawn at the left of its header, and the header text keeps its alignment.
- **Selection:**
  - **A selected item is highlighted on its label only,** and its icon is drawn blended with the highlight colour. The
    item with the focus has a dotted focus rectangle.
  - FullRowSelect highlights the whole row.
  - GridLines draws lines between the rows and the columns, carried on through the empty area below the last item.
- **An item's styles:**
  - Ghosted dithers the item's icon.
  - Bold makes the label bold.
  - **An item's ForeColor colours its label only.** A sub-item's ForeColor and Bold apply to its own cell.
  - A ReportIcon is drawn at the left edge of its cell, in a right-aligned or centred column too.
- **Losing the focus:** with HideSelection True, the selection is not drawn at all. With HideSelection False, the
  selected label is drawn on button-face grey.
- **Enabled False** does not grey the text, and the selected label stays highlighted. Each item's row, across the
  columns, is painted button-face grey, and the area below stays white.
- **Colours and borders:**
  - The control's ForeColor colours every label and cell that has no ForeColor of its own.
  - Appearance 0 with BorderStyle 0 draws the control flat, with no border. The header stays raised.

**Icon view, View 0,** with the 16-pixel ImageList as Icons:
- **The grid:** items sit on a grid 59 pixels across and 59 down, five to a row in the 333-pixel control, starting at
  Left 21 and Top 2.
- **An item's size:** each was 32 to 40 pixels wide and 37 high.
- **A long label:** the five-word caption was wrapped to two lines and cut short with `...`, making it 53 by 50.
  - With LabelWrap False it was one line, 133 pixels wide, drawn over its neighbour's label.
- **Arrange:**
  - **Arrange 1** laid the items out in columns down the left, and **Arrange 2** in rows across the top.
  - Both took the items in the order of where they already stood, not by Index. Arrange 1 read the old layout down each
    column, and Arrange 2 read it along each row.

**Small-icon view, View 1:**
- Items were 157 pixels apart: the widest item's 149 pixels, plus 8.
- They stayed five to a row, as in icon view, so the row ran past the right edge and a horizontal scroll bar appeared.

**List view, View 2:** one column of 17-pixel rows, each 157 pixels wide.

### The font: items, sub-items, headers and the label editor (2026-11-21, #2895, SP6)

**The question.** #2895 asked which parts of a running ListView VB6 draws in its `Font`, and whether the column headers follow it.

**The probe:**
- **The form held two report-view ListViews,** each with two columns and two items with a sub-item each.
  - The first was saved with Courier New 14.25, bold, italic, underlined and struck through.
  - The second had the default MS Sans Serif 8.25. While running, it was changed to Times New Roman 18, bold, then given a third item and a third column.
- **The program read each window's font with `WM_GETFONT` and `GetObject`:**
  - the list itself;
  - its header (`LVM_GETHEADER`);
  - the label editor's edit box (`LVM_GETEDITCONTROL`), after `StartLabelEdit` on the first item.
- **It also read the row height** (`LVM_GETITEMRECT`), and saved a picture of the form with `PrintWindow`.
- **The builds:** `/make` on vb6.exe SP6, as native code and as p-code, run on the guest's console. The two logged the same lines.

| ListView | List | Header | Label editor | Row height |
|---|---|---|---|---|
| saved Courier New 14.25, bold, italic, underline, strikethrough | Courier New, height -19, weight 700, italic, underline, strikeout | **the same** | **the same** | 23 pixels |
| default MS Sans Serif 8.25 | MS Sans Serif, height -11, weight 400 | the same | the same | 14 pixels |
| changed while running to Times New Roman 18, bold | Times New Roman, height -24, weight 700 | **the same** | **the same** | **27 pixels** |
| then given an item and a column | unchanged | unchanged | unchanged | 27 pixels |

**In the pictures:**
- **The saved ListView drew everything in its font:** its column headers, its items' labels and its sub-items all came out in Courier New, bold, italic, underlined and struck through.
- **The changed one redrew all of them in Times New Roman bold,** the headers included. The row height grew, and a label too long for its column was cut short with `...`.
- **The item and column added afterwards** drew in the same font.

**What it shows:**
- **One font serves the whole control:** items, sub-items, column headers and the label editor, with every attribute (name, size, weight, italic, underline, strikethrough).
- **A change at run time reaches all of them at once,** and the row height follows the font.

**Not measured:**
- an item's or sub-item's own `Bold`, which "Drawing" above covers;
- icon, small-icon and list views. Only report view was drawn here.

### The saved files

**The programs.**
- **The saves:** three forms of ListViews, written by hand, opened in VB6's IDE, and saved there once the form had been
  dirtied with a comment. Each block VB6 wrote is therefore its own serialisation of what it had loaded.
  - In the second form, a column's Icon Index was set and a column was inserted in the Column Headers property page
    before the save.
  - The Properties window was read for the first ListView of each form.
- **The run-time reads:** EXEs read every property back, natively and as p-code.
  - The first read the second form as written by hand, which is where the missing-line values below come from.
  - The second read VB6's own save of the third form, the round trip from VB6's writer to its reader.
- **The corpus:** VB6's saves are in `corpus/inbox-controls/saved/listview/` and `listview-columns/`.

**Double-clicked onto a form,** VB6 writes this block (corpus `defaults/`):

```
   Begin MSComctlLib.ListView ListView1 
      Height          =   750
      Left            =   2250
      TabIndex        =   5
      Top             =   1875
      Width           =   1500
      _ExtentX        =   2646
      _ExtentY        =   1323
      LabelWrap       =   -1  'True
      HideSelection   =   -1  'True
      _Version        =   393217
      ForeColor       =   -2147483640
      BackColor       =   -2147483643
      BorderStyle     =   1
      Appearance      =   1
      NumItems        =   0
   End
```

**The order VB6 writes the lines in,** whatever order they were read in: the extender's Height, Left, TabIndex, Top and
Width; `_ExtentX` and `_ExtentY`; then

| Lines |
|---|
| SortKey, View, Arrange, LabelEdit, SortOrder, Sorted, MultiSelect, LabelWrap, HideSelection, HideColumnHeaders |
| **OLEDragMode, OLEDropMode**, AllowReorder, Checkboxes, FlatScrollBar, FullRowSelect, GridLines, HotTracking, HoverSelection, PictureAlignment, TextBackground |
| `_Version` |
| Icons, SmallIcons, ColHdrIcons |
| ForeColor, BackColor, BorderStyle, Appearance, MousePointer, Enabled |
| the Font block |
| **OLEDragMode, OLEDropMode again** |
| NumItems, then one block per column |

- **OLEDragMode and OLEDropMode are written twice,** with the same values, once before AllowReorder and once after the
  Font block.
- **Three properties are saved under other names:**
  - AllowColumnReorder as `AllowReorder`;
  - ColumnHeaderIcons as `ColHdrIcons`;
  - a column's Icon as `ImageIndex`.

  Lines naming `AllowColumnReorder`, `ColumnHeaderIcons`, or a column's `Icon`, were dropped without a message.
- **SortOrder 1 and TextBackground 1 are written as `-1  'True`,** as if they were Booleans. Read back at run time, they
  are 1.
- **`_ExtentX` and `_ExtentY` are worked out again from the control's size in whole pixels.** A 5000×2500-twip control
  written by hand with 8819 and 4410 was saved with 8811 and 4419.
- **The bindings** are written as strings: `Icons = "ImageList1"`.

**Which lines are left out:**
- **LabelWrap, HideSelection, `_Version`, ForeColor, Appearance and NumItems were written in every save here, at their
  defaults too.** LabelWrap and HideSelection were seen at both values, Appearance at 0 and 1, and ForeColor at
  `&H80000008`, `&H80000012` and 255.
- **BorderStyle 0 is never written.** The line is left out, with Appearance 0 or 1.
- **BackColor `&H8000000F` was left out.**
- **Every other line is written only when off its default.** SortOrder 0 and TextBackground 0, written by hand, were
  dropped.

**A block missing a line** loads as follows, read at run time from a block with only its size and `_Version`:

| Property | Loaded as |
|---|---|
| View | 0 |
| LabelWrap, HideSelection | True |
| **BorderStyle** | **0**, no border, though a new control starts at 1 |
| Appearance | 1 |
| **BackColor** | **`&H8000000F`**, button face, though a new control starts at `&H80000005` |
| **ForeColor** | **`&H80000012`**, button text, though a new control starts at `&H80000008` |
| everything else | its default, as listed under Defaults |

Saved again, that block came back with LabelWrap, HideSelection, `ForeColor = -2147483630`, Appearance 1 and
NumItems 0 written, and no BackColor or BorderStyle.

**The columns:**

```
      NumItems        =   2
      BeginProperty ColumnHeader(1) {BDD1F052-858B-11D1-B16A-00C0F0283628} 
         Key             =   "name"
         Object.Tag             =   "first"
         Text            =   "Name"
         Object.Width           =   2000
         ImageIndex      =   1
      EndProperty
      BeginProperty ColumnHeader(2) {BDD1F052-858B-11D1-B16A-00C0F0283628} 
         Alignment       =   1
         SubItemIndex    =   1
         Key             =   "size"
         Object.Tag             =   "second"
         Text            =   "Size"
         Object.Width           =   1000
         ImageIndex      =   3
      EndProperty
```

- **The block structure:**
  - There is one flat block per column after NumItems, with the ColumnHeader coclass's GUID.
  - A nested `BeginProperty ColumnHeaders` block, in the style of the Toolbar's Buttons, was ignored, and saved as
    `NumItems = 0`.
- **The lines in a column block:**
  - They go in the order Alignment, SubItemIndex, Key, `Object.Tag`, Text, `Object.Width`, ImageIndex, each only when
    off its default.
  - Bare `Width` and `Tag` lines are read as well, and saved as `Object.Width` and `Object.Tag`.
  - Position is not saved.
- **`Object.Width` is HIMETRIC,** as a StatusBar panel's is, and unlike a Toolbar placeholder's, which is twips:
  - 2000 read back as 1133.858 twips, and 1800 as 1020.472.
  - The property page showed 1800 as 1020.47.
  - A column inserted in the page got 1440 twips, and was saved as **2540**.
- **A column with no `Object.Width` line is 1440 HIMETRIC,** 816.378 twips. VB6 left out a hand-written 1440.
  `Object.Width = 0` is written.
- **Inserting a column** in the page at Index 2 gave it SubItemIndex 1, and moved the later columns' SubItemIndex up by
  one, as `ColumnHeaders.Add` does at run time.
- **Nothing in the file holds ListItems.** The property pages have no page for them.
- **Not measured:** Picture, the background picture, and MouseIcon, the two properties that go to the `.frx`.

**In the IDE:**
- **The property pages:** General, Image Lists, Sorting, Column Headers, Color, Font and Picture.
- **Where the settings live:**
  - The Properties window lists AllowColumnReorder under that name.
  - Icons, SmallIcons and ColumnHeaderIcons are set only on the Image Lists page.
  - The columns are set only on the Column Headers page, where Width is shown in twips.
- **At design time, the control draws its Name as text at the top left, and no column headers,** even in report view.
  With Checkboxes, a box is drawn before the name. The text is in the control's Font and ForeColor, on its BackColor.

### In HexIDE

The #1085 object model implements ListItems, ColumnHeaders, ListSubItems and column-bounded SubItems, Text defaults,
Long counts/indexes, keys, item string tags, selection and checkbox state, measured properties, sorting and FindItem.
Sorted additions wait for a dispatcher turn, including DoEvents. It draws text in all four views, Report headers and
subitems, selection/focus and checkboxes. Mouse input, the measured navigation events and cancellable label editing
are implemented. Part C loads text-only saved properties and flat columns, including the distinct file
defaults and HIMETRIC widths; C2 carries saved own-property runs and flat columns verbatim while writing
designer extender edits and resize extents. Both corpus saves round-trip with their companions. Own-property
and column editing remains unavailable; the canonical edit writer for those properties is still to come. The
designer previews the name and optional checkbox without resolving ImageList bindings. ListView ImageList binding
remains unimplemented after merging #1083. Unmeasured conversions,
member edges and error descriptions are refused rather than supplied with inferred values; see MISSING_LANGUAGE.md's
ListView implementation
boundaries, including the unresolved SortOrder timing. These are implementation notes, not additional measurements.

### Two texts that differ only in their punctuation (2026-12-25, #8223, `/make`, native and p-code, SP6)

**The question.** The Sorting rows above have a hyphen or an apostrophe count for nothing except to break a tie. Which way does it break when both texts have one?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, MSCOMCTL.OCX 6.01.9782. A ListView in report view with `Sorted` True. Each pair was
added in both orders, with `SortOrder` ascending and descending, then `Refresh`, and `ListItems(1)` and `(2)` were read. The same two texts went to `StrComp` with
`vbTextCompare`, and to Windows' `lstrcmpi`. Native and p-code logged the same lines.

| The pair | Ascending | `StrComp`, text | by character code |
|---|---|---|---|
| `coop`, `co-op` | `coop`, `co-op` | -1 | 1 |
| `co-op`, `co'op` | `co'op`, `co-op` | 1 | 1 |
| `co-op`, `coo-p` | `coo-p`, `co-op` | 1 | -1 |
| `co'op`, `coo'p` | `coo'p`, `co'op` | 1 | -1 |
| `co-op`, `c-o-op` | `co-op`, `c-o-op` | -1 | 1 |
| `co'op`, `c'o'op` | `co'op`, `c'o'op` | -1 | 1 |
| `co-op`, `Co'op` | `Co'op`, `co-op` | 1 | 1 |
| `Co-op`, `co'op` | `co'op`, `Co-op` | 1 | -1 |
| `co-op`, `CO-OP` | as added | 0 | 1 |
| `co-op`, `co--op` | `co-op`, `co--op` | -1 | 1 |
| `co-'op`, `co'-op` | `co'-op`, `co-'op` | 1 | 1 |
| `-coop`, `coop-` | `coop-`, `-coop` | 1 | -1 |
| `co-op`, `co op` | `co op`, `co-op` | 1 | 1 |
| `co-op`, `co_op` | `co_op`, `co-op` | 1 | -1 |
| `co-op`, `co.op` | `co.op`, `co-op` | 1 | -1 |
| `co-op`, `coop'` | `coop'`, `co-op` | 1 | -1 |
| `c-oop`, `co'op` | `co'op`, `c-oop` | 1 | -1 |
| `c'oop`, `co-op` | `co-op`, `c'oop` | 1 | -1 |

- **The order is `StrComp`'s with `vbTextCompare`,** in all 18 pairs, and descending is its reverse. `lstrcmpi` gave the same signs.
  (discriminating: `co-op`, `coo-p`; rules out breaking the tie by character code)
- **Read from the left, the text whose mark comes later goes first,** `coo-p` before `co-op`. With the marks in one place, an apostrophe goes before a hyphen. With the same
  letters, one mark goes before two. (scope: the rows above)
- **Two texts that `StrComp` calls equal keep the order they were added in,** ascending and descending alike: `co-op` and `CO-OP`.
- **A space, an underscore and a full stop aren't like a hyphen.** They count where they stand, and go before the letters.

Nine of them in one ascending list: `co-o`, `coop`, `coop'`, `coo-p`, `co'op`, `co-op`, `Co-op`, `c-o-op`, `coops`.

**Not measured:** another locale; a sort by a sub-item; punctuation other than these; texts over 127.

**In HexIDE,** by #8223, run on main on 2026-12-23: the second `Add` of such a pair stops the program.
