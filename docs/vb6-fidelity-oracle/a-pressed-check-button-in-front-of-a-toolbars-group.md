## A pressed check button in front of a Toolbar's button group (2026-12-26, `/make`, native and p-code, SP6)

**The question.** `Buttons("r").Value = tbrPressed` releases the other button of its group. In a small program it didn't. When not?

**The probe.** An MSComctlLib Toolbar, its buttons added by code: a check button `k`, a group of `l` and `r`, and variants with a separator, a plain button, a third group button. One group button is pressed, then `k`, then another of the group, and all `Value`s are read. 32 rows more, with the form shown and not, `DoEvents` and `Refresh`, made no difference. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest, unelevated, on 2026-12-26 (hexide-vb6). The two builds gave the same.

| Buttons in order | Pressed one after another | Pressed afterwards |
|---|---|---|
| `k` `l` `r` | l, r | r |
| `k` `l` `r` | l, **k**, r | **l and r: `k` is let go** |
| `k`, separator, `l` `r` | l, k, r | k and r |
| `k`, a plain button, `l` `r` | l, k, r | k and r |
| `l` `r` `k` | l, k, r | k and r |
| `k` `l` `r` `s` | l, k, s | l and s |

- **VB6 lets go the first pressed button it finds from the left, and a check button that stands directly in front of the group counts.** (discriminating: the same buttons with a separator in between)
- **It's a fault of VB6's,** since two buttons of one group are pressed then. People put a separator there, and it doesn't show. HexIDE releases the group's own button, which is what's meant.

**Not measured:** pressing with the mouse, where Windows' own toolbar does the work.
