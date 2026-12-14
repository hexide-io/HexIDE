### Security

- **Add File no longer follows a carried member's path to another computer** (#6908). Checking whether the picked file
  was already carried made every member's path full in a way that read through a folder that had become a link to another
  computer since the project loaded, which could make Windows offer it the signed-in account's credentials. Paths are now
  compared by their text, with short names expanded only where a path stays on this computer or the project's share.
