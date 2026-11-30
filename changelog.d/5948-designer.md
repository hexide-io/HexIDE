### Fixed

- **The form designer respects VB6's 24-level control nesting limit** (part of #5948). Drawing,
  placing or pasting controls beyond the limit leaves the form unchanged and explains why in the
  status bar.
- **The form designer no longer slows down on deeply nested forms** (part of #5948). Finding where a
  container sits read each ancestor's position twice per level, so every level of nesting doubled the
  work: in a headless test, drawing into a box 24 levels deep took nearly three minutes. It now reads
  each ancestor once.
