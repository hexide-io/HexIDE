### Fixed

- **VB6 controls can fill in omitted sizes on twips forms with outer window geometry** (#6229).
  Controls directly on a form with all four readable outer lines use the measured defaults when
  the client rectangle is complete or its size lines are absent. DriveListBox, DirListBox and
  FileListBox also fill in a single missing size line on the measured twips forms.
