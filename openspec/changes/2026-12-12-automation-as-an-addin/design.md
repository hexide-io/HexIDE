# Design

## Context

See [proposal.md](proposal.md) for motivation and scope, and [the spec](specs/automation-addin/spec.md) for the contract.
Read at `2ce709591` unless a line says otherwise.

**Today's server:**
- **Build gating:** `Server/` (27 files, about 7,400 lines, 66 tools in `HexIdeTools.cs`) is compiled only in Debug. The
  csproj adds `Microsoft.AspNetCore.App` and `ModelContextProtocol.AspNetCore` for Debug only, and removes `Server\**`
  otherwise (`IDE/HexIDE.Desktop/HexIDE.Desktop.csproj:42-49`). Startup reads `--server-port` under `#if DEBUG`
  (`IDE/HexIDE.Desktop/DesktopStartup.cs:95-159`).
- **Transport:** Kestrel on loopback only (`IDE/HexIDE.Desktop/Server/IdeServer.cs:34`), stateless (`McpTransport.cs:36-39`),
  `/mcp` and `/health` (`IdeServer.cs:57-65`).
- **Guards:** `LoopbackMiddleware` refuses a Host or Origin that isn't loopback on the bound port, `/health` included
  (`Server/LoopbackMiddleware.cs:14-29`, `IDE/HexIDE.Core/Net/LoopbackOnly.cs:43-59`). `SessionGuard` refuses a
  `tools/call` whose `X-HexIDE-Session` names another session, as a tool error, not an HTTP one
  (`Server/SessionGuard.cs:22-66`). There is no authentication (#352).
- **What the tools reach:** `IdeContext` (`Server/IdeContext.cs:12-40`) holds about 20 services, among them the project,
  editor, runner, debugger, breakpoint and LSP services, the root view model, settings, localization and protocol capture.
  The tools also use three internal HexIDE types, `NativeMenuBar`, `ProcessWindows` and `DesignerClassCalls`, through
  `InternalsVisibleTo` (`IDE/HexIDE/HexIDE.csproj:43`).
- **Indicator:** `AutomationServerStatus` and its status-bar section live in core HexIDE, but compiled for Debug only
  (`IDE/HexIDE/Automation/AutomationServerStatus.cs:1`). Nothing stops the server short of shutting the IDE down.

**Today's add-ins:**
- **Loading:** each add-in gets its own collectible `AddinLoadContext`, its entry loaded by path. Private dependencies
  come only from its verified manifest. `HexIDE*`, `Avalonia*` and `System*` always come from the host
  (`IDE/HexIDE/Addins/AddinLoadContext.cs:59-135`).
- **First-party status is the key, not the id** (`IDE/HexIDE.Core/Addins/PackageVerification.cs:205`). A first-party
  add-in skips the consent prompt (`IDE/HexIDE/Addins/AddinRegistry.cs:245-252`), may use a `hexide.*` id (`:194-203`), and
  alone receives `ServerChatTools` (`AddinOwnedHost.cs:34-37`).
- **Grants:** `RegistrationGrants` gives a grant to a non-composed owner only when it's first-party, not
  developer-unsigned, and its id matches (`RegistrationGrants.cs:186-192`). The one grant today is the composed
  `hexide.basic`'s, and #3411 phase 3 moves it to a first-party signature.

## Goals / Non-Goals

**Goals:** a released IDE an agent can drive without building from source; one IDE binary for everyone; nothing listening
unless the user asked in this launch; reach limited to the user who runs the IDE; the same code in Debug and Release.

**Non-goals:**
- a stable public automation API;
- remote or multi-user access;
- a sandbox for add-ins. Add-ins run in-process with the user's privileges, and once loaded this one is as powerful as
  built-in code;
- redesigning any tool. They move as they are.

## Decisions

### 1. The facade: a lockstep first-party add-in behind a host grant (Proposed)

- **One add-in, id `hexide.automation`,** built from today's `Server/` code into `HexIDE.Automation`. It references
  `HexIDE.Core` and `HexIDE`, keeps `InternalsVisibleTo` for its three internal types, and carries `ModelContextProtocol.Core`
  privately.
- **No compatibility promise.** Its manifest names the exact IDE version it was built with, and a different version refuses
  to load, naming both versions. Only what a second consumer needs is ever stabilised.
- **The host hands over the automation context through a grant,** modelled on `RegistrationGrants`. The context is today's
  `IdeContext`, and the grant is deny-by-default and keyed to the first-party key plus the id `hexide.automation`. It's issued
  only in a launch that opted in, and revoked by Stop. A third-party or developer-unsigned package asking for it is refused
  and logged.
- **What the grant does and doesn't secure.** `InternalsVisibleTo` names an assembly, and an assembly's name can be copied,
  so it's a compile-time convenience, not a boundary. Any in-process add-in can already reach the IDE's internals by
  reflection. The grant keeps the curated host surface honest: no add-in gets the automation context through the API unless
  it's the signed first-party automation add-in in an opted-in launch. The boundary that keeps other code out is the
  signature check at load.
- **No `Microsoft.Extensions` type crosses the seam.** The add-in's private copy of `Microsoft.Extensions.Logging.Abstractions`
  isn't the host's, so it logs through the host's own logging entry point.

### 2. The transport: a current-user pipe and a stdio bridge (Proposed, measured)

**Shape:**
- **The host owns the listener, not the add-in.** In an opted-in launch, core HexIDE creates the pipe: a named pipe on
  Windows, a Unix domain socket elsewhere. It uses `PipeOptions.CurrentUserOnly` and claims the name exclusively with
  `PipeOptions.FirstPipeInstance`. It accepts each connection, reads a one-line preamble from the bridge, and hands the
  connected stream to the granted add-in, which runs `ModelContextProtocol.Core`'s `StreamServerTransport` over it.
  Several clients may connect at once.
- **So the controls are the host's.** Because the host holds the listener and every stream it handed over, it enforces
  these whatever the add-in does: the opt-in, the exclusive name, health, Stop, and the "add-in not installed" answer. The
  add-in never opens a pipe of its own.
- **The claim fails loudly.** If the session's name is already held, by another HexIDE for the same session or by anything
  else, automation doesn't start. The log and status bar say another process already serves that session, as today's
  exit 3 does for a taken port (#1212). The raw failure is .NET's "Access to the path is denied" (measured below), which the
  host translates.
- **The host refuses a connection from its own process.** It reads the client's process id (`GetNamedPipeClientProcessId` on
  Windows, the socket's peer credentials elsewhere). That stops an in-process add-in opening the pipe directly. It's a
  speed bump, not a boundary: an add-in can start a child process that connects.
- **The bridge** is `HexIDE.McpBridge [--session <name>]`, a small console executable that ships beside the IDE, built and
  signed with it as the LSP server's executable is (supervisor's decision, 2026-12-12). It has no Avalonia: it references
  only HexIDE.Core, which has no package dependencies and already ships beside the IDE, for the endpoint, preamble and
  peer-credential code the host uses too. It isn't a mode of the IDE's own executable, because a bridge
  lives as long as its client's session. One running from the IDE's `bin` would hold the apphost and `HexIDE.Desktop.dll`
  there, so every rebuild would fail while a client was connected (MSB3027, measured with an IDE running from that `bin`).
  The dev loop runs a copy staged outside `bin`. The IDE ships RID-specific and not single-file
  (`.github/workflows/publish.yml:5-30`), so the bridge is a self-contained apphost like the IDE's, not a DLL for a `dotnet`
  host.
- **The bridge owns the client's session.** It answers `initialize` itself, relays everything else, and keeps trying to
  reach the IDE. On each connection it replays the client's `initialize` to the IDE and sends the client
  `notifications/tools/list_changed`. A call that can't be delivered comes back as a tool error saying which case it is:
  - no IDE answered;
  - the IDE closed the connection mid-call;
  - the pipe belongs to another user account;
  - the IDE answered but has no automation add-in.

  Errors name the session, never the pipe. Errors land in client transcripts, and the pipe's name is no business of theirs.
  The bridge must treat "permission denied" on connect as a refusal, not as "nothing there". Under WSL, a squatter's socket
  left at .NET's default mode was reported as "not running" (measured below).
- **A GUI-subsystem bridge would also have worked.** A WinExe build of the prototype bridge relayed redirected stdio
  correctly (measured below), so the separate executable is chosen for the build lock above, not for the subsystem.
- **Names, which reveal no user name** (supervisor's review).
  - On Windows the pipe is `hexide-mcp-<hash>-<session>`. `<hash>` is a short hash of the user's SID, and `default` stands in
    when no session is set. Other local users can list `\\.\pipe\`, and user names bring character-set trouble, so the
    name carries neither.
  - On Linux and macOS the socket is `<hash>-<session>` in a per-user directory: `$XDG_RUNTIME_DIR/hexide`, falling back to
    `~/.local/state/hexide/run`, created 0700. `<hash>` is a short hash of the UID. .NET's default would put it in the shared
    `/tmp` (measured below), where another user can take the name first. In a 0700 directory they can't create it at all
    (reasoned, not measured).
  - The host refuses to start automation, loudly, in these cases. It doesn't adopt or truncate anything.
    - The directory already exists, but isn't owned by the user or isn't mode 0700.
    - The full socket path exceeds `sun_path`: 104 bytes on macOS, 108 on Linux. A long home directory under the
      `~/.local/state` fallback can reach it.
    - Something other than this user's socket, or this user's lock file, is at the session's paths: a symbolic link, a
      directory, or a file another user owns. Each path is read with `lstat`, not followed.
  - The pipe's name appears in no log line and no error. Logs go into diagnostic exports, so both name the session.
- **The Windows pipe rejects remote clients** (supervisor's review). A named pipe accepts SMB clients unless it's created
  with `PIPE_REJECT_REMOTE_CLIENTS`. `NamedPipeServerStream` doesn't set it: a client routed through the SMB redirector,
  `\\127.0.0.1\pipe\<name>`, connected to the prototype (measured below). So the host creates the pipe itself with
  `CreateNamedPipeW` through `LibraryImport`, and wraps the handle in a `NamedPipeServerStream`. It passes
  `PIPE_REJECT_REMOTE_CLIENTS`, `FILE_FLAG_FIRST_PIPE_INSTANCE`, and a descriptor granting only the user's SID.
  The pipe is owned by the token's default owner, not the user, because that's what .NET's `CurrentUserOnly` compares
  (`WindowsIdentity.Owner`). An elevated administrator's default owner is BUILTIN\Administrators under Windows Server's
  default policy, and a pipe owned by the user then refused its own bridge (#6887's first CI run). .NET's own servers do
  the same. Owning the pipe gives only implicit `READ_CONTROL` and `WRITE_DAC`. When the owner is Administrators, only an
  elevated administrator's token holds that SID enabled, another admin account's included, and such a token can already
  take ownership of, debug or read any process on the machine, so no principal gains reach (reasoned, not measured;
  supervisor's review). A non-elevated token's default owner is the user, so nothing changes there. The DACL granting the
  user alone and the label at the IDE's level do the real work.
- **On Linux and macOS the host checks each peer's UID** and closes a connection from any other UID. Linux's `SO_PEERCRED`
  gives the UID and PID. macOS gives the UID through `LOCAL_PEERCRED` and the PID through `LOCAL_PEERPID`, both at
  `SOL_LOCAL`; `getpeereid` gives no PID (read from the macOS SDK's `sys/un.h` on Kronos, macOS 27.2.1). That check sits
  beside the directory's 0700 mode, not in place of it.
- **A crashed IDE's socket is reclaimed, safely** (supervisor's decision). The session's claim is an exclusive `flock` on
  `<name>.lock` in the private directory, held for the IDE's life. .NET takes it for `FileShare.None`, and the kernel drops
  it when the process dies, SIGKILL included. A SIGKILLed IDE left its socket file behind, and an exclusive bind then refused
  the next IDE as if the session were still served (measured under WSL). So the lock's holder may remove a stale entry, but
  only a socket the user owns, never a symbolic link or any other kind of file. An IDE that can't take the lock refuses
  loudly. If .NET's file locking is switched off (`System.IO.DisableFileLocking`), the claim can't be trusted, so the host
  refuses rather than claiming.
- **The pipe carries a mandatory label at the IDE's own integrity level** (supervisor's decision, 2026-12-12, replacing an
  earlier refusal to run automation in an elevated IDE). Without a label, a medium-integrity process of the same user
  reached the pipe of a server running elevated (measured below), and could then drive an elevated IDE, which runs code.
  The label is no-write-up and no-read-up, so only clients at the IDE's level or above get in. Measured against a pipe
  created this way: a High client connected; a Medium client and a client through the SMB redirector were refused. Only
  elevated processes of the user remain, and they can already do anything, so nobody gains reach. A flat refusal would have
  switched automation off in every team IDE on the build workstation, where every session runs elevated (TokenElevationType
  2, the full half of a UAC split token, measured). .NET's ACL constructor asks for SeSecurityPrivilege to set the label;
  `CreateNamedPipeW` with the label in its SDDL doesn't. On Linux and macOS no refusal is needed: the peer-UID check already
  limits a root IDE to root clients.
- **The preamble is bounded** (supervisor's review). The host reads it per connection, off the accept loop. It allows at most
  512 bytes, waits at most 2 s, and refuses anything that isn't a preamble it knows. So a client that holds the line
  half-written stalls only itself.
- **Health.** `HexIDE.McpBridge --health [--session <name>]` sends the preamble. The host answers it itself, with its PID,
  its session, and whether the add-in is serving. The bridge exits 0 when the IDE answers, or 1 saying nothing answered.
  `scripts/dev-ide.ps1` uses it in place of `/health`.

**Measured** on Windows, 2026-12-12, with Claude Code 2.1.339 as the client (`claude -p` with a scratch `--mcp-config` and
`--strict-mcp-config`). One client process was driven through six turns while the server was stopped and restarted between
them. The prototype is in [measurement/](measurement/). Both transports used `ModelContextProtocol` 2.4.0.

| Case | Loopback HTTP, stateless (today) | Pipe and bridge (proposed) |
|---|---|---|
| Client starts with the server down | Status "failed". After the server started, the next turn found its tools and the call worked, with no `/mcp`. | Connected, no tools. Next turn: tools listed and the call worked. |
| Server restarted with one tool added | The added tool didn't appear on the next turn. | The added tool appeared on the next turn and answered. |
| Three calls with the server down | `ECONNREFUSED` twice, then "MCP server is not connected". The calls went out in parallel. | Each one: "HexIDE isn't running: nothing answered on pipe … within 5 s", as a tool error. |
| Next turn after the server came back | Worked, with no `/mcp`. The added tool now appeared. | Worked. |
| A 90 KB PNG returned inline | Delivered and described. | Delivered and described. |
| Server exits 1.5 s into a call | Not run. mcp-gaps entry 10 records a 120 s hang, then "Unable to connect", from an earlier session, not from this run. | Error after 1.55 s: "HexIDE closed the connection while 'tools/call' was running". Measured without Claude Code, by a script playing the client. |

**Further measurements, without Claude Code** (scripts playing the client, prototype servers, the same day):

| Case | Windows | Linux (WSL, Ubuntu 26.04) |
|---|---|---|
| Two servers, same user, same name, no exclusive claim; six fresh clients | Both ran. The clients alternated: A, B, A, B, A, B. A silent split. | Both ran. The second took the name: 6 of 6 reached B, and A was orphaned. A silent takeover. |
| The same with `FirstPipeInstance` | B exited: `UnauthorizedAccessException`, "Access to the path is denied". 6 of 6 reached A. | The same, naming `/tmp/CoreFxPipe_<name>`. 6 of 6 reached A. |
| A squatter running as another account, created first without `CurrentUserOnly` | `NT AUTHORITY\LOCAL SERVICE`, with a descriptor granting Everyone full control. The bridge was refused: "Could not connect to the pipe because it was not owned by the current user." | A second local user. At .NET's default mode, `srwxr-xr-x`, the connect failed, and the prototype bridge misreported it as "not running". Opened to 0777, it was refused with the same message as Windows. |
| Our server claiming the squatted name with `FirstPipeInstance` | Refused: "Access to the path is denied". A denial of service, not a hijack. | The same. |
| A WinExe (GUI-subsystem) bridge with redirected stdio | All eleven steps of the scripted check passed. The six-turn Claude Code run above, repeated with this build, matched turn for turn. | Not applicable. |
| A client routed through the SMB redirector, `\\127.0.0.1\pipe\<name>`, to a `NamedPipeServerStream` | Connected. .NET doesn't set `PIPE_REJECT_REMOTE_CLIENTS`. | Not applicable. |
| A medium-integrity client of the same user, against a pipe created by a server at High integrity | Connected. The client was started with its token's label lowered to Medium (`measurement/run-medium.ps1`). | Not measured. |
| A second local user, logged on interactively (Medium), against the pipe as the host creates it | Refused, "Access to the path is denied", both with the label left off, so by the user-only descriptor alone, and with a High label. This user's own client connected (`measurement/second-user.ps1`, serving through `label-server.ps1` with the host's own descriptor, 2026-12-12; the throwaway account and its profile were deleted afterwards). | Not applicable: the peer-UID check covers it. |

**What the table settles.**
- **The client no longer decides it.** Claude Code 2.1.339 reconnected over HTTP by itself, where CLAUDE.md's 2026-10-12
  notes record 2.1.296 needing `/mcp`. Two things changed between those observations, though: the version, and the mode.
  This run used `claude -p` with stream-json input, and the notes come from interactive sessions. So it's the one case
  that changed, not proof that either cause explains it. Phase 4 re-measures those notes interactively, together with the
  gaps `three-tool-calls-while-the-ide-is-down-drop-the-tools-until.md` and
  `mcp-tools-do-not-re-attach-to-a-resumed-session-while-the.md`.
- **An exclusive claim is required.** Without it, two IDEs for one session split or steal the clients silently, which is
  worse than today's exit 3.
- **The decisive point is packaging.** An add-in can't carry ASP.NET Core.
- **The bridge also helps.** It announces an added tool, says why a call failed, and reports a crash mid-call promptly. Those
  answers come from our code, not the client's, so they hold for every client. That narrows mcp-gaps entry 10 (a crashed IDE
  looks like a slow call) and CLAUDE.md's note that a tool added by a rebuild needs `/mcp`. Whether a tool whose schema the
  client has already loaded reads fresh after the announcement was not measured.

**Pipe security, per OS:**
- **Windows, measured:** the pipe's descriptor was `O:<user>G:<user>D:(A;;0x1f019f;;;<user>)`. Only the current user's SID
  has an entry, with no SYSTEM or Administrators entry.
- **Linux, measured under WSL:** the socket was `/tmp/CoreFxPipe_<name>`, mode `srw-------` and owned by the user, inside the
  world-writable, sticky `/tmp`. Hence the per-user directory above.
- **Both, measured:** a client opened with `CurrentUserOnly` refuses a server owned by another account. That stops a squatter
  posing as the IDE (table above). The squatter can still hold the name and deny service; the per-user directory closes that
  on Linux and macOS, and on Windows the host reports the held name.
- **Windows, measured:** against a plain `NamedPipeServerStream`, a remote client through the SMB redirector and a
  medium-integrity client against an elevated server both connected. Against the pipe as the host now creates it, both were
  refused and a High client connected. Hence the remote rejection and the label above.
- **Measured in phase 2 (2026-12-12):**
  - **macOS's `$TMPDIR` is per user and private:** `/var/folders/<a>/<b>/T/`, mode `drwx------`, owned by the user, on
    both Macs (Kronos, macOS 27.2.1 on Apple silicon, and Khitomer, macOS 15.7.8 on Intel). So .NET's default socket
    directory there, `Path.GetTempPath()`, isn't a shared one as Linux's `/tmp` is (reasoned from that, not measured with a
    socket). The host still uses the per-user directory above on macOS, so one rule covers both. `$XDG_RUNTIME_DIR` is unset
    on both Macs, so the host takes the `~/.local/state/hexide/run` fallback there.
  - **An interactive second user on Windows is refused** by the descriptor alone (table above). Before this only `LOCAL
    SERVICE`, a service logon, had been measured.
- **Not closed, and stated plainly:** any process running as the same user can connect, as any local process can reach
  today's loopback port.

### 3. Consent and lifecycle (Decided by Jen 12-13: both opt-ins, the setting off by default; Debug switches to the pipe; unsigned refused)

- **Installing doesn't start anything.** The add-in loads, as a first-party add-in does without a prompt, but its server
  starts only in a launch that opts in.
- **Opting in:** `--automation` on the command line, or a setting, "Start automation when HexIDE starts", off by default.
  Both, decided by Jen on 12-13 (card `q-3658-optin`). `--session <name>` keeps its meaning and selects the pipe name.
  The log, and the status bar's indicator, say which of the two turned automation on.
- **What the setting can't promise.** It's a file under the user's profile, and any process running as the user can change
  it. So "no other code can turn automation on" holds only for the host API. The setting is read once, at startup. Changed
  behind the IDE's back, it takes effect at the next launch, and the indicator then shows the server running. That is the
  real difference between the card's options: a launch flag can't be flipped by other code for a later launch.
- **Indicator and Stop.** A core status-bar section shows the pipe in every build: the session while it listens, and
  "Automation off" with the reason once stopped or when it didn't start. The Debug HTTP server's `AutomationServerStatus`
  and section stay Debug-only, since they describe that server, and go with it (4.3). Stop is a core command, in the
  section's context menu and, for the keyboard, as Tools → Stop Automation, which shows in an opted-in launch and is
  enabled while the pipe listens (#6942). Both run the same Stop. It closes the
  host's listener and every stream the host handed over, and revokes the grant. Because the host owns those (§2), Stop works
  whatever the add-in does. It stays stopped until the next opted-in launch.
- **Without the add-in,** `--automation` still claims the name and listens. It answers the bridge's preamble with "the
  automation add-in isn't installed", so a client is told the real reason. The log and status bar say the same.

### 4. Packaging and signing (Decided by Jen 11-10 for signing and publication; the rest Proposed)

- **Signed with the first-party key,** as `com.hexide.aichat` is. The id is under the reserved `hexide.` namespace, which only
  first-party packages may use.
- **Capabilities:** it declares `project.read`, `project.write`, `program.run` and `ui.contribute`. Its reach goes beyond
  those, through the grant, which is why the grant is first-party only.
- **Published as a separate package** beside the IDE downloads, never behind the main download button, with #352's sentence
  beside the link: it accepts commands from programs on this computer, and those commands can write files and run code.
- **Release builds of the IDE carry no MCP server.** They carry the five seams in §6. The only one that listens is the host's
  pipe, and only in an opted-in launch.
- **Debug** references the add-in project and composes it in-process, granted by composed origin, as
  `RegistrationGrants` composes `hexide.basic` today. So keyless builds, CI, Codex lanes and outside contributors keep a
  working server with no signing key. The tests that compile against `Server/` reference the add-in project instead.
- **The composed grant exists only in Debug** (supervisor's review). A test reads the Release build and finds no composed
  `hexide.automation` origin, so a shipped build has no keyless path to the grant.

### 5. The Command Palette (#3301)

Not a prerequisite. A command registry would serve the palette and the add-in's menu tool, but most tools are UI automation
and gain nothing from it.

### 6. The capability test: what the base build gains

| Seam in the base build | What it hands an add-in | New reach? |
|---|---|---|
| `HexIDE.McpBridge` | Nothing. It's a client: it connects to a pipe and relays stdio. | No. |
| The host's pipe listener and hand-off | Connected streams, only to the granted add-in | Not to add-ins, but see the next row. Tests: the exclusive claim; refused connections from the IDE's own process, from a remote client, and from a peer with another UID; the bounded preamble; no automation when elevated; and a stream never handed to an ungranted add-in. |
| The pipe itself, while automation is on | To any process running as the user, including a child process an add-in starts, every tool, whatever capabilities that add-in declared | **Yes. New reach in a Release build, for the length of an opted-in launch.** Mitigations: the per-launch opt-in, the indicator, Stop, and the own-process refusal. None is a boundary. |
| The automation grant | The automation context, only to the first-party key with id `hexide.automation`, in an opted-in launch | Yes, by design, to that one add-in only. Test: a third-party, a developer-unsigned, and a first-party package with another id are each refused. |
| Indicator and Stop | Nothing. Core UI. | No. |
| `--automation` and its setting | Nothing. They decide whether the host listens and grants. | No. |

**White-label (#3421):** the server keeps HexIDE's identity and tool descriptions under a brand manifest, as today. The
add-in changes nothing there.

### 7. #352's security list, item by item

| #352 item | Where it lands |
|---|---|
| Loopback-only, with the Host and Origin checks | The pipe's equivalent of loopback-only is refusing remote clients, which the host does explicitly (§2). The add-in has no HTTP, so no port and no Host. A browser can't open a pipe, so DNS rebinding doesn't apply. `LoopbackOnly` stays for as long as Debug keeps HTTP (card `q-3658-debug-transport`). |
| A per-launch token (authentication) | Replaced by the operating system's user check on the pipe, with a peer-UID check on Linux and macOS (§2). Other users are refused. Same-user processes aren't, as today, and the pipe's integrity label keeps a non-elevated process from driving an elevated IDE. |
| Opt-in | Both: at install (the package is separate) and at launch (`--automation` or the setting). |
| The session header | The session becomes part of the pipe name, so a bridge reaches only the IDE of the session it names. `SessionGuard`'s "no session on both sides" pairing maps to the `default` name. Two sessions that both set nothing still share one IDE, as today. |
| The visible indicator | The core status-bar section and Stop (§3). |
| Signing | The first-party key (§4). |
| The download-page sentence | Beside the package's link (§4). |

### 8. The provider and the runner

- **The debugger tools reach `HexIDE.Runtime.Debugging.IDebugController`** through `IdeContext`. That belongs to the Basic
  provider's run engine (#3411). The add-in reaches the run engine only through the IDE's runner service. With no run engine,
  those tools answer as `NoRunEngine` does today.
- **The add-in references `HexIDE.Runtime` only where the moved tools already do.** It adds no row to #5388's list, and
  phase 3 is sequenced after #3411 phase 3.
- **#6805's runner process** will draw running forms in another process. The automation tools then forward to it. The
  constraints are recorded for that design, and they don't change this one.

## Risks / Trade-offs

- **A second process per client.** The bridge is idle except when relaying. Its startup must exit before any UI loads.
- **The bridge answers `initialize` itself**, so the protocol version it accepts must be one the add-in's SDK supports. It
  logs a mismatch when it replays the handshake.
- **The pipe permits any same-user process.** That's narrower than today's loopback port, which permits every local
  process. But a hostile program running as the user can drive the IDE while automation is on, and so can another add-in
  through a child process (§6). The opt-in, the indicator and Stop are the mitigations.
- **The host gains a listener in Release.** It's small: a pipe, a preamble and a hand-off, with no MCP dependency. But it's
  code that only runs in opted-in launches, so the release acceptance in task 5.3 exercises it on each OS.
- **Lockstep versions** mean every IDE release ships a matching add-in. The release workflow builds both.

## Open questions

1. Jen's three policy questions, answered on 12-13: `q-3658-optin`, both, with the setting off by default;
   `q-3658-debug-transport`, Debug switches to the pipe and bridge with the add-in; `q-3658-unsigned`, no, the grant is for
   signed or compiled-in packages only.
2. The phase 2 measurements in §2: macOS `$TMPDIR`, and an interactive second Windows user. Both are recorded.
