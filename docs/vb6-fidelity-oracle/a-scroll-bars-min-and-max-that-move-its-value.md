## A scroll bar's `Min` and `Max` that move its `Value`, and `Change` (2026-12-25, `/make`, native and p-code, SP6)

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6). Native code and p-code agree in every row. An HScrollBar, a VScrollBar and one with values saved in the .frm, 32 assignments each, before `Show` and after it: no difference among them.

**When `Min` or `Max` puts `Value` out of range, VB6 moves `Value` to the nearest end and raises `Change`,** like an assignment to `Value`.

| In this order | `Value` after it | `Change` |
|---|---|---|
| as loaded: `Min` 0, `Max` 32767 | 0 | no |
| `Min = 10` | **10** | **yes** |
| `Max = 0`, so `Min` is the larger one | 10 | no |
| `Value = 7` | 7 | yes |
| `Min = 3` | **3** | **yes** |
| `Max = 5`, `Max = 20` | 3 | no |
| `Min = 8` | **8** | **yes** |
| `Min = 8` once more, `Value = 8` | 8 | no |
| `Max = 8`, `Max = 2` | 8 | no |
| `Min = 0` | **2** | **yes** |
| `Max = 1` | **1** | **yes** |
| `Max = -5` | **0** | **yes** |
| `Min = -9` | **-5** | **yes** |

- **The event comes during the assignment,** once, and `Value` is the new one in it.
- **It comes on a form that hasn't been shown** too, and with `Enabled` or `Visible` False.
- `LargeChange` and `SmallChange` raise nothing.

**HexIDE** at `6b3fbd8ec` moves `Value` the same way in every row, and doesn't raise `Change` for it.
