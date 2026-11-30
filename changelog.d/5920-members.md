### Fixed

- **A project no longer opens a member on another computer, a device or a file stream** (#5920). A member line such as
  `Module=Remote; \\host\share\Remote.bas` is refused on its text before anything touches it, and so is one naming a
  device (`NUL.bas`) or a file stream (`Hidden.bas:secret`, which used to load). The load says which members weren't
  opened, and keeps their lines, as it does a missing member's. A project opened from a network share still loads its
  members on that share.
