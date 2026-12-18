### Fixed

- **Wrapping Toolbar geometry reads account for separators and placeholders** (#7356). On the measured
  top Toolbar, narrowing the form can put a separator or placeholder on its own row. Button positions
  and heights reflect the shorter row, while the Toolbar's Height counts it as a full row.
