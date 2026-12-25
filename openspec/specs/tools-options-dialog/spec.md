# tools-options-dialog Specification

## Purpose
Define the Options dialog: the single place IDE settings and add-in management live, and the seam that lets
an add-in put its own settings there.

VB6's Options was a fixed tabbed window sized for the handful of settings it had. HexIDE has more than that
already and will have more again, and tabs stop scaling at around a dozen — they wrap, or shrink, or hide.
This is the one surface where fidelity was deliberately traded for something that grows.

## Requirements
### Requirement: Settings SHALL be organised as a navigable category tree beside a content pane
The dialog SHALL present setting categories in a hierarchical tree, with the selected category's settings
shown beside it.

A tree scales where tabs do not: adding a page means adding a node, and related pages nest instead of
competing for one row of headers. It is also the arrangement developers already know from the tools they use
alongside this one, so the layout needs no explanation.

#### Scenario: Navigating to a category
- **WHEN** the developer selects a category in the tree
- **THEN** that category's settings are shown in the content pane

#### Scenario: Adding a category
- **WHEN** a new settings category is introduced
- **THEN** it appears as a node in the tree without displacing the existing ones

### Requirement: Changes SHALL be committed or discarded as a whole
The dialog SHALL apply its changes when confirmed and abandon them when cancelled, with no separate step
that applies changes while it remains open.

Confirm-or-discard is what makes the dialog safe to explore: the developer can change several things across
several pages knowing that one cancel undoes all of it. An apply-without-closing step breaks that guarantee
in the one case it matters — the developer who has already applied something and then cancels, expecting to
be back where they started.

#### Scenario: Confirming
- **WHEN** the developer changes settings across categories and confirms
- **THEN** all the changes take effect together

#### Scenario: Confirming when the shortcuts can't be written
- **WHEN** the developer confirms with a changed shortcut, and the file that keeps shortcuts can't be written
- **THEN** the dialog stays open on the Keymap page and says why, with every edit still in it
- **AND** none of the changes has been committed

#### Scenario: Cancelling
- **WHEN** the developer changes settings and cancels
- **THEN** none of them take effect, including any that were previewed live

### Requirement: Settings that can be seen SHALL be previewed while choosing
Where a setting changes the IDE's appearance, the dialog SHALL preview it as the developer selects it,
and SHALL restore the previous value if cancelled. Themes SHALL preview across the IDE; editor formatting
SHALL preview locally on its page until confirmation.

#### Scenario: Previewing a theme
- **WHEN** the developer selects a different theme in the dialog
- **THEN** the IDE takes on that theme immediately

#### Scenario: Cancelling after previewing
- **WHEN** the developer previews a theme and then cancels
- **THEN** the IDE returns to the theme it had before the dialog opened

### Requirement: The dialog SHALL be where add-ins are managed
The dialog SHALL list the installed add-ins with their status, and SHALL allow enabling and disabling each
one.

Add-in management was previously an add-in of its own, which is a pleasing demonstration and a poor place to
put it — a developer whose add-ins are misbehaving should not have to rely on one of them loading to reach
the controls. Settings is where people look for it, and it is reachable regardless of what has gone wrong.

#### Scenario: Reviewing installed add-ins
- **WHEN** the developer opens the add-ins category
- **THEN** each installed add-in is listed with its status

#### Scenario: Disabling an add-in
- **WHEN** the developer disables an add-in
- **THEN** the choice is recorded and takes effect on the next start

### Requirement: The Add-Ins category SHALL provide an overview
The Add-Ins category SHALL explain add-ins, list installed add-ins, and describe signed-package installation
with the installation directory and restart instruction.

#### Scenario: Reviewing the overview
- **WHEN** the developer selects the Add-Ins category
- **THEN** its page explains add-ins and how to install one, and lists the installed add-ins

#### Scenario: Opening management without installed add-ins
- **WHEN** the developer chooses Add-Ins → Add-In Manager… with no add-ins installed
- **THEN** Options opens with the Add-Ins category selected and expanded
- **AND** the category contains a localized “(no add-ins installed)” leaf showing the same overview as the category
- **AND** Restore Defaults is disabled

### Requirement: An add-in SHALL be able to contribute its own settings page
The dialog SHALL accept settings pages contributed by add-ins, presenting them alongside the IDE's own.

An add-in with anything to configure otherwise has to build its own window and its own way of being opened,
which means every add-in invents a different one and none of them is where the developer looks. Letting them
contribute a page is what makes a third-party add-in feel like part of the IDE rather than a guest in it.

#### Scenario: An add-in with settings
- **WHEN** an installed add-in contributes a settings page
- **THEN** it appears in the tree alongside the IDE's own categories, and behaves like them

### Requirement: Numeric formatting and grid fields SHALL be named by their labels
The Tab width, grid Width and grid Height text boxes SHALL expose their localized labels as automation names,
without access-key markers or trailing colons. The names SHALL follow changes to those labels.

#### Scenario: Naming a numeric field
- **WHEN** the Formatting or Form Grid page is shown
- **THEN** each numeric text box has its label's text without access-key markers or trailing colons as its automation name

#### Scenario: Changing the label language
- **WHEN** a numeric field's localized label changes
- **THEN** its automation name changes too, including when the label has no access-key marker

### Requirement: Options lists SHALL have localized accessible names
The Language, Region, Theme and Keymap combo boxes SHALL expose accessible names from their visible
localized labels, without access-key markers or trailing colons (including full-width colons). Names SHALL
update when the labels change language and SHALL remain available when a list is disabled or empty.

#### Scenario: System default has no region
- **WHEN** the Language page shows System default and the Region list is disabled and empty
- **THEN** both lists still expose their localized Language and Region labels as accessible names

#### Scenario: Changing the dialog language
- **WHEN** a localized label changes while Options is open
- **THEN** the corresponding list's accessible name changes with it

### Requirement: Sticky-scroll depth spinner buttons SHALL have localized accessible names
The Editor General page's sticky-scroll depth spinner SHALL take its accessible name from its row's
localized label, without access-key markers or trailing colons. Its buttons SHALL expose localized
Increase and Decrease names describing a number changing rather than a size changing.

#### Scenario: Inspecting the depth spinner
- **WHEN** the Editor General page is rendered
- **THEN** the spinner exposes its localized row label without a trailing colon
- **AND** its buttons expose localized Increase and Decrease names, including while disabled

### Requirement: Stored lexical colour overrides SHALL be kept per theme
The settings store SHALL retain foreground and background overrides by theme and VB6 highlighter colour
name. The highlighter SHALL apply these after its existing light/dark palette, including for tokens absent
from a theme pack. Removing an override SHALL restore the existing fallback without modifying the pack.

#### Scenario: Switching between themes with the same variant
- **WHEN** the active theme changes from Dark to Abyss and back
- **THEN** each theme's own stored lexical overrides are restored
- **AND** backgrounds omitted by the newly active theme revert to the existing fallback

#### Scenario: Resetting stored choices
- **WHEN** a token's overrides or all overrides for a theme are removed
- **THEN** the affected colours return to the existing theme palette
- **AND** other themes' choices survive saving and restarting

### Requirement: Editor formatting SHALL preview locally and apply on confirmation
Editor → Formatting SHALL list the VB6 highlighter's named colours, allow foreground and background
choices, and offer reset for one token or the current theme. It SHALL offer editor font family and size.
The page SHALL preview staged choices locally. Open code windows and persisted settings SHALL change only
on confirmation; Cancel SHALL preserve the original overrides and font settings.

#### Scenario: Previewing and confirming editor formatting
- **WHEN** the developer changes a token colour or the editor font and size
- **THEN** the page preview reflects the choices while open code windows keep their confirmed settings
- **WHEN** the developer confirms Options
- **THEN** open code windows use the chosen colours and font and the choices survive a restart
- **AND** foreground and background choices apply to lexical and semantic token spans

#### Scenario: Cancelling editor formatting
- **WHEN** the developer edits colours, resets tokens or a theme, or changes font and size, then cancels
- **THEN** persisted overrides and font settings remain unchanged

#### Scenario: Switching themes during editing
- **WHEN** the developer switches themes while Options is open
- **THEN** Formatting shows that theme's overrides, retaining unconfirmed choices for the previous theme
