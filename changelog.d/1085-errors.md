### Fixed

- **A ListView's and a TreeView's errors have VB6's text in `Err.Description`** (#1085): "Element not found" for a key that isn't there, "Index out of
  bounds", "Key is not unique in collection" and "Invalid key". A ListView stopped the program when the text was read, and a TreeView gave none.
- **Selecting a TreeView's node in code expands the nodes above it** (#1086), and raises Expand, as in VB6. The node stayed out of sight.
- **A TreeView's `Enabled` can be read and set** (#1086), and a form's saved `Enabled = 0` turns it off. HexIDE stopped the program.
