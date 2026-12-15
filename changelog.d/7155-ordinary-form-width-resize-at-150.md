### Fixed

- **Assigning Width on a running ordinary form raises Resize once at 150% display scaling** (#7155).
  Resize runs inside the assignment, even when the window system has rounded the form's height.
