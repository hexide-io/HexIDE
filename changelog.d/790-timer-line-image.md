### Fixed

- **VB6 Let assignments use the default properties of Timer, Line and empty Image controls** (Part of #790).
  A Timer reads or writes Enabled, a Line reads Visible and writes it through As Object, and an empty Image
  reads as Long 0.
