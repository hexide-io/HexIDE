### Fixed

- **Graphics methods draw on MDI child forms** (#7435). A child can draw during `Form_Load`, and its
  `AutoRedraw` drawing survives minimizing and restoring the child.
