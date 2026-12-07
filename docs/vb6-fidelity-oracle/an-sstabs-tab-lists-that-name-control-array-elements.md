## An SSTab's tab lists that name control-array elements (2026-12-07, #6402, SP6 native and p-code, and the IDE's save)

**The question.** An SSTab's saved state lists each tab's controls by name, as `Tab(0).Control(0) = "Text1(1)"` for an
element of a control array (#6402). Does VB6 read that name as element 1 alone, or as the array, or as the first
control named Text1? And what does it do with a name that matches nothing: an element the array doesn't have, or a
control the form doesn't have? Then, what does VB6's own save write back for each?

The SSTab page above records that leaving a tab moves every child on the page and records them, and that "until a tab
has been left, its controls are the ones the form file put on it" (`in-box-controls-the-sstab.md`, "How the pages work
at run time"). So a tab shown for the first time moves back exactly the controls its saved list names. These probes
use that to read which controls a name resolves to.

**The software:** VB6 6.00.9782 (SP6), with TABCTL32.OCX 6.01.9782, on the oracle guest.

**The forms.** Each was written as text, not drawn in the designer. Each has an SSTab of two tabs, saved with tab 0
showing, and the TextBox array `Text1` inside it. A control on a hidden tab is saved 75000 twips to the left, as VB6
saves one.

| Form | `Text1(0)` | `Text1(1)` | `Text1(2)` | Tab 0's list | Tab 1's list |
|---|---|---|---|---|---|
| **A**, an element on each tab | Left 120, on the page | Left -74880 | Left -74880, Top 1200 | `"Text1(0)"` | `"Text1(1)"` |
| **B**, #6402's shape | Left 120, Top 600 | Left 120, Top 1200 | none | `"Text1(1)"`, `"Text1(0)"` | empty |
| **C**, a missing element | as A | as A | as A | `"Text1(0)"` | `"Text1(5)"` |
| **D**, an unknown name | as A | as A | as A | `"Text1(0)"` | `"Nothing1"` |

Form A's `Text1(2)` is off the page and on neither list, so a name read as "the array" or "every Text1" would bring it
back with `Text1(1)`.

The saved-state lines were these, in this order: `Tabs = 2`, `Tab = 0`, `TabHeight = 520`, `TabCaption(0)`,
`Tab(0).ControlEnabled = -1`, tab 0's `Tab(0).Control(i)` lines, `Tab(0).ControlCount`, `TabCaption(1)`,
`Tab(1).ControlEnabled = 0`, tab 1's lines, and `Tab(1).ControlCount`. No `Tab(i).Control(j).Enabled` lines were written.

**The run.** A Sub Main loads the form and logs every `Text1(i).Left` for i from 0 to 5, with error 340 for an element
that isn't there. It does this at load, after `SSTab1.Tab = 1`, after `SSTab1.Tab = 0`, and after `SSTab1.Tab = 1`
again. Each form was built with `/make` as native code and as p-code. All eight builds succeeded with no load log, and
the two builds of each form logged the same lines.

| Form | Step | `Text1(0)` | `Text1(1)` | `Text1(2)` |
|---|---|---|---|---|
| A | as loaded, Tab 0 | 120 | -74880 | -74880 |
| A | Tab = 1 | -74880 | **120** | **-74880** |
| A | Tab = 0 | 120 | -74880 | -74880 |
| A | Tab = 1 again | -74880 | 120 | -74880 |
| B | as loaded, Tab 0 | 120 | 120 | 340 |
| B | Tab = 1 | -74880 | -74880 | 340 |
| B | Tab = 0 | 120 | 120 | 340 |
| C | as loaded, Tab 0 | 120 | -74880 | -74880 |
| C | Tab = 1 | -74880 | **-74880** | -74880 |
| C | Tab = 0, then Tab = 1 again | as the two rows above | | |
| D | every step | as C | | |

Elements 3 to 5 read 340 in every row, as none exists.

**VB6's own save.** Each of A, C and D was opened in VB6's IDE as a one-form project, with its code window showing and
its designer never opened. A comment line was typed into the code, and Ctrl+S saved the form. The control blocks were
written back as before, apart from VB6's own alignment and comments. Its tab lines:

| Form | Tab 0's lines | Tab 1's lines |
|---|---|---|
| A | `Tab(0).Control(0) = "Text1(0)"`, **`Tab(0).Control(0).Enabled = 0 'False`**, `ControlCount = 1` | `Tab(1).Control(0) = "Text1(1)"`, `ControlCount = 1` |
| C | as A | **no `Control(0)` line, `ControlCount = 0`** |
| D | as A | **no `Control(0)` line, `ControlCount = 0`** |

In all three the save also dropped the `Tab = 0` line, the default, and wrote `Tab(0).ControlEnabled = -1 'True` and
`Tab(1).ControlEnabled = 0 'False` with their comments.

**Readings:**
- **A tab list's `"Text1(1)"` is element 1 of the array, and only that element.** Form A's first `Tab = 1` brought back
  `Text1(1)` and left `Text1(2)`, which is in the same array and was off the page, where it was.
- **The order of a list doesn't matter for which controls move.** Form B lists `Text1(1)` before `Text1(0)`, and both
  moved together.
- **A name that resolves to nothing is ignored at run time.** It isn't a load error, it builds with no log, and no
  run-time error is raised. It moves nothing. That holds for a missing element (`"Text1(5)"`) and for an unknown name
  (`"Nothing1"`).
- **VB6's save keeps an element's name as `Name(index)`, and drops a name that resolves to nothing,** with
  `ControlCount` lowered to match. So a form round-trips its element names unchanged, and an unresolved name doesn't
  survive VB6's next save.
- **The save added a `Tab(0).Control(0).Enabled = 0` line for the control on the tab showing at save, and none for
  tab 1's control.** The forms as written had no such lines. That differs from a form drawn in the designer, where the
  SSTab page's #2696 section found the line written for every listed control on every tab. These forms were never
  shown in the designer, and the probe doesn't say why only tab 0's control gained the line. Measured, but no rule
  here explains it.

**Also seen:** the first build of these forms had a generator fault. Each TextBox block's `End` ran onto the line of
the next block's `Begin`, as `End      Begin VB.TextBox Text1`, and the last `End` onto the SSTab's own. VB6 built that
form with no load log, ran it with the same rows as above, and its IDE saved it with each `End` and `Begin` on a line
of its own. The rows above are from the corrected forms.

**Not measured:**
- the designer, which didn't open any of these forms;
- a list naming one element on two tabs;
- an element on the page while it is listed on a hidden tab;
- an unresolved name on the tab showing at load.
