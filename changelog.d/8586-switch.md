### Added

- **An open project follows a switch of git branch** (#8586). When its project file changes on disk, HexIDE opens the project again, so
  new modules appear and deleted ones go. Tabs, breakpoints, bookmarks and carets stay, and so does the keyboard. Undo and the recent edits don't, as when you close
  a project. With something unsaved, it asks once whether to reload or keep your changes. An unsaved module that the branch has deleted
  can still be saved as a file.
