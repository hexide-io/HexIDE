### Fixed

- **Forms raise their own key events when no control has keyboard focus** (#7352). A form with hidden or disabled
  controls, a Label and Line, or only a Timer can now respond to `Form_KeyDown`, `Form_KeyPress` and `Form_KeyUp`.
