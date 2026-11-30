### Fixed

- **SavePicture over an existing file rewrites it in place, or raises 75** (part of #992). A plain existing destination
  is truncated and rewritten with the same bytes as a new file, keeping its creation time, as SP6 was measured doing. A
  read-only one, and on Windows a hidden one, raises 75 "Path/File access error" naming the path as passed, and is left
  as it was. It used to be refused as unmeasured.
