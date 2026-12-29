### Fixed

- **Zeros in front of a number in a date or a time don't count**, as in VB6: `CDate("1:030")` is 1:30, `CDate("001/02/2000")` a date, and
  `CDate("01/02/0002")` in 2002. HexIDE raised 13 for them, and read `"001/002"` as another date.
- **`CDate("Jan 2")` is 2 January of this year**, as in VB6. HexIDE took the 2 for the year 2002.
