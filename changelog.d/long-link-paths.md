### Security

- **A link at a very long path is seen as one on Windows.** HexIDE refuses a link inside an add-in's package,
  a theme, keymap or translation file that is one, and a printed-documents folder that is one. A link whose path has 260 characters or
  more was missed.
