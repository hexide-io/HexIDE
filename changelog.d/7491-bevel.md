### Changed

- **The IDE's own frames are drawn by a bevel of HexIDE's own** (#7491). At 125% and 150% a filled frame, such as the status
  bar, starts on a whole pixel instead of a blended one. Nothing moves, and no colour changes. `HexIDE.Chrome` holds the
  control, for a look that will draw its edges.
