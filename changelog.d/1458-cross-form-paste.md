### Fixed

- **Pasting a container into another form keeps its carried controls** (#1458). Cut and copy both
  bring along the source form's missing library declarations. One Undo removes the pasted
  controls and the declarations added with them.
