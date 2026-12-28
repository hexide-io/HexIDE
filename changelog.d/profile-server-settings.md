### Added

- **An add-in can name the settings of its language server that a profile may supply**, in `AddinLanguageServer.ProfileSettings`.
  The server gets those over the add-in's own, and the log names any other that the profile holds.

### Changed

- **Your own `settings` for a server in `lsp-servers.json` are used whole**, with nothing from a profile added to them.
