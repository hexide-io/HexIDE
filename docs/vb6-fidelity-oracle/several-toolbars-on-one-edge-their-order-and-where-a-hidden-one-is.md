### Several Toolbars on one edge: their order, and where a hidden one is (2026-12-22, #7402, #7817, `/make`, native and p-code, SP6)

**The question.** Earlier sittings read "the order on an edge is fixed" off bars that were hidden one at a time. Does the
order survive two hidden together, an inner bottom bar that grows as it wraps, and an assigned `Top`? What does a hidden
bar's `Top` do meanwhile?

**The probe.** Thirteen projects, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10
guest's console on 2026-12-22 and 23 (hexide-int). The two builds logged the same lines. Every bar was saved with
`Appearance = 1` on an ordinary form with a 6000 by 4005 client. The bar given buttons before the form is shown (A A
separator A A, "Alpha") is 660 high at 6000 wide and 1800 at 1800; the others are 420. After each statement the program called
`DoEvents`, then read `Top`, `Height` and `Visible` of every bar, and each bar's window with `GetWindowRect`. The tables
give `Top` before and after. A row that repeated is given once.

**The answer: the order isn't fixed.** VB6 lays an edge out again after every change, by where each bar is at that moment.

**The rule, on the top edge.** It gives every visible bar's place in all 376 steps of the five sittings that read a shared
top edge (computed by a script, not by eye), and a hidden bar's in all but 6:

1. **Sort the visible bars by `Top`,** in whole pixels. On a tie, the bar just shown, loaded or given a `Top` goes outside.
2. **Place them from the edge inwards,** each at the end of the one before.
3. **When that moves a visible bar, the bars beyond it move by the same distance,** hidden ones included. "Beyond" is a
   `Top` at or past the moved bar's when it's pushed in, and past it when it closes up.
4. **A hidden bar takes no space.** Its `Top` is wherever rule 3 has left it, and that is the `Top` rule 1 sorts by when
   it's shown again.

So one bar hidden and shown again goes back to its old place, and two hidden together may not. With A, B and C on the top
edge: hide B, hide A, show B, and B is **inside** C. The odd one out in the first table, `C.Top = 10` sending the hidden A
from 660 to 1305, is rule 3: C is put back from 10 to 660, 43 whole pixels, and A goes 43 pixels too.

**On the bottom edge** the same rule holds from the bottom up, sorting by each bar's bottom edge, `Top` plus `Height`. **So
an inner bar that wraps becomes the outer one:** it grows downwards from its `Top`, and its bottom edge passes the other's
(`narrow to 1800` in the second table). 299 of 310 steps fit.

**What resisted explanation.** Every one of the 11 bottom-edge misses is a tie between two bars of different heights whose
bottom edges are level when one is shown. Which goes outside then follows neither the bar shown, the file's order, the
taller nor the shorter. The hidden bars that miss are ties as well: a hidden bar level with the visible one being moved. In
6 top-edge steps and 5 bottom-edge ones it did the opposite of rule 3, staying where the rule moves it or the reverse.

**Overturned:** "the order on an edge is fixed, and showing or hiding a bar never changes it", which
[the `Load` sitting](in-box-controls-the-toolbar.md) read from 17 steps with one bar hidden at a time.

**Three bars on the top edge, B the 660 one,** `narrow` and `widen` changing the form's inside to 1800 and 6000:

| Statement | `Top` before | `Top` after |
|---|---|---|
| `C.Top = 1` | A 0, B 420, C 1080 | A 420, B 840, C 0 |
| `C.Top = 2000` | A 420, B 840, C 0 | A 0, B 420, C 1080 |
| `A.Top = 1100` | A 0, B 420, C 1080 | A 1080, B 0, C 660 |
| `A.Top = 5` | A 1080, B 0, C 660 | A 0, B 420, C 1080 |
| `B.Top = 1000` | A 0, B 420, C 1080 | A 0, B 420, C 1080 |
| `B.Top = 1` | A 0, B 420, C 1080 | A 660, B 0, C 1080 |
| `A.Top = 430` | A 660, B 0, C 1080 | A 660, B 0, C 1080 |
| `C.Top = 700` | A 660, B 0, C 1080 | A 660, B 0, C 1080 |
| `A.Visible = False` | A 660, B 0, C 1080 | A 660 hidden, B 0, C 660 |
| `C.Top = 10` | A 660 hidden, B 0, C 660 | A 1305 hidden, B 0, C 660 |
| `A.Visible = True` | A 1305 hidden, B 0, C 660 | A 1080, B 0, C 660 |
| `A.Top = 1` | A 1080, B 0, C 660 | A 0, B 420, C 1080 |
| `B.Top = 700` | A 0, B 420, C 1080 | A 0, B 420, C 1080 |
| `C.Top = 3000` | A 0, B 420, C 1080 | A 0, B 420, C 1080 |
| `narrow to 1800` | A 0, B 420, C 1080 | A 0, B 420, C 2220 |
| `hide B` | A 0, B 420, C 2220 | A 0, B 420 hidden, C 420 |
| `show B` | A 0, B 420 hidden, C 420 | A 0, B 420, C 2220 |
| `hide A` | A 0, B 420, C 2220 | A 0 hidden, B 0, C 1800 |
| `show A` | A 0 hidden, B 0, C 1800 | A 0, B 420, C 2220 |
| `widen to 6000` | A 0, B 420, C 2220 | A 0, B 420, C 1080 |
| `narrow again` | A 0, B 420, C 1080 | A 0, B 420, C 2220 |
| `add a button to B` | A 0, B 420, C 2220 | A 0, B 420, C 2220 |

**Two and three bars on the bottom edge, B the 660 one:**

| Statement | `Top` before | `Top` after |
|---|---|---|
| `narrow to 1800` | A 3585, B 2925 | A 1785, B 2205 |
| `hide A` | A 1785, B 2205 | A 1785 hidden, B 2205 |
| `show A` | A 1785 hidden, B 2205 | A 1785, B 2205 |
| `hide B` | A 1785, B 2205 | A 3585, B 2205 hidden |
| `show B` | A 3585, B 2205 hidden | A 3585, B 1785 |
| `widen to 6000` | A 3585, B 1785 | A 3585, B 2925 |
| `narrow again` | A 3585, B 2925 | A 1785, B 2205 |
| `add a button to B` | A 1785, B 2205 | A 1785, B 2205 |
| `C.Top = 3700` | A 3585, B 2925, C 2505 | A 3165, B 2505, C 3585 |
| `C.Top = 100` | A 3165, B 2505, C 3585 | A 3585, B 2925, C 2505 |
| `A.Top = 2800` | A 3585, B 2925, C 2505 | A 2925, B 3345, C 2505 |
| `A.Top = 3999` | A 2925, B 3345, C 2505 | A 3585, B 2925, C 2505 |
| `B.Top = 2700` | A 3585, B 2925, C 2505 | A 3585, B 2925, C 2505 |
| `B.Top = 3999` | A 3585, B 2925, C 2505 | A 2925, B 3345, C 2505 |
| `narrow to 1800` | A 3585, B 2925, C 2505 | A 1785, B 2205, C 1365 |
| `hide B` | A 1785, B 2205, C 1365 | A 3585, B 2205 hidden, C 3165 |
| `show B` | A 3585, B 2205 hidden, C 3165 | A 3585, B 1785, C 1365 |
| `hide A` | A 3585, B 1785, C 1365 | A 3585 hidden, B 2205, C 1785 |
| `show A` | A 3585 hidden, B 2205, C 1785 | A 3585, B 1785, C 1365 |
| `widen to 6000` | A 3585, B 1785, C 1365 | A 3585, B 2925, C 2505 |
| `narrow again` | A 3585, B 2925, C 2505 | A 1785, B 2205, C 1365 |
| `add a button to B` | A 1785, B 2205, C 1365 | A 1785, B 2205, C 1365 |

**Every order of hiding and showing two or three of three bars on the top edge,** with their `Top`s assigned in between to
put them back:

| Statement | `Top` before | `Top` after |
|---|---|---|
| `A.Visible = False` | A 0, B 420, C 1080 | A 0 hidden, B 0, C 660 |
| `B.Visible = False` | A 0 hidden, B 0, C 660 | A 0 hidden, B 0 hidden, C 0 |
| `A.Visible = True` | A 0 hidden, B 0 hidden, C 0 | A 0, B 420 hidden, C 420 |
| `B.Visible = True` | A 0, B 420 hidden, C 420 | A 0, B 420, C 1080 |
| `C.Top = 3000` | A 0, B 420, C 1080 | A 0, B 420, C 1080 |
| `B.Top = 1` | A 0, B 420, C 1080 | A 660, B 0, C 1080 |
| `A.Top = 1` | A 660, B 0, C 1080 | A 0, B 420, C 1080 |
| `B.Visible = True` | A 0 hidden, B 0 hidden, C 0 | A 660 hidden, B 0, C 660 |
| `A.Visible = True` | A 660 hidden, B 0, C 660 | A 660, B 0, C 1080 |
| `C.Top = 3000` | A 660, B 0, C 1080 | A 660, B 0, C 1080 |
| `B.Top = 1` | A 660, B 0, C 1080 | A 660, B 0, C 1080 |
| `C.Visible = False` | A 0 hidden, B 0, C 660 | A 0 hidden, B 0, C 660 hidden |
| `A.Visible = True` | A 0 hidden, B 0, C 660 hidden | A 0, B 420, C 1080 hidden |
| `C.Visible = True` | A 0, B 420, C 1080 hidden | A 0, B 420, C 1080 |
| `C.Visible = True` | A 0 hidden, B 0, C 660 hidden | A 0 hidden, B 0, C 660 |
| `A.Visible = True` | A 0 hidden, B 0, C 660 | A 0, B 420, C 1080 |
| `B.Visible = False` | A 0, B 420, C 1080 | A 0, B 420 hidden, C 420 |
| `A.Visible = False` | A 0, B 420 hidden, C 420 | A 0 hidden, B 420 hidden, C 0 |
| `B.Visible = True` | A 0 hidden, B 420 hidden, C 0 | A 0 hidden, B 420, C 0 |
| `A.Visible = True` | A 0 hidden, B 420, C 0 | A 0, B 840, C 420 |
| `C.Top = 3000` | A 0, B 840, C 420 | A 0, B 420, C 1080 |
| `A.Visible = True` | A 0 hidden, B 420 hidden, C 0 | A 0, B 840 hidden, C 420 |
| `B.Visible = True` | A 0, B 840 hidden, C 420 | A 0, B 840, C 420 |
| `C.Visible = False` | A 0, B 420 hidden, C 420 | A 0, B 420 hidden, C 420 hidden |
| `B.Visible = True` | A 0, B 420 hidden, C 420 hidden | A 0, B 420, C 420 hidden |
| `C.Visible = True` | A 0, B 420, C 420 hidden | A 0, B 840, C 420 |
| `C.Visible = True` | A 0, B 420 hidden, C 420 hidden | A 0, B 420 hidden, C 420 |
| `C.Visible = False` | A 0, B 420, C 1080 | A 0, B 420, C 1080 hidden |
| `A.Visible = False` | A 0, B 420, C 1080 hidden | A 0 hidden, B 0, C 660 hidden |
| `B.Visible = False` | A 0, B 420, C 1080 hidden | A 0, B 420 hidden, C 1080 hidden |
| `C.Visible = True` | A 0, B 420 hidden, C 1080 hidden | A 0, B 420 hidden, C 420 |
| `B.Visible = True` | A 0, B 420 hidden, C 1080 hidden | A 0, B 420, C 1080 hidden |
| `C.Visible = False` | A 0 hidden, B 0 hidden, C 0 | A 0 hidden, B 0 hidden, C 0 hidden |
| `A.Visible = True` | A 0 hidden, B 0 hidden, C 0 hidden | A 0, B 0 hidden, C 0 hidden |
| `B.Visible = True` | A 0, B 0 hidden, C 0 hidden | A 660, B 0, C 0 hidden |
| `C.Visible = True` | A 660, B 0, C 0 hidden | A 1080, B 420, C 0 |
| `C.Top = 3000` | A 1080, B 420, C 0 | A 660, B 0, C 1080 |
| `C.Visible = True` | A 0, B 0 hidden, C 0 hidden | A 420, B 420 hidden, C 0 |
| `B.Visible = True` | A 420, B 420 hidden, C 0 | A 1080, B 420, C 0 |
| `B.Visible = True` | A 0 hidden, B 0 hidden, C 0 hidden | A 0 hidden, B 0, C 0 hidden |
| `A.Visible = True` | A 0 hidden, B 0, C 0 hidden | A 0, B 420, C 0 hidden |
| `C.Visible = True` | A 0, B 420, C 0 hidden | A 420, B 840, C 0 |
| `C.Top = 3000` | A 420, B 840, C 0 | A 0, B 420, C 1080 |
| `C.Visible = True` | A 0 hidden, B 0, C 0 hidden | A 420 hidden, B 420, C 0 |
| `A.Visible = True` | A 420 hidden, B 420, C 0 | A 420, B 840, C 0 |
| `C.Visible = True` | A 0 hidden, B 0 hidden, C 0 hidden | A 0 hidden, B 0 hidden, C 0 |
| `narrow to 1800` | A 0, B 420, C 1080 | A 0, B 420, C 2220 |
| `hide A` | A 0, B 420, C 2220 | A 0 hidden, B 0, C 1800 |
| `show A` | A 0 hidden, B 0, C 1800 | A 0, B 420, C 2220 |
| `hide B` | A 0, B 420, C 2220 | A 0, B 420 hidden, C 420 |
| `show B` | A 0, B 420 hidden, C 420 | A 0, B 420, C 2220 |
| `widen to 6000` | A 0, B 420, C 2220 | A 0, B 420, C 1080 |
| `narrow again` | A 0, B 420, C 1080 | A 0, B 420, C 2220 |
| `add a button to B` | A 0, B 420, C 2220 | A 0, B 420, C 2220 |

**The same on the bottom edge:**

| Statement | `Top` before | `Top` after |
|---|---|---|
| `A.Visible = False` | A 3585, B 2925, C 2505 | A 3585 hidden, B 3345, C 2925 |
| `B.Visible = False` | A 3585 hidden, B 3345, C 2925 | A 3585 hidden, B 3345 hidden, C 3585 |
| `A.Visible = True` | A 3585 hidden, B 3345 hidden, C 3585 | A 3585, B 2925 hidden, C 3165 |
| `B.Visible = True` | A 3585, B 2925 hidden, C 3165 | A 3585, B 2925, C 2505 |
| `C.Top = 100` | A 3585, B 2925, C 2505 | A 3585, B 2925, C 2505 |
| `B.Top = 3999` | A 3585, B 2925, C 2505 | A 2925, B 3345, C 2505 |
| `A.Top = 3999` | A 2925, B 3345, C 2505 | A 3585, B 2925, C 2505 |
| `B.Visible = True` | A 3585 hidden, B 3345 hidden, C 3585 | A 3585 hidden, B 2925, C 3585 |
| `A.Visible = True` | A 3585 hidden, B 2925, C 3585 | A 3585, B 2505, C 3165 |
| `C.Top = 100` | A 3585, B 2505, C 3165 | A 3585, B 2925, C 2505 |
| `C.Visible = False` | A 3585 hidden, B 3345, C 2925 | A 3585 hidden, B 3345, C 2925 hidden |
| `A.Visible = True` | A 3585 hidden, B 3345, C 2925 hidden | A 3585, B 2925, C 2505 hidden |
| `C.Visible = True` | A 3585, B 2925, C 2505 hidden | A 3585, B 2925, C 2505 |
| `C.Visible = True` | A 3585 hidden, B 3345, C 2925 hidden | A 3585 hidden, B 3345, C 2925 |
| `A.Visible = True` | A 3585 hidden, B 3345, C 2925 | A 3585, B 2925, C 2505 |
| `B.Visible = False` | A 3585, B 2925, C 2505 | A 3585, B 2925 hidden, C 3165 |
| `A.Visible = False` | A 3585, B 2925 hidden, C 3165 | A 3585 hidden, B 2925 hidden, C 3585 |
| `B.Visible = True` | A 3585 hidden, B 2925 hidden, C 3585 | A 3585 hidden, B 2925, C 3585 |
| `A.Visible = True` | A 3585 hidden, B 2925 hidden, C 3585 | A 3585, B 2505 hidden, C 3165 |
| `B.Visible = True` | A 3585, B 2505 hidden, C 3165 | A 3585, B 2505, C 3165 |
| `C.Visible = False` | A 3585, B 2925 hidden, C 3165 | A 3585, B 2925 hidden, C 3165 hidden |
| `B.Visible = True` | A 3585, B 2925 hidden, C 3165 hidden | A 3585, B 2925, C 3165 hidden |
| `C.Visible = True` | A 3585, B 2925, C 3165 hidden | A 3585, B 2925, C 2505 |
| `C.Visible = True` | A 3585, B 2925 hidden, C 3165 hidden | A 3585, B 2925 hidden, C 3165 |
| `C.Visible = False` | A 3585, B 2925, C 2505 | A 3585, B 2925, C 2505 hidden |
| `A.Visible = False` | A 3585, B 2925, C 2505 hidden | A 3585 hidden, B 3345, C 2925 hidden |
| `B.Visible = False` | A 3585, B 2925, C 2505 hidden | A 3585, B 2925 hidden, C 2505 hidden |
| `C.Visible = True` | A 3585, B 2925 hidden, C 2505 hidden | A 3585, B 2925 hidden, C 3165 |
| `B.Visible = True` | A 3585, B 2925 hidden, C 2505 hidden | A 3585, B 2925, C 2505 hidden |
| `C.Visible = False` | A 3585 hidden, B 3345 hidden, C 3585 | A 3585 hidden, B 3345 hidden, C 3585 hidden |
| `A.Visible = True` | A 3585 hidden, B 3345 hidden, C 3585 hidden | A 3585, B 3345 hidden, C 3585 hidden |
| `B.Visible = True` | A 3585, B 3345 hidden, C 3585 hidden | A 3585, B 2925, C 3585 hidden |
| `C.Visible = True` | A 3585, B 2925, C 3585 hidden | A 3165, B 2505, C 3585 |
| `C.Top = 100` | A 3165, B 2505, C 3585 | A 3585, B 2925, C 2505 |
| `C.Visible = True` | A 3585, B 3345 hidden, C 3585 hidden | A 3165, B 2925 hidden, C 3585 |
| `B.Visible = True` | A 3165, B 2925 hidden, C 3585 | A 3165, B 2505, C 3585 |
| `B.Visible = True` | A 3585 hidden, B 3345 hidden, C 3585 hidden | A 3585 hidden, B 3345, C 3585 hidden |
| `A.Visible = True` | A 3585 hidden, B 3345, C 3585 hidden | A 3585, B 2925, C 3585 hidden |
| `C.Visible = True` | A 3585 hidden, B 3345, C 3585 hidden | A 3585 hidden, B 2925, C 3585 |
| `C.Visible = True` | A 3585 hidden, B 3345 hidden, C 3585 hidden | A 3585 hidden, B 3345 hidden, C 3585 |
| `narrow to 1800` | A 3585, B 2925, C 2505 | A 1785, B 2205, C 1365 |
| `hide A` | A 1785, B 2205, C 1365 | A 1785 hidden, B 2205, C 1785 |
| `show A` | A 1785 hidden, B 2205, C 1785 | A 1785, B 2205, C 1365 |
| `hide B` | A 1785, B 2205, C 1365 | A 3585, B 2205 hidden, C 3165 |
| `show B` | A 3585, B 2205 hidden, C 3165 | A 3585, B 1785, C 1365 |
| `widen to 6000` | A 3585, B 1785, C 1365 | A 3585, B 2925, C 2505 |
| `narrow again` | A 3585, B 2925, C 2505 | A 1785, B 2205, C 1365 |
| `add a button to B` | A 1785, B 2205, C 1365 | A 1785, B 2205, C 1365 |

**A control array, with the elements `Load` adds,** no `Top` assigned. B(0) is the 660 one, except in the rows where
B(1) is, and a loaded element copies the lowest one's buttons:

| Statement | `Top` before | `Top` after |
|---|---|---|
| `show B(2)` | B(0) 0, B(1) 660, B(2) 0 hidden | B(0) 660, B(1) 1320, B(2) 0 |
| `narrow to 1800` | B(0) 660, B(1) 1320, B(2) 0 | B(0) 1800, B(1) 3600, B(2) 0 |
| `hide B(0)` | B(0) 1800, B(1) 3600, B(2) 0 | B(0) 1800 hidden, B(1) 1800, B(2) 0 |
| `show B(0)` | B(0) 1800 hidden, B(1) 1800, B(2) 0 | B(0) 1800, B(1) 3600, B(2) 0 |
| `hide B(2)` | B(0) 1800, B(1) 3600, B(2) 0 | B(0) 0, B(1) 1800, B(2) 0 hidden |
| `show B(2)` | B(0) 0, B(1) 1800, B(2) 0 hidden | B(0) 1800, B(1) 3600, B(2) 0 |
| `widen to 6000` | B(0) 1800, B(1) 3600, B(2) 0 | B(0) 660, B(1) 1320, B(2) 0 |
| `narrow again` | B(0) 660, B(1) 1320, B(2) 0 | B(0) 1800, B(1) 3600, B(2) 0 |
| `add a button to B(0)` | B(0) 1800, B(1) 3600, B(2) 0 | B(0) 1800, B(1) 3600, B(2) 0 |
| `show B(2)` | B(0) 0, B(1) 420, B(2) 0 hidden | B(0) 420, B(1) 840, B(2) 0 |
| `narrow to 1800` | B(0) 420, B(1) 840, B(2) 0 | B(0) 420, B(1) 840, B(2) 0 |
| `hide B(1)` | B(0) 420, B(1) 840, B(2) 0 | B(0) 420, B(1) 840 hidden, B(2) 0 |
| `show B(1)` | B(0) 420, B(1) 840 hidden, B(2) 0 | B(0) 420, B(1) 840, B(2) 0 |
| `hide B(2)` | B(0) 420, B(1) 840, B(2) 0 | B(0) 0, B(1) 420, B(2) 0 hidden |
| `widen to 6000` | B(0) 420, B(1) 840, B(2) 0 | B(0) 420, B(1) 840, B(2) 0 |
| `narrow again` | B(0) 420, B(1) 840, B(2) 0 | B(0) 420, B(1) 840, B(2) 0 |
| `add a button to B(1)` | B(0) 420, B(1) 840, B(2) 0 | B(0) 420, B(1) 840, B(2) 0 |
| `show B(2)` | B(0) 3345, B(1) 2925, B(2) 3345 hidden | B(0) 2685, B(1) 2265, B(2) 3345 |
| `narrow to 1800` | B(0) 2685, B(1) 2265, B(2) 3345 | B(0) 405, B(1) -15, B(2) 2205 |
| `hide B(0)` | B(0) 405, B(1) -15, B(2) 2205 | B(0) 405 hidden, B(1) 1785, B(2) 2205 |
| `show B(0)` | B(0) 405 hidden, B(1) 1785, B(2) 2205 | B(0) 405, B(1) -15, B(2) 2205 |
| `hide B(2)` | B(0) 405, B(1) -15, B(2) 2205 | B(0) 2205, B(1) 1785, B(2) 2205 hidden |
| `show B(2)` | B(0) 2205, B(1) 1785, B(2) 2205 hidden | B(0) 405, B(1) -15, B(2) 2205 |
| `widen to 6000` | B(0) 405, B(1) -15, B(2) 2205 | B(0) 2685, B(1) 2265, B(2) 3345 |
| `narrow again` | B(0) 2685, B(1) 2265, B(2) 3345 | B(0) 405, B(1) -15, B(2) 2205 |
| `add a button to B(0)` | B(0) 405, B(1) -15, B(2) 2205 | B(0) 405, B(1) -15, B(2) 2205 |
| `B(2).Visible = True` | B(0) 0, B(1) 660, B(2) 0 hidden | B(0) 660, B(1) 1320, B(2) 0 |
| `B(0).Visible = False` | B(0) 660, B(1) 1320, B(2) 0 | B(0) 660 hidden, B(1) 660, B(2) 0 |
| `B(1).Visible = False` | B(0) 660 hidden, B(1) 660, B(2) 0 | B(0) 660 hidden, B(1) 660 hidden, B(2) 0 |
| `B(0).Visible = True` | B(0) 660 hidden, B(1) 660 hidden, B(2) 0 | B(0) 660, B(1) 660 hidden, B(2) 0 |
| `B(1).Visible = True` | B(0) 660, B(1) 660 hidden, B(2) 0 | B(0) 1080, B(1) 660, B(2) 0 |
| `B(0).Visible = False` | B(0) 1080, B(1) 660, B(2) 0 | B(0) 1080 hidden, B(1) 660, B(2) 0 |
| `B(1).Visible = False` | B(0) 1080 hidden, B(1) 660, B(2) 0 | B(0) 1080 hidden, B(1) 660 hidden, B(2) 0 |
| `B(1).Visible = True` | B(0) 1080 hidden, B(1) 660 hidden, B(2) 0 | B(0) 1080 hidden, B(1) 660, B(2) 0 |
| `B(0).Visible = True` | B(0) 1080 hidden, B(1) 660, B(2) 0 | B(0) 1080, B(1) 660, B(2) 0 |
| `B(2).Visible = False` | B(0) 1080 hidden, B(1) 660, B(2) 0 | B(0) 420 hidden, B(1) 0, B(2) 0 hidden |
| `B(0).Visible = True` | B(0) 420 hidden, B(1) 0, B(2) 0 hidden | B(0) 420, B(1) 0, B(2) 0 hidden |
| `B(2).Visible = True` | B(0) 420, B(1) 0, B(2) 0 hidden | B(0) 1080, B(1) 660, B(2) 0 |
| `B(2).Visible = True` | B(0) 420 hidden, B(1) 0, B(2) 0 hidden | B(0) 1080 hidden, B(1) 660, B(2) 0 |
| `B(1).Visible = False` | B(0) 1080, B(1) 660, B(2) 0 | B(0) 660, B(1) 660 hidden, B(2) 0 |
| `B(0).Visible = False` | B(0) 660, B(1) 660 hidden, B(2) 0 | B(0) 660 hidden, B(1) 660 hidden, B(2) 0 |
| `B(1).Visible = True` | B(0) 660 hidden, B(1) 660 hidden, B(2) 0 | B(0) 660 hidden, B(1) 660, B(2) 0 |
| `B(0).Visible = True` | B(0) 660 hidden, B(1) 660, B(2) 0 | B(0) 660, B(1) 1320, B(2) 0 |
| `B(1).Visible = False` | B(0) 660, B(1) 1320, B(2) 0 | B(0) 660, B(1) 1320 hidden, B(2) 0 |
| `B(0).Visible = False` | B(0) 660, B(1) 1320 hidden, B(2) 0 | B(0) 660 hidden, B(1) 1320 hidden, B(2) 0 |
| `B(0).Visible = True` | B(0) 660 hidden, B(1) 1320 hidden, B(2) 0 | B(0) 660, B(1) 1320 hidden, B(2) 0 |
| `B(1).Visible = True` | B(0) 660, B(1) 1320 hidden, B(2) 0 | B(0) 660, B(1) 1320, B(2) 0 |
| `B(2).Visible = False` | B(0) 660, B(1) 1320 hidden, B(2) 0 | B(0) 0, B(1) 660 hidden, B(2) 0 hidden |
| `B(1).Visible = True` | B(0) 0, B(1) 660 hidden, B(2) 0 hidden | B(0) 0, B(1) 660, B(2) 0 hidden |
| `B(2).Visible = True` | B(0) 0, B(1) 660 hidden, B(2) 0 hidden | B(0) 660, B(1) 1320 hidden, B(2) 0 |
| `B(2).Visible = False` | B(0) 660, B(1) 1320, B(2) 0 | B(0) 0, B(1) 660, B(2) 0 hidden |
| `B(0).Visible = False` | B(0) 0, B(1) 660, B(2) 0 hidden | B(0) 0 hidden, B(1) 0, B(2) 0 hidden |
| `B(2).Visible = True` | B(0) 0 hidden, B(1) 0, B(2) 0 hidden | B(0) 660 hidden, B(1) 660, B(2) 0 |
| `B(0).Visible = True` | B(0) 0 hidden, B(1) 0, B(2) 0 hidden | B(0) 0, B(1) 660, B(2) 0 hidden |
| `B(1).Visible = False` | B(0) 0, B(1) 660, B(2) 0 hidden | B(0) 0, B(1) 660 hidden, B(2) 0 hidden |
| `B(2).Visible = False` | B(0) 660 hidden, B(1) 660 hidden, B(2) 0 | B(0) 660 hidden, B(1) 660 hidden, B(2) 0 hidden |
| `B(0).Visible = True` | B(0) 660 hidden, B(1) 660 hidden, B(2) 0 hidden | B(0) 0, B(1) 660 hidden, B(2) 0 hidden |
| `B(1).Visible = True` | B(0) 660 hidden, B(1) 660 hidden, B(2) 0 hidden | B(0) 0 hidden, B(1) 0, B(2) 0 hidden |
| `B(2).Visible = True` | B(0) 660 hidden, B(1) 660 hidden, B(2) 0 hidden | B(0) 660 hidden, B(1) 660 hidden, B(2) 0 |
| `B(2).Visible = False` | B(0) 1080 hidden, B(1) 660 hidden, B(2) 0 | B(0) 1080 hidden, B(1) 660 hidden, B(2) 0 hidden |
| `B(2).Visible = True` | B(0) 1080 hidden, B(1) 660 hidden, B(2) 0 hidden | B(0) 1080 hidden, B(1) 660 hidden, B(2) 0 |
| `narrow to 1800` | B(0) 1080, B(1) 660, B(2) 0 | B(0) 2220, B(1) 1800, B(2) 0 |
| `hide B(0)` | B(0) 2220, B(1) 1800, B(2) 0 | B(0) 2220 hidden, B(1) 1800, B(2) 0 |
| `show B(0)` | B(0) 2220 hidden, B(1) 1800, B(2) 0 | B(0) 2220, B(1) 1800, B(2) 0 |
| `hide B(1)` | B(0) 2220, B(1) 1800, B(2) 0 | B(0) 1800, B(1) 1800 hidden, B(2) 0 |
| `show B(1)` | B(0) 1800, B(1) 1800 hidden, B(2) 0 | B(0) 2220, B(1) 1800, B(2) 0 |
| `widen to 6000` | B(0) 2220, B(1) 1800, B(2) 0 | B(0) 1080, B(1) 660, B(2) 0 |
| `narrow again` | B(0) 1080, B(1) 660, B(2) 0 | B(0) 2220, B(1) 1800, B(2) 0 |
| `add a button to B(0)` | B(0) 2220, B(1) 1800, B(2) 0 | B(0) 2220, B(1) 1800, B(2) 0 |
| `B(2).Visible = True` | B(0) 3345, B(1) 2925, B(2) 3345 hidden | B(0) 2685, B(1) 2265, B(2) 3345 |
| `B(0).Visible = False` | B(0) 2685, B(1) 2265, B(2) 3345 | B(0) 2685 hidden, B(1) 2925, B(2) 3345 |
| `B(1).Visible = False` | B(0) 2685 hidden, B(1) 2925, B(2) 3345 | B(0) 2685 hidden, B(1) 2925 hidden, B(2) 3345 |
| `B(0).Visible = True` | B(0) 2685 hidden, B(1) 2925 hidden, B(2) 3345 | B(0) 2685, B(1) 2925 hidden, B(2) 3345 |
| `B(1).Visible = True` | B(0) 2685, B(1) 2925 hidden, B(2) 3345 | B(0) 2685, B(1) 2265, B(2) 3345 |
| `B(1).Visible = True` | B(0) 2685 hidden, B(1) 2925 hidden, B(2) 3345 | B(0) 2685 hidden, B(1) 2925, B(2) 3345 |
| `B(0).Visible = True` | B(0) 2685 hidden, B(1) 2925, B(2) 3345 | B(0) 2685, B(1) 2265, B(2) 3345 |
| `B(2).Visible = False` | B(0) 2685 hidden, B(1) 2925, B(2) 3345 | B(0) 2685 hidden, B(1) 3585, B(2) 3345 hidden |
| `B(0).Visible = True` | B(0) 2685 hidden, B(1) 3585, B(2) 3345 hidden | B(0) 2925, B(1) 3585, B(2) 3345 hidden |
| `B(2).Visible = True` | B(0) 2925, B(1) 3585, B(2) 3345 hidden | B(0) 2265, B(1) 3585, B(2) 2925 |
| `B(0).Visible = False` | B(0) 2265, B(1) 3585, B(2) 2925 | B(0) 2265 hidden, B(1) 3585, B(2) 2925 |
| `B(2).Visible = False` | B(0) 2265 hidden, B(1) 3585, B(2) 2925 | B(0) 2265 hidden, B(1) 3585, B(2) 2925 hidden |
| `B(2).Visible = True` | B(0) 2265 hidden, B(1) 3585, B(2) 2925 hidden | B(0) 2265 hidden, B(1) 3585, B(2) 2925 |
| `B(0).Visible = True` | B(0) 2265 hidden, B(1) 3585, B(2) 2925 | B(0) 2265, B(1) 3585, B(2) 2925 |
| `B(1).Visible = False` | B(0) 2265, B(1) 3585, B(2) 2925 | B(0) 2685, B(1) 3585 hidden, B(2) 3345 |
| `B(0).Visible = False` | B(0) 2685, B(1) 3585 hidden, B(2) 3345 | B(0) 2685 hidden, B(1) 3585 hidden, B(2) 3345 |
| `B(1).Visible = True` | B(0) 2685 hidden, B(1) 3585 hidden, B(2) 3345 | B(0) 2265 hidden, B(1) 3585, B(2) 2925 |
| `B(0).Visible = True` | B(0) 2685 hidden, B(1) 3585 hidden, B(2) 3345 | B(0) 2685, B(1) 3585 hidden, B(2) 3345 |
| `B(1).Visible = True` | B(0) 2685, B(1) 3585 hidden, B(2) 3345 | B(0) 2265, B(1) 3585, B(2) 2925 |
| `B(2).Visible = False` | B(0) 2685, B(1) 3585 hidden, B(2) 3345 | B(0) 3345, B(1) 3585 hidden, B(2) 3345 hidden |
| `B(1).Visible = True` | B(0) 3345, B(1) 3585 hidden, B(2) 3345 hidden | B(0) 3345, B(1) 2925, B(2) 3345 hidden |
| `B(1).Visible = False` | B(0) 2685, B(1) 2265, B(2) 3345 | B(0) 2685, B(1) 2265 hidden, B(2) 3345 |
| `B(2).Visible = False` | B(0) 2685, B(1) 2265 hidden, B(2) 3345 | B(0) 3345, B(1) 2925 hidden, B(2) 3345 hidden |
| `B(2).Visible = True` | B(0) 3345, B(1) 2925 hidden, B(2) 3345 hidden | B(0) 2685, B(1) 2265 hidden, B(2) 3345 |
| `B(1).Visible = True` | B(0) 2685, B(1) 2265 hidden, B(2) 3345 | B(0) 2685, B(1) 2265, B(2) 3345 |
| `B(2).Visible = False` | B(0) 2685, B(1) 2265, B(2) 3345 | B(0) 3345, B(1) 2925, B(2) 3345 hidden |
| `B(0).Visible = False` | B(0) 3345, B(1) 2925, B(2) 3345 hidden | B(0) 3345 hidden, B(1) 3585, B(2) 3345 hidden |
| `B(2).Visible = True` | B(0) 3345 hidden, B(1) 3585, B(2) 3345 hidden | B(0) 3345 hidden, B(1) 2925, B(2) 3345 |
| `B(0).Visible = True` | B(0) 3345 hidden, B(1) 2925, B(2) 3345 | B(0) 3345, B(1) 2265, B(2) 2685 |
| `B(2).Visible = False` | B(0) 3345, B(1) 2265, B(2) 2685 | B(0) 3345, B(1) 2925, B(2) 2685 hidden |
| `B(0).Visible = False` | B(0) 3345, B(1) 2925, B(2) 2685 hidden | B(0) 3345 hidden, B(1) 3585, B(2) 3345 hidden |
| `B(0).Visible = True` | B(0) 3345 hidden, B(1) 3585, B(2) 3345 hidden | B(0) 3345, B(1) 2925, B(2) 3345 hidden |
| `B(1).Visible = False` | B(0) 3345, B(1) 2925, B(2) 3345 hidden | B(0) 3345, B(1) 2925 hidden, B(2) 3345 hidden |
| `B(1).Visible = True` | B(0) 3345, B(1) 2925 hidden, B(2) 3345 hidden | B(0) 3345, B(1) 2925, B(2) 3345 hidden |
| `B(2).Visible = False` | B(0) 2685 hidden, B(1) 2925 hidden, B(2) 3345 | B(0) 2685 hidden, B(1) 2925 hidden, B(2) 3345 hidden |
| `B(0).Visible = True` | B(0) 2685 hidden, B(1) 2925 hidden, B(2) 3345 hidden | B(0) 3345, B(1) 2925 hidden, B(2) 3345 hidden |
| `B(1).Visible = True` | B(0) 2685 hidden, B(1) 2925 hidden, B(2) 3345 hidden | B(0) 2685 hidden, B(1) 3585, B(2) 3345 hidden |
| `B(1).Visible = False` | B(0) 2265 hidden, B(1) 3585, B(2) 2925 | B(0) 2685 hidden, B(1) 3585 hidden, B(2) 3345 |
| `B(2).Visible = False` | B(0) 2685 hidden, B(1) 3585 hidden, B(2) 3345 | B(0) 2685 hidden, B(1) 3585 hidden, B(2) 3345 hidden |
| `B(1).Visible = True` | B(0) 2685 hidden, B(1) 3585 hidden, B(2) 3345 hidden | B(0) 2685 hidden, B(1) 3585, B(2) 3345 hidden |
| `B(2).Visible = True` | B(0) 2685 hidden, B(1) 3585, B(2) 3345 hidden | B(0) 2265 hidden, B(1) 3585, B(2) 2925 |
| `B(2).Visible = True` | B(0) 2685 hidden, B(1) 3585 hidden, B(2) 3345 hidden | B(0) 2685 hidden, B(1) 3585 hidden, B(2) 3345 |
| `narrow to 1800` | B(0) 2265, B(1) 3585, B(2) 2925 | B(0) 405, B(1) -15, B(2) 2205 |
| `hide B(1)` | B(0) 405, B(1) -15, B(2) 2205 | B(0) 405, B(1) -15 hidden, B(2) 2205 |
| `show B(1)` | B(0) 405, B(1) -15 hidden, B(2) 2205 | B(0) 405, B(1) -15, B(2) 2205 |
| `B(3).Visible = True` | B(0) 0, B(1) 660, B(2) 0 hidden, B(3) 0 hidden | B(0) 660, B(1) 1320, B(2) 660 hidden, B(3) 0 |
| `B(2).Visible = True` | B(0) 660, B(1) 1320, B(2) 660 hidden, B(3) 0 | B(0) 1320, B(1) 1980, B(2) 660, B(3) 0 |
| `B(3).Visible = False` | B(0) 1320, B(1) 1980, B(2) 660, B(3) 0 | B(0) 660, B(1) 1320, B(2) 0, B(3) 0 hidden |
| `B(0).Visible = False` | B(0) 660, B(1) 1320, B(2) 0, B(3) 0 hidden | B(0) 660 hidden, B(1) 660, B(2) 0, B(3) 0 hidden |
| `B(3).Visible = True` | B(0) 660 hidden, B(1) 660, B(2) 0, B(3) 0 hidden | B(0) 1320 hidden, B(1) 1320, B(2) 660, B(3) 0 |
| `B(0).Visible = True` | B(0) 1320 hidden, B(1) 1320, B(2) 660, B(3) 0 | B(0) 1320, B(1) 1980, B(2) 660, B(3) 0 |
| `B(2).Visible = False` | B(0) 1320, B(1) 1980, B(2) 660, B(3) 0 | B(0) 660, B(1) 1320, B(2) 660 hidden, B(3) 0 |
| `B(1).Visible = False` | B(0) 660, B(1) 1320, B(2) 660 hidden, B(3) 0 | B(0) 660, B(1) 1320 hidden, B(2) 660 hidden, B(3) 0 |
| `B(1).Visible = True` | B(0) 660, B(1) 1320 hidden, B(2) 660 hidden, B(3) 0 | B(0) 660, B(1) 1320, B(2) 660 hidden, B(3) 0 |
| `Load B(2)` | B(0) 1320, B(1) 1980, B(2) 660, B(3) 0 | B(0) 660, B(1) 1320, B(2) 660 hidden, B(3) 0 |
| `narrow to 1800` | B(0) 1320, B(1) 1980, B(2) 660, B(3) 0 | B(0) 3600, B(1) 5400, B(2) 1800, B(3) 0 |
| `hide B(0)` | B(0) 3600, B(1) 5400, B(2) 1800, B(3) 0 | B(0) 3600 hidden, B(1) 3600, B(2) 1800, B(3) 0 |
| `show B(0)` | B(0) 3600 hidden, B(1) 3600, B(2) 1800, B(3) 0 | B(0) 3600, B(1) 5400, B(2) 1800, B(3) 0 |
| `hide B(1)` | B(0) 3600, B(1) 5400, B(2) 1800, B(3) 0 | B(0) 3600, B(1) 5400 hidden, B(2) 1800, B(3) 0 |
| `show B(1)` | B(0) 3600, B(1) 5400 hidden, B(2) 1800, B(3) 0 | B(0) 3600, B(1) 5400, B(2) 1800, B(3) 0 |
| `widen to 6000` | B(0) 3600, B(1) 5400, B(2) 1800, B(3) 0 | B(0) 1320, B(1) 1980, B(2) 660, B(3) 0 |
| `narrow again` | B(0) 1320, B(1) 1980, B(2) 660, B(3) 0 | B(0) 3600, B(1) 5400, B(2) 1800, B(3) 0 |
| `add a button to B(0)` | B(0) 3600, B(1) 5400, B(2) 1800, B(3) 0 | B(0) 3600, B(1) 5400, B(2) 1800, B(3) 0 |

**Not measured:** an MDI form, a StatusBar or a PictureBox among them, more than four bars, and a `Top` assigned to a
hidden bar.
