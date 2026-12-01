### Fixed

- **A project group no longer opens a project on another computer** (#5920). A `.vbg` line such as
  `Project=\\host\share\x.vbp` made Windows connect to that host as the group opened, offering the user's credentials
  to it. A group now refuses network and device-namespace paths, and on Windows device names and file streams, before
  touching them, says which projects it didn't open, and keeps their lines in the group's file.
- **The Project Explorer no longer looks for a kept member on another computer** (#5920). A member line HexIDE couldn't
  load stays in the tree with a missing-file marker, and drawing it asked whether its file existed: for a line naming
  a network share, that connected to the host. A line naming another computer, or on Windows a device or a file stream,
  now shows as missing without being looked for.
