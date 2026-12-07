### Fixed

- **The Object box in a UserControl's code window opens event handlers and creates stubs** (#6261).
  It sorts the UserControl among its controls and omits Line and Shape. Choosing a control array with
  an existing handler opens that handler.
