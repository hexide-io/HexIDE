### Security

- **An external debug session no longer follows a project member's path to another computer** (#6908). Starting a
  session with a breakpoint saved in such a member, the gutter asking for the session's breakpoints, and Run To Cursor
  each made the member's path full in a way that read through a folder that had become a link to another computer since
  the project loaded, which could make Windows offer it the signed-in account's credentials. Each now works the path out
  by its text, and expands a short name only where the path stays on this computer.
