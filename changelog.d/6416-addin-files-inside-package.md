### Security

- **An unsigned add-in in developer mode no longer loads a file from outside its own folder**
  ([#6416](https://github.com/hexide-io/HexIDE/issues/6416)). Its entry, or an assembly it lists, could name a path above the
  folder, on another drive or on another computer, or go through a link. Such a package is now refused before its entry is
  opened, and its row in Options names the file. Signed add-ins were already refused for such a path; one that goes
  through a link inside the package is now refused too.
