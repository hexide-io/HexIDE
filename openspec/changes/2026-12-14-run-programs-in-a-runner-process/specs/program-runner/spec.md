## ADDED Requirements

### Requirement: A desktop program SHALL run in a runner process
On Windows, Linux and macOS, F5 SHALL run the program in a runner process separate from the IDE's. A made program SHALL
run in the same runner, so a program SHALL behave the same under F5 as when made. The designer's preview MAY run code in
the IDE's process.

#### Scenario: F5 on a form project
- **WHEN** the user presses F5 on a project whose startup object is a form
- **THEN** the form is a window of a runner process, not of the IDE's process

#### Scenario: A made program
- **WHEN** a project is made into an executable and run
- **THEN** it runs in the same runner that F5 uses, and shows the same dialogs

### Requirement: The runner SHALL have the project's bitness on Windows
On Windows, a VB6 project's runner SHALL be a 32-bit process under WoW64, whatever the IDE's architecture. A project that
declares its bitness SHALL run at that bitness. Elsewhere the runner SHALL have the host's architecture.

#### Scenario: A VB6 project on 64-bit Windows
- **WHEN** a VB6 project runs on Windows x64
- **THEN** its runner is a 32-bit process, and pointers and handles fit a `Long`

#### Scenario: Windows on Arm64
- **WHEN** a VB6 project runs on Windows on Arm64
- **THEN** its runner is the x86 runner, run under emulation

### Requirement: A runner's failure SHALL end the run, not the IDE
When a runner exits without ending its run, the IDE SHALL report the run's end with the runner's exit code, and SHALL
remain usable. End SHALL end a runner that doesn't answer within a bounded time by the process the IDE started, and SHALL
NOT end any other process. A runner SHALL exit when the IDE's end of its channel closes, whatever the program is doing, and
SHALL run none of the program's code as it does.

#### Scenario: A native call crashes the program
- **WHEN** a program's call into a DLL ends its runner
- **THEN** the IDE reports that the program's runner stopped, with its exit code, and the next F5 starts a new runner

#### Scenario: The IDE is killed while the program hangs
- **WHEN** the IDE's process ends while the program is in an endless loop, or in a call into a DLL that never returns
- **THEN** the runner exits

#### Scenario: The IDE is killed
- **WHEN** the IDE's process ends while a program runs
- **THEN** the runner exits

### Requirement: The runner's channel SHALL NOT be reachable by another process
The IDE SHALL talk to a runner only over two inherited anonymous pipes named on the runner's command line, which SHALL NOT
be the runner's standard streams. No other process the IDE starts SHALL be given either pipe. A runner SHALL NOT listen on
a named pipe, a socket or a port, the one .NET opens in every process for debuggers included, and SHALL NOT run at a higher integrity level than the IDE that started it. This is no
sandbox: a program the user allowed runs with the user's rights.

#### Scenario: A language server starts at the same moment
- **WHEN** the IDE starts a runner and a language server at once
- **THEN** the language server holds neither of the runner's pipes

#### Scenario: Another process looks for the runner
- **WHEN** a process other than the IDE tries to reach a running runner
- **THEN** there is no name, port or socket to connect to

### Requirement: The IDE SHALL treat a runner as untrusted
The IDE SHALL treat every message from a runner as untrusted input: each frame SHALL have a size limit, the amount the IDE
holds for a run SHALL have one, and each message SHALL be checked against its schema before use. No runner message SHALL reach code trust or any consent, settings,
project or recovery files, add-ins, the automation grant, or the IDE's own windows. The IDE SHALL NOT start a process
because a runner asked it to.

#### Scenario: A malformed message
- **WHEN** a runner sends a frame over its size limit, or a message that doesn't match its schema
- **THEN** the run ends as a runner failure, and nothing in the message is used

#### Scenario: A program prints without end
- **WHEN** a program runs `Do: Debug.Print x: Loop`
- **THEN** the IDE stays usable and its memory doesn't grow with what was printed, and End ends the run

#### Scenario: A reverse request
- **WHEN** a runner sends the IDE `runInTerminal` or `startDebugging`
- **THEN** the IDE refuses it and starts nothing

### Requirement: A runner SHALL inherit only its channel
On Windows, a runner SHALL be started with only its channel's two pipe ends inheritable, and SHALL NOT inherit any other
handle the IDE holds. On Linux and macOS, a runner SHALL NOT inherit any descriptor but its channel's two and its standard
streams. Before any program code runs, a runner SHALL check that both are pipes, SHALL clear their inheritance, and SHALL
point its standard streams where nothing reaches the channel.

#### Scenario: The IDE holds a language server's pipes
- **WHEN** a runner starts while a language server is connected and automation is listening
- **THEN** the runner's handles include neither the language server's pipes nor the automation pipe

#### Scenario: A program writes to standard output
- **WHEN** a program running in a runner writes to the process's standard output through a `Declare`d function
- **THEN** nothing reaches the channel, and the debugger and automation keep working

#### Scenario: A program shells a child
- **WHEN** a program running in a runner starts another program with `Shell`
- **THEN** the child holds no handle to either of the channel's pipes

### Requirement: Code from outside the computer SHALL be asked about before a runner sees it
The IDE SHALL ask `untrusted-code`'s question before it starts a runner for a project, writes that project's run folder or
sends it to a runner that's already there. What runs SHALL be what was asked about: code that changes between the answer
and the copy that's run SHALL be asked about again. The IDE SHALL retire the runner after a run whose code it asked about,
when another project runs next, and after a run that didn't end by itself.

#### Scenario: The user answers No
- **WHEN** a downloaded project is started and the user answers No
- **THEN** no runner is started for it, and nothing of it is written

#### Scenario: The code changes after the answer
- **WHEN** the user answers Yes, and a module of the project is replaced before the program starts
- **THEN** the IDE asks again before anything of it runs

#### Scenario: The next project
- **WHEN** a downloaded project has run, and the user then runs a project of their own
- **THEN** their project runs in a new runner

### Requirement: The run folder SHALL be the user's alone and SHALL go with the run
The folder that carries the project to a runner SHALL be readable by the user alone, SHALL lie in HexIDE's own folder in the
user's local data and never beside the project, and SHALL be deleted when the run ends, by whatever route, or doesn't start. One left
by an IDE that was killed SHALL be deleted at a later start. A project SHALL run in a runner when it runs in the IDE's
process, though it couldn't be saved.

#### Scenario: The IDE was killed
- **WHEN** the IDE is killed during a run, and started again later
- **THEN** the folder of that run is gone after the next run starts

#### Scenario: A form that can't be saved
- **WHEN** a project has a form that Save As refuses, because HexIDE can't write it back faithfully
- **THEN** F5 runs it, in a runner as in the IDE's process

### Requirement: A run SHALL be ended in order, and leave nothing unsaid
End, a new run and closing the IDE SHALL ask the runner to end its program before they end its process: the program's files SHALL be
closed first, with what it has written in them. The next run SHALL NOT start, and the IDE SHALL NOT exit, before that runner is gone. A text
that a program had written and that can't be put into its file at the end SHALL be told to the user, with the file's name.

#### Scenario: The IDE is closed while a program writes
- **WHEN** a program has printed to a file it hasn't closed, and the user closes HexIDE
- **THEN** the file has every line the program printed

#### Scenario: End while the program prints without end
- **WHEN** a program prints in an endless loop, and the user presses End
- **THEN** its files are closed and it ends, and nothing it printed after End is shown

### Requirement: A runner SHALL NOT show a security prompt
Every consent and trust prompt SHALL be shown by the IDE's process. A runner SHALL NOT show one, and the IDE SHALL NOT
treat any runner window as one of its security prompts, whatever its title or type.

#### Scenario: A program window titled like a prompt
- **WHEN** a program shows a form whose title and buttons copy one of the IDE's trust prompts
- **THEN** the automation tools and the IDE treat it as a program window, not a security prompt

### Requirement: Debugging SHALL reach a runner through the Debug Adapter Protocol
The IDE SHALL debug a program in a runner over the Debug Adapter Protocol. The debug views and the automation debug tools
SHALL keep driving it through `IDebugController` in Core. Breakpoints, error trapping, stepping, Break, Set Next
Statement, Run To Cursor, locals, the call stack, the Immediate window, watches and their breaks, inline values, the
unhandled-error halt and `Debug.Print` SHALL work across the boundary as they do in one process.

#### Scenario: A breakpoint toggled while running
- **WHEN** the user sets a breakpoint on a line while the program runs, and the program reaches it
- **THEN** the program stops there, and the debug views show its locals and call stack

#### Scenario: Ctrl+Break in a program window
- **WHEN** the user presses Ctrl+Break with a program window active
- **THEN** the program breaks into the debugger, as it does from the IDE

#### Scenario: An unhandled error
- **WHEN** a program raises an error nothing handles, and the user answers Debug
- **THEN** the program stays stopped at the statement that raised it

### Requirement: What a program shows SHALL be made in its runner
A program's forms, message boxes, input boxes and common dialogs SHALL be made in its runner, by the code a made program
runs. The IDE SHALL send the runner the project as its in-memory model stands, saved or not, and the user's regional
settings. `App.Path` SHALL be the project's folder. The runner SHALL report the program's output, errors and Shell
launches to the IDE.

#### Scenario: An unsaved edit
- **WHEN** the user edits a module and presses F5 without saving
- **THEN** the program runs the edited code

#### Scenario: A color dialog
- **WHEN** a program shows a CommonDialog's color dialog under F5 or as a made program
- **THEN** both show the same dialog

### Requirement: The automation tools SHALL reach a program in its runner
The automation tools SHALL reach a program's windows in its runner with the same arguments and paths as they would in one
process. Pointer and key input SHALL be delivered through the runner's own input, and snapshots SHALL be taken in the
runner. Every forwarded call SHALL be answered within a bounded time, and a dead or silent runner SHALL be named in the
reply.

#### Scenario: A snapshot of a running form
- **WHEN** `take_snapshot` is called while a program's form is showing
- **THEN** the image is the runner's rendering of that form

#### Scenario: The runner has exited
- **WHEN** a tool targets a program whose runner has exited
- **THEN** the reply says the program's runner exited and gives its exit code, without waiting for the client's timeout

### Requirement: Only the automation grant SHALL reach a runner
A call SHALL be forwarded to a runner only for the holder of the automation grant, through an interface whose only
instance the grant hands over. No add-in SHALL obtain it any other way. Withdrawing the grant, Stop and closing the IDE
SHALL refuse forwarded calls in flight and new ones, and SHALL release any state they left in the runner.

#### Scenario: An add-in without the grant
- **WHEN** an add-in that doesn't hold the automation grant looks for a way to drive a program's windows
- **THEN** none of the host API, the run engine or the running program offers one

#### Scenario: A launch that didn't opt in
- **WHEN** HexIDE starts without automation and a program runs
- **THEN** nothing is forwarded to its runner

#### Scenario: Automation stopped during a held drag
- **WHEN** automation is stopped while an `interact` drag is held in a program window
- **THEN** the drag is released in the runner and further forwarded calls are refused

### Requirement: Native calls SHALL run only in a runner
A program's `Declare` calls SHALL load and call their libraries only in its runner. The IDE's process SHALL NOT load a
program's native library.

#### Scenario: A Declare call
- **WHEN** a VB6 program on Windows calls a function declared with `Declare ... Lib "kernel32"`
- **THEN** the call runs in the program's 32-bit runner
