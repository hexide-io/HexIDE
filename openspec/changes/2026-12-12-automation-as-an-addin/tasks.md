## 1. Measure and decide

- [ ] 1.1 Jen answers cards `q-3658-optin`, `q-3658-debug-transport` and `q-3658-unsigned`: how a launch opts in,
      Debug's transport, and developer-unsigned packages.
- [ ] 1.2 The supervisor reviews this design (security) before anything is briefed.
- [ ] 1.3 Record `ModelContextProtocol.Core` 2.4.x and its dependencies in `scripts/package-licences.tsv`, read from the
      NuGet registration at the pinned version.

## 2. Core seams (security review before merge)

- [ ] 2.1 `--automation` and the setting "Start automation when HexIDE starts" (off), in `ServerOptions` and
      `docs/command-line.md`. The setting is localised in every shipped pack.
- [ ] 2.2 The automation grant: deny by default, first-party key plus `hexide.automation`, or Debug's composed copy, and only
      in an opted-in launch. Revoked by Stop. Capability tests: a third-party, a developer-unsigned, and a first-party package
      with another id are each refused and logged.
- [ ] 2.3 `AutomationServerStatus` and its status-bar section leave `#if DEBUG`, with a core Stop command and localised strings.
- [ ] 2.4 `HexIDE --mcp-bridge [--session <name>] [--health]`: exits before any UI starts, answers `initialize`, replays it on
      each connection, announces `tools/list_changed`, and turns each undeliverable case into a tool error naming the
      session: no IDE, a dropped connection, a pipe owned by another account (permission denied included), no add-in.
- [ ] 2.5 The host's listener: `hexide-mcp-<user>-<session>` on Windows, and a socket in a 0700 per-user directory
      elsewhere, current-user-only and `FirstPipeInstance`. A held name fails loudly. It reads the preamble, answers health,
      refuses its own process, and hands streams only to the granted add-in. Tests for each.
- [ ] 2.6 Measure the open items in design §2: a medium-integrity client and an elevated IDE, macOS's `$TMPDIR`, and an
      interactive second Windows user, refused. Record each in the design before 2.5 merges.

## 3. The add-in

- [ ] 3.1 `HexIDE.Automation`: `Server/` moves unchanged, over the pipe transport, with `ModelContextProtocol.Core` as a
      private dependency. Version-locked manifest, id `hexide.automation`, capabilities `project.read`, `project.write`,
      `program.run` and `ui.contribute`.
- [ ] 3.2 Debug references and composes it, granted by composed origin. Release references nothing.
- [ ] 3.3 The test projects that compile against `Server/` reference the add-in project. `McpToolTableDocumentationTests`, the
      tool-description tests, `McpRestartTests`, `SessionGuardTests` and `CaptureShipsWithoutTheServerTests` stay green.
- [ ] 3.4 The version check: an add-in built for another IDE version refuses to load and names both versions.

## 4. The dev loop

- [ ] 4.1 `.mcp.json` launches the bridge, with `HEXIDE_SESSION` as `--session`. `scripts/dev-ide.ps1` waits on
      `--mcp-bridge --health` for the PID it started.
- [ ] 4.2 `CLAUDE.md`'s MCP dev-loop sections, `docs/mcp-server-gaps.md` and `docs/mcp-gaps/`: re-measure what the bridge
      changes in an interactive session, not `claude -p`, with the client version named, and narrow or close each entry
      it settles.
- [ ] 4.3 Retire `--server-port` and `LoopbackOnly` once nothing uses HTTP, if card `q-3658-debug-transport` says Debug switches.

## 5. Packaging and release

- [ ] 5.1 `publish.yml` packs and signs `hexide.automation` with the first-party key, in lockstep with the IDE, as a
      separate download.
- [ ] 5.2 The download page links it beside the IDE, never behind the main button, with #352's sentence beside the link.
- [ ] 5.3 Release acceptance on Windows, Linux and macOS: install the add-in, opt in, drive the IDE from a client through
      the bridge, Stop, and confirm nothing listens afterwards.
- [ ] 5.4 Archive this change, modifying `hexide-mcp-server`'s statement that Release builds contain no server.
