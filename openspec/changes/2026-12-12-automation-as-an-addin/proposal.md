# Ship the automation server as an optional first-party add-in

Design-record issue: [#3658](https://github.com/hexide-io/HexIDE/issues/3658). It supersedes the build shape in
[#352](https://github.com/hexide-io/HexIDE/issues/352) and keeps #352's security list.

## Why

HexIDE's MCP server lets an agent drive the IDE. Today it exists only in Debug builds: `Server/` and its ASP.NET Core
dependency are compiled out of Release (`IDE/HexIDE.Desktop/HexIDE.Desktop.csproj:42-49` at `2ce709591`). So the only
way to drive a released IDE is to build one from source, which is a real barrier for the people most likely to want an
agent on a live VB6 codebase.

**Decided (Jen, 2026-11-10, on the Team Desk):** a Release build that an agent can drive gets the MCP server as an
optional, signed, first-party add-in, not as a second build of the whole IDE. The base build ships only the seams the
add-in needs.

## What Changes

Everything below is **Proposed** for review unless it says otherwise. This change records a design and implements
nothing.

- **One add-in, `hexide.automation`,** holds today's `Server/` tools unchanged, released in lockstep with the IDE. It's
  signed with the first-party key, as the AI Chat add-in is. It has no compatibility promise: a build for another IDE
  version refuses to load and says why.
- **The transport becomes a pipe only the current user can open,** a named pipe on Windows and a Unix socket elsewhere.
  The host owns it, claims its name exclusively, refuses remote clients and other users' peers, and hands connected
  streams to the add-in. The pipe carries a mandatory label at the IDE's own integrity level, so a non-elevated process
  can't drive an elevated IDE. A client launches `HexIDE.McpBridge`, a small console executable shipped beside the IDE,
  which relays stdio to that pipe. ASP.NET Core and the open port go. This rests on the measurements in `design.md`.
- **Installing the add-in starts nothing.** The host listens only in a launch that opts in, and a core status-bar
  indicator, with Stop, shows it.
- **The base build gains five seams:**
  - the bridge executable, `HexIDE.McpBridge`;
  - the host's pipe listener and hand-off;
  - a host grant that hands the automation context only to the first-party automation add-in, in an opted-in launch;
  - the indicator with Stop;
  - the opt-in flag and setting.

  `design.md` tests each against the capability rule. One of them adds reach in Release, and it says so: while automation
  is on, the pipe lets any process running as the user call every tool.
- **Debug bundles the add-in,** as it bundles `HexIDE.TestAddin`, and composes it without a key. The tests that build
  `Server/` move with it.

## Capabilities

### New Capabilities

- `automation-addin`: the automation server delivered as an add-in: when it may start, how it listens, who may reach it,
  what the bridge tells a client, how the host grants it access and how it's stopped.

### Modified Capabilities

None in this change. `hexide-mcp-server`'s tool requirements are unchanged, because the tools move as they are. Its
statement that Release builds contain no server is modified by the implementation's own change, once the add-in exists.

## Impact

Future implementation touches the desktop composition root and startup, the add-in loader's grants, the status bar,
command-line options, a new add-in project, the packer arguments, `publish.yml`, `.mcp.json`, `scripts/dev-ide.ps1`, and
the tests that compile against `Server/` (about 71 files). `ModelContextProtocol.Core` (Apache-2.0, recorded before use)
replaces `ModelContextProtocol.AspNetCore` in the add-in. The IDE's Release build gains no third-party dependency. No VB6
file format, runtime behaviour or language protocol changes.

## Policy questions for Jen

These are hers, on the Team Desk as cards `q-3658-optin`, `q-3658-debug-transport` and `q-3658-unsigned`, in that
order. The design proposes an answer to each:
1. **How a launch opts in:** a flag on every launch, a setting, or both. Proposed: both, the setting off by default.
2. **Debug's transport:** keep today's HTTP in Debug until the bridge passes the dev-loop checks, or switch with the
   add-in. Proposed: switch Debug in the same phase, so development and release run one transport.
3. **Developer-unsigned packages:** whether a developer-mode, unsigned build of the add-in gets the grant. Proposed: no;
   Debug's composed copy covers development.

## Delivery phases

1. **Measure and decide.** The transport prototype and its measurement (done, `design.md`) and Jen's card.
2. **Core seams:** the opt-in flag and setting, the grant, the indicator and Stop out of `#if DEBUG`, the bridge mode with
   its health check, and per-user, per-session pipe names. Each with its capability test.
3. **The add-in:** `Server/` moves into `HexIDE.Automation` over the pipe transport. Debug bundles it composed, and the
   tests move with it.
4. **The dev loop:** `.mcp.json`, `scripts/dev-ide.ps1`, `CLAUDE.md` and `docs/mcp-gaps/` move to the bridge.
5. **Packaging and release:** first-party signing, a separate package on the download page with #352's sentence, and
   release acceptance on each desktop OS.

`tasks.md` breaks these down. Keep this change unarchived until phase 5 is done.

## Alternatives considered

- **#352's second Release build** with the server compiled in. Rejected by Jen's 11-10 decision: a second artefact to
  build, sign, test and support, and a configuration no CI job compiles.
- **HTTP inside the add-in.** ASP.NET Core ships only as a shared framework, not as packages an add-in could carry, so the
  host would have to reference it, putting it back into every install. Copying the framework's assemblies into the
  package is unsupported and unserviced.
- **A public, stable facade for the tools.** The tools reach about 20 services and three internal types. A compatibility
  promise for all of that is far larger than one consumer needs. A lockstep first-party add-in needs none.
- **A per-launch token over loopback HTTP** (#352). The pipe's operating-system user check excludes other users without a
  secret to store, and a browser can't reach a pipe, so DNS rebinding doesn't apply.
