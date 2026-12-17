### Fixed

- **Aligned PictureBoxes can share an edge on a running ordinary form** (part of #7168). They stack by
  saved position, resize with the form and close the gap when one is hidden. Showing a hidden box again
  on a shared edge, or moving it across that edge reports a not-implemented error while the resulting order is unresolved.
  [VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/blob/main/docs/vb6-fidelity-oracle/aligned-pictureboxes-on-an-ordinary-form.md#more-aligned-shapes-on-an-ordinary-form-2026-12-15-7168).
