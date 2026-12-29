# External debug sessions

The title shows `[break]` while the external session is stopped and the status bar shows Ready,
as for an interpreter break. While the program runs they show `[run]` and the running message;
ending the session immediately returns the title to `[design]` and the status to Ready, even while
the adapter is still disconnecting (#2965).

When a stop opens Locals and Call Stack, re-docking the code editor does not interrupt frame and
variable inspection or print an error in Immediate. Editor callbacks from a previous attachment are
ignored (#3048). Inspection failures retain their exception and stack in the Debug-level log
(`HEXIDE_LOG_LEVEL=Debug`), as well as reporting the message in Immediate.

Choose **Run → Start External Debug Session…** and select a JSON launch configuration. The selected file
starts a separate adapter process; opening a project never executes such a file automatically. One debug
session runs at a time. The configuration does not convert or save the open VB6 project: prepare an existing
backend workspace and save its source files before launching.

```json
{
  "executable": "../adapter/adapter.exe",
  "arguments": ["--dap", "--workspace", "/absolute/path/to/workspace"],
  "workingDirectory": ".",
  "environment": {},
  "adapterId": "external",
  "launch": { "module": "Module1", "entryPoint": "Main" },
  "breakpoints": [{ "path": "Module1.bas", "lines": [6] }]
}
```

The executable, working directory and breakpoint source paths are resolved relative to the configuration
file. The executable must be a file path, not a shell command or a PATH lookup. Arguments stay separate
strings; no shell expansion or variable substitution occurs. Argument contents and launch properties are
adapter-specific and passed unchanged, so use absolute workspace paths there. Environment entries override
inherited variables; a null value removes a variable. An adapter that is a `.cmd` or `.bat` gets its arguments as they're written
too, and one that can't be given to it safely, such as `%NAME%`, stops the launch with a reason. On Windows HexIDE sets
`NoDefaultCurrentDirectoryInExePath` for such an adapter, so it doesn't look in the current folder for the programs it runs; a null
value takes that out as well. Lines are one-based and include source file headers.
Unknown top-level properties and invalid breakpoint lines are rejected. Each breakpoint entry accepts optional
`condition`, `hitCondition` and `logMessage` strings, applying to every line in that entry. Any other value,
null included, is refused before the adapter starts, with a message naming the option, the file and the entry.
Configuration failures appear in the Immediate window. The initial set combines explicitly listed breakpoints
with saved IDE gutter marks and their conditions. A launch-file condition wins over a gutter condition on the
same line for that session, including subsequent gutter condition edits (#4143).
External breakpoint edits are session-only and never rewrite the launch file or saved IDE marks.

**HexIDE asks before it starts a program you haven't agreed to (#1209).** The question shows the launch file, the program,
every argument, the folder it runs in and every environment variable the file sets or removes, in full. It says so when
the program or the folder leads to another computer, and nothing touches either path before you answer. **No** is the
default button, and starts nothing. If any code from outside this computer needs asking about too, it's in the same
question, so you answer once ([untrusted code](untrusted-code.md)).

- **A Yes is kept for that launch file,** in `debug-adapter-consent.json` in your
  [user data folder](command-line.md), never beside the launch file. HexIDE asks again when the program, an argument or
  their order, the folder, or an environment variable's name or value changes, or when a link makes the program or the
  folder lead somewhere else. One command is kept for each launch file, so going back to an earlier one asks again.
  To be asked about all of them again, delete that file while HexIDE is closed.
- **Environment values and arguments are never written there.** Only a hash of the whole command is. The automation tools'
  replies name at most ten of the variables, and give neither their values nor the arguments, since either can hold a password. The log has
  none of these. A screenshot of the question shows what you see.
- **What it doesn't notice:** a different program put at the same path, or a change to the file's `adapterId`, `launch` or
  `breakpoints`. `launch` can name the program the adapter debugs, so read it
  in a launch file you didn't write ([#8170](https://github.com/hexide-io/HexIDE/issues/8170)).
- **An add-in's launch doesn't ask.** Letting the add-in load is what agreed to what it starts.

`appliesSavedEditsOnResume`, false when it is absent, says that the adapter applies the saved sources when the program
resumes, as RDCore's does (#7616). It changes what an edit made while the program is stopped does: see **Edits reach the
program only through the adapter** below. Only a launch sets it: the launch file you choose here, or an add-in's launch.
A project file can't, and opening a project never starts a session.

`exceptionFilters` says which of the debugger's own filters go with **Error Trapping** in Options (#8925):

```json
"exceptionFilters": { "all": ["raised", "uncaught"], "unhandled": ["uncaught"] }
```

- **`all`** is sent for Break on All Errors, and **`unhandled`** for Break in Class Module and Break on Unhandled Errors: when the
  session starts, and again when you change the option during it.
- **The names are the debugger's.** It lists them in the `exceptionBreakpointFilters` of its answer to `initialize`. Debuggers name
  them differently, so HexIDE can't guess. A name the debugger doesn't list is left out, and the log says so.
- **Without `exceptionFilters`, or without one of the two,** the filters the debugger marks as its default are sent. With Break on All
  Errors chosen, Immediate then opens and says that the option has no effect in the session. It says so too if the debugger lacks the filter
  that makes the difference. An empty list sends none at all.

During the session:

- F5 continues a stopped program. Break requests a pause, End disconnects and cleans up the adapter, and
  Step Into/Over/Out send the corresponding remote commands. Starting an interpreter run is disabled.
- Once launch configuration completes, gutter clicks and F9 replace the external breakpoint set for that
  source, while running or stopped. Clear All removes the external session's sets. Saved interpreter marks
  reappear after the external session ends; the next launch rebuilds its initial set from JSON and saved IDE marks.
  External markers stay on requested lines: a solid circle is verified, a diamond means the adapter moved
  it, a hollow circle is pending, and a cross is unverified. Hover for requested/adapter lines and the adapter's
  message. A rejected removal keeps the uncertain marker visible; inspect the failure in Immediate and retry.
- Call Stack initially selects the stopped thread's top frame. Select a caller to inspect its non-expensive
  scopes in Locals and reveal its loaded source. Locals clears while the new request is pending; late results
  from older selections are rejected. Expanding a remote aggregate fetches its children asynchronously.
  An accepted resume clears inspection, and the next stop selects its top frame again. While a resume is
  pending, inspection remains visible but cannot be evaluated. A refused continue or step keeps the stack,
  selected frame, locals and current-line mark, and reports the adapter's refusal in Immediate
  ([#2912](https://github.com/hexide-io/HexIDE/issues/2912)).
- HexIDE advertises `supportsInvalidatedEvent`. An `invalidated` event while stopped refreshes Call Stack,
  scopes, Locals and Watches without resuming. The selected caller is retained if its frame ID still exists;
  otherwise the top frame is selected. Pending replies from before invalidation are discarded. This single-thread
  integration refreshes the whole stopped inspection even when area/thread/frame hints narrow the event.
  Events while running do not inspect frames; the next stop refreshes normally (#2914).
  See the [DAP invalidated event definition](https://microsoft.github.io/debug-adapter-protocol/specification#Events_Invalidated)
  for these refresh hints.
- A stop opens Call Stack and Locals. When the source is already part of a loaded IDE project, its code
  window is revealed and marks the current line. A file the project carries, such as a `.py`, does the same in its
  text editor, which has no breakpoint margin yet (#8331). The amber execution highlight and Show Next Statement
  continue to identify the top frame even when inspecting a caller. Sources outside loaded projects are not opened automatically.
- Adapter output and failures appear in Immediate, except output the adapter marks as telemetry, which isn't for you (#8330). Breakpoint verification appears in the gutter. A launch failure or End
  returns the IDE to its normal interpreter run commands. Closing the IDE also releases the adapter.
- When the debugger stops the program on an error, a dialog shows the error as the debugger tells it, and its title says which debugger
  that is (#8922). **Continue** lets the program go on, **End** ends it, and **Debug** leaves it stopped at the line. Some debuggers run
  the line again on Continue, so the same error can come straight back. Immediate has the error's text too.
- While stopped, type an Immediate command and press Enter to evaluate it in the selected Call Stack frame.
  The line is sent unchanged with DAP's `repl` context: expression/statement syntax and permitted side effects
  belong to the adapter. For example, an adapter may accept `? callerValue` and `callerValue = 99`.
  Results and adapter errors appear in Immediate; output events are appended independently. Locals refreshes
  after completion, including a refused command that may have partially changed state. Only one Immediate
  request is pending at a time. Switching frames or resuming replaces its eventual reply with an expired-context
  message; this does not undo execution. Requests are bounded and are never retried automatically.
- Language & Debug Servers displays the current or most recent DAP connection, with capabilities and shared
  protocol capture. Its previous row is replaced at the next launch; retained conversations remain in the log.

During an external run, Add/Edit/Quick Watch uses a separate expression list retained until the IDE closes.
The Watches window evaluates it in the selected Call Stack frame using the adapter's expression syntax,
refreshes after stops, frame changes, edits and Immediate completion, and clears values on resume.
Expandable results fetch children on demand. Adapter errors appear in the affected row (hover a truncated
value to read it). Break When True/Changed is disabled for external watches. End restores the interpreter
watch list; another external launch restores the external list. Neither list is copied into the other,
and external expressions are not saved in launch JSON. These are adapter evaluations, not a guarantee
that every adapter evaluates expressions without side effects.

While stopped, dwell over an identifier in the code editor to see its value in the selected Call Stack
frame. This requires the adapter's hover-evaluation capability. Unresolved names show no value tip;
frame changes, Immediate evaluation, stepping and End clear the tip. Tips inspect individual identifiers,
not selected expressions or member chains. While the external program runs, hovering retains language-server
quick info.

This integration inspects one stopped program thread. It does not implement thread selection,
or restart. Run To Cursor while stopped adds a temporary breakpoint at the saved source's cursor
line and continues. The next stop, wherever it occurs, removes that temporary breakpoint, as do
session end and failures. User breakpoints and conditions stay intact. If the adapter refuses the
line or moves it, the command reports that reason without continuing. Sources without a saved file
path cannot receive external breakpoints or Run To Cursor targets.

The adapter determines which operations it can perform. RDCore `84278aea` advertised goto targets and
conditional breakpoints and applied saved edits in the measurements recorded in [#2914](https://github.com/hexide-io/HexIDE/issues/2914):

- **Set Next Statement** while stopped sends `gotoTargets` for the active editor's saved source path and
  caret line, then `goto` with the first returned target and the stopped thread. This requires
  `supportsGotoTargetsRequest`; without it, the command reports that it is unavailable and sends nothing.
  Empty targets or a refused request report the adapter's message in Immediate and retain inspection and
  the current line, without moving the caret or scrolling the editor on refusal. A successful move displays the location from the following `stopped` event (#2914).
- **Breakpoint conditions** come from **Condition…** on a breakpoint's gutter context menu. They are sent
  only when the adapter advertises `supportsConditionalBreakpoints`. Otherwise the condition is omitted,
  and Immediate opens and explains this once per session. Launch entries also accept `condition`,
  `hitCondition` and `logMessage`; the latter two require `supportsHitConditionalBreakpoints` and
  `supportsLogPoints`, respectively. Each unsupported field is left out while the breakpoint remains,
  with one localized notice per field per session naming what was ignored. Supported fields survive live
  breakpoint updates and Run To Cursor cleanup ([#4143](https://github.com/hexide-io/HexIDE/issues/4143)).
- **Edits reach the program only through the adapter.** HexIDE sends nothing when you edit. What an edit made while the
  program is stopped does depends on the launch:
  - **A launch that sets `appliesSavedEditsOnResume`** (#7616). While the program is stopped, an edit lands without the
    reset prompt. Before each resume, whether Continue, a step, Run To Cursor or Set Next Statement, HexIDE saves the
    modules you edited at that stop, as Save does, and says so in Immediate. It writes only those modules, each to its
    own file, and the resume asks nothing of its own. A module with no file yet, or one that Save would ask about or
    refuse, holds the resume, and Immediate names it: save it yourself, then resume. Any file of the project's code that
    came from outside this computer and hasn't been allowed to run is asked about first, with the question F5 asks,
    whether you edited it or not, since the adapter runs what is on disk. A No holds the resume and saves nothing, and a
    question already open holds it too. The question is never answered through
    automation. A file keeps its download mark through these saves until a Yes removes it (#7511).
  - **Any other launch** keeps the reset prompt, as a run in the interpreter does: typing while the program is stopped
    asks to end the session.

  Ctrl+S saves the module you are in (#244), and **Save Project** saves them all.
  Where no blank line separates a module's declarations from its first procedure, Save Project inserts one,
  which moves every statement below it. An adapter that
  can't apply an edit refuses the step and leaves the program stopped. HexIDE prints its message in
  Immediate, and keeps Call Stack, Locals, the selected frame and the current line as they were, without moving the caret or scrolling the editor (#2912, #2914).
  Undo the edit and save again, or End. Where the refused step carried edits saved for a launch that sets
  `appliesSavedEditsOnResume`, the reset prompt then asks, as it does for the interpreter: OK ends the session, and
  Cancel leaves it stopped with the edits saved, to change and resume. When an adapter sends `invalidated` while the program is stopped,
  HexIDE refreshes Call Stack, Locals and Watches, keeping the selected frame where it still exists
  (#2914). RDCore's adapter sends it only after it applies a saved edit, just before that resume's
  `stopped`, so with RDCore the refresh arrives with the stop (measured against RDCore 84278ae, 2026-11-03).

Two behaviours of RDCore's adapter affect these commands. Both were measured against RDCore `84278aea` on
2026-11-03. Both are RDCore's own, so a later RDCore build may change either:

- **Break doesn't interrupt a running program.** RDCore handles one request at a time, so `pause` and
  `disconnect` wait behind the request that runs the program. In a loop that ran for about 7 s, Break's
  `pause` was answered only when the loop finished. No `stopped` event followed, and the program ran to its
  end ([#2976](https://github.com/hexide-io/HexIDE/pull/2976)). End still ends a program that never
  finishes. RDCore doesn't answer its `disconnect`. Before #6222, HexIDE stopped waiting after 5 s and closed
  the connection, and ended the adapter's process tree if it hadn't exited 5 s later. With an endless loop, the
  adapter and its host process were gone 10.1 s after End
  ([#2980](https://github.com/hexide-io/HexIDE/issues/2980)). HexIDE now stops waiting once 1 s passes with no
  reply and no incoming message, still within End's 5 s
  ([the DAP session lifetime](dap-client.md#asynchronous-sessions)). That hasn't been measured with RDCore.
- **Set Next Statement can land somewhere other than the target line.** RDCore moves to the first statement
  of the stopped procedure at or after the target line. So it refuses a line below the stopped procedure,
  and moves a line above it to that procedure's first statement. RDCore's own probe, reported in #2964,
  found that it reads only the line number, not the file, so a line in another file is treated as the same
  line of the stopped procedure's file. RDCore's `gotoTargets` reply labels such a target with the requested
  line, so HexIDE can't tell it from an ordinary move, and shows the line that RDCore's next `stopped` event
  reports ([#2964](https://github.com/hexide-io/HexIDE/pull/2964)).

Breakpoints stay on the line numbers they were set on. An edit that adds or removes lines above one leaves it
on a different statement.

During an external run, `get_debug_state` reports the adapter's state and `stop_project` stops it.
The inspection tools (`get_locals`, `get_call_stack`, the watch tools and `evaluate`) use the same
external data and evaluation as the IDE windows (#4305). Stop first with `break_program` or a
breakpoint; a running inspection reply explains this. Locals and watches use the selected frame,
whose adapter name is their context. There is no interpreter project identity for an external frame;
call-stack module fields are source paths, absent when the adapter supplies none. External watches
are Expression watches in the external Watch window; break-condition watches are refused.
`evaluate` sends the line to the adapter's Immediate/REPL path using its syntax. Its result contains
printed output followed by any response text, preserving the adapter's spacing and newlines. Output
read before the response is included even if its UI delivery is queued. An adapter refusal returns
`success: false` with its message as `error`. The tool doesn't write that message to the Immediate
window; a line typed there still shows the adapter's error in the window (#4323).
`set_breakpoints` replaces the editor's external set for a saved document, preserving omitted conditions;
`clear_all_breakpoints` clears that external set, and `get_breakpoints` reads it. Replies await adapter acknowledgement and report verified,
relocated or unverified lines, refusal messages and conditions an adapter cannot honour.

See [the measured external adapter setup](dap-adapter-smoke.md) for a reproducible workspace and platform.

The MCP tools `step_into`, `step_over`, `step_out`, `continue_program` and `break_program`
use these same external commands. Their replies wait up to two seconds for a new stop and its
stack, then report the top frame's source path and line, running, or ended. An adapter refusal
includes its message and says whether stopped inspection was kept. `set_next_statement` uses
`gotoTargets` then `goto` when supported, resolving its module name to the saved document's file
path; an unsaved target is refused. The interpreter's top-level-statement restriction does not
apply to the adapter. `run_to_cursor` requires a stopped session and a saved target document.
It uses the temporary breakpoint route described above, reports the actual stop, and says when
execution stopped before reaching the cursor target.

If an adapter does not answer **End** and must be killed after cleanup waits, Immediate shows one
localized notice with its name and elapsed wait in seconds. Any nonempty standard-error tail follows
separately. Exit codes and forced-termination details remain in the log and Protocol Inspector (#2980).
This also applies when stopped-frame inspection is available before startup's thread request finishes:
End's disconnect cleanup completes before startup disposes the session, and cancellation still reports
the adapter's final process result. Disconnect exceptions during End stay in the log (#3858).

### Breakpoint conditions (#2914)

Right-click an existing breakpoint in the gutter and choose **Condition…**. The dialog prompts for an
expression that must be True to break at that line. Enter an expression in the
adapter's language; an empty field removes the condition, keeping the breakpoint. Cancel keeps the previous
expression. A square around the breakpoint glyph marks a condition, and hovering shows the expression
alongside any adapter verification or message.

IDE breakpoints and their conditions survive in the per-user `.user.hexproj` sidecar, including document
renames and header shifts. They join the launch file's initial source breakpoints; editing them during an
external session follows the existing session-only breakpoint behavior.

A capable adapter receives the expression with `setBreakpoints`. An adapter without conditional breakpoint
support receives no condition; any supported launch hit condition or log message still applies. Interpreter runs also stop unconditionally: conditions are not evaluated
there yet. Immediate reports either fallback once per session, including when the first condition is added
while running.

## A launch an add-in contributes

An add-in can contribute a launch through `IHexIdeHost.RegisterDebugLaunch`: an `AddinDebugLaunch` with a title, which
projects it runs (`Claims`), and what makes its configuration for a run (`CreateConfigurationAsync`). The configuration,
an `AddinLaunchConfiguration`, holds a launch file's fields without its breakpoints: the executable, arguments, working
directory, environment, adapter id, `launch` arguments, `AppliesSavedEditsOnResume` and `ExceptionFilters`. Its executable and working directory are fully qualified,
since there is no file for them to be relative to; the working directory is the executable's folder when none is given.

**F8 starts the project with it too, if the debugger can stop where the program's code begins** (#8927). DAP leaves that to each
debugger's launch arguments, so the registration says which they are:

```csharp
new AddinDebugLaunch("Acme")
{
    CreateConfigurationAsync = MakeConfigurationAsync,
    StopAtStartArguments = JsonSerializer.SerializeToElement(new { stopOnEntry = true }),
}
```

HexIDE sets them in the configuration's `launch` arguments, in place of any of the same name, when someone presses F8, Shift+F8 or
Ctrl+Shift+F8 with nothing running. Without them, F8 starts the project in the IDE where that runs it too, and otherwise starts
nothing. The status bar says so either way.

The project is described to the add-in as `IProjectAccess` describes it, with its `StartupObject` too: `"Sub Main"`, the
startup form's name, or null. Its `HexIdeSection` is the project file's `[HexIDE]` section as it was read when the
project loaded, each key with its value, so a launch can claim only the projects that name it, such as those with
`Targets=RDCore` (#6223). The decision is the add-in's, as HexIDE acts on none of those values. They're the file's text,
so whoever wrote the file chose them. Keys compare case-insensitively, a key written twice keeps its first value, and a
project not read from a `.vbp` has none.

Nothing runs because an add-in is installed or a project opens. Whether a launch runs the project is asked as the Run menu
opens and when a run of it starts. For whether F5 can start an add-in project with its chosen or default launch, its answer is kept
until what it is told of the project changes (its name, file, startup object, references, or its members and their names
and files; its `[HexIDE]` section is read only as the project loads), so it is never asked at each edit. Its
configuration is asked for only when a run of it starts. That is under the session's cancellation, and End before the
session has started ends it even if the add-in never looks at its token.
The session is then the same as a launch file's: one at a time, with the project's saved gutter marks, and conditions
refused in the configuration.

**What F5 runs.** An explicit user choice, including In the IDE, always wins. Otherwise, F5 uses the profile's
`defaultRunner` when that launch is registered and claims the project. If the profile's launch is unavailable for
the project, F5 follows the runner prompt and usual default rules, and the status bar reports the unavailable launch
for 10 seconds, once per project in the session when F5 starts a runner. See the
[white-label guide](white-label.md#your-default-profile).

F5 defaults to the IDE's run engine when it can run the project and no add-in default applies. For a project
opened by an add-in, F5 defaults to that add-in's first registered debug launch that claims the project if
the project type does not offer IDE runs or the engine declines the project (#4111, #7702). The add-in is matched by its
whole id, so an add-in whose id only starts the same way is never taken for the project's own.
**The first F5 asks (#5917)** when the interpreter runs the project and a contributed launch says it runs it too. It
lists In the IDE, chosen to begin with, and each such launch, as F5 Runs names them. If only add-in launches run
the project and at least two claim it, F5 lists those launches, selecting the project's own add-in's first eligible
launch when offered (#6238). The answer is kept as if it had been chosen under F5 Runs, so later F5s run it without
asking. Cancel starts nothing and keeps nothing, so the next F5 asks again. A profile's `defaultRunner` that runs
the project answers in the question's place.
When F5 starts a default launch, the status bar names it and points to Run > F5 Runs for 10 seconds, once per project
in a session. If both notices are due, the unavailable profile runner appears first, followed by the default launch.
Both notices stay visible through ordinary adapter startup. Replacing the profile notice with a newer message or
closing the project cancels the pending default notice. The pending notice is also skipped if another project is
now the startup project, the user has chosen what F5 runs for this project, or the launch has been withdrawn. It can still appear on the next eligible F5.
**Run > F5 Runs** lists each contributed launch that runs the startup project, with the current choice checked.
In the IDE appears if the IDE's own run engine can start the project or In the IDE is already its stored choice.
The choice is per project and per user, kept in the user's profile by the project file's full path, as the add-in's id
and the launch's title, each on its own. One kept before #7702 as a single text is still read, unless it holds a second
`/`: that could name either of two add-ins' launches, so it counts as no choice.
A choice made since in a HexIDE from before #7702 stands over the launch kept here. Choosing In the IDE records an empty value, and no choice leaves the default in effect. It isn't
kept in the `.user.hexproj` sidecar, which sits beside the project where a download can carry it: a shipped sidecar's
`runWith` would choose F5's runner for the user (#5922). One an older version wrote there is left in place, unread.
**Run > Start Once With** runs a launch once without changing what F5 runs, and is shown while an add-in offers a launch
for the startup project. F5 Runs is also shown while the project has a choice whose launch is gone. Launches that look alike,
because two add-ins have the same name or use the same title, each show their add-in's id after the add-in's name.

If a stored launch choice is gone, because its add-in was removed or turned off, or no longer runs the project, F5 runs the
project in the IDE and the status bar says so. The choice stays, for when the add-in is back, and shows under F5 Runs as
not available. Choose an offered launch, or choose In the IDE if the IDE can run the project.
Only F5 and **Run > Start** follow the choice. Stepping in from idle (F8), Run To Cursor from idle, Restart and
Start With Full Compile run in the IDE, whatever F5 runs.

Disposing the handle `RegisterDebugLaunch` returns takes the launch out, as do a failed initialisation of its add-in,
turning the add-in off and revoking its consent. A run starts only while the add-in may start what it contributed,
checked before it is asked for the configuration and again before what it made is started; a run refused there ends with
the reason and starts no adapter. A session the launch has started ends when the launch is taken out, as End ends it, and
Immediate says why (#3198). A session from a launch file, or from another launch, goes on.
