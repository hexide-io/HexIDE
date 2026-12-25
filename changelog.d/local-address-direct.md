### Fixed

- **A model or a language server on this computer is reached directly when a proxy is set.** It used to fail. This is for AI
  Chat with an address such as `http://localhost:11434/v1`, and for a language server at a `ws://localhost` address.
