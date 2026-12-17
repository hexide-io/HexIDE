### Fixed

- **Ordinary forms lay out PictureBoxes on the right edge and boxes hidden at load** (part of #7168).
  A PictureBox on the form reads its saved Align. A PictureBox inside a Frame reads Align as 0
  and keeps its saved position and size.
  [VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/blob/main/docs/vb6-fidelity-oracle/aligned-pictureboxes-on-an-ordinary-form.md#more-aligned-shapes-on-an-ordinary-form-2026-12-15-7168).
