### Fixed

- **Running MDI forms can load aligned MSCOMCTL Toolbars and StatusBars** (part of #7191). A Toolbar can span the top or bottom edge and a StatusBar can span the bottom edge, with one aligned control per edge. Hiding or showing either bar updates the workspace while child windows keep their positions.
