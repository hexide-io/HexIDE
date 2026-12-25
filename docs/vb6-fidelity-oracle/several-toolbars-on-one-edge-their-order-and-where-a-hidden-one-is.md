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
taller nor the shorter. **Measured since: it's [the bar whose window is in front](#bottom-toolbars-level-with-each-other-the-one-in-front-goes-outside-2026-12-25-7894-make-native-and-p-code-sp6).**
The hidden bars that miss are ties as well: a hidden bar level with the visible one being moved. In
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

### Bottom Toolbars level with each other: the one in front goes outside (2026-12-25, #7894, `/make`, native and p-code, SP6)

**The question.** The section above left 11 ties on the bottom edge. Two bars of different heights had their bottom edges level when one was shown, and which went outside followed nothing it tried. What decides?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, 96 dpi, MSCOMCTL.OCX 6.01.9782. Forms 6000 by 4000 inside, with
button-less bars at the bottom, `Style = 0`, their heights set by `ButtonHeight`. Three runs:
- **Two bars, 16 forms:** eight pairs of heights, 420, 435, 660 and 1200, with each bar saved outside. 26 statements a form: hide and show in every order, a `Top` that brings the two level, a `Top` past either end, and a shorter and a taller form.
- **Two bars, 32 forms,** 420 and 660: the order in the file and the `TabIndex` each way round, and `ZOrder 0` or `1` on either bar before the first hide.
- **Three bars, 18 forms:** three sets of heights, saved in each of the six orders, and 30 hides and shows each.

Every `Top` was read before each statement and after it and a `DoEvents`, in the first run also between the two. The windows' own order came from `GetWindow`, in the other two runs. In the first, `T1` was first in the file. Native and p-code logged the same lines. **Every bar was in its place at once:** `DoEvents` changed nothing in the first run's 416 steps.

**Two bars of different heights, level, one of them just shown** (the second run):

| The forms | In front | Goes outside |
|---|---|---|
| `A` before `B` in the file, either `TabIndex` order | A | A, 16 of 16 |
| `B` before `A` in the file, either `TabIndex` order | B | B, 12 of 12 |
| `A` before `B`, then `A.ZOrder 0` or `B.ZOrder 1` | A | A, 16 of 16 |
| `A` before `B`, then `A.ZOrder 1` or `B.ZOrder 0` | B | B, 12 of 12 |

- **The bar whose window is in front goes outside.** It doesn't matter which one was shown, which is taller, or which was outside before. (discriminating: the last row; rules out the file's order)
- **The first bar in the file starts in front,** and that is why the file's order looked half right.

**The whole rule for the bottom edge.** It puts every *visible* bar in its place in all the steps of this section, 988 here and the rest below. That was checked by a script.

1. **List all the bars, hidden ones too, by their bottom edge,** `Top` plus `Height` in whole pixels, from the form's edge inwards.
2. **Level bars go by their windows, the one in front first.** Two exceptions, both for bars of the *same* height at the *same* place: the one being shown, or given a `Top`, goes before the other, and the two stay together in the list.
3. **Go down the list, placing each visible bar at the end of the one before.** When that moves a bar, every bar later in the list moves by the same distance. A hidden bar takes no space.
4. **When a bar moves towards the edge, one of the same height at the same place moves with it,** though it's earlier in the list.

**It holds for an assigned `Top` and a resized form too:** the first run's other 160 steps, 128 of them a `Top` and 32 a new height for the form, all came out as the rule gives. A `Top` puts the bar where it says before step 1.
So a bar given a `Top` that brings it level goes inside a bar in front of it. (discriminating: putting the bar just given a `Top` outside misses 24 of the 64 steps that made two level) `T1` was in front in all of these.

**Hidden bars** follow it in all 988 of these steps too, 650 of them with one, but not in the random ones below. So for a hidden bar's `Top` it's close, and not the whole rule.

#### Bars that wrap, a loaded bar, and random steps on both edges

Four more runs the same day, by the same probe, native and p-code logging the same lines:

| Run | Steps | A visible bar out of place |
|---|---|---|
| a bar whose buttons wrap to two rows and back, beside one of 420 or 660, with either window in front | 312 | 0 |
| an element made by `Load`, beside another bar of 420 or 1290 | 176 | 0 |
| random steps on the bottom edge | 1,372 | 0 |
| random steps on the top edge | 1,372 | 0 |

**The random steps:** 60 forms with two, three or four bars, 420, 660 or 1290 high, saved in any order. 12 of them were MDI forms. Each step hid or showed a bar, gave one a `Top`, level with another or anywhere, or called `ZOrder`.

- **A bar that wraps is sorted by its new height.** (discriminating: sorting by the old one misses 10 of the 48 steps that made the form narrower)
- **A bar given a `Top` counts as one being shown,** in step 2 above. (discriminating: counting only shown ones misses 17 random steps)
- **A loaded element's window is behind all the others.** So once shown it goes inside a level bar of another height, and outside its template, which has its own height.
- **Two level bars of different heights came up 120 times** in the random steps, by a show or a `Top`. The one in front went outside in 118, and the other two are step 2's exceptions.
  (discriminating: always putting the bar just shown outside misses 59 steps; always going by the windows misses 45)
- **On the top edge the rule in the section above holds:** sort by `Top`, and on a tie the bar just shown or given a `Top` goes outside, whatever its height. The windows' order doesn't count there. (discriminating: going by the windows misses 130 steps)
- **An MDI form does the same,** in 972 of the random steps.
- **`ZOrder` alone moved nothing,** in 197 steps. Nor did giving a hidden bar a `Top`, in 505. It reads back in whole pixels, and moves no other bar.

**What resisted explanation: a hidden bar's `Top`,** in the random steps. The rule above misses it in 66 of the 1,130 bottom-edge steps with a hidden bar. The same rule on the top edge misses 106 of 1,133, and no variant tried did better than 84. Most of the misses are a hidden bar level with a visible one that moves. When it's shown again, the bar goes by the `Top` it has then, so a wrong one can matter later.

**Not measured:** bars on an edge at another scaling than 96 dpi; a bar that's hidden while it wraps to a third row.

**In HexIDE,** by #7894: these ties are refused, or will be once #7402's layout lands.
