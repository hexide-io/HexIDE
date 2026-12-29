# Command line

HexIDE runs with no arguments and opens the New Project dialog. Everything below is optional,
and exists to skip a step you would otherwise take by hand, or to turn on something that has to be on before
the IDE finishes starting.

```text
HexIDE [options] [<project file>]
```

**Where to type it:**

- **Windows:** in a Command Prompt, with the whole path to `HexIDE.exe`, in quotes if it has spaces. For a start you use often, put
  the options at the end of **Target** in a shortcut's Properties.
- **Mac:** in Terminal, `/Applications/HexIDE.app/Contents/MacOS/HexIDE`, if that's where you put it.
- **Linux:** in a terminal, `~/hexide/HexIDE`, or wherever you extracted it.

```bat
"C:\Program Files\HexIDE\HexIDE.exe" "D:\My Projects\Address Book.vbp"
```

**Everything on the Releases page is a release build,** so skip the options marked "Debug builds only": they're for people who
build HexIDE from its source.

**Both prefixes work.** `--newproject` and `/newproject` are the same flag, and both are matched
case-insensitively. The `/` form is VB6's own convention and is kept for the muscle memory; `--` is what
most people will type today.

The examples use the release executable, `HexIDE` (`HexIDE.exe` on Windows); a build from source runs `HexIDE.Desktop`.

## Options

| Option | Argument | What it does |
|---|---|---|
| `--help` | — | Prints usage and exits without starting the IDE. Also `-h`, `/?` and `-?`. |
| `--platform` | `x11`, `auto` or `wayland` | Linux display backend; defaults to `x11`. Works in Release. |
| `--newproject` | — | Creates a Standard EXE, saves it in a unique temporary directory and skips the New Project dialog. |
| `--newproject-unsaved` | — | Creates a Standard EXE without writing project or component files and skips the New Project dialog. Save Project asks where to put them. |
| `--capture-lsp` | — | Arms the [protocol capture](lsp-client.md#reading-the-conversation) for every language-server connection before the first one is made. |
| `--automation` | — | Lets agents drive this IDE, for this launch, through `HexIDE.McpBridge`. Works in Release. See below. |
| `--user-data-dir` | a directory | Keeps this session's settings and other per-user files there instead of the usual place, `%AppData%/HexIDE` on Windows. See below. |
| `--profile` | a name, directory, or `none` | Selects a base profile for this session: which kinds of project New Project offers, and which menu holds References. Omission selects embedded `neutral`, which offers what `vb6` does. |
| `--look` | `none` | Starts in the standard look this once, whatever look is chosen. Works in Release. See below. |
| `--server-port` | a port number | Starts the automation server on that port. **Debug builds only** — see below. |
| `--session` | a name | Names the automation session this IDE serves. In Debug builds it also ties the automation server on `--server-port` to that session. See below. |
| `--developer-mode` | — | Turns on session developer mode. **Debug builds only** — see below. |
| `--ansi-code-page` | a Windows code page number, such as `932` | Reads and writes VB6 sources as a machine whose ANSI code page is that one would. **Debug builds only** — see below. |
| `--dpi-unaware` | — | Runs the IDE at scale 1 on a Windows display scaled above 100%, so a layout can be checked as a 100% display shows it. Windows only. **Debug builds only** — see below. |
| `--no-vb6` | — | Leaves VB6's type unregistered. **Debug builds only** — see below. |
| `--no-provider` | — | Skips Basic provider composition, including VB6's project type, controls, toolbox items, control libraries, editing helpers, run engine, maker, themes, designer pictures, design positions and text. **Debug builds only** — see below. |
| *(positional)* | a path to an existing project file | Opens through the same project-type lookup as File → Open Project, including add-in types, instead of showing the New Project dialog; a `.twinproj` opens read-only. Absolute paths are accepted, including Unix paths beginning `/`; relative paths are relative to where you ran HexIDE from. |

## The ones that behave differently in a distributed build

This asymmetry is deliberate and it is easy to read the wrong way round.

**`--server-port`, `--developer-mode`, `--ansi-code-page`, `--dpi-unaware`, `--no-vb6` and `--no-provider` are inert in a release build.** The HTTP automation
server is compiled out entirely, and developer mode is hard-disabled, so a distributed binary opens no port
and cannot be put into developer mode however it is launched. Nor can it be told to read files as another
machine would: what a release reads a file as is what the machine it runs on reads it as. None of the six
errors; each simply does nothing.

**`--capture-lsp` is not.** The protocol capture ships in release builds, because the people it is for are
writing a language server against a HexIDE they downloaded. A flag that was inert exactly there would put
the feature out of reach of its audience.

**Nor are `--automation` and `--session`.** `--automation` is how one launch opts in to automation, in a release
build too. The setting **Start automation, so agents can drive the IDE** (Options → Environment → General, off by
default) does the same for every launch; it's read once, at startup, so a change takes effect at the next start, and
any program running as you can change it. Installing the automation add-in starts nothing. With either, the IDE
claims its session's automation
pipe, a named pipe on Windows and a Unix socket elsewhere that only the same user can open, and answers
`HexIDE.McpBridge`, which an agent's client launches. `--session` names that session, `default` when it's
absent; a name that isn't lower-case letters, digits, `.`, `_` and `-`, at most 64 characters, starts nothing,
and the log says why, and which of the two turned automation on. With neither there is no pipe. A second launch
for a session that's already
served doesn't take it over: it opens without automation, and the log says another process serves that
session. A connection reaches the IDE's tools only through the automation add-in, and only while it holds
the automation grant; until then the bridge is told the add-in isn't serving. The status bar says so while it
listens, as `Automation · <session>`, and its context menu holds **Stop Automation**, which closes the pipe and every
connection for the rest of the launch, whatever the add-in is doing. The keyboard reaches the same command as
**Tools → Stop Automation**, which shows only in a launch that opted in. A launch that left the session to another process,
or that stopped, shows `Automation off` and says why on hover.

## Details worth knowing

**`--ansi-code-page` shows a file as another machine would read it.** VB6 source carries no declaration of
its encoding, so the same bytes read differently on a Japanese and a Western Windows. A file the machine's
code page cannot read is opened byte for byte instead, with a notice. On a Western machine every byte
decodes, so that path cannot otherwise be reached there. `--ansi-code-page 932` makes it reachable without
changing the machine's own settings. A value that is not a code page this platform has a table for stops
HexIDE starting, with exit code 2, rather than run as this machine and look as though it had worked. This
includes 65001, since the provider has no table for it. On Windows set to UTF-8, HexIDE reads VB6 sources in
the user locale's ANSI code page ([#845](https://github.com/hexide-io/HexIDE/issues/845)).

**`--dpi-unaware` shows the IDE as a 100% display would.** On a display scaled to 150%, HexIDE renders at scale
1.5, and `take_snapshot` returns 1.5 image pixels for every device-independent one. With this flag Windows tells HexIDE
the display is at 96 DPI. So it renders at scale 1, `take_snapshot` of an 860 × 640 window is 860 × 640, and the
layout reads as it would at 100%. On the screen itself, Windows stretches the window to the display's scaling, so it
looks blurred there, and `get_window_state` says so. It gives scale 1 and nothing else: Avalonia's Windows platform offers
no other scale, so there is no way to show 150% on a display at 100%. `AVALONIA_GLOBAL_SCALE_FACTOR` is read only
by Avalonia's X11 platform. On Linux and macOS the flag stops HexIDE starting, with exit code 2, rather than run at the
display's own scale and look as though it had worked.

**`--no-vb6` starts with no project type installed.** It leaves VB6's type, templates and member
format unregistered so the no-provider paths can be checked, while normal user launches stay unchanged.
With it, `--newproject` and `--newproject-unsaved` explain that no installed project type makes a
Standard EXE and leave the IDE running without a project. The New tab and the New Project flyout
distinguish no installed templates from a profile that offers none of the registered templates.

**`--no-provider` starts without composing the Basic provider.** The narrower `--no-vb6` keeps the provider
running with VB6's project type left out. Both flags reach the same explanations in the New tab and when a
default project is requested. Once phase 3 moves the Basic provider to a bundled add-in, `--no-provider`
will skip loading `hexide.basic`.

**`--user-data-dir` keeps a session away from your real settings.** Everything HexIDE stores per user
lives in one directory — `settings.json`, the window layout, recent projects, [`lsp-servers.json`](language-servers.md),
add-in consent and revocations, your own translations. Point this flag at another directory and all of it is
read from and written to there instead, for that session only. Use it to set up a demo, an automation run or
an experiment without touching the configuration you work in:

```sh
HexIDE --user-data-dir ./demo-settings
```

- **The directory is created on first use**, so a new one starts from HexIDE's defaults exactly as a first
  install would. That is also what a typo gets you: an empty profile, not an error.
- **A relative path is relative to where you ran HexIDE from**, as it is for any other program.
- **A program's `SaveSetting` settings move with it on Linux and macOS, but not on Windows.** There they
  are kept in the registry key VB6 itself uses, so a program run in HexIDE and the same program compiled by
  VB6 share them, and this flag does not move them. Elsewhere they are in `program-settings.json` in this
  directory. Without a redirect, Linux and macOS use stock HexIDE’s configuration directory for program
  settings across all brands and made EXEs ([#4070](https://github.com/hexide-io/HexIDE/issues/4070),
  measured in [oracle PR #4072](https://github.com/hexide-io/HexIDE/pull/4072)).
- **Copies of unsaved work move with it.** [Crash recovery](crash-recovery.md) normally keeps them apart from
  your settings, in a local directory that never roams. Under this flag they are in `Recovery` in this directory, so
  a session's copies stay with the session.
- **Logs are not per-user files** and stay in their usual place. IDE log pruning keeps at least the seven
  most recent sessions and deletes an older session only when all its parts were last modified more than
  seven days ago. Frequent launches across profiles do not shorten that window.
- **Add-ins still load.** They live beside the executable, not in this directory; only the record of which
  ones you allowed moves, so a fresh profile asks about each third-party add-in again.
- **A malformed one refuses to start, as a malformed `--server-port` does.** Given with nothing after it —
  or with another flag where the directory should be — HexIDE prints why and exits with status 2. Most
  arguments are skipped when HexIDE cannot use them, but starting normally here would put the session on
  exactly the settings you asked it to stay away from.

**New-project flags win.** `--newproject-unsaved` takes precedence over `--newproject`, regardless of their
order. With either flag and a project path, the new project is created and the path is ignored.

**`--server-port` needs its value as the next argument**, and that value must be a port number from 1 to
65535. In a Debug build, a missing or unusable value stops HexIDE before it opens a window, rather than letting it
start without the server you asked for. `--server-port=5123` is different: HexIDE doesn't recognise it, so it's skipped
like any other unknown argument, and HexIDE starts with no server. A distributed build has no automation server, so there
it ignores the flag and its value alike.

**A port something else already holds stops HexIDE too.** Usually the something else is another HexIDE
started with the same port. HexIDE used to open anyway, with no server behind it, and a client went on
talking to the other instance with nothing to say it was the wrong one. Now it says the port is in use and
exits with code 3; the window may flash first, because the server starts once the window is open. To tell
which process a client is actually reaching, `/health` reports the answering process's `pid`.

**`--session` ties automation to one agent session.** With `--automation`, in any build, it names the pipe the IDE
claims, so a bridge started for another session finds nothing there. In a Debug build it also ties the HTTP automation
server to that session. Several agent sessions on one machine each run
their own IDE on their own port, and a session that reaches another's port, or a stale IDE left on its own, would
otherwise drive that IDE with nothing in any reply to say so. Given `--session <name>`, the server serves a tool call
only when the client names that session in its `X-HexIDE-Session` header, which the repository's `.mcp.json` sends
from `HEXIDE_SESSION`. Any other call is answered with an error saying whose IDE this is and what to check, and is not
run. Listing the tools still works, and so does `/health`, which reports the `session` beside the `pid`. Without the
flag, a client that names no session is served, as before, and one that names a session is refused: it was meant for an
IDE started for it. Two clients that both name none cannot be told apart, so this does not separate those.
The status bar shows the port and the session, as `MCP :5140 · docs-pass`, so a person can tell several sessions' IDEs
apart, and hovering over it shows the build directory, the last call and any calls refused from other sessions.
A session's name is matched as plain ASCII: Claude Code sends the header in Latin-1, and the server refuses a header
byte outside ASCII as a malformed request, which the client counts towards dropping its tools. Like `--user-data-dir`, it refuses to start with exit code 2 when given
nothing after it, in any build, because starting would serve every session's client, which is what it was given to prevent. It is a
guard against mistakes between cooperating sessions, not access control: the header is not a secret. The
`scripts/dev-ide.ps1` launcher passes it from `HEXIDE_SESSION`; `CLAUDE.md` describes the setup under *Parallel
sessions*.

**`--profile` selects a bundle once per launch**, in Debug and Release. The value is classified in order:
exact `none`, a path (rooted, starting with `.`, or containing `/` or backslash), then a lower-case bundle
name. Relative paths resolve where you invoked HexIDE; use `./example` for a directory rather than a name.
The built-in names `neutral`, `vb6`, `vbaode` and `vba` are reserved and always select embedded bundles. Other names
load only from `profiles/<name>/profile.json` inside the active user-data directory. The user-data flag
may appear before or after the profile flag. An explicit path can select a bundle with a built-in id.
Selection is never saved. Missing/repeated selectors or invalid bundles refuse startup with exit code 2;
bundle errors name the source and file to check. Started from Explorer or a shortcut on Windows, where there is no
console, a bundle error shows in a "Cannot start" box, as a broken `brand.json` does (#4169). Saved user choices
override bundle defaults and packs.

The default `neutral` built-in names no templates or visibility overrides: it offers every registered
template in registration order and the host's References defaults (Project shown, Tools hidden).
With VB6 registered, it offers the same eight entries as `vb6`. The other built-ins retain their
References placement and New Project offerings: `vb6` offers all eight
entries with Project References; `vbaode` offers Standard EXE with Tools References; `vba` offers none
with Tools References. The toolbar Add Project flyout uses the same ordered offerings, with a disabled explanation when none are offered (#418).
`--profile none` is a recovery launch: it loads no bundle, discovered user keymaps, user translations,
saved settings/layout or add-ins. It starts with baseline project offerings and References placement,
Default keymap, Classic theme and neutral English. A persistent localized window-title notice identifies
the recovery session and says settings changes will not be saved (#2888). Settings, layout and translation edits stay in
memory; the language confirmation gate and automation reply describe language changes as session-only. Those saved files are neither overwritten nor deleted, including when resetting the layout.
Explicit project paths and the new-project flags still work. This bypasses customization only: language
server configuration and launch retain their usual behaviour, and this is no network/process sandbox.

**`--look none` is the way out of a look that makes the IDE unusable,** in Debug and Release. A look that ends the IDE before
its window is first drawn is skipped at the next start by itself. One that fails later, such as whenever a menu opens, isn't.
Start with `--look none`: the IDE opens in the standard look with your settings, and under Options → Environment → Look you can
choose another. The option changes nothing by itself, so the next start without it uses the chosen look again. `none` is the
only value it takes, and anything else stops HexIDE starting, with exit code 2. `--profile none` starts without the look too,
but it neither reads nor saves your settings, so it can't turn the look off.

The old personality flag (`--personality <name>` or `/personality <name>`) now refuses startup with
exit code 2 and an actionable message naming the three replacement profile commands. This also applies
beside a valid profile flag. Help-only requests still succeed.

**Paths are relative to where you ran HexIDE from.** HexIDE moves its working directory to its own folder as
it starts, and used to resolve the project path *after* that move — so `HexIDE ../demo/x.vbp` looked
beside the executable, found nothing, and opened nothing without saying so.

**The positional path must name an existing file.** If it names a project that isn't there, HexIDE says so, with the full path,
and then starts normally. If only a new add-in knows that kind of project, HexIDE says so once you've allowed the add-in. A file that is there opens through the same project-type lookup as
**File → Open Project**, including types contributed by add-ins. A `.vbg` opens the whole project group,
and a `.twinproj` opens read-only, for browsing its sources (#1189). If no loaded type claims the file,
HexIDE waits for first-load add-in consent after the main window appears, then tries again. If it remains
unclaimed, a message names the file; the New Project dialog is not shown (#4110).

**Almost nothing is rejected.** An argument HexIDE does not recognise — a misspelled flag, a value in the wrong
place, or a path that does not exist and isn't named like a project — is skipped in silence and the IDE starts normally. The
exceptions are the flags whose whole purpose would be defeated by carrying on without them: a
`--user-data-dir` with no directory, a `--session` with no name, a `--server-port` with no usable port, and an
`--ansi-code-page` HexIDE has no table for, `--dpi-unaware` anywhere but Windows, a `--look` other than `none`, malformed profile
selection, a rejected profile bundle, or the removed personality flag. So a flag
that appears to have done nothing has usually not been read at all. Worth checking the spelling before
looking for a deeper cause, and `--help` will tell you how a flag is spelled.

**HexIDE starts even on an X display without a window manager** to activate its window (#1964).

**`--help` is answered before anything starts.** No window, no project, no port — it prints and exits. On
Windows it writes to the console that launched it: HexIDE is a GUI program and owns no console of its own,
so run from a shortcut or Explorer there is nowhere for the text to go and nothing appears.
An inherited file or pipe is used directly, before trying to attach to a console. In particular, a
Windows batch file can capture help and refusals with `HexIDE.exe --help > out.txt 2>&1`,
even when the batch file's cmd has no console window.

**The mark at the top is in colour where the terminal can show it.** That means output going to a
terminal rather than a file or pipe, `NO_COLOR` unset, `TERM` not set to `dumb`, and a terminal that takes
24-bit colour: any Windows console since Windows 10 1703, Windows Terminal (including one hosting a WSL
shell), and on other platforms a terminal declaring `COLORTERM=truecolor` or `COLORTERM=24bit`. Anywhere
else, `--help > file` included, the same mark is drawn in plain ASCII, so the captured text reads the same
in an editor.

The mark sits beside the text in a window at least 120 columns wide — the default for both Windows
consoles and Windows Terminal — and above it in anything narrower. Stacking costs a couple of rows, and
below about 94 columns the option lines wrap as well; the mark moves first because a wrapped row pushes the
next mark row down, which arrives as the mark sliced into bands with text between them.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | HexIDE ran and closed normally, or `--help` answered. |
| 2 | The command line was refused before anything started: `--user-data-dir` without a directory, `--session` without a name, `--server-port` without a port from 1 to 65535, `--ansi-code-page` without a code page this platform can read, or `--dpi-unaware` anywhere but Windows (the last three in Debug builds only); also a `--look` other than `none`, malformed profile selection, a rejected bundle, or the removed personality flag. |
| 3 | The automation server's port was already in use. Debug builds only. |
| 4 | The automation server could not start for any other reason; the message gives the cause. Debug builds only. |

Each non-zero exit also prints why, to the console HexIDE was started from, the same way `--help` does.

## Keeping this page true

The options above are declared once, in `ServerOptions.Options`, and both the parser and `--help` read
that list — so the program cannot accept a flag it does not print. This page is the part a list cannot
enforce, so `CommandLineDocumentationTests` fails the build when a flag is missing from the table above,
and when the table names a flag the parser does not accept.

Adding an option is therefore three things in one place and one row here — plus a summary short enough
that the rendered row stays inside 94 columns, so the mark still fits beside it in a 120-column window.
`CommandLineDocumentationTests` measures that too, and names the offending option when it fails.

## Examples

```sh
# Open a project
HexIDE C:\src\Battleship\Battleship.vbp

# Straight into an empty Standard EXE
HexIDE --newproject-unsaved

# Record every language-server conversation from its first handshake
HexIDE --capture-lsp C:\src\Battleship\Battleship.vbp

# The VBA profile
HexIDE --profile vba

# Debug builds: drive the IDE from an automation client on port 5123
HexIDE --server-port 5123 --newproject

# What all of this says, from the program itself
HexIDE --help
```

## Linux display backend

Desktop’s `--platform <name>` overrides `HEXIDE_PLATFORM`. Desktop and windowed Standalone read that environment
variable. Unset, missing or unrecognised values select `x11`. Values are case-insensitive. Windows and
macOS keep their normal backend regardless of this choice.

- `x11`: the existing X11 path, through XWayland in a Wayland session.
- `auto`: try native Wayland, falling back to X11 when it cannot start.
- `wayland`: require native Wayland. If Avalonia cannot start it, Desktop and Standalone exit 2
  without falling back or dumping core. A single localized diagnostic on stderr includes Avalonia’s
  reason and identifies how Wayland was required. For `--platform wayland`, it suggests starting
  with `--platform x11` or `--platform auto`. For `HEXIDE_PLATFORM=wayland`, it suggests setting
  `HEXIDE_PLATFORM` to `x11` or `auto`, or unsetting it. Desktop writes the same line to the IDE
  log directory (`logs/ide`). Standalone selects the backend through `HEXIDE_PLATFORM` and writes
  only to stderr, without creating an IDE log folder.

Serilog records the actual windowing implementation after startup. Native Wayland needs
libwayland-client, libwayland-cursor and libxkbcommon; GPU rendering additionally needs libEGL and
libwayland-egl. This opt-in is experimental pending desktop verification in [#868](https://github.com/hexide-io/HexIDE/issues/868).
Under it only the compositor places a window, so a form's `Left`, `Top` and `StartUpPosition` have no effect.

On native Wayland only, tooltips without their own placement open below their control, and editor hovers
anchor below the hovered word. This works around [AvaloniaUI/Avalonia#22780](https://github.com/AvaloniaUI/Avalonia/issues/22780),
whose pointer placement omits the client-side decoration inset (#3604). Explicit placements such as the
slider's remain unchanged. Context menus still use the affected pointer path; X11 and XWayland are unchanged.

## Running programs without a network

Set the environment variable `HEXIDE_NO_CONNECTIONS` to `1`, and no program that HexIDE runs gets a connection to another computer
([#6394](https://github.com/hexide-io/HexIDE/issues/6394)). It's for running programs whose code you haven't read, such as a collection of old
projects: they may call whatever address is in them.

- **It covers** F5, `HexIDE.Standalone`, a made program, and a program that one of these starts with `Shell`.
- **A Winsock's `Connect` then fails as on a computer without a network:** the `Error` event comes with 10051. No name is looked up.
- **Anything but `0` or an empty value turns connections off.**
- **It isn't a sandbox.** A program can still start another one that connects, such as a browser. See
  [code from outside this computer](untrusted-code.md).

## Standalone: --headless

```text
HexIDE.Standalone --headless <project.vbp> [--command <text>] [--allow-downloaded]
```

Run a `Sub Main` project unattended, including on a machine with no display. The headless mode uses
Avalonia's headless platform. Quote the value in `--command <text>` to pass it as one argument. `Command$`
returns that argument verbatim, including spaces or an empty value. With the option omitted, `Command$`
reads the project's `Command32`, as it does when the windowed runner is given a project.
[#6390](https://github.com/hexide-io/HexIDE/issues/6390)

**Pictures and `libfontconfig1`** (#8123). HexIDE reads pictures with SkiaSharp, which on Linux needs `libfontconfig1`. A desktop has it,
and a bare container may not. Without it the program still runs, and one that loads a picture stops there with exit 5 and a line
that names the library.

Read the program's results from the files it writes. Stdout stays empty, and `Debug.Print` produces no
output, as in a [made VB6 program](vb6-fidelity-oracle/what-the-corpus-prints-not-just-whether-it-parses.md).
Each failure writes one English line to stderr, with line breaks in the description replaced by spaces. Where an error
stopped the program (exits 1, 2 and 5), a second line says where, as `at: module Module1, procedure Main, line 4`
([#6609](https://github.com/hexide-io/HexIDE/issues/6609)):

- **The line** is counted from the top of the module's file, a form's designer block included.
- **A property's accessor** is named as `Total(Get)`.
- **What HexIDE doesn't know, it says:** `procedure not known` for a module it couldn't read past that line, `outside any
  procedure` for a module's declarations, and `at: not known` for an error it can't place, as when nothing says where to start.

| Exit | Outcome | Stderr |
|---|---|---|
| 0 | `Sub Main` returned or `End` ran | Empty unless there were load warnings |
| 1 | Unhandled run-time error | `run-time <n>: <description>` |
| 2 | Compile error | `compile: <message>` |
| 3 | Project load failed | `load: <reason>` |
| 4 | A window was needed | `window: <what>` |
| 5 | HexIDE fault | `internal: <exception type>: <message>` |
| 6 | The project's code came from outside this computer, and the run wasn't told to allow it | `trust: code from outside this computer: <files>; run with --allow-downloaded to run it anyway` |

A repeated control name with no Index is reported as `load warning:` on stderr. The warning allows
the program to run. [#8003](https://github.com/hexide-io/HexIDE/issues/8003)

**Code from outside this computer** (#7015). The IDE asks before it runs a project any of whose code files a
browser, mail client or Explorer's unzipping marked as downloaded ([`untrusted-code.md`](untrusted-code.md)). A
headless run can't ask, so it refuses such a project before any of its code runs, with exit 6. To run it anyway,
add the option, as `HexIDE.Standalone --headless <project.vbp> --allow-downloaded`. The windowed runner refuses in
the same way, with a message box, and takes the same option, as `HexIDE.Standalone <project.vbp> --allow-downloaded`.
After the project, `--command <text>` and the allow option may come in either order, each at most once.

`<n>` is the number `Err.Number` would report. A startup form is refused before its code runs. Showing
a form, `MsgBox` or `InputBox` also ends the run. The caller can impose a timeout by stopping the process.

## A made program's own arguments

A program made with **File > Make** is the Standalone runner, renamed for the project, beside an archive of
its sources: `Book.exe` and `Book.dll`. It needs both, under the names they were made with, so copy them together and don't
rename them ([#8319](https://github.com/hexide-io/HexIDE/issues/8319)). Every argument a made program
is given is its own, as a made VB6 EXE's are. It reads no options: not `--headless <project.vbp>`, not
`--check <project.vbp>`, and not a project to run in place of its own. Only the runner under its own name,
`HexIDE.Standalone`, reads those. [#6391](https://github.com/hexide-io/HexIDE/issues/6391)

A made program's `Command$` is its own command line after its name, never the project's `Command32`, which is
what a run in the IDE gives:

- **Windows:** the command line exactly as the program was started with it, after its name. The spaces before
  the first argument are dropped; quotes, inner spaces and trailing spaces stay. Started as `Made.exe "a b"`,
  it reads `"a b"`. These are VB6's own answers, measured in
  [#6446](https://github.com/hexide-io/HexIDE/pull/6446).
- **Linux and macOS:** the shell has already split the command line, so `Command$` joins the arguments with one
  space, putting any that is empty or holds a space or tab in double quotes. VB6 has no build there to compare
  with; this is HexIDE's choice.
- **No arguments:** `Command$` is empty.
