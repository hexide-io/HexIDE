### Added

- **Procedure Attributes edits Data Binding and Don't show in Property Browser** for public properties
  and variables (#6310, part of #62). Hide keeps an existing Don't show tick, and clearing Property is
  data bound clears its four options. The dialog names the member that already binds to DataField if
  another member is assigned to it. Moving the assignment is tracked in #6281. Measured in VB6 SP6
  ([#6274](https://github.com/hexide-io/HexIDE/pull/6274),
  [#6305](https://github.com/hexide-io/HexIDE/issues/6305),
  [#6309](https://github.com/hexide-io/HexIDE/issues/6309)).
