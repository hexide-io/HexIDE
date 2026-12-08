### Fixed

- **A ListView's ItemClick, ItemCheck and ColumnClick stubs pass their argument `ByVal`,** as VB6's do (#6457).
  VB6 refuses a handler holding a statement that takes the argument by reference, at F5 and Make alike, and F5 in
  HexIDE now refuses it too. An empty one still runs.
