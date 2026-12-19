### Fixed

- **Modal forms and MDI child forms receive their own key events when no control has focus** (#7386).
  When no control can take focus, Tab raises KeyDown and KeyPress on the form without moving focus.
