# command-line Specification

## Purpose
How HexIDE interprets the arguments it is started with. The option list itself is documented for users in
`docs/command-line.md` and checked against the parser by `CommandLineDocumentationTests`; this capability holds
the behaviour that list cannot express, starting with what a relative path on the command line is relative
to.

## Requirements

### Requirement: A relative path on the command line SHALL mean relative to where HexIDE was started
A relative path given on the command line — a project to open, or a user data directory — SHALL be resolved
against the working directory HexIDE was started in, as it would be for any other program run from that
shell.

#### Scenario: A relative project path from another directory
- **WHEN** HexIDE is started from a directory `D` with the argument `sub/Project.vbp`
- **THEN** the project opened is `D/sub/Project.vbp`

#### Scenario: A relative user data directory
- **WHEN** HexIDE is started from a directory `D` with `--user-data-dir profile`
- **THEN** per-user files are kept in `D/profile`, not beside the executable

HexIDE moves its working directory to its own folder as it starts. Paths SHALL be resolved against the
directory it was started in, not the one it moved to; resolved after the move, a relative project path named
a file beside the executable, and the IDE opened nothing and reported nothing.

### Requirement: Desktop startup does not depend on window activation
The desktop main window SHALL initialize its startup project hook, dock layout-save handler and add-in
menus and commands once when it opens. Activation SHALL continue to refresh command availability without
repeating initialization.

#### Scenario: An X display without a window manager
- **WHEN** the desktop main window opens without being activated, with `--newproject` specified
- **THEN** the startup hook creates the default project
- **AND** later activation or reopening the same window does not run initialization again

### Requirement: Absolute project paths are accepted alongside slash-prefixed flags
HexIDE SHALL accept an absolute positional path ending in `.vbp`, `.vbg` or `.twinproj`, including a Unix
path beginning `/`. Recognized slash-prefixed flags SHALL continue to take precedence over positional paths.

#### Scenario: An absolute Unix project path
- **WHEN** HexIDE is started with `/capture-lsp /tmp/example/Project.vbp`
- **THEN** capture is armed and `/tmp/example/Project.vbp` is selected as the project to open

### Requirement: Native Wayland is opt-in on Linux
Desktop SHALL accept `--platform <name>` in Debug and Release, overriding `HEXIDE_PLATFORM`.
Desktop and windowed Standalone SHALL read that variable and use the same backend selection: `x11` (default)
uses platform detection, `auto` tries Wayland with the detected backend as fallback, and `wayland`
requires Wayland without fallback. Selection SHALL leave Windows and macOS platform detection unchanged.
Values SHALL be case-insensitive.

#### Scenario: A made program opts in
- **WHEN** a Standalone program starts on Linux with `HEXIDE_PLATFORM=auto`
- **THEN** it tries native Wayland and falls back to X11 if Wayland initialization fails

#### Scenario: Desktop overrides the environment
- **WHEN** Desktop starts with `--platform x11` and `HEXIDE_PLATFORM=wayland`
- **THEN** it uses the existing platform detection path

### Requirement: Linux platform selection defaults
An absent Desktop selection SHALL use the environment variable;
an absent environment selection or an unrecognized value SHALL select `x11`.
A flag without a value SHALL be ignored.

#### Scenario: No platform is selected
- **WHEN** Desktop has no selection and the environment has no selection
- **THEN** Desktop selects `x11`

### Requirement: Required Wayland initialization failures have startup diagnostics
If required Wayland initialization throws Avalonia’s Wayland exception on Linux, both launchers SHALL
report one localized line on stderr, including Avalonia’s message, and exit 2 without a core dump.
Desktop SHALL write the same line to the IDE log.
Standalone SHALL write only to stderr and SHALL NOT create an IDE log folder.
Other exceptions SHALL propagate unchanged.

#### Scenario: Diagnosis requires Wayland
- **WHEN** Desktop starts on Linux with `--platform wayland` and Wayland cannot initialize
- **THEN** startup exits 2 with the same diagnostic on stderr and in the IDE log, rather than silently using X11

#### Scenario: A made program requires an unavailable Wayland display
- **WHEN** Standalone starts on Linux with `HEXIDE_PLATFORM=wayland` and Wayland initialization throws Avalonia’s Wayland exception
- **THEN** startup exits 2 with the environment-source diagnostic on stderr and creates no IDE log folder

### Requirement: The Wayland diagnostic identifies the selection source
The diagnostic SHALL identify the selection source: `--platform wayland` SHALL suggest `--platform x11`
or `--platform auto`; `HEXIDE_PLATFORM=wayland` SHALL suggest setting `HEXIDE_PLATFORM` to `x11` or `auto`,
or unsetting it.

#### Scenario: The flag selected unavailable Wayland
- **WHEN** Desktop starts on Linux with `--platform wayland` and required Wayland initialization throws Avalonia’s Wayland exception
- **THEN** the diagnostic suggests `--platform x11` or `--platform auto`

#### Scenario: The environment selected unavailable Wayland
- **WHEN** the launcher selects Wayland on Linux through `HEXIDE_PLATFORM=wayland` and required Wayland initialization throws Avalonia’s Wayland exception
- **THEN** the diagnostic suggests setting `HEXIDE_PLATFORM` to `x11` or `auto`, or unsetting it

### Requirement: Standalone can run a Sub Main project without a display

Standalone SHALL accept `--headless <project.vbp> [--command <text>] [--allow-downloaded]`, the options in either
order and each at most once, and run the project on Avalonia's headless platform.
[#6390](https://github.com/hexide-io/HexIDE/issues/6390)

#### Scenario: The program needs a window
- **WHEN** the startup object is a form, or a form or dialog opens during the run
- **THEN** the runner exits 4 with `window: <what>` on stderr
- **AND** a startup form's code does not run

#### Scenario: The project's code came from outside this computer
- **WHEN** any of the project's code files is marked as downloaded and `--allow-downloaded` isn't given
- **THEN** the runner exits 6 with `trust: code from outside this computer: <files>; run with --allow-downloaded to run it
  anyway` on stderr, before any of the project's code runs (#7015, `untrusted-code`)

### Requirement: Standalone headless command text
`Command$` SHALL return the option's value verbatim if supplied and the project's `Command32` otherwise.

#### Scenario: A headless run supplies command text
- **WHEN** a headless run supplies `--command <text>`
- **THEN** `Command$` returns the option's value verbatim

#### Scenario: A headless run omits command text
- **WHEN** a headless run omits `--command`
- **THEN** `Command$` returns the project's `Command32`

### Requirement: Standalone headless console output and exit status
Stdout SHALL stay empty, including when the program uses `Debug.Print`. The runner SHALL write one
line to stderr for a failure and no stderr for success without load warnings. Where an error stopped the
program, the following line SHALL say where, and what isn't known SHALL be said rather than guessed (#6609).

#### Scenario: The program finishes
- **WHEN** `Sub Main` returns or the program executes `End`
- **THEN** the runner exits 0

#### Scenario: A saved form has a repeated unindexed control name

- **WHEN** the form reader reports a repeated unindexed name during a headless run
- **THEN** the runner writes the English diagnostic to stderr with the prefix `load warning:`
- **AND** the warning does not stop the program or determine its exit status ([#8003](https://github.com/hexide-io/HexIDE/issues/8003))

#### Scenario: The run fails
- **WHEN** the project fails to load, a compile error is raised, a run-time error goes unhandled, or HexIDE faults
- **THEN** the runner reports `load: <reason>` and exits 3, `compile: <message>` and exits 2,
  `run-time <n>: <description>` and exits 1, or `internal: <exception type>: <message>` and exits 5, respectively
- **AND** the run-time error's number is the number exposed by `Err.Number`

#### Scenario: The place an error stopped the program
- **WHEN** the runner exits 1, 2 or 5
- **THEN** the line after the failure diagnostic is `at: module <module>, procedure <procedure>, line <n>`, with the line counted from the top of the
  module's file and an accessor named as `Total(Get)`
- **AND** it has `procedure not known` or `outside any procedure` in place of the procedure where that is so, and is
  `at: not known` where the error has no known place

### Requirement: A made program's arguments are its own

A made program, the Standalone runner under its project's name, SHALL read no option and no project path from its
arguments, and `Command$` SHALL return its command line after its name, never `Command32`. Only `HexIDE.Standalone`
under its own name SHALL read options. Any other process SHALL count as a made program, even with its archive
missing. [#6391](https://github.com/hexide-io/HexIDE/issues/6391)

#### Scenario: A made program is given arguments on Windows
- **WHEN** a made program is started on Windows as `Made.exe "a b"`, or as `Made.exe` followed by `   x  `
- **THEN** it runs its own project, and `Command$` returns `"a b"`, quotes included, or `x  `: the raw command line
  after the program's name, with only the spaces before the first argument removed

#### Scenario: A made program is given arguments on Linux or macOS
- **WHEN** a made program is started with the arguments `a b`, as one argument, and `c`
- **THEN** `Command$` returns `"a b" c`: the arguments joined with one space, each that is empty or holds a space or
  tab in double quotes

#### Scenario: A made program is given another project's path
- **WHEN** a made program is started with the path of another `.vbp`, or with `--headless` and such a path
- **THEN** it runs its own project, and `Command$` returns those arguments

#### Scenario: A made program is given no arguments
- **WHEN** a made program whose project sets `Command32` is started with no arguments
- **THEN** `Command$` returns an empty string

#### Scenario: The runner is given a project
- **WHEN** `HexIDE.Standalone` is started with a project's path
- **THEN** it runs that project, and `Command$` returns the project's `Command32`
