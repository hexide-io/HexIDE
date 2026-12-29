### Fixed

- **A folder that can't be opened no longer ends a program that lists files.** `Dir` raises 52 there, which `On Error` catches. A path with a `Chr(0)` in it ends at that, as in VB6, and
  `FileLen`, `LOF` and `FileCopy` take files of 2 GB and more. All of these stopped the program.
- **`FileCopy` onto the source by another name, such as a link, raises 70** and leaves the file whole. So does a target that another program has open, which was 75 at times.
- **`Dir` of one name asks Windows for that name.** It read every file in the folder, which took long in a large one. It finds short names too, such as `ALONGN~1.TXT`.
- **`String(3, 149)` is `•••`.** The codes from 128 to 159 gave invisible control characters, and on a Cyrillic or Greek system most codes from 128 on gave a wrong letter.
- **`Val` stops at a digit of another script,** where it gave 0 for the whole text. `CLng("&H0x10")` raises 13, and `Format` checks its first day and first week for a number too.
- **`ReDim` works on a Type's Variant whatever it holds,** and an array that shrinks in two dimensions ends its objects in VB6's order.
