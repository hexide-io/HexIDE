### Security

- **A workspace file HexIDE writes for a language server leaves out a member whose folder has become a link to another
  computer since its project loaded** (#6908). Working out the member's path for the file followed the link to that
  computer as the server started, before HexIDE asked whether it may write the file, which could make Windows offer the
  host the signed-in account's credentials. Every provider is now handed only the members that stay on this computer or
  the project's share.
