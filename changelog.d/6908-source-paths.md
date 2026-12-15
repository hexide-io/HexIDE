### Security

- **Matching a language server's or debug adapter's location to a project's documents no longer follows a member's
  path to another computer** (#6908). When a location names no loaded document exactly, such as a definition in a header
  the project doesn't hold, HexIDE compares it with each document through their links. A member whose folder had become a
  link to another computer since its project loaded was followed to that computer, which could make Windows offer it the
  signed-in account's credentials. Paths are now compared through links only while both stay on this computer or the
  project's share.
