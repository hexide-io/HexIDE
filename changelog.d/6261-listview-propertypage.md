### Fixed

- **The ListView code window offers all 24 VB6 events** (#6261). Choosing the ListView in the Object box or
  double-clicking it in the designer writes `BeforeLabelEdit` when no handler exists. ItemClick, ItemCheck
  and ColumnClick stubs omit `ByVal` pending #6457.
- **A PropertyPage's Object box opens or writes event procedures** (#6261). Choosing the page or a VB-library
  control opens its first existing handler by event name or writes its default event stub. Lines and Shapes
  are omitted from the list.
