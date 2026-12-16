### Security

- **Restoring a never-saved project from crash recovery no longer follows a member's path to another computer** (#6908).
  Rebuilding the project asked whether each member's file still existed, which read through a folder that had become a
  link to another computer while the IDE was down, and could make Windows offer it the signed-in account's credentials.
  The path is now judged first, and one that leads off this computer is taken as a file that isn't there.
