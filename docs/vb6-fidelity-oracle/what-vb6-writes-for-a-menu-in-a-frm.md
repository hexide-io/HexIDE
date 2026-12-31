## What VB6 writes for a menu in a .frm (2026-11-16, #4141, IDE)

**The question.** For HexIDE's Menu Editor (#4141), the exact `.frm` text vb6.exe writes for a menu item. That covers:
- each Shortcut it offers;
- HelpContextID, NegotiatePosition, Index and the other properties;
- the order of the lines within a `Begin VB.Menu` block.

**The probe.**
- **The IDE:** VB6.EXE 6.00.8176 SP6, in the guest's console session through the agent ("Reaching the VB6 *IDE*, not
  just the compiler" in the README).
- **The forms:** two, hand-written with guessed spellings.
  - **Form A:** a menu `Keys` holding 75 items, one per shortcut: Ctrl+A to Ctrl+Z, F1 to F12 without F10, the same F
    keys with Ctrl, with Shift and with Shift+Ctrl, Ctrl+Ins, Shift+Ins, Del, Shift+Del and Alt+Bksp.
  - **Form B:**
    - the alternative spellings;
    - an item with every property set, in scrambled order;
    - a two-element menu array;
    - items with HelpContextID 0 and 7;
    - top-level menus with NegotiatePosition 0 to 3;
    - a top-level menu with WindowList.
- **The method:** each form's project was opened in the IDE, its load log read, and the form saved with File > Save As.
  A save regenerates the file from what the IDE loaded, so the saved text is VB6's own, not the input echoed. That's
  shown by B's alternative spellings coming back rewritten.

**Shortcut spellings.** Form A loaded with no errors, and its re-save wrote every one as given:

| Keys | VB6 writes |
|---|---|
| Ctrl+A to Ctrl+Z | `^A` … `^Z` |
| F1 to F12, no F10 | `{F1}` … `{F9}`, `{F11}`, `{F12}` |
| Ctrl+F*n* | `^{F1}` … |
| Shift+F*n* | `+{F1}` … |
| Shift+Ctrl+F*n* | **`+^{F1}`** … |
| Ctrl+Ins | **`^{INSERT}`** |
| Shift+Ins | **`+{INSERT}`** |
| Del | **`{DEL}`** |
| Shift+Del | **`+{DEL}`** |
| Alt+Bksp | **`%{BKSP}`** |

**Form B's alternatives:**

| Read | Written back |
|---|---|
| `^+{F1}` | `+^{F1}`: accepted, and canonicalised Shift first |
| `{DELETE}` | `{DEL}` |
| `+{DELETE}` | `+{DEL}` |
| `%{BACKSPACE}` | `%{BKSP}` |
| `^{INS}` | **refused**: the load log reads "Line 20: Property Shortcut in mnuB1 had an invalid value." The item saves with **no Shortcut line**. |
| `+{INS}` | refused the same way |

**The other properties,** from form B's re-save:
- **HelpContextID:**
  - 0 writes **no line**, even when the input had one;
  - 7 writes `HelpContextID   =   7`.
- **NegotiatePosition:**
  - 0 writes no line;
  - 1 to 3 write `NegotiatePosition=   1  'Left`, `2  'Middle` and `3  'Right`. The 17-character name leaves no padding
    before `=`.
- **Index:** each element of a menu array is its own `Begin VB.Menu` block with the shared name, and an
  `Index           =   0` line.
- **Defaults are omitted:** `Visible = -1` and `Enabled = -1` were in the input and are not written. `Visible = 0` and
  `Enabled = 0` are written, as `0   'False`.
- **WindowList** was written for the top-level menu, as `WindowList      =   -1  'True`, and not for the sub-menu, with no
  log line. This page took that for a rule about sub-menus until 2026-12-31. It isn't one: form B had it on both, and
  VB6 keeps [the last in the file](#windowlist-on-any-menu-and-on-several-2026-12-31-9355-ide).

**Line order:** after `Caption`, the lines come in **alphabetical order of the property names**, whatever order the
input had:

| Input order | Written order |
|---|---|
| WindowList, Visible, Shortcut, HelpContextID, Enabled, Checked (a sub-menu, with a later WindowList in the form) | Caption, Checked, Enabled, HelpContextID, Shortcut, Visible |
| HelpContextID, Index, Checked (an array element) | Caption, Checked, HelpContextID, Index |
| WindowList, NegotiatePosition, HelpContextID, Visible, Enabled (a top-level menu) | Caption, HelpContextID, NegotiatePosition, WindowList |

Caption first is also alphabetical: "Caption" sorts before "Checked". So no row here tells "Caption first, then
alphabetical" from "all alphabetical".

**Not measured:**
- the form header's own lines, which moved because the menu bar changes the client height;
- a menu's `Tag` or `Name` changed;
- the Menu Editor's own spellings, as opposed to a hand-written `.frm`.

### WindowList on any menu, and on several (2026-12-31, #9355, IDE)

**The question.** Real forms, saved by VB6, have `WindowList = -1` on a menu below the menu bar. This page said that VB6
drops it there. Which is it, and what happens to a second one?

**The probe.** VB6.EXE 6.00.9782 SP6, in the guest's console session. Hand-written forms, with `WindowList = -1` spelled without
VB6's padding, so that a line in the saved file is one that VB6 wrote. Each was opened and saved with File > Save As, and what
came out was opened and saved once more: that second file had the same bytes each time. 30 shapes of menu on an ordinary
form, 18 of them on an MDI form and an MDI child as well, with the same answers. None got a load log.

`W` is a menu with the line, and `{ }` holds the menus below one.

**One on a form is always kept,** as `WindowList      =   -1  'True`:

| Form | Saved on |
|---|---|
| `File{Exit}, Win W{Casc}` and `File{Exit}, Win W` | Win |
| `File{Exit}, Win{Casc, List W}`, `Win{List W}` and `Win{List W, Casc}, File{Exit}` | List |
| `File{Exit}, Win{Casc, List W{A, B}}`, with items of its own | List |
| `File{Exit}, Win{More{List W}}` and `File{Exit}, Win{More{List W{A}}}`, two levels down | List |
| `File{Exit}, Win{List W}`, List with Checked, Enabled, HelpContextID, Shortcut and Visible set too | List, with all of them |
| `File{Exit}, Win{A, - W}`, a separator | the separator |

**Of several, the last in the file keeps it.** The others lose it without a word:

| Form | Saved on |
|---|---|
| `One W{A}, Win{List W}` | List |
| `Win{List W}, One W{A}`, also with every property of List set, as in form B | One |
| `One W{A}, Two W{B}` and `Win{One W, Two W}` | Two |
| `Win{One W{A}, Two W{B}}` and `Win{One{A W}, Two W}` | Two |
| `Win{One W, Two{B W}}` | B |
| `Win{One W, Two W}, Bar W, End{Last W}` | Last |

**A menu and one below it, with no rule that we'd defend:**

| Form | Saved on |
|---|---|
| `File{Exit}, Win W{List W}` | **both**, and both again after the second save |
| `File{Exit}, Win{More W{List W}}` | **More and List** |
| `Bar W, Win W{List W}` and `End{Last W}, Win W{List W}` | **Win and List** |
| `Win W{A, List W, B}` | List |
| `Win W{One W, Two W}` | Two |
| `Win W{More{List W}}` and `Win W{More W{List W}}` | List |
| `Win W{One{A W}, Two{B W}}` | B |
| `Win W{List W}, Bar W` | Bar |
| `Win W{List W}, End{Last W}` | Last |

So a pair stays where the lower menu is the only item of the upper one and no later menu has the line. The three nested ones
don't fit that: only the innermost is left there.

**The Menu Editor** takes one on a form. An ordinary form with `One{A, B}, Two{C}`:

| Ticked | At OK | Then |
|---|---|---|
| A alone | taken | saved on A |
| A and B | **"Can't have more than one Window List menu"**, titled "Microsoft Visual Basic", with OK and Help | the editor stays open on B. With B unticked it's taken, and saved on A |
| One and C | the same box | the editor stays on C. With C unticked it's taken, and saved on One |
| One and A, its first item | the same box | the editor stays on A |

The box is enabled for every item, and ticking one leaves the other ticked. So the pair that loading keeps can't be made there.

**What HexIDE does.** It writes the line on every menu that has it. A form that VB6 saved comes back as it was, and one
with several loses none of them. VB6 opens such a form too, and does with it what the tables say. HexIDE's Menu Editor doesn't
refuse a second one yet (#9357).
