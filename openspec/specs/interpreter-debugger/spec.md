# interpreter-debugger Specification

## Purpose
Define the VB6-style step-through debugging experience over HexIDE's in-box tree-walking interpreter:
breakpoints, break mode, stepping, and the inspection windows a VB6 developer expects to find behind
F5, F8 and F9.

**Known divergence:** Edit Watch has no default key, where the scenarios below bind Ctrl+W (#3430).

The debugger is deliberately built on the interpreter rather than deferred to an external compiled-execution
backend, because the interpreter is a permanent part of HexIDE and a developer who cannot stop a program on a
line cannot evaluate the IDE at all. Its limits follow from that choice and are stated as behaviour, not
hidden: execution is a live host call stack rather than a re-pointable program counter, so edits during a run
prompt for a reset and the execution point moves only between top-level statements of the paused procedure.

## Requirements

### Requirement: Inline value evaluation preserves paused state
Server-provided inline debug values SHALL resolve through `IDebugController`: variable lookups use the
formatted Locals values and expressions use `EvaluateWatchAsync` only (#5014). The Immediate statement
executor SHALL never be called for a server expression. This optional code-window display SHALL clear
on continuation or session end and SHALL NOT alter how the program stops or steps.

#### Scenario: An expression resembles an assignment
- **WHEN** an inline-value provider supplies `x = 1` while the program is paused
- **THEN** the editor uses the watch evaluator and leaves `x` unchanged
- **AND** only a successful result is displayed

### Requirement: Desktop run-time dialogs and keyboard focus

A run-time error dialog SHALL retain the active running form as owner and SHALL disable all existing desktop
windows, including the IDE, until answered, restoring each window's previous enabled state afterwards.
Opening the error SHALL NOT activate the IDE. Debug from the error and entering break mode after Ctrl+Break
SHALL activate the IDE.

#### Scenario: Error while the running form is active
- **WHEN** the running form is active and an unhandled run-time error opens its dialog
- **THEN** the form owns the dialog, and the IDE is disabled without being brought forward
- **AND** choosing Debug closes the dialog, restores enabled states and activates the IDE

### Requirement: IDE shortcuts while a running form has focus

With a desktop running form focused, IDE shortcuts SHALL NOT execute; Ctrl+Break SHALL still reach the
IDE's Break command.

#### Scenario: Keys while a running form has focus
- **WHEN** a desktop running form has focus
- **THEN** Find and Immediate shortcuts do not open IDE windows
- **AND** Ctrl+Break requests a pause and the IDE comes forward when the statement gate enters break mode

Measured on vb6.exe SP6 in
[issue #1297's 2026-11-16 comment](https://github.com/hexide-io/HexIDE/issues/1297).

### Requirement: Failed breakpoint conditions explain the stop

The interpreter SHALL pause when a breakpoint condition cannot be evaluated. The stop SHALL retain
the expression and evaluation error as breakpoint details. The IDE SHALL show the expression, module,
line and error in its localized status bar while paused. Run-control replies and debug-state inspection
SHALL explain the failed condition and its line; the evaluation error SHALL NOT enter program output.

#### Scenario: A condition cannot be parsed or resolved in the executing frame
- **WHEN** evaluating a breakpoint condition returns an error or throws
- **THEN** execution pauses before the statement with the failed expression and error attached
- **AND** the run or step note and debug-state note explain the failed evaluation
- **AND** only program output appears in `printed`
- **AND** resuming or ending the run clears the paused failure detail

### Requirement: Breakpoints SHALL be toggleable from every VB6-familiar entry point
The IDE SHALL let the developer toggle a breakpoint from the keyboard, the Debug menu, and the breakpoint gutter, and SHALL clear every breakpoint on request.

A developer sets and clears breakpoints on a code line without leaving the keyboard or the editor.

#### Scenario: Toggling a breakpoint on the caret line
- **WHEN** the developer presses F9 in a code window, or chooses Debug ▸ Toggle Breakpoint, or clicks the breakpoint gutter beside a line
- **THEN** a breakpoint is added on that line, or removed if one was already present
- **AND** the gutter shows a solid dark-red dot on every line carrying a breakpoint

#### Scenario: Clearing every breakpoint in the project
- **WHEN** the developer presses Ctrl+Shift+F9, or chooses Debug ▸ Clear All Breakpoints
- **THEN** all breakpoints across all documents are removed

### Requirement: Breakpoint lines and document identity
The breakpoint store is a set of line numbers per document, keyed by the document's identity rather than by any
of its names, and counted from the top of the file; a line that never executes simply never breaks. A line in
a read-only region of the code window SHALL NOT take a breakpoint.

#### Scenario: Pressing F9 on a header line
- **WHEN** the developer presses F9 on a line of a form's designer block
- **THEN** no breakpoint is set

### Requirement: Interpreter breakpoints on local Dim declarations
The interpreter's run engine SHALL refuse a new breakpoint at the start of a logical line in a procedure body
whose sole statement is a `Dim` declaration.

#### Scenario: Pressing F9 on a local Dim declaration
- **WHEN** the developer presses F9 on the first line of a standalone `Dim` declaration in a procedure served by the interpreter, with no breakpoint on that line
- **THEN** the IDE shows “Breakpoint not allowed on this line” with its default title and an OK button
- **AND** no breakpoint is set

### Requirement: Interpreter breakpoints on lines with no code
The interpreter's run engine SHALL refuse a new breakpoint on a blank line and on a line with only a comment, `Rem` included
(measured, #8494).

#### Scenario: Pressing F9 on a blank line or a comment
- **WHEN** the developer presses F9 on a blank line, or on one with only a comment, with no breakpoint on that line
- **THEN** the IDE shows “Breakpoint not allowed on this line”, as for a local `Dim`
- **AND** no breakpoint is set

### Requirement: Open-window breakpoints follow statements through edits

In an open code window, breakpoints SHALL follow their statements through document changes, preserving
conditions. Inserts, pastes and deletes above a statement, Enter at its first non-blank character, and
undo/redo SHALL move its breakpoint. Deleting its line or joining it onto the preceding line SHALL
remove the breakpoint.
Whole-text replacements and edits while an external debugger is active SHALL NOT remap the interpreter
store.

#### Scenario: Insert and undo above a conditional breakpoint
- **WHEN** a line is inserted above a statement carrying a conditional breakpoint
- **THEN** the breakpoint and its condition move down one line
- **AND** undo moves both back and redo moves both down again

These shapes reproduce the
[measured SP6 rows](../../../docs/vb6-fidelity-oracle/a-breakpoint-through-edits-above-it.md); other edits
use the same rule as decided in #1053, without claiming further measurements.

### Requirement: Breakpoint lines in closed documents and during header refreshes
Closed-document edits SHALL retain stored numbers. Explicit header refreshes SHALL shift
closed-document breakpoints, while an open window's document change moves its breakpoints exactly once.

#### Scenario: Header growth ends at the first body line
- **WHEN** a header grows by three lines in an open window whose first body line carries a breakpoint
- **THEN** the breakpoint and its condition move down three lines and are not removed
- **AND** bookmarks below the header also move three lines

See [Open-window bookmarks follow statements through edits](../bookmarks/spec.md#requirement-open-window-bookmarks-follow-statements-through-edits)
for the bookmark rule.

### Requirement: Breakpoints SHALL persist across sessions per user
Breakpoints SHALL be stored per user beside the project and restored when it is reopened.

VB6 discarded breakpoints when the project closed. HexIDE keeps them, stored per user beside the project so the developer may commit or ignore them at their discretion.

#### Scenario: Reopening a project
- **WHEN** the developer sets breakpoints, closes the project, and reopens it
- **THEN** the breakpoints are restored on the same lines of the same documents

### Requirement: Breakpoints SHALL only take effect in code loaded for the run
A breakpoint SHALL cause a break only when it sits in code loaded into the interpreter for the current run.

A form's run loads its code and the project's standard (`.bas`) and class (`.cls`) modules into the interpreter. UserControl (`.ctl`) definitions with designer parts are registered as instance templates for placed controls, sharing the program interpreter; their declarations run per placed instance. PropertyPage (`.pag`) modules are not loaded by this path.

#### Scenario: A breakpoint in a standard or class module
- **WHEN** the developer sets a breakpoint on an executable line in a `.bas` or `.cls` module and the running form calls that code
- **THEN** execution breaks at that line under the module's name
- **AND** the stop reason is `Breakpoint`, with the line counted from the top of the module's file

#### Scenario: A breakpoint in a UserControl or PropertyPage module
- **WHEN** the developer sets a breakpoint in a `.ctl` or `.pag` module and runs the startup form
- **THEN** the breakpoint is retained and displayed
- **AND** the form's module-loading path does not load that module as a free-standing module

### Requirement: The developer SHALL be able to suspend and resume a running program
The IDE SHALL let the developer break into a running program, continue from break mode, and end the run from either state.

Break mode is entered from a breakpoint, a step, an explicit pause, or a `Stop` statement, and left by continuing, ending the run, or a step returning from the outermost event handler without another stop.

#### Scenario: Breaking into a running program
- **WHEN** the developer presses Ctrl+Break, or chooses Run ▸ Break, while the project is running
- **THEN** the program suspends at the next executed statement and enters break mode
- **AND** between events it enters break mode immediately with no current statement

#### Scenario: Ctrl+Break during a loop without DoEvents
- **GIVEN** on Windows, a program is in a loop that never calls `DoEvents`, with or without a statement in it
- **WHEN** Ctrl+Break is held down while one of HexIDE's windows is in front
- **THEN** the program pauses in the loop, once for each press
- **AND** what was typed during the loop SHALL go to the program's form before the IDE comes forward
- **AND** asking for the key SHALL NOT let any event of the program run

#### Scenario: Breaking while a handler waits for a modal form
- **WHEN** Pause is requested while a handler waits in `Show vbModal` with no other code running
- **THEN** the modal loop SHALL wake and enter break mode with reason Pause on the waiting Show line
- **AND** Locals and Call Stack SHALL use that calling procedure's frame
- **AND** Continue SHALL resume the wait without returning from Show or dismissing the modal form
- **AND** nested modal waits SHALL stop at the innermost waiting Show (a HexIDE choice, unmeasured in VB6)

The single-wait Pause and Continue behavior is measured in [#4708, rows c/d](https://github.com/hexide-io/HexIDE/issues/4708).
Stepping from that stop retains the ordinary gate rules; its VB6 behavior remains unmeasured.

#### Scenario: Breaking a DoEvents loop from the IDE
- **WHEN** a running form has focus and its event handler loops with `DoEvents`
- **THEN** the Standard and Debug toolbar Break buttons remain enabled
- **AND** invoking Break suspends execution at the next statement
- **AND** those controls disable while paused and enable again on Continue

#### Scenario: Continuing from break mode
- **WHEN** the developer presses F5 while paused
- **THEN** the program resumes, the current-statement bar clears, the inspection windows blank, and any frozen event handlers are released

#### Scenario: Continue restores the program window active at Pause
- **WHEN** a Pause stop brings the IDE forward while a running program's window is active
- **THEN** the IDE SHALL remember that window, including a modal form
- **AND** Continue through the interpreter runner SHALL first request non-activating raises of the program's other shown, non-minimised forms, least recently activated first, on Windows, macOS and X11 (#4667; X11 window managers may decline the request; Wayland and unknown backends do not raise)
- **AND** Continue through the interpreter runner SHALL activate it once if still shown
- **AND** bringing these forms back SHALL add no form Activate or Deactivate events ([measured rows c/d](https://github.com/hexide-io/HexIDE/issues/4667))
- **AND** Step Into and Step Over SHALL leave the IDE in front and retain that window for a later Continue
- **AND** ending or starting the run SHALL forget the window

#### Scenario: A program stops after its project was closed
- **WHEN** a program stops whose project isn't open any more
- **THEN** its code SHALL NOT be opened, since nothing would ask about or save what's typed there (#8983)

#### Scenario: A step returns to event idle
- **WHEN** Step Into, Step Over or Step Out runs off the outermost event handler
- **THEN** break-mode chrome clears and frozen events are released
- **AND** the step remains armed for the next event's handler declaration, before any statement executes
- **AND** events raised inside the still-running chain retain its stepping depth rules

#### Scenario: Stepping from idle break mode
- **WHEN** a program is paused between events with no current statement
- **THEN** Continue resumes with no step armed
- **AND** Step Into and Step Over resume with a step armed for the next handler's declaration
- **AND** stepping from that declaration stops at the first statement with the handler on the call stack
- **AND** Show Next Statement, Set Next Statement, Step Out, Run To Cursor and Call Stack are disabled until a statement exists

#### Scenario: Ending the run from break mode
- **WHEN** the developer chooses End while paused
- **THEN** the suspended execution is unwound and the project is reset
- **AND** no `Class_Terminate` handlers run, matching VB6's `End`

### Requirement: A run SHALL end with its project
The IDE SHALL end the run once the project it's running is unloaded, and a command that takes that project away SHALL ask first, with
the question that an edit during a run asks. VB6 greys these commands instead while a program is stopped (measured, #8483).

#### Scenario: Replacing or removing the project during a run
- **WHEN** a program is running or paused, in HexIDE's interpreter or an add-in's debugger, and the developer chooses New Project, Open Project, a
  recent project or Remove Project, or has the project's own file read again
- **THEN** the IDE SHALL ask whether to reset the project, before any question about saving
- **AND** the run SHALL end after both are answered, as the project is unloaded
- **AND** Cancel at either SHALL leave the program, the open projects and their files as they were

#### Scenario: Removing a form or module during a run
- **WHEN** the developer removes a form or module of the project that's running or paused
- **THEN** the IDE SHALL ask the same question, and OK SHALL end the run before the form or module goes

#### Scenario: Another project of the group
- **WHEN** the developer removes a project that isn't the one running, or a form or module of one
- **THEN** the IDE SHALL NOT ask about the run, and the run SHALL go on

#### Scenario: Closing HexIDE during a run
- **WHEN** the developer closes HexIDE while a program is running or paused
- **THEN** the IDE SHALL NOT ask whether to reset the project

### Requirement: A fresh run SHALL be isolated from prior execution
A walk suspended at a time-slice yield SHALL abort before executing its statement if the run ended or the debug
session changed. The runner SHALL accept static fault and `End` notifications only from interpreters tagged with
its controller and session when attached to the run.

#### Scenario: Restart while a running walk has yielded
- **WHEN** End and a fresh run's Reset happen before the old time-slice continuation resumes
- **THEN** the old walk unwinds without executing its parked statement

#### Scenario: An old or unrelated interpreter reports a fault or End
- **WHEN** a startup-form or Sub Main run is active and another run's interpreter reports a fault or `End`
- **THEN** the current run stays active and reports no error from that interpreter

### Requirement: A `Stop` statement SHALL enter break mode under the debugger
A `Stop` statement SHALL enter break mode when the debugger is attached, and SHALL terminate the program when it is not.

`Stop` is the source-level equivalent of a breakpoint. Its behaviour differs between a debugged run and a standalone one, matching VB6.

#### Scenario: `Stop` reached under the IDE debugger
- **WHEN** execution reaches a `Stop` statement while the debugger is attached
- **THEN** the program enters break mode at that line, exactly as a breakpoint would

#### Scenario: `Stop` reached in a standalone run
- **WHEN** execution reaches a `Stop` statement with no debugger attached
- **THEN** the program terminates, matching a compiled executable

### Requirement: The paused location SHALL be shown in the editor
The IDE SHALL reveal and highlight the statement at which execution is suspended.

The developer must be able to see where execution stopped without hunting for it.

#### Scenario: Breaking at a line
- **WHEN** the program enters break mode
- **THEN** the IDE opens or activates the tab for that module, scrolls the line into view, moves the caret to it, and paints a full-width amber bar across it

### Requirement: The developer SHALL be able to step through execution
The debugger SHALL support stepping into, over and out of calls, and running to the cursor, one statement at a time.

Stepping follows VB6's gestures and granularity: one statement at a time, with control over whether calls are entered.

#### Scenario: Stepping into a call
- **WHEN** the developer presses F8 while paused
- **THEN** one statement executes and the program breaks again, descending into any procedure called by that statement

#### Scenario: Starting a run with F8
- **WHEN** the developer presses F8 while the project is idle
- **THEN** the project starts and breaks at the startup procedure's declaration: Main, Form_Initialize when present, or Form_Load otherwise (#4449)

#### Scenario: Stepping over a call
- **WHEN** the developer presses Shift+F8 while paused on a line that calls a procedure
- **THEN** that procedure runs to completion and the program breaks at the next statement in the same or a shallower frame

#### Scenario: Stepping out of a procedure
- **WHEN** the developer presses Ctrl+Shift+F8 while paused
- **THEN** the rest of the current procedure runs and the program breaks in its caller after it returns

#### Scenario: Running to the cursor
- **WHEN** the developer presses Ctrl+F8 with the caret on a line
- **THEN** the program runs until that line is reached and breaks there
- **AND** a breakpoint encountered on the way still breaks first

### Requirement: Break mode SHALL freeze the whole program
While paused, the runtime SHALL prevent any new event handler from beginning execution.

VB6 suspends the entire program at a break, not just the frame that stopped. Without this, timers and control events would run while the developer inspects state.

#### Scenario: An event fires while paused
- **WHEN** a timer tick or control event would begin while the program is paused
- **THEN** that handler is held before its first statement and does not execute
- **AND** it resumes only when the developer continues

### Requirement: The Locals window SHALL show the paused frame's variables
The Locals window SHALL present the paused frame's parameters, locals and module scope as an expandable tree.

Locals is the primary inspection surface, showing what is in scope where execution stopped.

#### Scenario: Inspecting locals while paused
- **WHEN** the program is paused and the Locals window is open
- **THEN** it shows the module and procedure context, and an expandable tree of the frame's parameters and locals plus a `Me`/module root, with expression, value and type columns

#### Scenario: Expanding a structured value
- **WHEN** the developer expands an array, a user-defined type, or an object instance
- **THEN** its elements or fields are shown, guarded against cycles and bounded in depth

#### Scenario: Going on to the next stop
- **WHEN** the program goes on, by a step or by F5, and stops again in the same run
- **THEN** the rows the developer had opened SHALL be open (measured, #8475)
- **AND** End SHALL forget them

#### Scenario: A value of many lines
- **WHEN** a value in Locals, in Watches or in a data tip is long or has line breaks in it
- **THEN** it SHALL be shown on one line, cut to a length that can be read there (measured for Locals and Watches, #8478)
- **AND** the Immediate window and the automation tools SHALL give it whole

#### Scenario: A watched string
- **WHEN** a watch's value is a String
- **THEN** the Watches window SHALL show it in quotes, as Locals does (measured, #8481)

#### Scenario: Expanding a control whose property cannot be read
- **WHEN** the developer expands a control one of whose listed properties raises when read
- **THEN** that property is listed with the raised error's own description in angle brackets, and the member's declared
  type where it is measured, as a Timer's is, and otherwise no type
- **AND** the control's other properties are still listed, and the expansion does not fail

#### Scenario: Expanding a Timer
- **WHEN** the developer expands a Timer
- **THEN** it lists VB6's seven rows in VB6's order, `[_Default]`, `Enabled`, `Index`, `Interval`, `Name`, `Parent` and
  `Tag`, each with the member's declared type, and `Parent` opens to the form

#### Scenario: Expanding a control array
- **WHEN** the developer expands a control array
- **THEN** its elements are listed as `Item 1`, `Item 2` and on, in index order, numbered from 1 whatever their Index

#### Scenario: An object's Type column
- **WHEN** the paused procedure holds `Dim objO As Object` set to a Class1, and `Dim nilC As Class1` never set
- **THEN** `objO`'s Type reads `Object/Class1`, and `nilC` reads `Nothing` with type `Class1`
- **AND** an array declared `(1 To 2) As Class1` reads `Class1(1 to 2)`, and its elements follow the same rule

#### Scenario: Expanding a running form's Me
- **WHEN** the developer expands `Me` on a running form
- **THEN** its first row is `[_Default]`, reading VB6's "Wrong number of arguments" error with type `Object`
- **AND** its properties, controls and own variables follow as one list sorted by name, case ignored, and an `Item`
  row per control ends it, in the order the form's file holds them

### Requirement: The Immediate window SHALL evaluate expressions against the paused frame
The Immediate window SHALL evaluate expressions and execute assignments against the paused frame, and SHALL reject calls to user procedures.

The Immediate window is VB6's primary interactive debugging surface. It is a single editable buffer that also receives `Debug.Print` output.

#### Scenario: Evaluating an expression
- **WHEN** the developer types `?expr`, `Print expr`, or a bare expression and presses Enter while paused
- **THEN** the expression is evaluated against the paused frame and the result is printed on the next line

#### Scenario: Assigning to a variable
- **WHEN** the developer types an assignment or a `Set` statement and presses Enter while paused
- **THEN** it is executed and the paused program's state is changed
- **AND** Locals and Watches show the new values without a step

#### Scenario: Opening the window after a run
- **WHEN** the Immediate window is opened after a program has printed to it
- **THEN** its caret is after the output, in view, so what's typed doesn't land in the output

#### Scenario: Calling a user procedure
- **WHEN** the entered expression calls a user-defined `Sub` or `Function`
- **THEN** it is rejected, because running user code on the suspended execution path is not supported

#### Scenario: Typing while not paused
- **WHEN** the developer presses Enter in the Immediate window while the program is not in break mode
- **THEN** a message explains that evaluation is only available in break mode

### Requirement: Editing code during a run SHALL offer VB6's reset prompt
The IDE SHALL prompt to reset the project when code is edited during a run, except for an edit within
the editable lines of the document stopped at a deferred compile halt. To keep the run, an edit SHALL
stay between the start of the first editable line and the end of the last. It SHALL keep the same
line count if a later procedure, accessor or Declare would move. A paste at a stop with a fixed line
count SHALL still prompt.

#### Scenario: Editing while the project is running or paused
- **WHEN** the developer edits code while the project is running or in break mode, outside the deferred-halt exception
- **THEN** a localized prompt asks "This action will reset your project, proceed anyway?" with OK and Cancel
- **AND** choosing OK ends the run and keeps the edit, while choosing Cancel reverts the edit and lets the program continue

Procedures that are already executing keep their existing code. The reset prompt gives the developer
a way to apply other edits by restarting the project.

#### Scenario: Typing on while the prompt opens
- **WHEN** the edit that opens the prompt is followed by more keys, a Space, Enter or Escape among them
- **THEN** none of them answers it, and a key answers it once a second has passed without one, when pressed anew
- **AND** a key that does nothing in the prompt, such as a letter, starts that second anew
- **AND** the mouse answers it at once

#### Scenario: Completion in a code window that opens the reset prompt
- **WHEN** an edit in either pane opens the reset prompt
- **THEN** both panes close completion lists and snippet choice pickers and discard pending completion replies
- **AND** Cancel ends a completion snippet being filled in, in either pane, before it restores the code, so the
  snippet's linked fields can't rewrite it; after OK the snippet can still be filled in (#7678)
- **AND** neither pane opens or applies a completion while the prompt is open
- **AND** an automatic single-match Complete Word edit SHALL use the same reset-prompt rules as a list commit, including after a delayed server reply (#7777)
- **AND** if any edit in a completion requires a reset, the prompt SHALL open before any part of the completion changes the code, caret, selection or undo history. Only OK applies the completion and activates its snippet placeholders.
- **AND** the same prompt decision SHALL cover the line break and indentation from Enter or the space from Space when that key accepts the completion.
- **AND** the decision SHALL include edits to active snippet mirrors and language-server linked ranges, and an approved completion SHALL change all of them or none.
- **AND** the editor SHALL recheck write protection before applying an approved completion. Where an edit would ask to reset, a refused completion SHALL also consume its accepting key. With nothing running, the key SHALL do in the text what it does without a completion.

#### Scenario: Edit the body at a deferred compile halt
- **GIVEN** a deferred compile halt with editable lines for the procedure body
- **WHEN** the developer types within those lines and respects the line-count limit
- **THEN** the edit lands without a reset prompt and the current document text reaches the runtime on Continue
- **AND** editing the declaration, the closing statement or any other document still prompts

### Requirement: The reset prompt disables other desktop windows
While the prompt waits, the IDE SHALL disable every other desktop window and restore each window's previous
enabled state when the prompt finishes.

#### Scenario: The window the reset prompt is shown over
- **WHEN** the reset prompt is asked while the code window's own window is visible and not minimized
- **THEN** the prompt is modal over that window, which it disables until answered
- **AND** when that window is minimized, the prompt is modal over the top window instead, which may be the running form
- **AND** all other desktop windows, including the IDE and running forms, are disabled until the prompt finishes
- **AND** a window that was already disabled remains disabled afterwards
- **AND** ownership still differs from VB6, as recorded in D2 in `docs/debugger-vb6-divergences.md`

### Requirement: The debugger SHALL expose the VB6 default keyboard gestures
The default keymap SHALL bind the VB6 debugging gestures without requiring an opt-in keymap pack.

The debug keymap is the deepest layer of VB6 muscle memory and is bound by default.

#### Scenario: Using the VB6 debug keys
- **WHEN** the developer uses the default keymap
- **THEN** F5 starts or continues, Shift+F5 restarts, Ctrl+Break breaks, F8 steps into, Shift+F8 steps over, Ctrl+Shift+F8 steps out, Ctrl+F8 runs to cursor, F9 toggles a breakpoint, Ctrl+Shift+F9 clears all breakpoints, Ctrl+F9 sets the next statement, Shift+F9 opens Quick Watch, Ctrl+W edits a watch, Ctrl+G opens the Immediate window, and Ctrl+L opens the Call Stack

### Requirement: Debug command enablement follows the handler guards
The shared routed Debug commands SHALL follow their handler guards: Toggle Breakpoint and Run To Cursor require a code window; Edit Watch requires a selected watch. Without an active external debugger, Set Next Statement SHALL require a code window and a current interpreter stop, and Show Next Statement SHALL require a current stop. Both commands SHALL retain their existing enablement during an active external debugger session.

#### Scenario: Changing the active document
- **WHEN** the active document changes between a code window and another document or no document
- **THEN** Toggle Breakpoint, Run To Cursor and Set Next Statement refresh their enablement

#### Scenario: Setting the next statement in design mode
- **WHEN** a code window is active without a paused interpreter or an active external debugger
- **THEN** Set Next Statement is disabled

#### Scenario: Entering or leaving a debugger stop
- **WHEN** the debug controller raises Stopped or Continued (including reset)
- **THEN** Set Next Statement and Show Next Statement refresh their enablement from the current stop

#### Scenario: Changing watch selection without changing focus
- **WHEN** a watch row is selected or selection is cleared, including when the rows are rebuilt
- **THEN** Edit Watch refreshes its enablement without requiring a focus change

#### Scenario: The Watches window's menu
- **WHEN** the developer right-clicks in the Watches window
- **THEN** Add Watch SHALL be offered, and Edit Watch and Delete Watch SHALL be greyed with no watch selected (measured, #8486)

#### Scenario: Editing a watch
- **WHEN** the developer edits a watch
- **THEN** the dialog SHALL also offer Delete, which removes the watch (measured, #8486)
- **AND** the edited watch SHALL stay selected in the Watches window after OK

### Requirement: Set Next Statement is scoped to the running project
The interpreter's Set Next Statement menu handler SHALL refuse a document outside the running project,
or a request with no running project, before passing its module name to the debug controller. Refusal
SHALL display the localized Set Next Statement refusal message.

#### Scenario: Another project's same-named module
- **WHEN** the interpreter is paused and the active code window belongs to another project with the same module name
- **THEN** Set Next Statement refuses the move and leaves the execution point unchanged

### Requirement: The debugger SHALL be drivable by automation
The debugger SHALL expose an automation surface mirroring the IDE debug commands.

A stepping session cannot be verified by screenshot, so the automation surface is how the debugger is tested as well as scripted. It mirrors the IDE commands rather than offering a separate model.

#### Scenario: Driving a debug session without the UI
- **WHEN** an automation client is connected
- **THEN** it can set and clear breakpoints, break, continue, step into, over and out, run to cursor, set the next statement, read the debug state, read locals, read the call stack, add and read watches, and evaluate an expression

#### Scenario: Reading state that requires a paused program
- **WHEN** locals, the call stack, or an evaluation are requested while the program is not paused
- **THEN** the request returns no result rather than an error

### Requirement: The developer SHALL be able to move the execution point within the paused procedure
The debugger SHALL let the developer move the execution point to another top-level statement of the paused procedure, and SHALL refuse targets it cannot address.

Setting the next statement lets a developer re-run or skip code without restarting. The tree-walking interpreter can address top-level statements of the paused procedure; targets inside nested blocks are refused rather than silently mishandled.

#### Scenario: Moving to another top-level statement
- **WHEN** the developer places the caret on a top-level statement of the paused procedure and presses Ctrl+F9
- **THEN** the execution point moves to that line without running the statements in between, and the amber bar follows

#### Scenario: Targeting a statement inside a nested block
- **WHEN** the target line is inside an `If`, `For`, `Do` or `Select` block, or the program is paused inside one
- **THEN** the move is refused with an explanation of the limit

### Requirement: The developer SHALL be able to watch expressions
The debugger SHALL evaluate watched expressions at each break, and SHALL support watches that themselves cause a break.

Watches persist an expression across breaks, so the developer does not re-type it, and can turn a value change into a breakpoint.

#### Scenario: Adding a watch
- **WHEN** the developer chooses Debug ▸ Add Watch and presses OK
- **THEN** the watch SHALL be added, the Watches window SHALL open if it was closed, and the new watch SHALL be the selected row
  (measured, #8481)

#### Scenario: Quick Watch
- **WHEN** the developer presses Shift+F9, or chooses Debug ▸ Quick Watch
- **THEN** a Quick Watch box SHALL show the expression, its context and its value now, or `<Out of context>` when no program is
  paused (measured, #8481)
- **AND** the expression SHALL be the selection, or with none the name the caret is in or beside, with what it's a member of
- **AND** Add SHALL be the box's default button, and SHALL add the watch as Add Watch's OK does
- **AND** with no expression, or with text that isn't one, a message SHALL say so and no box SHALL open

#### Scenario: Choosing a watch context
- **WHEN** the developer adds or edits an interpreter watch
- **THEN** the dialog SHALL offer the project's code modules in project order and the selected module's collected procedures, preceded by `(All Procedures)`
- **AND** changing Module SHALL refill Procedure
- **AND** OK SHALL store `Module` for `(All Procedures)` or `Module.Procedure` for a chosen procedure, displayed verbatim in the Watches Context column
- **AND** Edit Watch SHALL initially select and retain its stored choice, including a stored procedure the collected list does not name

#### Scenario: Procedure lists without server symbols
- **WHEN** Add Watch collects the project's procedure choices
- **THEN** an open code window SHALL supply its outline symbols, or its current text if the outline is empty
- **AND** an unopened module SHALL supply declarations from its loaded code without a server request
- **AND** each Property accessor SHALL be an entry of its own, written `Name(Get)`, `Name(Let)` or `Name(Set)` as VB6 writes it, and the list SHALL be sorted rather than in source order (measured, #4401)
- **AND** a watch stored as `Module.Name(Get)` SHALL evaluate only while that accessor runs, reading `<Out of context>` while another accessor of the same property runs (measured, #4401)
- **AND** the shared VB-family collector SHALL collect Sub, Function, Property Get/Let/Set, Enum and Type headers without binding names or selecting conditional-compilation branches

#### Scenario: A watch scoped to another module
- **WHEN** the program is paused in one module and a watch is scoped to another
- **THEN** a watch scoped to a procedure SHALL read that procedure's frame below the paused one, in whichever module it is, and SHALL read `<Out of context>` with no such frame (measured one frame down across modules, #4481)
- **AND** a watch scoped to a class or form SHALL read the instance whose procedure is on the call stack below the paused one, and SHALL read `<Out of context>` with none there (measured for a class, #4481)
- **AND** a watch scoped to a standard module SHALL evaluate at that module's scope wherever the program is paused, the module on the call stack or not (measured, #4481)
- **AND** it SHALL never evaluate in the paused frame instead, where a name of the same spelling could give another variable's value

#### Scenario: A watch on (All Modules)
- **WHEN** the developer opens Add Watch
- **THEN** the Module list SHALL start with `(All Modules)`, which offers `(All Procedures)` alone, and SHALL default to it when no code window is active and no program is paused (measured, #4452)
- **AND** a watch added there SHALL show a blank Context column
- **AND** while paused it SHALL evaluate against the project's Public module-level names only, so a module's Private variable, a class's Private variable or a procedure's local SHALL read `<Expression not defined in context>`, even where the program is paused in its scope (measured, #4452)
- **AND** that text SHALL come from a name missing as the expression is evaluated, never from checking its names up front
- **AND** outside break mode it SHALL read `<Out of context>`, as every watch does, where VB6 evaluates it (divergence D34)

#### Scenario: Adding a watch from declarations
- **WHEN** the active code window's caret is in the module's declarations
- **THEN** Add Watch SHALL default to that module and `(All Procedures)` ([measured context](../../../docs/vb6-fidelity-oracle/a-watch-and-its-context.md), #4354)
- **AND** with no active code window, a paused program SHALL give the paused frame's `Module.Procedure` whole, which is unmeasured and retains the earlier choice
- **AND** otherwise the unmeasured fallback SHALL choose the active module, then the project's first code module, with `(All Procedures)`
- **AND** existing bare `(All Procedures)` watch contexts SHALL retain their existing behaviour
- **AND** an external session's watch dialog SHALL stay expression-only, showing the selected frame's context as fixed text

#### Scenario: Adding a watch from inside a procedure
- **WHEN** the active code window's caret is in a procedure, from its header to its End line
- **THEN** Add Watch and Quick Watch SHALL default to that module and procedure, whether nothing runs or the program is paused in another ([measured](../../../docs/vb6-fidelity-oracle/a-watch-and-its-context.md#where-add-watch-and-quick-watch-start-by-the-caret-2026-12-24-8397-ide-sp6), #8397)
- **AND** in a property they SHALL default to the accessor with the caret, such as `X(Get)`
- **AND** Edit Watch SHALL keep the watch's own context

#### Scenario: Reading a value in the Watches window
- **WHEN** the Watches window shows a watch
- **THEN** Expression and Value SHALL share the width that Type and Context leave, so that a sentence such as `<Expression not defined in context>` can be read (#8397)

#### Scenario: Localizing a watch context
- **WHEN** the IDE language changes
- **THEN** the all-procedures context label SHALL refresh in existing Watches rows and the Add/Edit Watch dialog
- **AND** named module/procedure contexts SHALL remain unchanged

#### Scenario: The Watches window's row order
- **WHEN** interpreter watch rows are rebuilt after adding, editing or deleting a watch
- **THEN** the window SHALL sort by displayed Context, then Expression, both ordinal, with a blank Context first
- **AND** equal Context and Expression SHALL retain added order, without reordering the watch store
- **AND** `get_watches` SHALL return interpreter watches in that same order while retaining their stored context fields
- **AND** external debugger watches SHALL retain their existing order
- **AND** the measured rows SHALL be `m`, `v`, `g` for contexts `Class1`, `Class1.X(Let)`, `Module1`, and `1 + 1`, `Loc`, `g`, `p`, `zq` within a blank Context ([measurement](../../../docs/vb6-fidelity-oracle/a-watch-and-its-context.md), #4543)
- **NOTE** Equal-row stability is HexIDE's retained behaviour; VB6 ties, Contexts differing only in case, and immediate re-sorting on add remain unmeasured.

#### Scenario: Watching a value across breaks
- **WHEN** an expression watch exists and the program breaks
- **THEN** its current value is displayed, expandable in the same way as Locals

#### Scenario: Evaluating a stored watch context while paused
- **WHEN** an expression watch names the paused module or one of its procedures
- **THEN** a module-scoped watch SHALL exclude procedure locals
- **AND** a procedure-scoped watch SHALL read that procedure's frame anywhere on the call stack
- **AND** an undefined module-scoped name SHALL display `<Expression not defined in context>` with type `Empty`
- **AND** a procedure that has returned SHALL display `<Out of context>` with type `Empty`

#### Scenario: Inactive watch types
- **WHEN** an interpreter watch is displayed at design time or after End
- **THEN** its Type column SHALL show `Empty`

#### Scenario: Selecting an expanded watch child
- **WHEN** the developer selects a child of an expanded watch after selecting another watch
- **THEN** Edit Watch and Delete SHALL do nothing, including the context menu and Delete key
- **AND** rebuilding the watch rows SHALL clear selection

#### Scenario: Breaking when a watch condition is met
- **WHEN** a watch is configured to break when its expression becomes true, or when its value changes
- **THEN** the program breaks at the statement where that occurs

### Requirement: The Call Stack window SHALL show the chain of active procedures
The Call Stack window SHALL list the active procedure activations, anchored at the paused frame.

The call stack answers "how did execution get here", which Locals alone cannot.

#### Scenario: Viewing the call stack while paused
- **WHEN** the developer presses Ctrl+L while paused
- **THEN** the Call Stack window lists the active procedure activations, deepest first, each with its name and current line

#### Scenario: Showing a caller
- **WHEN** the developer selects or double-clicks a caller in the built-in Call Stack window
- **THEN** the code window opens that module at the calling statement with a green call-site triangle
- **AND** the current execution statement stays unchanged
- **AND** the call-site marker clears on continuing or the next break

#### Scenario: A concurrent event frozen above the paused frame
- **WHEN** an event handler was frozen by break mode after the paused frame began
- **THEN** it is excluded from the call stack, which is anchored at the paused frame

### Requirement: Hovering an identifier while paused SHALL show its value
The editor SHALL show the live value of an identifier hovered while the program is paused.

Data tips let a developer read state without opening a window or typing an expression.

#### Scenario: Hovering a variable in break mode
- **WHEN** the developer hovers an identifier in a code window while the program is paused
- **THEN** a tip shows the identifier and its live value, taking precedence over the ordinary quick-info tooltip

#### Scenario: Hovering something that is not an expression
- **WHEN** the hovered word does not resolve to an evaluable expression
- **THEN** no data tip is shown

#### Scenario: Going on with a value tip open
- **GIVEN** a tip shows a variable's value
- **WHEN** the developer steps, continues or ends the program, or runs a line in the Immediate window, without moving the mouse
- **THEN** the tip closes by the next stop at the latest, so it never shows an earlier value there
- **AND** the next move of the mouse over the variable shows its value of that moment

### Requirement: The debugger's line numbers SHALL be the code window's
Each document a run loads SHALL be given to the interpreter as its whole text, as the code window holds it,
header included, so that the line a statement starts on in the interpreter is the line it is shown on in the
code window, with no conversion anywhere between them.

#### Scenario: Stopping on a breakpoint in a form
- **WHEN** a run reaches a breakpoint in a form's code
- **THEN** the current-statement bar is on the line the breakpoint was set on, counted from the top of the file

Which documents a run loads is a separate question, governed by its own requirement and unchanged here.

Breakpoints, the current-statement bar, Run To Cursor, Set Next Statement and the Call Stack all exchange line
numbers with the interpreter. Giving it only the code after the header would mean correcting by the header's
length at every one of those, and a single place that forgot would stop on, or show, the wrong line.

### Requirement: A run-time error nothing handles SHALL halt the program at the statement that raised it
Under every setting, a run-time error that no active error handler traps SHALL
stop the program at the statement that raised it, before any procedure unwinds. The developer SHALL be offered End and Debug, and nothing else in the program
SHALL run until they choose. Debug SHALL enter break mode at that statement with its procedure still active, and
continuing SHALL run that statement again, all of it. End SHALL end the program as the End command does.

#### Scenario: An event procedure divides by zero
- **WHEN** an event procedure with no error handler raises a run-time error under the debugger
- **THEN** the program stops at that statement, and the run-time error dialog offers End and Debug
- **AND** no timer tick or other event runs until the developer chooses

#### Scenario: Debug, then continue
- **WHEN** the developer chooses Debug
- **THEN** the program enters break mode at the statement that raised the error, with that procedure's variables readable
- **AND** continuing runs the statement again, and the dialog returns if it fails again

#### Scenario: A condition that raised
- **WHEN** the error was raised by the condition of an `ElseIf` or of a `Loop Until` or `Loop While`
- **THEN** continuing asks that condition again, without the conditions before it and without another pass through the loop

#### Scenario: A single-test Case expression that raised
- **WHEN** a single-test `Case` expression raises an unhandled run-time error and the developer chooses Debug
- **THEN** the debugger SHALL stop on that `Case` line
- **AND** continuing SHALL evaluate that test again with the retained selector value, without repeating the selector
  or earlier Case tests, as [measured in VB6's IDE](../../../docs/vb6-fidelity-oracle/what-f5-runs-again-after-debug.md) (#1079)
- **AND** faults in the selector or a comma-separated Case list retain their existing whole-statement retry, pending measurement

#### Scenario: End
- **WHEN** the developer chooses End
- **THEN** the program ends with no `QueryUnload`, `Unload` or `Terminate` event, as the End command ends it

VB6's IDE halts this way, and leaving the procedure abandoned while the program carried on let timers and clicks run
on whatever state it had left half-updated. Measured on vb6.exe: the dialog, what runs behind it, the break's location,
the retry, and the event boundary (`docs/vb6-fidelity-oracle/an-unhandled-run-time-error.md`, "An unhandled run-time error").
The default follows the measured direct class-caller shapes
(`docs/vb6-fidelity-oracle/the-error-trapping-option.md`, hexide-io/HexIDE#5303); unmeasured shapes retain their handlers.

### Requirement: Run-time error handler search stops at the program entry
The error is handled if the procedure that raised it, or any procedure below it, would trap it. The search SHALL stop
at the procedure where the program was entered: an event procedure, a procedure called to handle a `RaiseEvent`, or
`Sub Main`. A handler in the code that raised an event SHALL NOT see that event's error.

#### Scenario: A handler in the code that raised the event
- **WHEN** code with an active error handler raises an event, by setting a property or with `RaiseEvent`, and the
  event's procedure raises an error it does not handle
- **THEN** the program halts in the event's procedure, and the handler in the raising code does not run

### Requirement: Error Trapping settings and errors raised by classes
The halt SHALL follow the Error Trapping setting in Tools > Options > Environment > General. Its default SHALL be
Break in Class Module. A class's error that its caller traps SHALL go to the caller under Break on Unhandled Errors,
and in a made program. Under the default, a class with no handler of its own SHALL halt when its direct
standard-module or form caller has an active handler.

#### Scenario: Break on All Errors with a standard-module handler
- **WHEN** Error Trapping is Break on All Errors and a standard-module handler would trap an error
- **THEN** the program halts at the faulting statement, including when it is in a directly called class
- **AND** Debug followed by Continue retries that statement instead of running the handler
- **AND** a class's or form's own handler retains its existing behaviour, pending measurement

Measured G1, G2 and G3: `docs/vb6-fidelity-oracle/the-error-trapping-option.md` (#1070).

#### Scenario: Break in Class Module with a trapping direct caller
- **WHEN** Error Trapping is Break in Class Module and a class without a handler raises an error
- **AND** its direct caller is a standard module or form with an active handler
- **THEN** the program halts at the class's faulting statement
- **AND** Debug followed by Continue retries that statement, without running the caller's handler

Measured G3: `docs/vb6-fidelity-oracle/the-error-trapping-option.md`, and c1:
`docs/vb6-fidelity-oracle/an-unhandled-run-time-error.md` (#1070). Unmeasured shapes retain their existing
handler behaviour: a form or standard module raising, a class caller, a longer call chain, and a class's own handler.

#### Scenario: A caller's handler
- **WHEN** a procedure with no handler of its own, in a standard module or a class, raises an error, and a caller with an
  active handler called it from the same event
- **THEN** the caller's handler runs and the program does not halt under Break on Unhandled Errors, and for the
  shapes Break in Class Module does not cover when that setting is selected

### Requirement: Run state in the IDE chrome
The IDE SHALL show localized design, run and break title tags, with break selected while the interpreter debugger is paused. The no-project title SHALL be localized. Title and OS window title SHALL refresh on debugger stop, continue and language changes. The running status message SHALL be cleared while paused and restored on continuing a running program.

#### Scenario: Pausing and continuing
- **WHEN** a running program pauses at a breakpoint, a Stop statement, a step or a requested break
- **THEN** the title shows the break tag and the running status message is cleared
- **WHEN** execution continues
- **THEN** the title shows the run tag and the running status message returns

### Requirement: Declaration lines are not step positions

The debugger SHALL skip `Dim`, `Static` and `Const` when stepping or checking break-type watches,
including inside nested blocks. `ReDim` SHALL remain a statement position. Existing declaration breakpoints
and Run To Cursor targets SHALL still pause (#4326).
F8 is measured in [the oracle](../../../docs/vb6-fidelity-oracle/where-step-into-stops-around-dim-static-const-and-redim.md).

#### Scenario: Step past declarations
- **WHEN** Step Into resumes before a `Dim`, `Static` or `Const` line
- **THEN** it pauses at the next statement or the procedure's natural End line
- **AND** the declarations still execute

#### Scenario: Declaration and assignment on one line
- **WHEN** stepping reaches `Dim a As Integer: a = 5`
- **THEN** it pauses once on that line, before the assignment

### Requirement: The lines that close a block or divide it are stop positions

A step, a breakpoint and Run To Cursor SHALL stop on `Next`, `Loop`, `Loop While` and `Loop Until`, `Wend`, `ElseIf`, `Else`, `Case`,
`End If`, `End Select` and `End With` each time a run comes to that line, as the VB6 IDE does (#8254). The stops are measured in
[the oracle](../../../docs/vb6-fidelity-oracle/a-breakpoint-on-a-procedures-end-line-or-its-header.md).

#### Scenario: Step round a loop
- **WHEN** stepping goes round a `For`, a `For Each`, or a `Do` that asks at its `Loop`
- **THEN** it stops on the closing line, and then on the first line of the body, and not on the loop's first line again
- **AND** a `Do While`, a `Do Until` or a `While` is stopped on again after its `Loop` or `Wend`, since it asks again there

#### Scenario: Step through a branch
- **WHEN** the branch that ran has ended, or none was taken
- **THEN** the next stop is `End If` or `End Select`, with no stop on the branches after it
- **AND** each `ElseIf` and `Case` that is tried is a stop, and so is the `Else` that runs

#### Scenario: Leave a block early
- **WHEN** an `Exit For`, an `Exit Do`, an `Exit Sub` or a `GoTo` leaves a block
- **THEN** its closing line isn't a stop

#### Scenario: Several statements on one line
- **WHEN** stepping reaches `If a = 1 Then b = 3: a = 2`
- **THEN** the test and each statement after `Then` is a stop of its own
- **AND** a loop written on one line doesn't stop on its `Loop` or `Wend`

#### Scenario: Break into a loop with nothing in it
- **WHEN** Ctrl+Break stops a `Do` and `Loop` with nothing between them
- **THEN** the current statement shown is the `Loop`

### Requirement: Procedure boundary stop positions

The interpreter debugger SHALL stop on the declaration line of a Sub, a Function or a Property before executing its body, and on
its natural End line after the last statement and before returning, in a module, a class or a form, for a breakpoint and for Step
Into (#2172, #8254). A step from the last statement of a called procedure SHALL stop on its End line; the following step
SHALL reach the caller's next line. These positions retain the callee's frame until return.

#### Scenario: Break on a procedure's natural End line
- **WHEN** a procedure finishes its last statement with a breakpoint on its End line
- **THEN** execution pauses on that line before the caller continues
- **AND** the call stack still contains the callee

#### Scenario: Step from a Function's last statement
- **WHEN** Step Over runs the Function's last statement
- **THEN** execution pauses on End Function
- **AND** the next Step Over pauses on the caller's next line

### Requirement: Event handler boundary stepping

Event handlers SHALL also stop on their End Sub when stepping (#4619, measured in
[the idle-break oracle](../../../docs/vb6-fidelity-oracle/break-on-an-idle-program-and-a-step-off-an-event-handler.md)).

#### Scenario: Step off an event handler
- **WHEN** Step Over runs Form_Click's last statement
- **THEN** execution pauses on End Sub
- **AND** the next Step Over runs off the handler, retaining a step for the next event's declaration
- **WHEN** Step Into runs Timer1_Timer's last statement
- **THEN** execution pauses on End Sub
- **AND** the next Step Into pauses on the declaration at the next tick

#### Scenario: Step Out across event idle
- **WHEN** Step Out runs from an outermost event handler, including one entered at Stop
- **THEN** the next event SHALL pause at its declaration
- **AND** Step Out again from that declaration SHALL run the handler and carry again
- **AND** Continue SHALL clear the carried step

### Requirement: Startup procedure boundary stepping

Startup procedures SHALL also stop on their End lines when stepping, as measured in
[#4449](https://github.com/hexide-io/HexIDE/issues/4449) (VB6 SP6, 2026-11-18, oracle PR #4651).

#### Scenario: Step through form startup
- **WHEN** Step Into from design mode starts a form with Form_Initialize
- **THEN** execution pauses on Initialize's declaration
- **AND** Step Over advances through its statement, its End Sub, Load's declaration and Load's first statement
- **WHEN** the form has no Form_Initialize
- **THEN** the initial step pauses on Load's declaration (#4449, oracle PR #4683)

#### Scenario: Step Over off startup Load's end
- **WHEN** Step Over resumes from a startup form's Form_Load End Sub, with or without Form_Initialize
- **THEN** Form_Resize runs without a step stop, after Load and before Activate
- **AND** execution pauses on Form_Activate's declaration, before its first statement
- **AND** subsequent Step Over commands pause on Activate's statement and End Sub, then resume running
- **AND** this startup-show rule does not change stepping through later window resizes
- **AND** Step Into off Load's End Sub retains its existing, unmeasured positions

#### Scenario: Step through startup Main
- **WHEN** Step Into or Step Over starts a project at Sub Main from design mode
- **THEN** execution pauses on Main's declaration
- **WHEN** Step Into executes Form1.Show in Main
- **THEN** execution pauses on Form_Load's declaration before any statement runs
- **WHEN** Step Over executes Form1.Show instead
- **THEN** Load runs without a step stop
- **WHEN** Step Over executes Main's last statement
- **THEN** execution pauses on Main's End Sub

#### Scenario: Carry past startup Main
- **WHEN** Step Into runs past Main's End Sub, or Step Out runs from inside Main
- **THEN** the step SHALL carry to the next event's declaration before any statement runs
- **WHEN** Step Over runs past Main's End Sub
- **THEN** the program SHALL run freely without carrying the step

### Requirement: A made program surfaces fatal errors
The standalone host SHALL apply the same event boundary when deciding whether a run-time error is unhandled. It SHALL
show a warning box titled with the program's name, containing the run-time error number and description, with OK only.
Nothing in the program, including Timers, SHALL run behind it. Dismissal SHALL exit the process without QueryUnload,
Unload or Terminate.

#### Scenario: A sink fails in a made program
- **WHEN** a RaiseEvent sink leaves a run-time error unhandled
- **THEN** the warning box appears before any handler in the raiser can catch it
- **AND** dismissal exits the program without running that handler or unload and terminate events

#### Scenario: Startup or event failure
- **WHEN** Sub Main or an event procedure leaves a run-time error unhandled
- **THEN** the host shows the fatal warning and holds execution until dismissal

### Requirement: A made program reports compile errors and engine faults
Compile errors and faults SHALL also be reported; an unimplemented construct SHALL be identified
as such and an engine fault SHALL report Internal error (51).

#### Scenario: An engine fault in a made program
- **WHEN** an engine fault occurs
- **THEN** the standalone host reports Internal error (51)

### Requirement: A compile error met during an IDE run halts at the executing statement
With the IDE's compile-error halt host set, a `VBCompileErrorException` met in a program activation SHALL
halt through the existing run-time error dialog, regardless of On Error handlers. Debug SHALL suspend at
that statement with reason RuntimeError; Continue SHALL retry it, meeting the error again. End SHALL end
the run.

#### Scenario: Continue from a compile-error break
- **GIVEN** a click handler prints "before", calls a missing Sub, then prints "after"
- **WHEN** the IDE runs it and the developer chooses Debug at the halt
- **THEN** it breaks at the missing call, with only "before" printed
- **WHEN** the developer continues
- **THEN** the same error halts again and "after" never prints

This is #833's execution-time translation of VB6's Compile On Demand behaviour, measured in
`docs/vb6-fidelity-oracle/a-compile-error-met-while-a-program-runs.md`: VB6 compiles at procedure entry and
breaks at its declaration; the walk reaches the offending statement after earlier statements have run.

### Requirement: Compile errors outside the IDE run-time halt path
Without that host the existing reporting route SHALL remain, including standalone runs. A made program SHALL parse each
module whole and SHALL refuse to start on any syntax error, as `/make` does. In an IDE run, a syntax error outside any
procedure, or one that the procedure's own text doesn't reproduce, SHALL remain a failed start.

#### Scenario: A syntax error before a run starts
- **WHEN** the IDE finds a syntax error outside any procedure before a run starts
- **THEN** the run fails to start

#### Scenario: A made program with a procedure that doesn't parse
- **GIVEN** a project whose form has an event Sub with an `End If` with no block `If`
- **WHEN** it runs as a made program
- **THEN** it refuses to start, and none of its code runs

### Requirement: A procedure that doesn't parse SHALL wait for its first call in an IDE run
In an IDE run started as F5 starts one, when a module's parse fails inside one procedure's body, and that procedure's
own text fails to parse alone, the IDE SHALL run the program with the rest of the module. It SHALL raise that compile
error when the procedure is first called, before any of the procedure's own statements run. A made program SHALL NOT
do this, and neither SHALL a run started with Start With Full Compile (#7311).

#### Scenario: A block error in an event Sub
- **GIVEN** a form whose `Form_Load` logs "load" and calls a Sub in the same form that logs "goodform"
- **AND** whose Timer handler disables the Timer, logs "tick", then has an `End If` with no block `If`
- **WHEN** the IDE runs it
- **THEN** "load" and "goodform" are logged
- **AND** when the Timer fires, "End If without block If" halts the run, and "tick" is never logged

#### Scenario: A sibling in a standard module
- **GIVEN** a standard module holding a Sub that compiles and a Sub with an `End If` with no block `If`
- **WHEN** the IDE runs a program that calls the first, then the second
- **THEN** the first runs, and the compile error comes at the call to the second

#### Scenario: The fault lies in another procedure
- **GIVEN** a module whose parse fails inside one procedure because of an unclosed block in the procedure before it
- **WHEN** the IDE runs it
- **THEN** the run fails to start, as before, and no procedure raises a deferred compile error

#### Scenario: Start With Full Compile
- **GIVEN** a project with an `End If` with no block `If` in a procedure of the startup form, of a standard module, of a
  form nothing shows, or of a class nothing creates
- **WHEN** Start With Full Compile starts it
- **THEN** the start fails with "End If without block If", naming that module, and nothing is logged

#### Scenario: A missing Sub at Start With Full Compile
- **GIVEN** a Timer handler that calls a Sub that doesn't exist
- **WHEN** Start With Full Compile starts the project
- **THEN** the program runs, and the call fails when it's reached, because telling it before running needs binding

### Requirement: A deferred compile error SHALL halt at its procedure's declaration
The halt for a deferred compile error SHALL break on the procedure's declaration line, and SHALL give the error's own
line. The caller's arguments SHALL have been evaluated once before it. On Continue or step, the runtime SHALL
run a confined fix using those arguments, halt again with the new error if that fix still fails to compile,
or repeat the previous error if the text did not change or the edit is refused. Set Next Statement SHALL refuse there.

#### Scenario: An argument with a side effect
- **GIVEN** a call `BadArg Side("x")`, where `Side` logs "arg x" and `BadArg` has an `End If` with no block `If`
- **WHEN** the IDE runs the call
- **THEN** "arg x" is logged once, and the run halts with the break on `BadArg`'s declaration line
- **WHEN** the developer continues without editing
- **THEN** the same error halts again, and "arg x" is still logged once

#### Scenario: Fix the deferred procedure before continuing
- **GIVEN** a deferred compile halt for the call to `BadArg`
- **WHEN** the developer removes the stray `End If` inside the body and continues
- **THEN** the fixed procedure starts at its first statement, the caller continues, and "arg x" remains logged once

#### Scenario: The runtime refuses a body edit at Continue
- **GIVEN** a deferred compile halt with editable lines
- **WHEN** a change within those lines also changes which code is active outside the body, or changes a member's attribute lines
- **THEN** Continue halts again at the declaration with the same error

### Requirement: A deferred compile error on the start path SHALL halt a started run
When a procedure deferred for a parse failure is first called on the start path, such as `Form_Load` or `Sub Main`,
the run SHALL have started, and the error SHALL halt it as at any other first call, rather than failing the start.

#### Scenario: A broken Form_Load
- **GIVEN** a startup form whose `Form_Load` has an `End If` with no block `If`
- **WHEN** the IDE runs it
- **THEN** the IDE is running, the compile error halts the run before the form is shown, and the developer can end it
