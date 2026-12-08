### Fixed

- **The code window's boxes show the event procedure just written** (#6468). A stub written above an existing
  handler, from the Procedure box or a designer double-click, left the boxes on that handler, or on `(General)`,
  until the language server had seen the stub. The Procedure box could also throw while choosing.
