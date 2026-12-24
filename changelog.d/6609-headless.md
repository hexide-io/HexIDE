### Added

- **`HexIDE.Standalone --headless` says where a program stopped** (#6609). After the line saying what the error was, it writes
  a second one: `at: module Module1, procedure Main, line 4`. The first line hasn't changed. Where HexIDE doesn't know the place,
  it says so.
