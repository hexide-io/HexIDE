## A ListBox's Scroll event: what raises it, and what doesn't (2026-11-06, #3275)

**The question.** HexIDE's ListBox has no Scroll event (#3275). When does vb6.exe raise it, how many times, and in what
order against Click and the key events?

**The probe.** Two forms, each built with `/make` as native code and as p-code on the Win10 guest, VB6 SP6, and run in
the guest's console session. All four builds logged the same lines.
- Form1 holds List1, 2400 by 2205 twips, which shows 11 rows. It gets 60 items, `item 00` to `item 59`, in Form_Load.
- The list has the focus, and the form has the foreground.
- Each handler logs its event with `TopIndex` and `ListIndex`: Scroll, Click, KeyDown, KeyUp, MouseDown and MouseUp.
- A Timer takes one step every 500 ms:
  - the mouse with `SetCursorPos` and `mouse_event`, with the arrows, the track and the thumb found by
    `GetScrollBarInfo`;
  - the wheel with `mouse_event`, a notch being 120;
  - the keys with `keybd_event`;
  - messages with `SendMessage`.

The first form was also run in session 0, where no real input arrives. It raised the same events for every code and
message row.

**From code:**

| Step | vb6.exe |
|---|---|
| `TopIndex = 5`, from 0 | **Scroll** once, with `TopIndex` already 5 inside it |
| `TopIndex = 5` again | nothing |
| `TopIndex = 0`, from 5 | Scroll once, 0 inside it |
| `TopIndex = 59`: the last page starts at 49 | Scroll once, with `TopIndex` **49** inside it |
| `TopIndex = 49`, and then `59`, with `TopIndex` already 49 | nothing, both times |
| `TopIndex = 60`, which is `ListCount`, and `TopIndex = -1` | error 380, "Invalid property value"; nothing raised, and `TopIndex` unchanged |
| `ListIndex = 27`, the bottom row shown | Click only |
| `ListIndex = 50`, below the rows shown, with `TopIndex` 0 | **Click only**, though the list scrolls to `TopIndex` 40 |
| 60 `AddItem` calls in Form_Load | nothing |

**The mouse**, real input:

| Input | vb6.exe |
|---|---|
| one wheel notch down, `TopIndex` 0 | **nothing**, though `TopIndex` goes to 3 |
| one notch up | nothing; back to 0 |
| two notches down, sent in the same Timer tick | nothing; `TopIndex` 6 |
| one notch up, from 49 | nothing; 46 |
| click the down arrow, `TopIndex` 6 | Scroll once, 7 inside it |
| click the track below the thumb, `TopIndex` 7 | Scroll once, 17 inside it |
| click the up arrow, `TopIndex` 0 | nothing |
| press on the thumb, move 20 px down, move 20 px more, release, one Timer tick apart | Scroll at each move, with `TopIndex` 11 and then 22; nothing at the release |

No press on the scroll bar raised MouseDown or MouseUp. The Timer went on ticking during the drag, inside the scroll
bar's own message loop, so the moves and the release came from it.

**Keys**, the list focused:

| Key | vb6.exe |
|---|---|
| Down, on the bottom row shown: `ListIndex` 27, `TopIndex` 17 | KeyDown, Click (`ListIndex` 28, `TopIndex` already 18), **Scroll** (18), KeyUp |
| Up, to a row still shown | KeyDown, Click, KeyUp: no Scroll |
| Page Down, `ListIndex` 27, `TopIndex` 18 | KeyDown, Click (37), Scroll (27), KeyUp |
| Home | KeyDown, Click (0), Scroll (0), KeyUp |
| End, `TopIndex` 0 | KeyDown, Click (59), Scroll (49), KeyUp |
| Down, on the last item | KeyDown, KeyUp |

**Messages**, sent to List1 with `SendMessage`:

| Message | vb6.exe |
|---|---|
| `WM_VSCROLL` `SB_LINEDOWN`, `TopIndex` 40 | Scroll once, 41 inside it |
| `SB_ENDSCROLL` | nothing |
| `SB_THUMBPOSITION` 20, `TopIndex` 41 | Scroll once, 20 inside it |
| `SB_LINEUP`, `TopIndex` 0 | nothing |
| `SB_LINEDOWN`, `TopIndex` 49, the last page | nothing |

What these add:
- **Scroll comes once for each change of the top row** made through the scroll bar, the keyboard, a `WM_VSCROLL`
  message or an assignment to `TopIndex`. Whatever the input, it never comes when the top row stays where it was.
- **The wheel scrolls the list and raises no Scroll.** Neither does a `ListIndex` assignment that brings its item into
  view. In both cases `TopIndex` has moved by the time the program next reads it.
- **During a thumb drag, Scroll comes with each move**, so a handler can follow the thumb. The release raises nothing
  more.
- **A key that scrolls raises Click and then Scroll**, both between KeyDown and KeyUp. Inside Click, `TopIndex` already
  has its new value.
- **`TopIndex` accepts 0 to `ListCount - 1`**, and moves only as far as the last page. Outside that range it is error
  380.

**Overturned.** The obvious reading is that anything that scrolls the list raises Scroll, the wheel included. vb6.exe
raises nothing for the wheel, nor for a `ListIndex` assignment that scrolls. #3275's own report scrolled with the
wheel, and there vb6.exe is as silent as HexIDE.

**Not explained.** These rows don't show why the wheel and `ListIndex` are left out, when the keyboard and `TopIndex`
are not.

**Not measured:**
- a horizontal scroll bar, with `Columns` above 0;
- a MultiSelect list, or Style 1, with check boxes;
- a scroll arrow held down so that it repeats;
- `Selected(i) = True` or `Text`, where the item is out of view;
- a run under the VB6 IDE: only compiled exes ran;
- the wheel at a setting other than this guest's, which scrolled 3 rows a notch.

**In HexIDE**, at main 0ee530a5d, the ListBox has no Scroll event, so no row above raises one (#3275).

### A MultiSelect list's TopIndex, and TopIndex before the form is shown (2026-11-15, #3986)

**The question.** The rows above are a single-select list on a shown form. Does `TopIndex` behave the same on a
MultiSelect list, and before the form is shown, while its rows have never been drawn?

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, which logged the same lines. Where it ran wasn't recorded.
  Re-run on the guest's console (2026-11-18, #4768), the IDE, p-code and native agreeing, beside session 0: every
  row of the table below read the same in both.
- **The form:** three ListBoxes, each 1,425 twips high and showing 7 rows, with 20 items added after `Load Form1` and
  before `Show`: `List0` with `MultiSelect` 0, `List1` with 1 (Simple), `List2` with 2 (Extended).
- **The count:** each list's Scroll handler adds 1 to a counter, and each row reads `TopIndex`, `ListIndex`,
  `SelCount` and the counter.

| Step, on each list in turn | List0 (MultiSelect 0) | List1 (Simple), List2 (Extended) |
|---|---|---|
| loaded, not shown: read | `TopIndex` 0, `ListIndex` -1, Scroll 0 | `TopIndex` 0, **`ListIndex` 0**, Scroll 0 |
| `TopIndex = 5`, not shown | 5, Scroll 1 | 5, Scroll 1 |
| `TopIndex = 18`, not shown: the last page starts at 13 | 13, Scroll 2 | 13, Scroll 2 |
| `TopIndex = -1`; `TopIndex = 20`, not shown | | 380 each, `TopIndex` still 13, no Scroll |
| `Show`, then read | 13, Scroll 2 | 13, Scroll 2 |
| `TopIndex = 8` | 8, Scroll 3 | 8, Scroll 3 |
| `TopIndex = 19`, then `TopIndex = 0` | | 13, Scroll 4; 0, Scroll 5 |
| `List0.ListIndex = 3`, `TopIndex` 8 | **`TopIndex` 3**, `ListIndex` 3, still Scroll 3 | |
| `Selected(3) = True`, `TopIndex` 0 | | `TopIndex` 0, **`ListIndex` 3**, `SelCount` 1, still Scroll 5 |
| `TopIndex = 10` | | 10, Scroll 6 |

**Readings:**
- **A MultiSelect list's `TopIndex` behaves as a single-select list's does.** It accepts 0 to `ListCount - 1`, moves
  only as far as the last page, raises 380 outside that range, and raises Scroll once for each move.
- **None of it waits for the form to be shown.** A list on a loaded, hidden form has `TopIndex` 0, takes assignments,
  clamps to its last page and raises Scroll, and the form shows at that `TopIndex`.
- **A MultiSelect list's `ListIndex` is 0 before anything is selected,** where a single-select list's is -1.
  `Selected(3) = True` moves it to 3.
- `ListIndex = 3` scrolls `List0` up to 3 without a Scroll, as the `ListIndex = 50` row above scrolls down without one.

**Not measured:** Style 1 lists, `Columns` above 0, a held arrow, `Selected` or `Text` on an item out of view, and
`WM_VSCROLL`. They're #3986's other rows.

### Keys, letters, the wheel and the scroll bar on every kind of list (2026-12-23, #8139, `/make`, native and p-code, SP6)

**The question.** Do a MultiSelect list, a checkbox list and one with `Columns` scroll as a plain one does, and where does each come to rest?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, run unelevated on an oracle guest's console on 2026-12-23 (hexide-int). One form holds five ListBoxes, each 2400 x 2205 twips with 60 items, "item 00" to "item 59", but "x40" in the bar and letter rows. They are plain, `MultiSelect` 1, `MultiSelect` 2, `Style = 1` and `Columns = 2`. Keys, the wheel and clicks are real input (`keybd_event`, `mouse_event`). Each cell is ListIndex, TopIndex, then the events raised, in order. Every event read the TopIndex shown.

**`MultiSelect` 1 and 2 gave the plain list's answer in every row,** and the two builds agreed throughout.

| Step, each after the one above | Plain, and MultiSelect | Checkbox | Columns |
|---|---|---|---|
| start | 0, 0 | 0, 0 | 0, 0 |
| wheel down | 0, 3 | 0, 3 | 0, 27 |
| wheel down again | 0, 6 | 0, 6 | 0, 45 |
| wheel up | 0, 3 | 0, 3 | 0, 18 |
| wheel down by a third | 0, 4 | 0, 4 | 0, 27 |
| and the other two thirds | 0, 6 | 0, 6 | 0, 45 |
| at the end | 59, 49 | 59, 51 | 59, 45 |
| wheel up from the end | 59, 46 | 59, 48 | 59, 18 |
| wheel down twice | 59, 49 | 59, 51 | 59, 45 |
| ListIndex = 50 | 50, 40: Click | 50, 42: Click | 50, 36: Click |
| ListIndex = 5 | 5, 5: Click | 5, 5: Click | 5, 0: Click |
| ListIndex 10, TopIndex 0 | 10, 0 | 10, 0 | 10, 0 |
| Down | 11, 1: Click and Scroll | 11, 3: Click and Scroll | 11, 0: Click |
| Down | 12, 2: Click and Scroll | 12, 4: Click and Scroll | 12, 0: Click |
| Page Down | 22, 12: Click and Scroll | 20, 12: Click and Scroll | 29, 18: Click and Scroll |
| Page Down | 32, 22: Click and Scroll | 28, 20: Click and Scroll | 46, 36: Click and Scroll |
| End | 59, 49: Click and Scroll | 59, 51: Click and Scroll | 59, 45: Click and Scroll |
| Up | 58, 49: Click | 58, 51: Click | 58, 45: Click |
| Page Up | 48, 48: Click and Scroll | 50, 50: Click and Scroll | 41, 36: Click and Scroll |
| Page Up | 38, 38: Click and Scroll | 42, 42: Click and Scroll | 24, 18: Click and Scroll |
| Home | 0, 0: Click and Scroll | 0, 0: Click and Scroll | 0, 0: Click and Scroll |
| start | 0, 0 | 0, 0 | 0, 0 |
| the last arrow | 0, 1: Scroll | 0, 1: Scroll | 0, 9: Scroll |
| the track | 0, 11: Scroll | 0, 9: Scroll | 0, 27: Scroll |
| the first arrow | 0, 10: Scroll | 0, 8: Scroll | 0, 18: Scroll |
| the letter x | 40, 30: Click and Scroll | 40, 32: Click and Scroll | 40, 27: Click and Scroll |
| the letter i | 41, 31: Click and Scroll | 41, 33: Click and Scroll | 41, 27: Click |
| Selected(30) = True | 30, 20: Click | 30, 22: Click | 30, 18: Click |

"start", "at the end" and "ListIndex 10, TopIndex 0" are assignments with no events counted. "ListIndex = 50", "the letter x" and "Selected(30) = True" each follow a return to 0, 0.

- **A list always rests on whole rows,** 11 here, 9 with check boxes. One with `Columns` rests on whole columns, of 9 rows.
- **A wheel notch is 3 rows, or 3 columns, and a third of a notch is one.** It raises nothing.
- **An arrow of the bar moves one row or column. A click on its track moves the rows shown less one, or both columns shown.** Each raises Scroll. A second run with MouseDown and MouseUp handlers logged neither, on any of the five.
- **A letter that finds an item out of view raises Click and then Scroll,** as a key does.
- **`Text = "item 33"`,** after a return to 0, 0, found the item on the plain and the Columns list. On the other three it raised Click and left ListIndex 0. No error number was kept, so what it did there isn't known.

**Not measured:** `Columns` with `MultiSelect` or check boxes; the thumb dragged on any but a plain list; File and Directory lists.

### What letters and digits typed into a list find, sorted or not (2026-12-23, #8139, `/make`, native and p-code, SP6)

**The question.** Does a second letter start a new search, or add to the first, and what does a letter pressed again and again do?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, on an oracle guest's console on 2026-12-23 (hexide-int), with real keys (`keybd_event`). Each list has eleven items, added in this order: apple, apricot, banana, avocado, blue, x40, cherry, apt, 42, x41, Apex. Before each step code sets ListIndex to 0 or 3, as "from" says. The letters of a step are sent together. The numbers are the ListIndex each Click read, then the one left. The builds agreed on every row.

**A list that isn't sorted,** and one with `MultiSelect = 1`, which gave the same in all 40 rows, a second apart. The timed rows sent `a`, waited, and sent `v`:

| Typed | Click, with ListIndex | Left at |
|---|---|---|
| a from 0 | 1 | 1 |
| aa from 0 | 1, 3 | 3 |
| aaa from 0 | 1, 3, 7 | 7 |
| aaaa from 0 | 1, 3, 7, 10 | 10 |
| ap from 0 | 1 | 1 |
| apr from 0 | 1 | 1 |
| apt from 0 | 1 | 1 |
| av from 0 | 1 | 1 |
| ba from 0 | 2, 3 | 3 |
| bl from 0 | 2 | 2 |
| blu from 0 | 2 | 2 |
| xa from 0 | 5, 7 | 7 |
| xx from 0 | 5, 9 | 9 |
| x4 from 0 | 5, 8 | 8 |
| x41 from 0 | 5, 8 | 8 |
| z from 0 | nothing | 0 |
| za from 0 | 1 | 1 |
| az from 0 | 1 | 1 |
| azb from 0 | 1, 2 | 2 |
| 4 from 0 | 8 | 8 |
| 42 from 0 | 8 | 8 |
| a from 3 | 7 | 7 |
| aa from 3 | 7, 10 | 10 |
| aaa from 3 | 7, 10, 0 | 0 |
| aaaa from 3 | 7, 10, 0, 1 | 1 |
| ap from 3 | 7 | 7 |
| apr from 3 | 7 | 7 |
| apt from 3 | 7 | 7 |
| av from 3 | 7 | 7 |
| ba from 3 | 4, 7 | 7 |
| bl from 3 | 4 | 4 |
| blu from 3 | 4 | 4 |
| xa from 3 | 5, 7 | 7 |
| a, 300 ms, v | 1 | 1 |
| a, 600 ms, v | 1 | 1 |
| a, 1000 ms, v | 1 | 1 |
| a, 1500 ms, v | 1 | 1 |
| a, 2000 ms, v | 1 | 1 |
| a, 2500 ms, v | 1 | 1 |
| a, 3500 ms, v | 1 | 1 |

**A sorted list,** in the order 42, Apex, apple, apricot, apt, avocado, banana, blue, cherry, x40, x41, six seconds apart:

| Typed | Click, with ListIndex | Left at |
|---|---|---|
| a from 0 | 1 | 1 |
| aa from 0 | 1, 2 | 2 |
| aaa from 0 | 1, 2, 3 | 3 |
| aaaa from 0 | 1, 2, 3, 4 | 4 |
| ap from 0 | 1, 1 | 1 |
| apr from 0 | 1, 1, 3 | 3 |
| apt from 0 | 1, 1, 4 | 4 |
| av from 0 | 1, 5 | 5 |
| ba from 0 | 6, 6 | 6 |
| bl from 0 | 6, 7 | 7 |
| blu from 0 | 6, 7, 7 | 7 |
| xa from 0 | 9 | 9 |
| xx from 0 | 9, 10 | 10 |
| x4 from 0 | 9, 9 | 9 |
| x41 from 0 | 9, 9, 10 | 10 |
| z from 0 | nothing | 0 |
| za from 0 | 1 | 1 |
| az from 0 | 1 | 1 |
| azb from 0 | 1 | 1 |
| 4 from 0 | 0 | 0 |
| 42 from 0 | 0, 0 | 0 |
| a from 3 | 1 | 1 |
| aa from 3 | 1, 2 | 2 |
| aaa from 3 | 1, 2, 3 | 3 |
| ap from 3 | 1, 1 | 1 |
| av from 3 | 1, 5 | 5 |
| bl from 3 | 6, 7 | 7 |
| a, 500 ms, v | 1, 5 | 5 |
| a, 1000 ms, v | 1, 5 | 5 |
| a, 1500 ms, v | 1, 5 | 5 |
| a, 2000 ms, v | 1, 5 | 5 |
| a, 2500 ms, v | 1 | 1 |
| a, 3000 ms, v | 1 | 1 |
| a, 4000 ms, v | 1 | 1 |
| a, 5000 ms, v | 1 | 1 |

- **Without `Sorted`, each letter or digit is a search of its own.** It finds the next item after the selected one that starts with it, whatever its case, and wraps round. So "ap" is `a` and then `p`, which finds nothing.
- **With `Sorted`, letters typed within two seconds of each other make one prefix,** and it finds the first item in the list that starts with it, not the next. At 2.0 seconds `v` still joined the `a` before it. At 2.5 it didn't.
- **The same letter again,** where nothing starts with it doubled, goes to the next item.
- **A sorted list raises Click whenever it finds an item,** the selected one too: "ap" from 0 raised it twice at 1.
- **A letter that finds nothing** raises nothing and leaves the selection. As the first letter it's forgotten, so "za" finds the first `a`. After another it isn't: "azb" didn't find banana.

A first run sent the sorted list's steps a second apart, so each step's letters joined the ones before. Those rows are left out.

**Not measured:** a sorted list with `MultiSelect`; other characters, a space included; whether the two seconds run from the last letter or the first.

### A list with a row shown in part, and a letter that finds the selected item (2026-12-23, #8139, `/make`, native and p-code, SP6)

**The question.** After a review of #8168: where does a list stop when it isn't a whole number of rows high, and does a letter that finds the item
already selected raise Click? Lists of 60 items, item 40 the only one with an x, `IntegralHeight` False unless said. Real input. Native and p-code
wrote the same lines. The events show ListIndex and TopIndex as each read them.

| The list | Step | ListIndex, TopIndex after | Events |
|---|---|---|---|
| 765 twips high: 3 rows and a part | `TopIndex = 59`, `= 58` or `= 57` | 0, **57** | Scroll 57 |
| | End | 59, 57 | Click 59/57, Scroll 57 |
| | Page Down twice | 4, 2 | Click 2/0, Click 4/2, Scroll 2 |
| 2160 high: 10 rows and a part | click on the part row at the bottom | 10, **1** | Click 10/1, and no Scroll |
| | then move the mouse onto the scroll bar | 10, 1 | nothing more |
| | x, with item 40 selected and TopIndex 0 | 40, **31** | **Click 40/31**, Scroll 31 |
| | x, with item 40 selected and in view | 40, 36 | **Click 40/36** |
| | x twice, the same | 40, 36 | Click 40/36, Click 40/36 |
| | z, which finds nothing | 40, 0 | nothing |
| | `ListIndex = 40` when it is 40, out of view | 40, 0 | nothing |
| | End twice | 59, 50 | Click 59/50, Scroll 50, Click 59/50 |
| 2205 high, IntegralHeight True | x, whose Click sets `ListIndex = 50`, then Down | **51**, 41 | Click 40/30, Click 50/40, Scroll 40, Click 51/41, Scroll 41 |
| | a mouse click whose Click does the same, then Down | 51, 41 | Click 6/0, Click 50/40, Click 51/41, Scroll 41 |
| | `Font.Size = 12`, or `Font.Name = "Arial"`, with TopIndex 5 | 7, **5** | nothing. The list's Height became 2160, then 1950 |
| Columns 2 | a sideways wheel notch to the right, and back | 0, **27**, then 0 | nothing |
| | a third of a notch | 0, 9 | nothing |
| | `TopIndex = 59` in Form_Load | reads **45** in the next statement | Scroll 45 |
| Columns 0 | a sideways notch | 0, 0 | nothing |

- `MultiSelect` 1 and 2 gave the same ListIndex, TopIndex and events as 0 in the rows of the second list.
- **A letter raises Click whenever it finds an item,** whether or not the list is sorted. The page above had this for a sorted list only.
- **A sorted list with `MultiSelect` 1 or 2 searches as a sorted one without:** `av` from "42, Apex, apple, avocado, ..." went to Apex, then avocado. With 1 the
  letters move only ListIndex.
- **`Clear` doesn't end the search.** `av`, then `Clear` and two new items, "alpha" and "blue", then `b` at once found nothing: it looked for "avb". After 3
  seconds `b` found blue.

### The last page when the list, or what's in it, changes (2026-12-23, #8139, `/make`, native and p-code, SP6)

Two lists, 2160 twips high with IntegralHeight False (10 rows and a part), one plain and one with `MultiSelect` 2, with 60 items. Each took these steps in turn, with real clicks on the
bar's arrows. Both, and both builds, gave the same.

| Step | TopIndex after | Scroll |
|---|---|---|
| `TopIndex = 49` | 49 | 49 |
| the bar's down arrow | **50** | 50 |
| the down arrow again | 50 | none |
| the up arrow | 49 | 49 |
| `TopIndex = 59` | 50 | 50 |
| `RemoveItem 59` | **49** | **none** |
| `AddItem` | 49 | none |
| `TopIndex = 59` | 50 | 50 |
| `Height = 2205`, 11 rows | **49** | none |
| the up arrow | 48 | 48 |
| `Height = 1500`, then `Height = 2160` | 48, 48 | none |
| `TopIndex = 20`, `Height = 1500`, `Height = 2160` | 20, 20, 20 | 20, for the first |
| `Clear`, one item, `TopIndex = 0`, then one more | 0, 0 | none |
| 60 items again, `TopIndex = 59` | 50 | 50 |
| `RemoveItem` down to 5 items | 0 | none |

So the last page always starts on a whole row, whatever moves the list there, and when the list can't be that far down any more it goes back to the last row it can, without a Scroll.

**With `Columns = 2`,** 8 rows high, 60 items: `TopIndex = 59` gave 48 and Scroll 48. `Width = 3000` left it at 48 with no Scroll, and `TopIndex = 59` again changed nothing. The columns
are as wide as before in proportion: a click 1300 twips in was in the first column at 3000 wide, and in the second at 2400.

**A new font or height while it's scrolled** (40 changes on four lists, the same day, native and p-code alike). One column: `TopIndex` stays, or goes back to the last it can be. With
columns, nine rows high, it goes to the start of the column that now holds the item that was first:

| Change | Rows after it | `Columns = 2`, from 9, 27, 45 and 54 | `Columns = 3`, `IntegralHeight` False |
|---|---|---|---|
| `FontSize = 12` | 6 | 6, 24, 42, 54 | the same |
| `FontSize = 24` | 2, and 3 | 8, 26, 44, 54 | 9, 27, 45, 54 |
| `Height = 1500` | 6 and then 5, and 6 | 5, 20, 40, 50 | 6, 24, 42, 54 |
| `Height = 3000` | 13 | 0, 26, 39, 52 | the same |
| `FontSize = 6`, `FontBold`, `Width = 3600`, or `Width = 0` and back | | no change | no change |

`FontSize = 6` leaves nine rows because a font that small is still 8.25 high for MS Sans Serif in these lists (reasoned from the count, not read back).
