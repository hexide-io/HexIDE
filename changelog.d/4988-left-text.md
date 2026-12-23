### Fixed

- **A control whose saved `Left` only starts with a number, such as `1.5.2` or `5-`, sits where VB6 puts it**
  ([#4988](https://github.com/hexide-io/HexIDE/issues/4988)). HexIDE put it at the left edge. The text is kept until the control
  moves.
- **A `Left` too big for VB6, such as `-1e39`, is reported and left unset**
  ([#4988](https://github.com/hexide-io/HexIDE/issues/4988)). HexIDE put the control there.
