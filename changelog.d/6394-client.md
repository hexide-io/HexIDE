### Added

- **A program can connect to another computer with a Winsock** (#6394). `Connect`, `SendData`, `GetData`, `PeekData` and `Close` work over TCP, with the events, states and error numbers VB6 gives. Waiting for others to connect (`Listen`, `Accept`, `Bind`) and UDP stop the program there, and the message says so. What the program doesn't fetch has a limit of 64 MB for each connection. There the other side has to wait, and Immediate says so. Everything closes when the program ends.
- **`HEXIDE_NO_CONNECTIONS=1` in the environment runs programs as on a computer without a network** (#6394), for code you haven't read. See [running programs without a network](docs/command-line.md#running-programs-without-a-network).

### Fixed

- **When a program ends and one of its files can't be written, as on a full disk, its other files are still written, and the run ends** (#6394). The files after that one lost what the program had printed last, and HexIDE could go on showing the program as running.
