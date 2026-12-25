### Fixed

- **A save HexIDE itself fails at now says so** (#8541). When HexIDE couldn't write a form, Save, Close Project and Exit all did
  nothing you could see, and crash recovery stopped keeping copies of your other unsaved files too. A message now names the file,
  closing asks first as it does for any unsaved file, and the other files keep their copies.
