## An open ComboBox with the mouse and the keys mixed (2026-12-26, `/make`, native and p-code, SP6)

**The question.** A list is open, the pointer rests on one item, and then a key comes. Does the key go on from the pointer's item or from the chosen one, and what do Enter, Escape and F4 do? [Keys alone and the mouse alone](a-comboboxs-click-change-and-dropdown-with-real-input.md) are known.

**The probe.** Ten items with item 0 chosen, a line for each event, and `ListIndex` and the list window's own highlighted row (`LB_GETCURSEL`) read after each step. The list opens with F4, and the pointer moves over item 5 without a click. Real input, `keybd_event` and `mouse_event`. A DriveListBox with three drives, the pointer over 1. 43 runs. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest, unelevated, on 2026-12-26 (hexide-vb6). The two builds gave the same.

**While the list is open, `ListIndex` is the highlighted row. Moving the pointer over item 5 makes it 5, and no event comes.** Then:

| Key | Dropdown List (Style 2) | Dropdown Combo (Style 0) | DriveListBox |
|---|---|---|---|
| Enter | stays 5, **Click** | **back to 0, no Click**, `Text` stays `item0` | stays 1, Change |
| F4 | stays 5, Click | **stays 5, Click** | stays 1, Change |
| Escape | back to 0, nothing | back to 0, nothing | back to 0, nothing |
| Tab | back to 0, LostFocus reads 0 | the same | the same |
| Down | **6, Click,** list open | the same | 2, no event yet |
| Down, then Enter or F4 | stays 6, nothing more | the same | Enter: stays 2, Change |
| Down, then Escape | **stays 6** | the same | not run with the pointer |
| Up, Enter | 4, Click at the Up | the same | 0, nothing |

- **A key goes on from the pointer's item,** 5 to 6. (discriminating: from the chosen item 0 it would be 1, which it is without the pointer)
- **An arrow key chooses, the pointer only marks.** Escape takes back a mark, and not a choice.
- **Enter in a Dropdown Combo drops the mark, and F4 keeps it.** The Dropdown List keeps it with both. (no rule fits; measured in both builds, and in each run the same)
- KeyDown comes before all this and reads the `ListIndex` from before the key. Click comes between KeyDown and KeyPress.
- **A DriveListBox raises Change once, as the list closes,** and also at an Escape after an arrow key.
- Without the pointer, F4 and then Enter, Escape or F4 raises nothing.

**Not measured:** a Simple Combo; a click outside the list; Page Down, Home, End or a letter over a marked item; a list that scrolls under the pointer.
