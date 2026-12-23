### Changed

- **Building with VB6 asks first when the project file gives its compiler or linker switches that HexIDE doesn't know**
  ([#7834](https://github.com/hexide-io/HexIDE/issues/7834)). It shows them as written, before every build. The ones it knows name
  no file, such as `/LARGEADDRESSAWARE` and `/SUBSYSTEM:CONSOLE`, are passed on as before.
