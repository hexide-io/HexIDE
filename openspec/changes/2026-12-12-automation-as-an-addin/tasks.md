## 1. Measure and decide

- [ ] 1.1 Jen answers cards `q-3658-optin`, `q-3658-debug-transport` and `q-3658-unsigned`: how a launch opts in,
      Debug's transport, and developer-unsigned packages.
- [x] 1.2 The supervisor reviews this design (security) before anything is briefed.
- [ ] 1.3 Record `ModelContextProtocol.Core` 2.4.x and its dependencies in `scripts/package-licences.tsv`, read from the
      NuGet registration at the pinned version.

## 2. Core seams (security review before merge)

- [ ] 2.1 `--automation` and the setting "Start automation when HexIDE starts" (off), in `ServerOptions` and
      `docs/command-line.md`. The setting is localised in every shipped pack.
- [x] 2.2 The automation grant: deny by default, first-party key plus `hexide.automation`, or Debug's composed copy, and only
      in an opted-in launch. Revoked by Stop. Capability tests: a third-party, a developer-unsigned, and a first-party package
      with another id are each refused and logged.
- [x] 2.3 A core status-bar indicator for the pipe, in every build, with a core Stop command and localised strings. The Debug
      HTTP server's `AutomationServerStatus` and section stay Debug-only and go with `--server-port` (4.3).
- [x] 2.4 `HexIDE.McpBridge [--session <name>] [--health]`, a console executable beside the IDE: answers `initialize`, replays it on
      each connection, announces `tools/list_changed`, and turns each undeliverable case into a tool error naming the
      session: no IDE, a dropped connection, a pipe owned by another account (permission denied included), no add-in.
- [x] 2.5 The host's listener: `hexide-mcp-<hash>-<session>` on Windows, and `<hash>-<session>` in a 0700 per-user
      directory elsewhere, current-user-only and first-instance. A held name fails loudly. It answers health, refuses its
      own process, and hands streams only to the granted add-in, which 2.2's grant supplies. Tests for each.
- [x] 2.6 Windows: create the pipe with `CreateNamedPipeW` through `LibraryImport`, passing `PIPE_REJECT_REMOTE_CLIENTS`,
      `FILE_FLAG_FIRST_PIPE_INSTANCE` and a user-SID-only descriptor. Test: a client through `\\127.0.0.1\pipe\` is refused.
- [x] 2.7 Linux and macOS: refuse a socket directory not owned by the user with mode 0700, and a path over `sun_path`'s limit,
      saying which; close any peer whose UID (`SO_PEERCRED`; `LOCAL_PEERCRED` on macOS) isn't the user's. Claim the session
      with an `flock` on `<name>.lock` held for the IDE's life; the holder may remove a stale socket the user owns, never a
      symbolic link or other file. Tests for each, including an owner killed with SIGKILL and a symbolic link at each path.
- [x] 2.8 The name: a short hash of the SID or UID plus the session, never the user name. Tests: no pipe name or socket path
      in the log, or in any error a client sees.
- [x] 2.9 The Windows pipe carries a mandatory label, no write up and no read up, at the IDE's own integrity level. Tests:
      the label read back from the pipe; a client at the IDE's level connects; a Medium client is refused by an elevated
      IDE. (The remote refusal is 2.6's test.)
- [x] 2.10 The preamble: read off the accept loop, at most 512 bytes within 2 s, unknown preambles refused. Tests: a stalled
      client doesn't delay a second one, and an oversized or unknown preamble is closed.
- [x] 2.11 Measure the open items in design §2: macOS's `$TMPDIR`, and an interactive second Windows user, refused. Record
      each in the design before 2.5 merges.

## 3. The add-in

- [ ] 3.1 `HexIDE.Automation`: `Server/` moves unchanged, over the pipe transport, with `ModelContextProtocol.Core` as a
      private dependency. Version-locked manifest, id `hexide.automation`, capabilities `project.read`, `project.write`,
      `program.run` and `ui.contribute`.
- [ ] 3.2 Debug references and composes it, granted by composed origin. Release references nothing. Test: a Release build
      contains no composed `hexide.automation` origin.
- [ ] 3.3 The test projects that compile against `Server/` reference the add-in project. `McpToolTableDocumentationTests`, the
      tool-description tests, `McpRestartTests`, `SessionGuardTests` and `CaptureShipsWithoutTheServerTests` stay green.
- [ ] 3.4 The version check: an add-in built for another IDE version refuses to load and names both versions.

## 4. The dev loop

- [ ] 4.1 `.mcp.json` launches a copy of `HexIDE.McpBridge` staged outside `bin`, with the `HexIDE.Core.dll` it loads beside it,
      and `HEXIDE_SESSION` as `--session`.
      `scripts/dev-ide.ps1` stages it and waits on `HexIDE.McpBridge --health` for the PID it started.
- [ ] 4.2 `CLAUDE.md`'s MCP dev-loop sections, `docs/mcp-server-gaps.md` and `docs/mcp-gaps/`: re-measure what the bridge
      changes in an interactive session, not `claude -p`, with the client version named, and narrow or close each entry
      it settles.
- [ ] 4.3 Retire `--server-port` and `LoopbackOnly` once nothing uses HTTP, if card `q-3658-debug-transport` says Debug switches.

## 5. Packaging and release

- [ ] 5.1 `publish.yml` packs and signs `hexide.automation` with the first-party key, in lockstep with the IDE, as a
      separate download, and builds and signs `HexIDE.McpBridge` beside the IDE on every RID.
- [ ] 5.2 The download page links it beside the IDE, never behind the main button, with #352's sentence beside the link.
- [ ] 5.3 Release acceptance on Windows, Linux and macOS: install the add-in, opt in, drive the IDE from a client through
      the shipped `HexIDE.McpBridge`, Stop, and confirm nothing listens afterwards.
- [ ] 5.4 Archive this change, modifying `hexide-mcp-server`'s statement that Release builds contain no server.
