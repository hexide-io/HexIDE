## Selecting a TreeView's hidden node by code opens the nodes above it (2026-12-26, `/make`, native and p-code, SP6)

**The question.** `Set tv.SelectedItem = n`, where `n` lies under a closed node. Does the tree open, and do events come?

**The probe.** An MSComctlLib TreeView with `r` over `a` over `b` over `c`, all closed, on a form that's shown and on one that's only loaded. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest, unelevated, on 2026-12-26 (hexide-vb6). All four gave the same.

| Statement | Open afterwards | Selected | Expand comes for |
|---|---|---|---|
| `Set tv.SelectedItem = tv.Nodes("c")` | **r, a, b** | c | **r, a, b, in that order** |
| `tv.Nodes("c").Selected = True` | r, a, b | c | r, a, b |
| `tv.Nodes("c").EnsureVisible` | r, a, b | none | r, a, b |
| `Set tv.SelectedItem = tv.Nodes("b")` | r, a | b | r, a |
| the same, with r open already | r, a | b | a |
| then `tv.Nodes("a").Expanded = False`, with c selected | r, b | **a** | Collapse for a |

- **Only the nodes above it open,** never the node itself.
- **NodeClick doesn't come,** not even where the selection moves up to `a`.

**Not measured:** a tree with check boxes; `Sorted`; the same by a click or a key.
