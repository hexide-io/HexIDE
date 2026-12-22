### Fixed

- **MultiSelect ListBoxes fit their loaded height to whole rows, and Simple Combos widen when their width
  rounds below 26 pixels** (Part of [#6665](https://github.com/hexide-io/HexIDE/issues/6665)). This applies to
  form-level controls on twips forms in MS Sans Serif 8.25 with a 3-D border. ListBoxes fit rows with
  `Columns = 0` and `IntegralHeight` enabled. Simple Combos apply the minimum on load and on direct
  Width assignments. At load, both size rules use the last readable line rounded to whole twips. A size the
  rule changes saves in whole twips, by Save As after a refused duplicate; one it leaves keeps its line until
  edited, as any fractional position does.
- **Single-select ListBoxes now fit fractional heights to whole rows too** (Part of
  [#6665](https://github.com/hexide-io/HexIDE/issues/6665)). A plain list with the same settings loads
  and saves `Height = 1000.5` as 840 twips.
