### Fixed

- **Text outside ASCII with a line break loads, runs and saves in a form's `.frx`** (#6771). A caption,
  tooltip, tag, ComboBox text or TextBox text holding one goes to a record of the form's code page bytes,
  as VB6 does, where HexIDE used to stop the run and refuse the save.
