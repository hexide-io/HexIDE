## Purpose

How HexIDE's chrome can take a look: a set of control themes and icons that a trusted first-party package registers,
beyond what a colour theme can change. The core look stays the default, and a look never reaches a program, the form
design surface or a trust surface. Tracked by [#7491](https://github.com/hexide-io/HexIDE/issues/7491).

## ADDED Requirements

### Requirement: A look SHALL be registered only by an owner granted it
An owner SHALL register a look only when HexIDE's own grant table names that look id for it, and SHALL name it only by a
text key the same grant gives it. Only HexIDE's own add-ins SHALL hold such a grant: the Basic provider HexIDE composes,
and, once that provider is a package ([#3411](https://github.com/hexide-io/HexIDE/issues/3411)'s phase 3), only a package
signed by the first-party key.

#### Scenario: A signed third-party package registers a look
- **WHEN** a package not signed by the first-party key registers a look
- **THEN** it is refused, and no look is listed for it

#### Scenario: A package takes the provider's id
- **WHEN** a package with the Basic provider's id, which HexIDE didn't compose, registers the provider's look
- **THEN** it is refused, whoever signed it, while the composed provider holds the grant

### Requirement: A look's dictionary SHALL hold only what a look may restyle
A look's dictionary SHALL hold only control themes keyed on the types in HexIDE's look allowlist, and icon images keyed on
the IDE's icon keys. One key outside those SHALL refuse the whole look, and the refusal SHALL be logged naming the key.

#### Scenario: A look holds a text key
- **WHEN** a granted owner's look dictionary holds a `Str.*` key, at its top or in a merged dictionary
- **THEN** the whole look is refused, the log names the key, and the IDE's text is unchanged

### Requirement: A look's themes SHALL set only presentational properties
Every setter in a look's control themes, including those under nested selectors, SHALL set a property on HexIDE's
allowlist of presentational properties, with a constant value or, for a colour, a reference to a colour theme key. A
setter of any other property, or with any other binding, SHALL refuse the whole look, and the refusal SHALL be logged
naming the selector and the property.

#### Scenario: A look sets a button's command
- **WHEN** a granted owner's look holds a theme for buttons that sets `Command`
- **THEN** the whole look is refused, the log names the setter, and every button keeps its command

#### Scenario: A look hides controls on hover
- **WHEN** a granted owner's look sets `IsVisible` under a pointer-over selector
- **THEN** the whole look is refused, and the log names the selector and the property

### Requirement: A look's theme for the chrome's frames SHALL set only their edges' colours
`Bevel` frames the menu, the toolbars and the status bar. A theme for it SHALL set only the colours of its edges, and one
that sets anything else, its shape included, SHALL refuse the whole look. A template MAY use one and set what it likes on it.

#### Scenario: A look gives every frame a thick border
- **WHEN** a granted owner's look holds a theme for `Bevel` that sets its thickness
- **THEN** the whole look is refused, the log names the setter, and the status bar keeps its room

#### Scenario: A button drawn with a bevel
- **WHEN** a granted owner's theme for buttons has a template with a `Bevel` that has a shape and a thickness
- **THEN** it is accepted

### Requirement: A look's theme MAY be based on the core's own theme for the same type
A theme MAY be based on the core look's own theme for the same control type, known by being that very theme. What the
core's theme sets SHALL NOT be checked, since the core look sets it already; what the look's theme sets over it SHALL be.
A theme based on any other SHALL be checked with its base, and one based on the core's theme for another type SHALL refuse
the whole look.

#### Scenario: A look builds on the core's text box
- **WHEN** a granted owner's theme for text boxes is based on the core's theme for text boxes and sets a background
- **THEN** it is accepted, and the text box keeps the core's Cut, Copy and Paste menu

#### Scenario: A look borrows the core's theme for another control
- **WHEN** a granted owner's theme for toggle buttons is based on the core's theme for buttons
- **THEN** the whole look is refused, and the log names both types

### Requirement: A look's theme SHALL NOT leave a control drawing nothing
A theme with no template, its own or its base's, set whatever the control's state, SHALL refuse the whole look, since a
theme for a type replaces the core's. So SHALL a theme that makes a control's text colour transparent or unset. `Bevel` has
no template to leave out, since it draws itself.

#### Scenario: A look leaves out a template
- **WHEN** a granted owner's look holds a theme for buttons with colours and no template, based on nothing
- **THEN** the whole look is refused, and every button is still drawn

### Requirement: A look SHALL restyle only the IDE's chrome
A look SHALL apply to the main window and to the IDE dialogs on HexIDE's allowlist. It SHALL NOT change how the form
design surface, a running program's windows, the runtime's own message and input boxes, or the standalone runner draw.

#### Scenario: A program runs under a look
- **WHEN** a look is active and a program shows a form with a command button
- **THEN** the button draws as it does with no look active

#### Scenario: The form design surface under a look
- **WHEN** a look is active and a form is open in the designer
- **THEN** the designer's pictures of its controls are the ones drawn with no look active

### Requirement: Trust surfaces SHALL keep the core look
Whatever look is active, these SHALL draw with the core look: every security prompt, every view that shows a trust
verdict, every control that changes a security grant, every page where trust is taken back, every add-in's tool window, and
the setting that selects a look. A test SHALL read them from the code of every project the IDE ships, and SHALL fail when
one takes any part of a look, a font or text colour from around it included.

#### Scenario: An add-in asks for consent under a look
- **WHEN** a look is active and an add-in's consent prompt opens
- **THEN** its buttons and text draw with the core look's themes

#### Scenario: A message box opened as a security prompt
- **WHEN** a look that themes message boxes is active and a message box opens as a security prompt
- **THEN** it draws with the core look

#### Scenario: A new security prompt without a pin
- **WHEN** a dialog whose view model is a security prompt is added and isn't kept to the core look
- **THEN** the trust-surface test fails, naming the dialog

#### Scenario: AI Chat asks to approve an edit
- **WHEN** a look is active and AI Chat's tool window shows an approval
- **THEN** the approval and its buttons draw with the core look

#### Scenario: A new view that says whether an add-in is trusted
- **WHEN** a view that shows one of HexIDE's trust verdicts is added and isn't kept to the core look
- **THEN** the trust-surface test fails, naming the view

### Requirement: What says the IDE is being driven SHALL keep the core look and stay shown
Everything that tells the person something is driving the IDE, and its stop command, SHALL draw with the core look
whatever look is active. A test SHALL find these in the code, and SHALL fail when one takes any part of a look, or isn't
shown once what holds it is open.

#### Scenario: The automation indicator under a look
- **WHEN** a look that themes the status bar and menus is active and automation is on
- **THEN** the status bar's automation section and its Stop, and Tools → Stop Automation, draw with the core look and
  are shown

### Requirement: A look SHALL leave what says the IDE is being driven its room
The status bar SHALL have its height before the menu, the toolbars and the documents have theirs, and SHALL be drawn over
them, so that nothing a look makes larger can push it out of the window or cover it. Under each look HexIDE ships, its
automation sections SHALL show what they show under the core look, pixel for pixel, at the window sizes the test
measures, from 1600 by 900 down to 136 by 90.

#### Scenario: A look with tall buttons
- **WHEN** a look gives every button a least height taller than the window and automation is on
- **THEN** the status bar's automation sections show whole

#### Scenario: A narrow window
- **WHEN** a look HexIDE ships is active and the window is too narrow for the whole status bar
- **THEN** the automation sections show what they show with no look

### Requirement: The status bar SHALL come last in the main window's tree
The status bar SHALL come after the menu, the toolbars and the documents in the main window's tree, whatever order they're
laid out in, so that a screen reader reads the menu first and the paths of the menu and toolbars stay as they are.

#### Scenario: A script presses a toolbar button by its path
- **WHEN** a path to a toolbar button was saved before the status bar was given its room first
- **THEN** it still finds the button

### Requirement: The window's title SHALL stay out of a look's reach
A look SHALL NOT style a window, and the main window SHALL NOT draw a title bar of its own in the chrome, since its title
says when unsigned add-ins may load and when the IDE is in recovery mode.

#### Scenario: Unsigned add-ins may load under a look
- **WHEN** a look is active and developer mode loads unsigned add-ins
- **THEN** the window's title says so, as it does with no look active

### Requirement: A look SHALL be selected by its id and SHALL take effect at the next start
The active look SHALL be a setting holding a look id, or none for the core look, and a profile MAY name it as a default.
A look SHALL activate at start-up only when its owner is installed, trusted and enabled, and registered that id this run.
Otherwise the core look SHALL apply. Changing the setting SHALL take effect at the next start, and the setting SHALL say so.

#### Scenario: A profile names a look whose package isn't installed
- **WHEN** the profile's default names a look id and no installed, trusted package registers it
- **THEN** the core look applies, and nothing is downloaded or asked because of the look

#### Scenario: A look is chosen in Options
- **WHEN** the person selects a look and confirms
- **THEN** the chrome keeps its current look until the next start, and the page says the change applies then

### Requirement: The look setting SHALL say why a look isn't in use, and how to leave one that can't be used
Options SHALL show the look setting whenever a look is offered or one is chosen. The setting SHALL keep the core look, give
the reason when the chosen look isn't in use, and name `--look none`, since a look that fails after the first frame isn't
remembered and may leave Options out of reach. After a start that failed with the chosen look, it SHALL
show the core look as the one in use.

#### Scenario: Nothing offers a look
- **WHEN** no look is registered and none is chosen
- **THEN** Options has no look setting

#### Scenario: A look that failed is chosen again
- **WHEN** the last start failed with a look, and the person selects that look and confirms
- **THEN** the next start applies it

#### Scenario: OK without a choice
- **WHEN** the chosen look isn't in use, and the person presses OK without choosing another
- **THEN** the setting still names that look

### Requirement: `--look none` SHALL start the IDE in the core look and change nothing else
Started with `--look none`, in any build, the IDE SHALL use the core look for that start with the person's settings loaded and
saved as usual. The chosen look SHALL stay chosen until the person changes it, and no failed start SHALL be recorded or
forgotten. Any other value SHALL stop the IDE from starting, with a message that names `none`. The log SHALL name the option
each time a look is applied.

#### Scenario: A look that crashes when a menu opens
- **WHEN** the person starts the IDE with `--look none`, chooses the standard look in Options and confirms
- **THEN** every later start uses the core look

#### Scenario: Nothing is chosen
- **WHEN** the person starts the IDE with `--look none` and presses OK in Options without choosing a look
- **THEN** the next start without the option applies the look that was chosen before

#### Scenario: Another value
- **WHEN** the IDE is started with `--look retro`
- **THEN** it doesn't start, and the message says that `none` is what the option takes

### Requirement: A look's id SHALL be its owner's id and a name
An id SHALL be the owner's id, a slash, and a name, in lower-case letters, digits, dots and hyphens, up to 128 characters. A
look with any other id SHALL be refused, and any other text in the setting SHALL count as no look, from a profile or a person.

#### Scenario: A profile names a look in words
- **WHEN** a profile sets `activeLook` to a sentence
- **THEN** the profile is refused, naming the field

### Requirement: A look SHALL fall back to the core look on any failure, and recovery SHALL load none
A look SHALL NOT activate when its owner's assemblies were built against another version of the UI framework than the
IDE runs, or when its owner carries its own copy of a UI theme package that the IDE shares. The core look SHALL apply
instead, and Options and the log SHALL name the look and the reason. Recovery mode SHALL load no look, and disabling a
look's owner or revoking its consent SHALL leave the core look at the next start.

#### Scenario: A look built against another framework version
- **WHEN** the selected look's owner references a different UI framework version from the IDE's
- **THEN** the core look applies, and Options says why the look didn't load

#### Scenario: Recovery mode
- **WHEN** the IDE starts in recovery mode with a look selected
- **THEN** no look is loaded and the core look applies

### Requirement: A fault while a look is checked SHALL NOT stop the IDE from starting
Any fault while a look is being checked SHALL leave the core look, with the fault in the log, and the IDE SHALL start.

#### Scenario: The folder that remembers failed starts can't be read
- **WHEN** a look is selected and listing that folder is refused
- **THEN** the IDE starts with the core look, and the log says what was refused

### Requirement: A look that ended the last start before its first frame SHALL be skipped
The IDE SHALL record that a look is activating before the first frame, and clear the record once the first frame has
rendered or the IDE closes as asked. When a start left its record, a later one SHALL skip that look, apply the core look,
and say so in the look setting until the person selects a look again. A record held by an IDE that's still starting on the
same profile SHALL NOT count, and a look SHALL NOT activate when its start can't be recorded.

#### Scenario: A look crashed the last start
- **WHEN** the IDE starts and the last start ended before its first frame with a look activating
- **THEN** the core look applies, and Options says the look was skipped because the last start with it failed

### Requirement: High contrast SHALL suspend a look
When the IDE starts with a high-contrast palette active, chosen by the person or followed from the platform, the core look
SHALL apply, with its icons, and the look setting SHALL say the look is suspended. When one becomes active while a look is
applied, its colours SHALL apply at once, since a look takes every colour from the theme, and the core look SHALL apply at
the next start.

#### Scenario: The platform switches to high contrast
- **WHEN** a look is active and the IDE starts with a high-contrast palette followed from the platform
- **THEN** the chrome draws with the core look and the high-contrast palette

### Requirement: A look SHALL take its colours from the active theme
A look's control themes SHALL take every colour from the active colour theme's keys, and SHALL NOT name a colour
literal, except Transparent.

#### Scenario: A colour theme under a look
- **WHEN** a look is active and the person changes the colour theme
- **THEN** the chrome's colours change as they do with no look active

### Requirement: A look SHALL change no automation path
A control reached by an automation path with no look active SHALL be reached by the same path under each shipped look,
and its automation name SHALL be unchanged. A test SHALL compare the main window, a docked tool and the Options window
under the core look and under each shipped look.

#### Scenario: A look renames a scroll bar's button part
- **WHEN** a look's scroll bar template renames a button part whose automation name the IDE supplies
- **THEN** the path test fails, naming the control whose name changed

### Requirement: Every control a look themes SHALL render at 100%, 125% and 150% scaling
For each shipped look, every control type it themes SHALL have a render test that draws it under that look at 100%,
125% and 150% display scaling. Each one-pixel edge SHALL land on whole device pixels with no blended colour.

#### Scenario: A bevel at 150%
- **WHEN** a themed button is rendered under a look at 150% scaling
- **THEN** each pixel of its bevel edges is the edge's own colour

### Requirement: A look's icons SHALL replace the core's by key
A look MAY supply icons keyed on the IDE's icon keys. An icon the look supplies SHALL be drawn in place of the core's
icon for that key while the look is active, and a key the look doesn't supply SHALL keep the core icon.

#### Scenario: A look without an icon for a command
- **WHEN** a look is active and supplies no icon for a toolbar command's key
- **THEN** that command shows the core icon
