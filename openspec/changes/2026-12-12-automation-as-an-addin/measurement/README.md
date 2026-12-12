# The transport measurement behind design §2

A prototype, not product code. Nothing in the solution builds it.

- `server/` is one MCP server, `ModelContextProtocol` 2.4.0, reachable two ways with the same tools:
  - `--pipe <name>`: a current-user-only named pipe, or a Unix socket;
  - `--http <port>`: loopback HTTP, stateless, as `IdeServer` serves today.
  - `--extra` adds a tool. `--png <file>` makes `proto_big` return that image. `proto_die` exits 1.5 s into a call.
    `--print-acl` prints the Windows pipe's security descriptor.
- `bridge/` is the stdio bridge a client launches: `--pipe <name> --wait <seconds> [--log <file>]`. It answers
  `initialize` itself, reconnects to the server, replays the handshake, and sends `tools/list_changed` on each connection.

**To run** (from this folder, with the .NET 11 SDK):

```sh
dotnet build server/ProtoServer.csproj -c Release
dotnet build bridge/ProtoBridge.csproj -c Release
python -I drive_bridge.py                       # the bridge's mechanics, with a script playing the client
python -I drive_crash.py                        # a server that dies mid-call
python -I drive_claude.py pipe <a .png file>    # a real Claude Code client, six turns, over the bridge
python -I drive_claude.py http <a .png file>    # the same turns over loopback HTTP
```

`drive_claude.py` writes a scratch `--mcp-config` beside itself and passes `--strict-mcp-config`, so no other MCP server
or shared configuration is involved. It runs `claude -p` with the Haiku model, and allows only the prototype's tools.

Measured 2026-12-12 on Windows with Claude Code 2.1.339. The results are the table in `design.md` §2.
