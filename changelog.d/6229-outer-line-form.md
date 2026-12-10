### Fixed

- **VB6 forms with measured outer window geometry open at the derived client size** (#6229).
  Saving the form writes the client rectangle and scale dimensions. Saving the project or group
  leaves the form and its companion file on disk when the form is unchanged.
