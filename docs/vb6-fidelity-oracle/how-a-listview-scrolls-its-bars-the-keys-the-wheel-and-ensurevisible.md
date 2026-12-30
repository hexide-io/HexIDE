## How a ListView scrolls: its bars, the keys, the wheel, `EnsureVisible`, and what `Top` and `HitTest` say then (2026-12-30, #9272, #1085, `/make`, native and p-code, SP6)

**The question.** When a ListView of MSCOMCTL.OCX shows a scroll bar, how far each step goes in the four views, which keys and statements move the list, and what an item's place is afterwards. HexIDE's ListView doesn't scroll at all (#9272).

**The probe.** 111 small lists on a signed-in desktop at 100%, Windows 10, MS Sans Serif 8.25, on a form with ScaleMode 3. The list is 300 by 200 pixels with a border of 3, so its inside is 294 by 194. Its items are `Row 001`, `Row 002` and so on, mostly 100, without pictures: a row is 14 pixels high, the header 17. After each step the program read the window's two bars (`GetScrollInfo`), the first item (`LVM_GETTOPINDEX`), `GetFirstVisible`, `SelectedItem` and the events that came. Keys, wheel and clicks were messages posted to the control, and the bars' steps were sent to it. Native and p-code gave the same 477 lines.

### Report

**P is the number of whole rows that fit:** the inside's height without the header and without the lower bar, divided by a row's height, rounded down. Here (194 - 17) / 14, so 12, and 11 with the bar.

| | |
|---|---|
| The bar at the right | when there are more than P rows: with 13, not with 12. It takes 17 pixels of the width |
| The bar at the bottom | when the columns together are more than 2 pixels wider than the inside: with 400, not with 296 in 294. It takes 17 pixels of the height, so P can get smaller, and then the other bar comes too |
| It scrolls | **by whole rows.** The last position has the last row at the bottom, whole: with 100 rows and P = 12 the first one is then row 89 |
| One step of the bar, and a page | 1 row, and P rows |
| The wheel | **3 rows for a notch of 120,** but at most P - 1, and at least 1. Half a notch does nothing, the second half does. It works without the focus on the list, and on a disabled one, when the message reaches it |
| Along the bottom | 6 pixels a step, and as much as is seen for a page |

**`EnsureVisible`** moves the list as little as possible. A row below comes to the bottom, whole; one above comes to the top; one that's seen whole moves nothing, and one that's cut at the bottom does. It doesn't move the list sideways, doesn't select, and gives True.

**The keys** select an item and then move the list as `EnsureVisible` does. Each raises KeyDown, ItemClick and KeyUp, in this order:

| | |
|---|---|
| Down, Up | the next one, from the selected item on, **also when that isn't in sight:** the list jumps back to it. Down on the last item and Up on the first raise no ItemClick |
| Home, End | the first and the last |
| PageDown | the last row that is seen whole. If that's the selected one already, P - 1 further, at least 1, so the old one is now at the top |
| PageUp | the same the other way round |
| Left, Right | the list goes 6 pixels sideways. The selected item stays, and its ItemClick comes all the same |
| Space | nothing moves |

PageUp on the first item and PageDown on the last raise ItemClick too.

**A click on the last row, when it's cut,** selects it and doesn't move the list.

**What the program does while the list is scrolled:**

| | |
|---|---|
| Rows added, wherever, or removed | the position stays the same number, so the rows in it may be others. A new row at the end isn't scrolled to |
| So many removed that the position is beyond the end | the last position there is |
| `Clear` | the start |
| `Sorted` | the position stays |
| `SelectedItem =`, `Selected = True`, `Checked`, `Text`, `FindItem`, `Refresh`, hidden and shown | nothing moves |
| `StartLabelEdit` | the row comes into sight |
| Another `View`, also when it's set back | the start |
| A higher list | the position stays, except at the end: then no room is left empty, and more rows are seen above |
| A lower one, a wider or a narrower one | the position stays |
| Narrower columns, or one taken away, while the list is moved to the right | as far to the left as is needed to leave no room empty |
| `EnsureVisible` while the list is hidden | is kept |

### List

It scrolls sideways, **by whole columns,** and has no bar at the right. A column here has 12 items (177 / 14) and is 96 pixels wide, so 3 columns fit whole.

- The bar comes when the items need more columns than fit whole: with 41 items, not with 29.
- A step is one column and a page as many as fit. The wheel goes 3 columns, but at most one less than fit.
- Left and Right select the item beside, 12 away. PageDown and PageUp go 36 items on or back, and where that's beyond the end, to the same line of the last column.
- With another height the number of items in a column changes, and the position goes on counting columns: the third column stays the first that's seen, with other items in it.
- A row added at 1 brings the list back to the start. In Report it doesn't.

### Icon and small icon

They scroll **by pixels,** and have both bars when they need them. The inside's size + 2 is a page.

- **A step is 21 pixels in both, a notch of the wheel 63.**
- `EnsureVisible` and the keys move the list so far that the item is just seen: up to its top edge (in icon view 2 pixels less, the cell's top), or down to the bottom edge of its label.
- Left and Right go to the item beside, Up and Down to the one above and below. PageDown goes as many whole lines on as fit, in the same place of the line: 4 lines of 43 in icon view, 13 of 14 in small icon. Where that's beyond the end, the last item.
- A row added at 1 arranges all anew and brings the list back to the start.
- Wider or narrower, the items stay where they are; then a bar comes at the bottom.

### `GetFirstVisible`, an item's place, and `HitTest`

- **`GetFirstVisible`** is the item at the top in Report and List. In the other two views it's the first one in the first line of which at least half is seen: at 63 the line from 56 to 70 counts, at 65 it doesn't. That fits all 144 positions that I read.
- **`Left`, `Top`, `Width` and `Height` of an item** are counted from the list's inside, in the form's units, **and change when the list scrolls:** row 1 had Top 17, under the header, and -515 with row 39 at the top. Items out of sight have a place too. They're whole pixels taken through hundredths of a millimetre, so 17 reads 17.00788 and 14 reads 13.98425.
- **`HitTest` finds what is drawn,** below.

### `HitTest`, and `Left`, `Top`, `Width`, `Height` in the four views

**The second probe** (2026-12-30, 239 rows, native and p-code alike). A list of four items (`beta`, `Alpha`, `gamma 10`, `delta`) on a form in twips, without pictures and with ones of 16 and 32, with and without `Checkboxes` and `FullRowSelect`. `HitTest` was asked for each pixel along two lines across and four down. The numbers here are pixels.

| | Item 1 is found across | and down |
|---|---|---|
| Report | 2 to 30, its label | 4 to 30 |
| Report, pictures of 16 | 2 to 46 | 1 to 33 |
| Report, pictures of 32 | 2 to 62 | 0 to 49 |
| Report, pictures of 16, `Checkboxes` | 3 to 15, the box, and 18 to 62 | 1 to 33 |
| Report, `FullRowSelect` | 0 to 200, the three columns | as without it |
| List, pictures of 16 | 0 to 40 | 0 to 16 |
| Small icon, pictures of 16 | 0 to 40 | 0 to 16 |
| Icon, pictures of 16, at 21 to 36 | 13 to 44 beside the picture | 0 to 19 and 22 to 36 |
| Icon, pictures of 32, at 21 to 52 | 13 to 60 beside the picture, 25 to 49 on the label | 0 to 35 and 38 to 52 |

- **It takes the picture and the label, on the row's whole height, and nothing beside them,** but with `FullRowSelect` the row. In icon view the picture counts 8 pixels further to each side.
- **It doesn't know of the header.** The rows go on upwards behind it, so a point there gives the item that would be there: 38 when 39 is the first. At the start it's item 1, up to one pixel less than a row above it.
- **It takes twips,** on a form in pixels too. A text that's a number is taken, Empty is 0, Null is error 13, a third argument 450.

| An item's | Left, Top | Width, Height |
|---|---|---|
| Report, pictures of 16 | 2, 17 | 45, 17: from the picture's left edge to the label's right one, and the row |
| Report, `Checkboxes` | 18, 17 | the same |
| Report, `FullRowSelect` | 2, 17 | 201, 17: the columns together |
| List, pictures of 16 | 0, 0 | 112, 17: the column |
| Small icon, pictures of 16 | 0, 0 | 41, 17 |
| Icon, pictures of 16 | 21, 2 | 32, 37 |
| Icon, pictures of 32 | 21, 2 | 48, 53 |

- On a form in twips these read 30.04725, 255.1181, 675.2126 and so on: whole pixels through hundredths of a millimetre.
- **In icon and small-icon view `Left =` and `Top =` move the item** to that place, and the others stay. In Report they're taken and do nothing. `Width =` and `Height =` are error 383.

### Measured, with no rule I'd defend

- **After `Checkboxes = True` with a row out of sight,** `GetFirstVisible` gave row 32 with 39 at the top, and 73 with 89.
- **After `Font.Size = 14`** with 38 rows above, 21 were above.
- **Without a header, 14 rows of 14 pixels in 194** brought no bar, though 13 fit whole. The 14th had been added after `HideColumnHeaders`.
- **A list too low for one row** jumped one row too far with Down and with `EnsureVisible`.
- **In List, before anything had scrolled it,** the bar's page was 5 columns, as if they were narrower, and 3 afterwards.
