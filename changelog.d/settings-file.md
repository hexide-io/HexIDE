### Fixed

- **`SaveSetting` keeps its file's permissions on Linux and macOS** (#8753), except for what your account's umask takes away from
  any new file. A new one is for your account alone, as your part of the registry is on Windows.
