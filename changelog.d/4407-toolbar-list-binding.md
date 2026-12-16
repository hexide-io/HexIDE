### Fixed

- **Toolbar image-list assignments report the measured VB6 errors** (part of #4407). Non-object
  Variants raise 424 through a named Toolbar and 13 through an Object or Variant receiver. Populated
  alternate lists bind at any size that matches the normal list, and empty alternates report the error
  for whether a normal list is bound.
