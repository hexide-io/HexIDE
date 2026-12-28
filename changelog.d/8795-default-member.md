### Fixed

- **An operator beside an object whose default member gives another object, or `Nothing`, answers as in VB6** (#8795). It stopped the program.
  Now `1 + o` goes on to the second object's own default, and `Nothing` raises error 13 or 91.
