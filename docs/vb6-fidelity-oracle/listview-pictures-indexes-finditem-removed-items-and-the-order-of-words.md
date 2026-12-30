## ListView: pictures, indexes, `FindItem`, removed items and the order of words (2026-12-28, #1085, `/make`, native and p-code, SP6)

**The question.** What the ListView of MSCOMCTL.OCX does with values, counts and items it wasn't made for, and how it sorts two words that differ only in punctuation.

**The probe.** 1086 rows, each on a new form, on a signed-in desktop. The list has three columns, `c1` to `c3`, and four items, `k1` to `k4`: beta, Alpha, gamma 10, delta, each with two ListSubItems (`s1`, `t1` and so on) and a Tag (`tag1`). `I1` is an ImageList with two pictures, `k1` and `k2`, `I2` one of 32 by 32, `I0` an empty one. **The native build gave the same in every row.**

**A trap for whoever measures this:** without a desktop, in a service's session, `ColumnHeaders.Add` with a width raises error 11, `Division by zero`. The column is there all the same. On a desktop there's no error.

### The rules that the tables show

- **`Icons`, `SmallIcons` and `ColumnHeaderIcons`** take an ImageList with `Set` and without. An empty one is 35613, any other object 35610, a number, a text or Null 424.
- **A new ImageList, or Nothing, sets the pictures of all items back to 0.**
- **A picture's number or key is checked when it's given:** 35600 for a number that isn't there, -1 among them, 35601 for a key, 35603 for `""` and Null. Without an ImageList everything but 0 and Empty is 35613.
- **0 and Empty take the picture away.** What a ListItem or a ListSubItem was given is read back as it was, with its type: 2.5 reads 2.5. A ColumnHeader reads an Integer.
- **An index is a key when it's a text, and keys depend on case.** `ListItems("2")` is 35601. `SubItems` takes numbers only, also as a text, and is 380 outside the columns.
- **`FindItem` wants the whole text unless it's told otherwise,** and doesn't look at case. **Partly, it finds only the start,** and only with `lvwText`: `"s"` in the ListSubItems and `"tag"` in the Tags find nothing. The place to start from is a number, a key is 13.
- **A Tag that is Null, an object or an array, on the way to the one that's looked for:** `FindItem` didn't come back in 45 seconds.
- **`SelectedItem =`** ignores an item of another ListView without an error. **`LV.SelectedItem = "k2"` without `Set` changes the text of the selected item.** After `Remove` the item in its place is selected.
- **A removed item still knows what's its own:** `Text`, `Key`, `Tag`, `Bold`, `ToolTipText`, the pictures and its ListSubItems. What the list knows is 35605: `Index`, `Selected`, `Checked`, `Ghosted`, its place and size, `SubItems`. `Clear` does the same as `Remove`.
- **`Refresh` and `StartLabelEdit` as a value** are Empty, `EnsureVisible` is a Boolean.
- **`SortKey`** beyond the last column is 380.
- `ForeColor` of an item is an unsigned Long, which a Variant holds and `&` doesn't take.

### The lists and the pictures' numbers, asked again (2026-12-30, #9271)

189 more rows on a signed-in desktop, native and p-code alike, of which six don't compile (a number or a text given to `Icons` is "Type mismatch"; from a Variant it's 424).

- **The first list given to a member also sets the numbers to 0,** so an item that was there before reads Integer 0 and no longer Empty. An item added afterwards without a picture reads Empty.
- **The same list given again changes nothing,** with `Set`, without, and as `Set LV.Icons = LV.Icons`.
- **A wrong object (35610) takes the bound list away:** the member is `Nothing` afterwards, but the items keep their numbers. **An empty ImageList (35613) does the opposite:** the old list stays bound, and the numbers are 0. 424 changes nothing.
- **A `ReportIcon` keeps its number** through another list, `Nothing` and the 35613.
- **A number of any type is kept as given:** Long 1, Byte 1, Single 1.6 (picture 2), Currency 2.5, Decimal 1, Date, `False` (no picture). `True` is 35600.
- **`ColumnHeaders.Add` and `ListSubItems.Add`** take and refuse the same as `ListItems.Add`. `Nothing` and a control are 35603. A refused `Add` adds nothing. A column keeps a number as an Integer, rounded, and Empty as 0.
- **Without a list,** whatever rounds to 0 is taken, `0.4` and `False` too, and Empty. Everything else is 35613, also `"0"`, `CVErr(5)`, Null and an object.
- **While an ImageList is bound:** `ListImages.Add` at the end works, and the new number can be used. `Add 1, …`, `Remove` and `Clear` are 35617, and `ImageWidth = 24` is 35611. After the ListView was given `Nothing` or another list, `Clear` works, unless a second member still has it.
- **A form saved with an ImageList that has no pictures loads,** with all three members bound to it, whether the list comes before or after the ListView in the file. Pictures added by code can be used at once. Before that a number is 35613.

### The order of words

471 pairs, each added in both orders. **Upper and lower case are equal, and so are `ß` and `ss`, `æ` and `ae`:** these stay in the order they came in (`co-op` and `CO-OP`, `e` and `E`, `ß` and `ss`, `ae` and `æ`, `A` and `a`). Everything else has one order:

- `12`, `1'2`, `1-2`, `a b`, `a(b`, `a.b`, `a_b`, `ab`, `a'b`, `a-b`, `a-c`, `co op`, `co.op`, `co_op`, `coop`, `coop-`, `coo-p`, `co'op`, `co-op`, `CO-OP`, `co-'op`, `co--op`, `c-oop`, `'coop`, `-coop`.
- nothing, `#`, `$5`, `_`, `~`, `10`, `5`, `9`, `A`, `a`, `ae`, `æ`, `e`, `E`, `é`, `eé`, `ß`, `ss`, `Z`.

**So `-` and `'` don't count at first, and decide only between words that are equal without them:** then none comes before one, `'` before `-`, and one further back in the word before one further to the front. Every other mark counts, and comes before digits, and they before letters.

### The tables

On the left what VB6 reads after the statement, with the error before it if there was one.

**Icons, a value**

| VB6 | |
|---|---|
| error 424, "Nothing" | `5`, `"x"`, `Null`, `Empty` |

**Icons, an object**

| VB6 | |
|---|---|
| "I1" | `Set LV.Icons = I1` |
| error 35613, "Nothing" | `Set LV.Icons = I0` |
| "I2" | `Set LV.Icons = I2` |
| "Nothing" | `Set LV.Icons = Nothing` |
| error 35610, "Nothing" | `Set LV.Icons = Text1`, `Set LV.Icons = F`, `Set LV.Icons = New Collection`, `Set LV.Icons = LV` |

**Icons = I1 without Set**

| VB6 | |
|---|---|
| "I1" | `LV.Icons = I1` |

**Icons, another list after the first**

| VB6 | |
|---|---|
| "I2 item 1: Integer 0 Empty header Integer 0" | `LV.ListItems(1).Icon = 1 : Set LV.Icons = I2`, `LV.ListItems(1).Icon = 2 : Set LV.Icons = I2`, `LV.ListItems(1).Icon = "k2" : Set LV.Icons = I2` |
| "Nothing item 1: Integer 0 Empty header Integer 0" | `LV.ListItems(1).Icon = 1 : Set LV.Icons = Nothing` |
| "I1 item 1: Integer 0 Empty header Integer 0" | `Set LV.Icons = I2 : LV.ListItems(1).Icon = 1 : Set LV.Icons = I1` |
| error 35613 | `Set LV.Icons = I0 : Set LV.Icons = I1`, `Set LV.Icons = I0 : Set LV.Icons = Nothing` |
| error 35613, "I1 item 1: Integer 0 Empty header Integer 0" | `LV.ListItems(1).Icon = 1 : Set LV.Icons = I0` |

**ListItems(1).Icon = , list bound**

| VB6 | |
|---|---|
| 1 | `w = 1 : LV.ListItems(1).Icon = w`, `w = CLng(1) : LV.ListItems(1).Icon = w` |
| 2 | `w = 2 : LV.ListItems(1).Icon = w`, `w = CDbl(2) : LV.ListItems(1).Icon = w` |
| error 35600, 0 | `w = 3 : LV.ListItems(1).Icon = w`, `w = -1 : LV.ListItems(1).Icon = w`, `w = True : LV.ListItems(1).Icon = w` |
| 0 | `w = 0 : LV.ListItems(1).Icon = w` |
| 2.5 | `w = 2.5 : LV.ListItems(1).Icon = w` |
| 0.4 | `w = 0.4 : LV.ListItems(1).Icon = w` |
| "k1" | `w = "k1" : LV.ListItems(1).Icon = w` |
| error 35601, 0 | `w = "K1" : LV.ListItems(1).Icon = w`, `w = "nope" : LV.ListItems(1).Icon = w`, `w = "1" : LV.ListItems(1).Icon = w`, `w = "2" : LV.ListItems(1).Icon = w`, `w = CVErr(5) : LV.ListItems(1).Icon = w` |
| error 35603, 0 | `w = "" : LV.ListItems(1).Icon = w`, `w = Null : LV.ListItems(1).Icon = w`, `w = Array(1) : LV.ListItems(1).Icon = w`, `w = 1E+10 : LV.ListItems(1).Icon = w` |
| Empty | `w = Empty : LV.ListItems(1).Icon = w` |
| Byte 1 | `w = CByte(1) : LV.ListItems(1).Icon = w` |

**ListItems(1).Icon = , no list bound**

| VB6 | |
|---|---|
| error 35613, Empty | `1`, `"k1"`, `""`, `Null` |
| 0 | `0` |
| Empty | `Empty` |

**ListItems(1).Icon = , cleared after 2**

| VB6 | |
|---|---|
| 0 | `LV.ListItems(1).Icon = 2 : w = 0 : LV.ListItems(1).Icon = w` |
| error 35603, 2 | `LV.ListItems(1).Icon = 2 : w = "" : LV.ListItems(1).Icon = w` |
| Empty | `LV.ListItems(1).Icon = 2 : w = Empty : LV.ListItems(1).Icon = w` |
| error 35600, 2 | `LV.ListItems(1).Icon = 2 : w = -1 : LV.ListItems(1).Icon = w`, `LV.ListItems(1).Icon = 2 : w = 3 : LV.ListItems(1).Icon = w` |

**ColumnHeaders(1).Icon = , list bound**

| VB6 | |
|---|---|
| 1 | `Set LV.ColumnHeaderIcons = I1 : w = 1 : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = CLng(1) : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = CByte(1) : LV.ColumnHeaders(1).Icon = w` |
| 2 | `Set LV.ColumnHeaderIcons = I1 : w = 2 : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = 2.5 : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = CDbl(2) : LV.ColumnHeaders(1).Icon = w` |
| error 35600, 0 | `Set LV.ColumnHeaderIcons = I1 : w = 3 : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = -1 : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = True : LV.ColumnHeaders(1).Icon = w` |
| 0 | `Set LV.ColumnHeaderIcons = I1 : w = 0 : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = 0.4 : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = Empty : LV.ColumnHeaders(1).Icon = w` |
| "k1" | `Set LV.ColumnHeaderIcons = I1 : w = "k1" : LV.ColumnHeaders(1).Icon = w` |
| error 35601, 0 | `Set LV.ColumnHeaderIcons = I1 : w = "K1" : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = "nope" : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = "1" : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = "2" : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = CVErr(5) : LV.ColumnHeaders(1).Icon = w` |
| error 35603, 0 | `Set LV.ColumnHeaderIcons = I1 : w = "" : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = Null : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = Array(1) : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : w = 1E+10 : LV.ColumnHeaders(1).Icon = w` |

**ColumnHeaders(1).Icon = , no list bound**

| VB6 | |
|---|---|
| error 35613, 0 | `1`, `"k1"`, `""`, `Null` |
| 0 | `0`, `Empty` |

**ColumnHeaders(1).Icon = , cleared after 2**

| VB6 | |
|---|---|
| 0 | `Set LV.ColumnHeaderIcons = I1 : LV.ColumnHeaders(1).Icon = 2 : w = 0 : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : LV.ColumnHeaders(1).Icon = 2 : w = Empty : LV.ColumnHeaders(1).Icon = w` |
| error 35603, 2 | `Set LV.ColumnHeaderIcons = I1 : LV.ColumnHeaders(1).Icon = 2 : w = "" : LV.ColumnHeaders(1).Icon = w` |
| error 35600, 2 | `Set LV.ColumnHeaderIcons = I1 : LV.ColumnHeaders(1).Icon = 2 : w = -1 : LV.ColumnHeaders(1).Icon = w`, `Set LV.ColumnHeaderIcons = I1 : LV.ColumnHeaders(1).Icon = 2 : w = 3 : LV.ColumnHeaders(1).Icon = w` |

**ListItems(1).ListSubItems(1).ReportIcon = , list bound**

| VB6 | |
|---|---|
| 1 | `Set LV.SmallIcons = I1 : w = 1 : LV.ListItems(1).ListSubItems(1).ReportIcon = w`, `Set LV.SmallIcons = I1 : w = CLng(1) : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| 2 | `Set LV.SmallIcons = I1 : w = 2 : LV.ListItems(1).ListSubItems(1).ReportIcon = w`, `Set LV.SmallIcons = I1 : w = CDbl(2) : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| error 35600, Empty | `Set LV.SmallIcons = I1 : w = 3 : LV.ListItems(1).ListSubItems(1).ReportIcon = w`, `Set LV.SmallIcons = I1 : w = -1 : LV.ListItems(1).ListSubItems(1).ReportIcon = w`, `Set LV.SmallIcons = I1 : w = True : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| 0 | `Set LV.SmallIcons = I1 : w = 0 : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| 2.5 | `Set LV.SmallIcons = I1 : w = 2.5 : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| 0.4 | `Set LV.SmallIcons = I1 : w = 0.4 : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| "k1" | `Set LV.SmallIcons = I1 : w = "k1" : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| error 35601, Empty | `Set LV.SmallIcons = I1 : w = "K1" : LV.ListItems(1).ListSubItems(1).ReportIcon = w`, `Set LV.SmallIcons = I1 : w = "nope" : LV.ListItems(1).ListSubItems(1).ReportIcon = w`, `Set LV.SmallIcons = I1 : w = "1" : LV.ListItems(1).ListSubItems(1).ReportIcon = w`, `Set LV.SmallIcons = I1 : w = "2" : LV.ListItems(1).ListSubItems(1).ReportIcon = w`, `Set LV.SmallIcons = I1 : w = CVErr(5) : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| error 35603, Empty | `Set LV.SmallIcons = I1 : w = "" : LV.ListItems(1).ListSubItems(1).ReportIcon = w`, `Set LV.SmallIcons = I1 : w = Null : LV.ListItems(1).ListSubItems(1).ReportIcon = w`, `Set LV.SmallIcons = I1 : w = Array(1) : LV.ListItems(1).ListSubItems(1).ReportIcon = w`, `Set LV.SmallIcons = I1 : w = 1E+10 : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| Empty | `Set LV.SmallIcons = I1 : w = Empty : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| Byte 1 | `Set LV.SmallIcons = I1 : w = CByte(1) : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |

**ListItems(1).ListSubItems(1).ReportIcon = , no list bound**

| VB6 | |
|---|---|
| error 35613, Empty | `1`, `"k1"`, `""`, `Null` |
| 0 | `0` |
| Empty | `Empty` |

**ListItems(1).ListSubItems(1).ReportIcon = , cleared after 2**

| VB6 | |
|---|---|
| 0 | `Set LV.SmallIcons = I1 : LV.ListItems(1).ListSubItems(1).ReportIcon = 2 : w = 0 : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| error 35603, 2 | `Set LV.SmallIcons = I1 : LV.ListItems(1).ListSubItems(1).ReportIcon = 2 : w = "" : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| Empty | `Set LV.SmallIcons = I1 : LV.ListItems(1).ListSubItems(1).ReportIcon = 2 : w = Empty : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |
| error 35600, 2 | `Set LV.SmallIcons = I1 : LV.ListItems(1).ListSubItems(1).ReportIcon = 2 : w = -1 : LV.ListItems(1).ListSubItems(1).ReportIcon = w`, `Set LV.SmallIcons = I1 : LV.ListItems(1).ListSubItems(1).ReportIcon = 2 : w = 3 : LV.ListItems(1).ListSubItems(1).ReportIcon = w` |

**ListItems.Add with an image**

| VB6 | |
|---|---|
| "5 Integer 1 Empty" | `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", 1` |
| "5 Integer 0 Empty" | `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", 0` |
| error 35600, "4 Integer 0 Integer 0" | `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", 3`, `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", -1`, `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", , 3`, `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", , -1` |
| "5 String k1 Empty" | `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", "k1"` |
| error 35601, "4 Integer 0 Integer 0" | `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", "nope"`, `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", , "nope"` |
| error 35603, "4 Integer 0 Integer 0" | `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", ""`, `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", Null`, `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", , ""`, `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", , Null` |
| "5 Empty Empty" | `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", Empty`, `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", , Empty` |
| "5 Double 2.5 Empty" | `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", 2.5` |
| "5 Empty Integer 1" | `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", , 1` |
| "5 Empty Integer 0" | `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", , 0` |
| "5 Empty String k1" | `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", , "k1"` |
| "5 Empty Double 2.5" | `Set LV.SmallIcons = I1 : LV.ListItems.Add , , "n", , 2.5` |

**ListItems.Add with an image, no list**

| VB6 | |
|---|---|
| error 35613, 4 | `LV.ListItems.Add , , "n", 1`, `LV.ListItems.Add , , "n", "k1"`, `LV.ListItems.Add , , "n", ""` |
| 5 | `LV.ListItems.Add , , "n", 0` |

**ListItems(index)**

| VB6 | |
|---|---|
| "beta" | `1` |
| error 35600 | `0`, `5`, `-1`, `True` |
| "delta" | `4` |
| "Alpha" | `2.5`, `"k2"`, `CDbl(2)`, `CByte(2)` |
| error 35601 | `"K2"`, `"nope"`, `"2"`, `Empty`, `CVErr(5)` |
| error 35603 | `""`, `Null`, `Array(1)`, `1E+10` |

**ListItems.Remove**

| VB6 | |
|---|---|
| 3 | `LV.ListItems.Remove 1`, `LV.ListItems.Remove 2.5` |
| error 35600, 4 | `LV.ListItems.Remove 0`, `LV.ListItems.Remove 9` |
| error 35601, 4 | `LV.ListItems.Remove "nope"`, `LV.ListItems.Remove "2"`, `LV.ListItems.Remove Empty` |
| error 35603, 4 | `LV.ListItems.Remove Null` |

**ListItems, counts of arguments, late-bound**

| VB6 | |
|---|---|
| error 450 | `Set o = LV.ListItems : r = o.Item()`, `Set o = LV.ListItems : r = o.Item(1, 2)`, `Set o = LV.ListItems : r = o(1, 2)`, `Set o = LV.ListItems : o.Remove : r = o.Count`, `Set o = LV.ListItems : o.Remove 1, 2 : r = o.Count`, `Set o = LV.ListItems : o.Clear 1 : r = o.Count`, `Set o = LV.ListItems : o.Add 1, "z1", "a", 1, 1, 1, 1, 1 : r = o.Count` |
| 4 | `Set o = LV.ListItems : r = o.Count` |
| error 451 | `Set o = LV.ListItems : r = o.Count(1)` |
| 0 | `Set o = LV.ListItems : o.Clear : r = o.Count` |
| 5 | `Set o = LV.ListItems : o.Add : r = o.Count` |
| "IListItems" | `Set o = LV.ListItems : r = TypeName(o)` |
| error 438 | `Set o = LV.ListItems : r = o.Nope` |
| "IListItem" | `Set o = LV.ListItems : r = TypeName(o.Item(1))`, `Set o = LV.ListItems : r = TypeName(o.Add())` |
| "1,2,3,4," | `Set o = LV.ListItems : For Each e In o: r = r & e.Index & ",": Next` |

**ColumnHeaders(index)**

| VB6 | |
|---|---|
| "One" | `1` |
| error 35600 | `0`, `5`, `4`, `-1`, `True` |
| "Two" | `2.5`, `"c2"`, `CDbl(2)`, `CByte(2)` |
| error 35601 | `"C2"`, `"nope"`, `"2"`, `Empty`, `CVErr(5)` |
| error 35603 | `""`, `Null`, `Array(1)`, `1E+10` |

**ColumnHeaders.Remove**

| VB6 | |
|---|---|
| 2 | `LV.ColumnHeaders.Remove 1`, `LV.ColumnHeaders.Remove 2.5` |
| error 35600, 3 | `LV.ColumnHeaders.Remove 0`, `LV.ColumnHeaders.Remove 9` |
| error 35601, 3 | `LV.ColumnHeaders.Remove "nope"`, `LV.ColumnHeaders.Remove "2"`, `LV.ColumnHeaders.Remove Empty` |
| error 35603, 3 | `LV.ColumnHeaders.Remove Null` |

**ColumnHeaders, counts of arguments, late-bound**

| VB6 | |
|---|---|
| error 450 | `Set o = LV.ColumnHeaders : r = o.Item()`, `Set o = LV.ColumnHeaders : r = o.Item(1, 2)`, `Set o = LV.ColumnHeaders : r = o(1, 2)`, `Set o = LV.ColumnHeaders : o.Remove : r = o.Count`, `Set o = LV.ColumnHeaders : o.Remove 1, 2 : r = o.Count`, `Set o = LV.ColumnHeaders : o.Clear 1 : r = o.Count`, `Set o = LV.ColumnHeaders : o.Add 1, "z1", "a", 1, 1, 1, 1, 1 : r = o.Count` |
| 3 | `Set o = LV.ColumnHeaders : r = o.Count` |
| error 451 | `Set o = LV.ColumnHeaders : r = o.Count(1)` |
| 0 | `Set o = LV.ColumnHeaders : o.Clear : r = o.Count` |
| 4 | `Set o = LV.ColumnHeaders : o.Add : r = o.Count` |
| "IColumnHeaders" | `Set o = LV.ColumnHeaders : r = TypeName(o)` |
| error 438 | `Set o = LV.ColumnHeaders : r = o.Nope` |
| "IColumnHeader" | `Set o = LV.ColumnHeaders : r = TypeName(o.Item(1))`, `Set o = LV.ColumnHeaders : r = TypeName(o.Add())` |
| "1,2,3," | `Set o = LV.ColumnHeaders : For Each e In o: r = r & e.Index & ",": Next` |

**ListItems(1).ListSubItems(index)**

| VB6 | |
|---|---|
| "s1" | `1`, `"sk1"` |
| error 35600 | `0`, `5`, `4`, `-1`, `True` |
| "t1" | `2.5`, `CDbl(2)`, `CByte(2)` |
| error 35601 | `"SK1"`, `"nope"`, `"2"`, `Empty`, `CVErr(5)` |
| error 35603 | `""`, `Null`, `Array(1)`, `1E+10` |

**ListItems(1).ListSubItems.Remove**

| VB6 | |
|---|---|
| 1 | `LV.ListItems(1).ListSubItems.Remove 1`, `LV.ListItems(1).ListSubItems.Remove 2.5` |
| error 35600, 2 | `LV.ListItems(1).ListSubItems.Remove 0`, `LV.ListItems(1).ListSubItems.Remove 9` |
| error 35601, 2 | `LV.ListItems(1).ListSubItems.Remove "nope"`, `LV.ListItems(1).ListSubItems.Remove "2"`, `LV.ListItems(1).ListSubItems.Remove Empty` |
| error 35603, 2 | `LV.ListItems(1).ListSubItems.Remove Null` |

**ListItems(1).ListSubItems, counts of arguments, late-bound**

| VB6 | |
|---|---|
| error 450 | `Set o = LV.ListItems(1).ListSubItems : r = o.Item()`, `Set o = LV.ListItems(1).ListSubItems : r = o.Item(1, 2)`, `Set o = LV.ListItems(1).ListSubItems : r = o(1, 2)`, `Set o = LV.ListItems(1).ListSubItems : o.Remove : r = o.Count`, `Set o = LV.ListItems(1).ListSubItems : o.Remove 1, 2 : r = o.Count`, `Set o = LV.ListItems(1).ListSubItems : o.Clear 1 : r = o.Count`, `Set o = LV.ListItems(1).ListSubItems : o.Add 1, "z1", "a", 1, 1, 1, 1, 1 : r = o.Count` |
| 2 | `Set o = LV.ListItems(1).ListSubItems : r = o.Count` |
| error 451 | `Set o = LV.ListItems(1).ListSubItems : r = o.Count(1)` |
| 0 | `Set o = LV.ListItems(1).ListSubItems : o.Clear : r = o.Count` |
| 3 | `Set o = LV.ListItems(1).ListSubItems : o.Add : r = o.Count` |
| "IListSubItems" | `Set o = LV.ListItems(1).ListSubItems : r = TypeName(o)` |
| error 438 | `Set o = LV.ListItems(1).ListSubItems : r = o.Nope` |
| "IListSubItem" | `Set o = LV.ListItems(1).ListSubItems : r = TypeName(o.Item(1))`, `Set o = LV.ListItems(1).ListSubItems : r = TypeName(o.Add())` |
| "1,2," | `Set o = LV.ListItems(1).ListSubItems : For Each e In o: r = r & e.Index & ",": Next` |

**SubItems**

| VB6 | |
|---|---|
| "s1" | `1` |
| error 380 | `0`, `5`, `4`, `-1`, `Empty`, `True` |
| "t1" | `2.5`, `"2"`, `CDbl(2)`, `CByte(2)` |
| error 13 | `"nope"`, `""`, `CVErr(5)`, `Array(1)` |
| error 94 | `Null` |
| error 6 | `1E+10` |

**SubItems, written**

| VB6 | |
|---|---|
| "z,t1,2" | `LV.ListItems(1).SubItems(1) = "z"`, `LV.ListItems(1).SubItems("1") = "z"` |
| "s1,z,2" | `LV.ListItems(1).SubItems(2) = "z"`, `LV.ListItems(1).SubItems(2.5) = "z"` |
| error 380, "s1,t1,2" | `LV.ListItems(1).SubItems(3) = "z"`, `LV.ListItems(1).SubItems(0) = "z"`, `LV.ListItems(1).SubItems(-1) = "z"` |
| error 94, "s1,t1,2" | `LV.ListItems(1).SubItems(Null) = "z"` |

**SubItems, counts, late-bound**

| VB6 | |
|---|---|
| error 450 | `Set o = LV.ListItems(1) : r = o.SubItems`, `Set o = LV.ListItems(1) : r = o.SubItems()`, `Set o = LV.ListItems(1) : r = o.SubItems(1, 2)` |
| "s1" | `Set o = LV.ListItems(1) : r = o.SubItems(1)` |

**a removed ListItem, read**

| VB6 | |
|---|---|
| "Alpha" | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Text` |
| "k2" | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Key` |
| "tag2" | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Tag` |
| error 35605 | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Index`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Selected`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Checked`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Ghosted`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Left`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Top`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Width`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Height`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.SubItems(1)` |
| False | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Bold` |
| "" | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.ToolTipText` |
| Empty | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.Icon`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.SmallIcon` |
| 2 | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.ListSubItems.Count` |
| "s2" | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.ListSubItems(1).Text` |

**a removed ListItem, written**

| VB6 | |
|---|---|
| error 35605, "Alpha" | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Text = "z"` |
| error 35605, "k2" | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Key = "z"` |
| "z" | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Tag = "z"`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.ToolTipText = "z"`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.ListSubItems(1).Text = "z"` |
| error 383, error 35605 | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Index = 1`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Width = 10`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Height = 10` |
| True | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Bold = True` |
| error 35605, error 35605 | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Selected = True`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Checked = True`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Ghosted = True`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Left = 10`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Top = 10`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.SubItems(1) = "z"` |
| error 35605, Empty | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.Icon = 0`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.SmallIcon = 0` |

**a removed ColumnHeader, read**

| VB6 | |
|---|---|
| "Two" | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : r = o.Text` |
| "c2" | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : r = o.Key` |
| "" | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : r = o.Tag` |
| error 35605 | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : r = o.Index`, `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : r = o.Width`, `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : r = o.Left`, `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : r = o.Position` |
| 1 | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : r = o.SubItemIndex` |
| 0 | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : r = o.Alignment`, `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : r = o.Icon` |

**a removed ColumnHeader, written**

| VB6 | |
|---|---|
| error 35605, "Two" | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : o.Text = "z"` |
| error 35605, "c2" | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : o.Key = "z"` |
| error 35605, "" | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : o.Tag = "z"` |
| error 383, error 35605 | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : o.Index = 1`, `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : o.Left = 10` |
| error 35605, error 35605 | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : o.Width = 500`, `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : o.Position = 1` |
| error 382, 1 | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : o.SubItemIndex = 1` |
| error 35605, 0 | `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : o.Alignment = 1`, `Set o = LV.ColumnHeaders(2) : LV.ColumnHeaders.Remove 2 : o.Icon = 0` |

**a removed ListSubItem, read**

| VB6 | |
|---|---|
| "s1" | `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : r = o.Text` |
| "sk1" | `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : r = o.Key` |
| "" | `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : r = o.Tag`, `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : r = o.ToolTipText` |
| error 35605 | `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : r = o.Index` |
| False | `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : r = o.Bold` |
| Empty | `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : r = o.ReportIcon` |

**a removed ListSubItem, written**

| VB6 | |
|---|---|
| "z" | `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : o.Text = "z"`, `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : o.Key = "z"`, `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : o.Tag = "z"`, `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : o.ToolTipText = "z"` |
| error 383, error 35605 | `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : o.Index = 1` |
| True | `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : o.Bold = True` |
| 0 | `Set o = LV.ListItems(1).ListSubItems(1) : LV.ListItems(1).ListSubItems.Remove 1 : o.ReportIcon = 0` |

**a ListSubItem of a removed ListItem, read**

| VB6 | |
|---|---|
| "s2" | `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : r = o.Text` |
| "sk1" | `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : r = o.Key` |
| "" | `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : r = o.Tag`, `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : r = o.ToolTipText` |
| error 35605 | `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : r = o.Index` |
| False | `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : r = o.Bold` |
| Empty | `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : r = o.ReportIcon` |

**a ListSubItem of a removed ListItem, written**

| VB6 | |
|---|---|
| "z" | `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : o.Text = "z"`, `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : o.Key = "z"`, `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : o.Tag = "z"`, `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : o.ToolTipText = "z"` |
| error 383, error 35605 | `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : o.Index = 1` |
| True | `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : o.Bold = True` |
| 0 | `Set o = LV.ListItems(2).ListSubItems(1) : LV.ListItems.Remove 2 : o.ReportIcon = 0` |

**a removed ListItem, methods**

| VB6 | |
|---|---|
| False | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = o.EnsureVisible` |
| error 35605 | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = TypeName(o.CreateDragImage)`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : r = It(o)` |
| 3 | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : o.ListSubItems.Add , , "q" : r = o.ListSubItems.Count` |
| error 35610 | `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : Set LV.SelectedItem = o : r = It(LV.SelectedItem)`, `Set o = LV.ListItems(2) : LV.ListItems.Remove 2 : Set LV.DropHighlight = o : r = It(LV.DropHighlight)` |

**ForeColor, in the list and taken out** (asked on 2026-12-29, #9132: 648 rows on the guest's desktop, native and p-code alike but for two rows)

| | in the list | taken out, by `Remove` or `Clear` |
|---|---|---|
| a ListItem or a ListSubItem, no colour set: `n = o.ForeColor`, `n` a Long | -2147483630 (`&H80000012`) | the same |
| `o.ForeColor = 255` before | 255 | 255 |
| `o.ForeColor = 65280`, then read | 65280 | the same: taken, no error |
| `o.ForeColor = -1` or `"x"` | an error, and the colour stays | the same |
| a ColumnHeader | 438, read and written | the same |

A ListSubItem whose ListItem was removed answers like one that was removed itself. **Late-bound, `ForeColor` comes in a type that VB6 can't handle:** with `o As Object`, `VarType(o.ForeColor)` is 19, an unsigned Long; `TypeName` of it and `o.ForeColor = vbWindowText` are error 458 "Variable uses an Automation type not supported in Visual Basic", `o.ForeColor & ""` is "2147483666", and -1 is refused with 6 where the early-bound item gives 380. `CLng`, `Hex$` and a Long variable take it. That's the same for an item that's still in its list.

**SelectedItem**

| VB6 | |
|---|---|
| "IListItem 1 beta" | `r = 0`, `Set LV.SelectedItem = LV2.ListItems(2)`, `LV.ListItems(1).Selected = False`, `Set LV.DropHighlight = LV2.ListItems(2)` |
| "Nothing" | `Set LV.SelectedItem = Nothing`, `LV.ListItems.Clear` |
| "IListItem 3 gamma 10" | `Set LV.SelectedItem = LV.ListItems(3)`, `LV.SelectedItem = LV.ListItems(3)`, `LV.ListItems(3).Selected = True` |
| error 13, "IListItem 1 beta" | `LV.SelectedItem = 2`, `Set LV.SelectedItem = Text1`, `Set LV.SelectedItem = LV.ColumnHeaders(1)` |
| "IListItem 1 k2" | `LV.SelectedItem = "k2"` |
| "IListItem 1 Alpha" | `LV.ListItems.Remove 1` |
| "IListItem 3 delta" | `LV.ListItems(3).Selected = True : LV.ListItems.Remove 3` |

**FindItem**

| VB6 | |
|---|---|
| "IListItem 1 beta" | `r = It(o.FindItem("beta"))`, `r = It(o.FindItem("BETA"))`, `r = It(o.FindItem("bet", 0, , 1))`, `r = It(o.FindItem("bet", 0, 1, 1))`, `r = It(o.FindItem("bet", , , 1))`, `r = It(o.FindItem("beta", "0"))`, `r = It(o.FindItem("beta", 0.4))`, `r = It(o.FindItem("", 0, , 1))` |
| "Nothing" | `r = It(o.FindItem("bet"))`, `r = It(o.FindItem("bet", 0))`, `r = It(o.FindItem("bet", 0, 1, 0))`, `r = It(o.FindItem("s", 1, , 1))`, `r = It(o.FindItem("tag", 2, , 1))`, `r = It(o.FindItem("gamma"))`, `r = It(o.FindItem("10", 0, , 1))`, `r = It(o.FindItem("beta", 0, 2))`, `r = It(o.FindItem(""))`, `r = It(o.FindItem("", 1))`, `r = It(o.FindItem("", 2))`, `r = It(o.FindItem(5))`, `r = It(o.FindItem(Empty))`, `r = It(o.FindItem("beta", 0, 2.5))` |
| "IListItem 2 Alpha" | `r = It(o.FindItem("s2", 1))`, `r = It(o.FindItem("s2", 1, , 1))`, `r = It(o.FindItem("t2", 1))`, `r = It(o.FindItem("tag2", 2))`, `r = It(o.FindItem("TAG2", 2))`, `r = It(o.FindItem("tag2", 2, , 1))` |
| "IListItem 3 gamma 10" | `r = It(o.FindItem("gamma 10"))`, `r = It(o.FindItem("gamma", 0, , 1))` |
| error 13 | `r = It(o.FindItem("beta", 0, "k1"))`, `r = It(o.FindItem("beta", 0, "k2"))`, `r = It(o.FindItem("delta", 0, "k2"))`, `r = It(o.FindItem("beta", 0, "nope"))`, `r = It(o.FindItem("beta", Null))`, `r = It(o.FindItem(Null))` |
| error 380 | `r = It(o.FindItem("beta", 0, 9))`, `r = It(o.FindItem("beta", 0, 0))`, `r = It(o.FindItem("beta", 0, -1))`, `r = It(o.FindItem("beta", 3))`, `r = It(o.FindItem("beta", -1))`, `r = It(o.FindItem("beta", 0, , 2))`, `r = It(o.FindItem("beta", 0, , -1))` |
| error 450 | `r = It(o.FindItem("beta", 0, 1, 0, 1))` |

**FindItem without arguments**

| VB6 | |
|---|---|
| error 450 | `r = It(o.FindItem())` |

**FindItem, a Tag of 5, Null, an object**

| VB6 | |
|---|---|
| "IListItem 2 Alpha" | `LV.ListItems(2).Tag = 5 : r = It(LV.FindItem("5", 2))` |
| HANGS | `LV.ListItems(2).Tag = Null: LV.ListItems(3).Tag = 5 : r = It(LV.FindItem("5", 2))`, `Set LV.ListItems(2).Tag = New Collection: LV.ListItems(3).Tag = 5 : r = It(LV.FindItem("5", 2))`, `LV.ListItems(2).Tag = Array(1): LV.ListItems(3).Tag = 5 : r = It(LV.FindItem("5", 2))` |
| "Nothing" | `LV.ListItems(2).Tag = "05" : r = It(LV.FindItem("5", 2))` |

**Refresh and others as a value**

| VB6 | |
|---|---|
| Empty | `r = o.Refresh`, `r = o.StartLabelEdit` |
| "IListItem" | `r = TypeName(o.GetFirstVisible)` |
| error 450 | `r = o.HitTest` |
| "Nothing" | `r = TypeName(o.HitTest(10, 10))` |
| True | `r = o.ListItems(1).EnsureVisible` |
| error 451 | `r = o.Sorted(1)` |
| error 438 | `r = o.Nope`, `r = o` |

**sorted by a column**

| VB6 | |
|---|---|
| "Alpha,beta,delta,gamma 10," | `LV.SortKey = 0: LV.SortOrder = 0: LV.Sorted = True : For Each e In LV.ListItems: r = r & e.Text & ",": Next` |
| "gamma 10,delta,beta,Alpha," | `LV.SortKey = 0: LV.SortOrder = 1: LV.Sorted = True : For Each e In LV.ListItems: r = r & e.Text & ",": Next` |
| "beta,Alpha,gamma 10,delta," | `LV.SortKey = 1: LV.SortOrder = 0: LV.Sorted = True : For Each e In LV.ListItems: r = r & e.Text & ",": Next`, `LV.SortKey = 2: LV.SortOrder = 0: LV.Sorted = True : For Each e In LV.ListItems: r = r & e.Text & ",": Next` |
| "delta,gamma 10,Alpha,beta," | `LV.SortKey = 1: LV.SortOrder = 1: LV.Sorted = True : For Each e In LV.ListItems: r = r & e.Text & ",": Next`, `LV.SortKey = 2: LV.SortOrder = 1: LV.Sorted = True : For Each e In LV.ListItems: r = r & e.Text & ",": Next` |
| error 380 | `LV.SortKey = 3: LV.SortOrder = 0: LV.Sorted = True : For Each e In LV.ListItems: r = r & e.Text & ",": Next`, `LV.SortKey = 3: LV.SortOrder = 1: LV.Sorted = True : For Each e In LV.ListItems: r = r & e.Text & ",": Next`, `LV.SortKey = 9: LV.SortOrder = 0: LV.Sorted = True : For Each e In LV.ListItems: r = r & e.Text & ",": Next`, `LV.SortKey = 9: LV.SortOrder = 1: LV.Sorted = True : For Each e In LV.ListItems: r = r & e.Text & ",": Next` |

`SmallIcons` and `ColumnHeaderIcons` answer as `Icons`, `SmallIcon` as `Icon`, and a cleared item as a removed one.

**The errors' texts**

| | |
|---|---|
| 6 | Overflow |
| 13 | Type mismatch |
| 94 | Invalid use of Null |
| 380 | Invalid property value |
| 382 | Property cannot be set at runtime |
| 383 | Property is read-only |
| 424 | Object required |
| 438 | Object doesn't support this property or method |
| 450 | Wrong number of arguments or invalid property assignment |
| 451 | Property let procedure not defined and property get procedure did not return an object |
| 35600 | Index out of bounds |
| 35601 | Element not found |
| 35603 | Invalid key |
| 35605 | This item's control has been deleted |
| 35610 | Invalid object |
| 35613 | ImageList must be initialized before it can be used |
