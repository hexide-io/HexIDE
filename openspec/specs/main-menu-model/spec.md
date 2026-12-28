# Main menu model

## Purpose

Describe the host-owned main-menu declaration introduced by #3510. The IDE renders its main menu from this
embedded data. Profiles cannot author or expose new placements
through this component yet.

## Requirements

### Requirement: The declaration models the existing menu

The host SHALL embed the whole main menu as an ordered recursive declaration of submenus, separators,
command references, named dynamic providers, boolean toggles and disabled placeholders. Each item SHALL
have a unique stable placement id. Every labelled item SHALL carry an existing localization key;
separators have no label. A host-bound dynamic caption SHALL retain its named label binding and fallback
localization key.

#### Scenario: Disabled unfinished entries

View → Property Pages is a placeholder with no action, state, provider or children.

#### Scenario: Split the active code window

Window → Split references the registered split command, handled by the active code editor (#70).

#### Scenario: Return to Last Position

View → Last Position references the application-wide Last Position command (#69). It is disabled until
there is a history entry. Ctrl+Shift+F2 (Cmd+Shift+F2 on macOS) walks the eight most recent edited lines,
Definition and Find origins, and run-start positions, newest first and cycling after the oldest. Edited
lines enter when left; a press selects its destination before recording the edited line it leaves.
Entries store fixed line numbers and land at column 1, clamped to the last line, activating or reopening
their code window. Removing a module or unloading its project drops its entries. Clear All Bookmarks
retains its menu and toolbar actions without a default key. The measured cases are recorded in the
[oracle page](../../../docs/vb6-fidelity-oracle/view-last-position.md) and
[oracle PR #5426](https://github.com/hexide-io/HexIDE/pull/5426).

#### Scenario: Host-populated menus

Recent Projects, Start With, Run With, Recently Closed, Panel Layouts and Add-ins name registered host
providers. Add-ins retains its static Manager child; Panel Layouts' renderer separator is an opening-time
sentinel rather than declared menu content.

#### Scenario: Brand Help links

Help's brand home and support commands retain their dynamic caption bindings and localization keys,
precede the existing repository web entry, and record the `HasBrandHome` and `HasBrandSupport`
visibility bindings used by the host.

### Requirement: Project captions follow renames

The host SHALL refresh the main and OS window titles and name-aware project menu headers when the
focused or startup project's Name changes. It SHALL follow the current group's Name for the title and
Save Project Group header, and stop following a project or group when it is replaced or cleared.

#### Scenario: Rename in Project Properties

- **WHEN** Project Properties applies a new project name
- **THEN** the window title and Save, Remove and Make project headers show the new name immediately

#### Scenario: Rename the current group

- **WHEN** the current group's name changes
- **THEN** the window title and Save Project Group header show the new group name immediately

### Requirement: Toolchains with colliding captions have distinct menu headers

File > Make With, File > Make Uses, Run > Start Once With and Run > F5 Runs SHALL distinguish toolchain
entries whose captions collide after any bitness labels are applied. The IDE SHALL suffix those entries
with their toolchain ids for a single owner, or with the owners' Add-In Manager names for different
owners. A toolchain whose header looks like a launch's SHALL be suffixed too. A suffixed header SHALL NOT
match one already in the menu, a toolchain's or a launch's, or read as the entry for a choice that is gone:
it SHALL take the next free number instead. Every other header SHALL stay as it is. The IDE SHALL preserve literal trailing underscores when adding a suffix.

#### Scenario: Two toolchains from one provider share a caption

- **WHEN** both toolchains appear together under Make With or Start Once With
- **THEN** each entry displays its own toolchain id alongside the caption
- **AND** its corresponding choice under Make Uses or F5 Runs uses the same header

#### Scenario: An add-in launch shares a Start Once With header

- **WHEN** a toolchain's suffixed header would match the header of a launch any add-in registered
- **THEN** the toolchain's takes the next free number and the launch's stays as it is, so each can be started by its own path

### Requirement: Launches that look alike show their add-ins' ids

Run > Start Once With, Run > F5 Runs, the first F5's question and `run_project` SHALL add the add-in's id to the name of every
launch whose name looks like another launch's, or like a toolchain's in those menus. Two names look alike when they differ
only in case, in spaces, in characters that don't show, or in an access key. Letters from another alphabet that look the
same, such as a Cyrillic "А" in "Acme", don't count as alike. Every launch registered SHALL count, whether or
not it runs the project. The id SHALL be shown on one line, without characters that don't show or that reorder text.

#### Scenario: Two add-ins with one name contribute launches with one title

- **WHEN** both launches run the startup project
- **THEN** each shows its own add-in's id, and neither shows the plain name

#### Scenario: One of the two declines the project

- **WHEN** only one of them runs the startup project
- **THEN** its name still holds the id

#### Scenario: The chosen toolchain is unavailable

- **WHEN** F5's chosen toolchain isn't installed, and shares its caption with another
- **THEN** the checked F5 Runs entry SHALL show the caption as not available, without the suffix

### Requirement: Command arguments have registered types

Command arguments SHALL carry explicit string, boolean or integer types and match the registered command
signature in both names and value types. Today's menu command references have no arguments.

#### Scenario: An argument is supplied to a parameterless command

The declaration is refused for that placement rather than discarding or coercing the argument.

### Requirement: Invalid declarations are refused before use

The declaration validator SHALL reject unknown commands, providers, states, label bindings and visibility bindings, duplicate
placements, invalid argument signatures or values, unknown JSON members and invalid item shapes. Errors
SHALL identify the source and offending placement, or the JSON path when parsing fails. Toggle states
SHALL name host-owned getters and setters over the five existing toolbar and minimap settings.

#### Scenario: Unknown boolean state

A toggle naming an unregistered state is refused with the declaration source and placement id.

### Requirement: Tests guard the declaration and installed menu

Ordinary tests SHALL pin placement ids independently, verify localized keys and host command
registrations, and check the installed menu recursively against the declaration in every shipped
language, including after language changes. MainView SHALL contain no handwritten main-menu items.

#### Scenario: The menu is installed

MainView builds its menu from the validated declaration when it receives its view model. Existing named
menu items remain findable, automation menu paths remain resolvable, profile visibility targets retain
their bindings, and routed commands retain their keyboard routes and live gesture text.

### Requirement: The replacement renderer preserves host behavior

The renderer SHALL build Avalonia menus from validated declarations, preserving localized mnemonic
captions, host-bound dynamic labels, icons, commands, typed argument maps, separators, visibility bindings,
two-way settings toggles and disabled placeholders. Routed-command gestures SHALL follow the existing
keymap refresh mechanism. It SHALL retain live resource bindings when the language changes.

#### Scenario: Host label and visibility bindings

A declared `labelBinding` supplies the header from the host view model and follows language changes.
A declared `visibilityBinding` supplies `IsVisible` from the host view model, including the brand Home
and Support Help entries.

#### Scenario: Dynamic providers

Recent Projects and Recently Closed bind the host collections. Start With and Run With use the host run
collections, including radio state, and refresh when Run opens. Panel Layouts uses the existing opening-time
builder. Add-ins and Tools append host contributions in order and remove their collection subscriptions
when the renderer is disposed.

#### Scenario: The view model changes

MainView disposes its previous renderer before installing the new menu, removing the old collection
subscriptions. With no view model, no main menu is installed.

### Requirement: macOS app menu commands

On macOS the application menu SHALL offer localized About and Settings… items in that order.
Settings… SHALL use Command+Comma and open the IDE Options dialog. Quit SHALL use Command+Q and
follow the IDE's save-on-close flow. Hide Others SHALL use Option+Command+H (#5383).

#### Scenario: macOS main menu placements

- **WHEN** the IDE builds its menus on macOS
- **THEN** the main menu omits File → Exit, Tools → Options and Help → About
- **AND** File, Tools and Help have no leading, trailing or consecutive visible separators

#### Scenario: Windows and Linux main menu placements

- **WHEN** the IDE builds its menus on Windows or Linux
- **THEN** File → Exit, Tools → Options and Help → About are shown in the main menu
