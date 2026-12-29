### Fixed

- **`Str`, `Hex`, `Oct`, `Partition`, `IIf`, `Switch` and every condition raise 94 for an object whose default member is Null**, a DTPicker without a date among them, as in VB6. They gave Null, or
  counted it as False. A plain Null still does that.
- **`o(0)` raises 451, or 438 for Nothing, where the default property of `o` takes no index and gives no object**, as in VB6. HexIDE left out the index.
