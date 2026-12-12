# The transport measurement behind design §2

A prototype, not product code. Nothing in the solution builds it.

- `server/` is one MCP server, `ModelContextProtocol` 2.4.0, reachable two ways with the same tools:
  - `--pipe <name>`: a current-user-only named pipe, or a Unix socket;
  - `--http <port>`: loopback HTTP, stateless, as `IdeServer` serves today.
  - `--extra` adds a tool. `--png <file>` makes `proto_big` return that image. `proto_die` exits 1.5 s into a call.
    `--print-acl` prints the Windows pipe's security descriptor.
  - `--first` claims the name exclusively (`FirstPipeInstance`). `--squat` creates the pipe the way a hostile process
    would: no current-user restriction and, on Windows, a descriptor granting Everyone full control.
- `bridge/` is the stdio bridge a client launches: `--pipe <name> --wait <seconds> [--session <name>] [--log <file>]`.
  It answers `initialize` itself, reconnects to the server, replays the handshake, and sends `tools/list_changed` on each
  connection. On Windows it builds as a WinExe, as HexIDE.Desktop does. In the prototype, unlike the design, the server
  owns its own pipe.

**To run** (from this folder, with the .NET 11 SDK):

```sh
dotnet build server/ProtoServer.csproj -c Release
dotnet build bridge/ProtoBridge.csproj -c Release
python -I drive_bridge.py                       # the bridge's mechanics, with a script playing the client
python -I drive_crash.py                        # a server that dies mid-call
python -I drive_claude.py pipe <a .png file>    # a real Claude Code client, six turns, over the bridge
python -I drive_claude.py http <a .png file>    # the same turns over loopback HTTP
python -I drive_two.py [--first]                # two servers on one name, six fresh clients
python -I drive_squat.py <name>                 # after another account ran: ProtoServer --pipe <name> --squat
pwsh -File pipe-client.ps1 -Name <name> -PipeHost 127.0.0.1 -Out <file>   # a client through the SMB redirector
pwsh -File run-medium.ps1 -CommandLine "<pwsh> -File pipe-client.ps1 ..."  # the same client at medium integrity; run elevated
pwsh -File label-server.ps1 -Name <name> [-Level HI|ME|none]  # the pipe as §2 creates it, label included; the two
                                                              # client lines above then measure it
pwsh -File second-user.ps1 -Measurement <this folder>         # a throwaway second user's client; run elevated.
                                                              # Deletes the user and its profile afterwards
```

For `drive_squat.py`, the measurement ran the squatter as `NT AUTHORITY\LOCAL SERVICE` through a one-off scheduled task on
Windows, and as a second local user under WSL. Remove that task, or that user, afterwards.

`drive_claude.py` writes a scratch `--mcp-config` beside itself and passes `--strict-mcp-config`, so no other MCP server
or shared configuration is involved. It runs `claude -p` with the Haiku model, and allows only the prototype's tools.

Measured 2026-12-12 on Windows with Claude Code 2.1.339, and under WSL (Ubuntu 26.04). The results are the tables in
`design.md` §2.
