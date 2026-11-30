### Fixed

- **Standalone VB6 PropertyBags handle indexed Contents and persist StdPicture values** (part of #4741).
  Early-bound indexing returns a Byte, and empty pictures and uncompressed 24-bit BMPs round-trip.
  The bag also handles measured non-String names and default comparisons, and reports the VB6
  compile error for a Private user-defined type passed to WriteProperty.
