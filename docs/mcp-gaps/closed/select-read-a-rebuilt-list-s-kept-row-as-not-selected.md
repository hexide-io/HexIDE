# `select` read a rebuilt list's kept row as unselected — **CLOSED** (#6470, 2026-12-07)

`interact` with `action: "select"` on the code window's Procedure box row `Click` replied `'Click' was not selected:
its list did not take the selection`. The event stub was written, and `inspect_element` on the Procedure box showed
`Click` selected. Observed on #6464's head on 2026-12-07 and recorded in [#6468](https://github.com/hexide-io/HexIDE/issues/6468).

Inspect the Procedure box's selection before retrying the call.

> **Fixed.** When the list reuses the row for a different item during selection, `select` also checks the list's own
> selected item. The choice counts if the list announced the original item and still has it selected.
> `SelectUnreadTests` exercises this with a real `ListBox` that replaces its items in its selection handler and reuses
> the original row. [#6470](https://github.com/hexide-io/HexIDE/issues/6470)
