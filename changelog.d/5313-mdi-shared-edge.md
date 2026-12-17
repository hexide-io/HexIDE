### Added

- **MDI forms can stack aligned controls on the top and bottom edges** (part of #5313). The top edge can
  hold PictureBoxes and Toolbars, and the bottom can hold PictureBoxes and one StatusBar. They stack by
  their saved positions. Hidden controls keep their place in the stack without taking space, and
  PictureBox Resize events follow the stack from the outside in. Re-showing a hidden control on a shared
  edge still reports a named refusal.
