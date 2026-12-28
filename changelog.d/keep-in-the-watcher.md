### Fixed

- **Keep My Changes no longer covers a change that came while the question was open.** When another program changed a file with
  unsaved edits, and then changed it once more just before you answered, the second change was never asked about, and the next save
  wrote over it. The same went for a file that two open projects share, and for a project file that changed while a save was asking
  about something else. Each version is a question of its own now. HexIDE also asked twice about one version when a program wrote
  it twice.
