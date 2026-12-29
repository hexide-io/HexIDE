# serialization-round-trip Specification

## Purpose
Define what the IDE guarantees when it reads a project's files and writes them back.

This is the promise that decides whether the IDE can be pointed at work that matters. A developer opening a
real project is not evaluating a feature list — they are asking whether it is safe to press Ctrl+S. Real
projects are full of content the IDE has no model for: third-party component properties, add-in metadata,
binary resources, whole component types it has never heard of. If any of that is quietly dropped on save,
the damage is invisible at the moment it happens and discovered later, in the original product, on a file
that no longer opens.

The rule that follows from that is not "save everything correctly" — no reimplementation of a
twenty-year-old file format achieves that on the first pass. It is that the IDE must never write a file it
cannot reproduce. Preservation where it understands the content, and refusal where it does not.

The text is content in the same sense. VB6 source declares no encoding: it is in the code page of the
machine that wrote it. So the IDE keeps each source file of a project in the encoding it was read in, and
refuses an edit that encoding cannot hold rather than converting the file. A file in a code page this machine
cannot read is still loaded, byte for byte, rather than dropped from the project. A file the project only
carries is read as UTF-8 or, where that fails, as Latin-1, and is saved in the encoding it was read in.

> **Known divergence — narrower than this note once said.** The requirements below state the intended
> contract. It once read that no file of VB6's own shipped samples survived a save byte-identically, and that
> 6 of 22 were held read-only. Against the corpus gate today, every designer file VB6 wrote (28, from its
> Template tree and from `corpus/`) survives a save byte-identically, its companion included, and none is held
> read-only. The last one held, `Web Browser.frm`, was freed when the companion records cited by a control
> the IDE does not model began to be carried with it ([#60](https://github.com/hexide-io/HexIDE/issues/60)).
> The epic, [#21](https://github.com/hexide-io/HexIDE/issues/21), stays open, and the requirements are still
> stated as intent rather than rewritten to describe the code. The refusal and read-only requirements are met,
> and are what makes any remaining gap safe to ship with.
>
> That read-only count was 12 until menu hierarchies began surviving a round-trip
> ([#83](https://github.com/hexide-io/HexIDE/issues/83)), and container nesting has since been fixed as
> well ([#84](https://github.com/hexide-io/HexIDE/issues/84)) — a control inside a `Frame` or a
> `PictureBox` is recorded, written back nested, hosted by its container at run time and drawn inside it in
> the designer.
>
> The count did not fall, and that is the honest part. Two forms left the read-only set and two entered it:
> closing the container gap freed `Options Dialog.frm` and `Tip of the Day.frm`, while teaching the gate to
> recognise **blob loss** caught `Button ListBox.frm` and `Mover ListBox.frm`, which until then saved
> lossily — dropping a control's picture reference while the `.frx` bytes survived on disk. All six that
> remain are held for unreproducible companion binary content, and none for nesting. That is why the gate is
> tracked as a SET rather than a count: a count would have reported no progress on a change that removed two
> whole classes of corruption.
>
> The set is gated by a corpus test, so membership cannot change quietly in either direction. It has since
> fallen to none, each form leaving only by round-tripping, the last of them when content cited by a control
> the IDE does not model began to be carried ([#60](https://github.com/hexide-io/HexIDE/issues/60)).

The module-name collection and save order follows [measurement #3777](../../../docs/vb6-fidelity-oracle/a-modules-name-line-below-the-top-of-its-file.md).

The form nesting rule follows the [VB6 SP6 load and Save As measurements](../../../docs/vb6-fidelity-oracle/how-deep-controls-nest-in-a-form.md)
([#6004](https://github.com/hexide-io/HexIDE/issues/6004), completing #5948). The same boundary and
diagnostic apply to UserControl, PropertyPage and MDIForm, replacing #5937's depth-100 guard.
[#6016](https://github.com/hexide-io/HexIDE/issues/6016), [oracle PR #6082](https://github.com/hexide-io/HexIDE/pull/6082).

## Requirements

### Requirement: Apply the form nesting limit before recursive loading

For a `VB.Form`, `VB.UserControl`, `VB.PropertyPage` or `VB.MDIForm` root, the reader SHALL drop each
level-25 control with its subtree before TabStrip validation or recursive loading, log VB6's diagnostic
at the end of its properties, and mark the load as having errors. Save SHALL require a new file for
all four roots, preserving the original bytes and modification time. The binary save gate SHALL count
citations from controls that will be written.

#### Scenario: A form contains a control at level 25
- **WHEN** a form contains 25 nested PictureBoxes and a CommandButton inside the last
- **THEN** the form loads with only the first 24 PictureBoxes and one diagnostic naming PictureBox25
- **AND** `Line N: Maximum nesting level for controls exceeded with Name.` uses the first child `Begin` or its own `End` after its properties
- **AND** drops are logged in file order, without diagnostics for descendants of a dropped control
- **AND** Save opens Save As and writes neither PictureBox25 nor its CommandButton

#### Scenario: A form at the measured bound
- **WHEN** a form's deepest PictureBox is at level 24, depth 25 counting the form
- **THEN** all 25 components load without errors, save, reload and can be spawned at run time

#### Scenario: Another root contains a control at level 25
- **WHEN** a UserControl, PropertyPage or MDIForm contains a chain of at least 25 PictureBoxes
- **THEN** the root loads with only the first 24 PictureBoxes and one diagnostic naming PictureBox25

#### Scenario: A dropped control is a TabStrip
- **WHEN** any root contains a level-25 TabStrip whose saved tabs would fail validation
- **THEN** the nesting walk drops the TabStrip and validation checks the retained controls

### Requirement: Report repeated control names when loading a form

The loader SHALL group the control blocks in a saved `VB.Form` by name, ignoring case, across all
containers. For each repeated name whose blocks all lack an `Index`, it SHALL report one localized
diagnostic at the second block's `Begin` line, using the name as written there. The designer SHALL
retain the blocks so the developer can rename them and save the form. See the [VB6 measurements](../../../docs/vb6-fidelity-oracle/two-controls-of-one-name.md)
and [#8003](https://github.com/hexide-io/HexIDE/issues/8003).

#### Scenario: Leaf controls share an unindexed name

- **WHEN** the matching blocks have no child controls and none is a menu
- **THEN** the diagnostic says that the running program omits all controls with that name
- **AND** the running form leaves them out of its visual tree, its Controls collection and its named members
- **AND** the surviving controls keep their positions, relative stacking and tab order
- **AND** an event procedure of that name is an ordinary procedure
- **AND** a save writes every one of those controls back

#### Scenario: A repeated name includes a menu, a container with children, or an Index

- **WHEN** a matching block is a menu or contains another control
- **THEN** the running form uses its existing loading rules
- **AND** if none of the matching blocks has an Index, the diagnostic reports the repeated name
- **AND** a name with at least one explicit Index follows the existing loading rules without a repeated-name diagnostic

### Requirement: Protect designer modules that loaded with errors

For a UserControl or PropertyPage that loaded with errors, Save and Save As SHALL ask for a new
file and reject the original path with a warning. A noninteractive write to the original SHALL
refuse. A successful save to a new path SHALL clear the load-error flag.
[#6100](https://github.com/hexide-io/HexIDE/issues/6100)

#### Scenario: Make packages a designer module that loaded with errors
- **WHEN** Make packages a UserControl or PropertyPage that loaded with errors
- **THEN** it writes a temporary copy and restores the designer and module paths afterwards
- **AND** the original remains protected when the developer next saves

#### Scenario: Crash recovery restores a designer module that loaded with errors
- **WHEN** a backup is restored into the open module's designer
- **THEN** the original remains protected even if the backup loads without errors

#### Scenario: A linked destination names the original designer file
- **WHEN** a form, UserControl or PropertyPage loaded with errors and the chosen path reaches its original file through a file link, directory link or junction
- **AND** both paths stay local or on the original file's share
- **THEN** the save SHALL reject that destination, warn and ask for a new path
- **AND** a noninteractive write to that original SHALL refuse

### Requirement: A designer file whose blocks aren't whole is refused

A form, UserControl or property page SHALL be refused when its code begins, or its file ends, inside an open `Begin` or
`BeginProperty` ([#8558](https://github.com/hexide-io/HexIDE/issues/8558)), or when a git conflict mark `<<<<<<<`, `|||||||` or
`>>>>>>>` stands inside one ([#8613](https://github.com/hexide-io/HexIDE/issues/8613)). A refusal SHALL leave the file, and the
project's line for it, as they are.

VB6's `/make` refuses these files too. Its IDE differs on conflict marks, and HexIDE doesn't follow it there on purpose: VB6 reads
past the marks, and a save then loses one side of the merge.

#### Scenario: Open a project with such a file
- **WHEN** a project lists a form whose designer part isn't closed, or holds a conflict mark
- **THEN** the project opens without that form, and the load report names it
- **AND** a UserControl or property page is kept as text and saved as that text

#### Scenario: Another program writes such a file over an open one
- **WHEN** the file of an open form, UserControl or property page changes to one that's refused
- **THEN** HexIDE keeps the one it has, code and designer

#### Scenario: The same characters elsewhere
- **WHEN** the marks stand above the first `Begin`, among the `Attribute` lines or in the code, or a property's text holds them
- **THEN** the form loads, and a save keeps them

#### Scenario: A lone line of `=======`
- **WHEN** a line of `=======` stands inside a block with none of the other marks
- **THEN** the form loads, and a save drops the line, as in VB6

### Requirement: Loaded MDI forms retain their source

A `VB.MDIForm` root SHALL load as a project form. At its current path, an unchanged CRLF file SHALL save
byte for byte. Code edits SHALL preserve the contents of its original designer header. Save As SHALL retarget companion
citations. The save gate SHALL count all citations from that header, including those on dropped controls.
Its designer SHALL refuse with #5313.

#### Scenario: Load a measured MDI form
- **WHEN** a project lists the VB6 SP6 MDI form recorded in [#5313](https://github.com/hexide-io/HexIDE/issues/5313)
- **THEN** it appears beside ordinary forms listed by `Form=` lines
- **AND** its code window offers the measured MDIForm events described in the code editor spec

#### Scenario: Save an MDI form after editing its code
- **WHEN** a project loads VB6 SP6's saved MDI form and its code is edited
- **THEN** the saved file contains the original designer header followed by the edited code
- **AND** opening its designer refuses without creating a designer document

#### Scenario: Save As after an MDI form drops an over-deep control
- **WHEN** the developer saves the recovered MDI form to a new file
- **THEN** the saved designer header still contains the dropped control

#### Scenario: Render an MDI form with a missing companion record
- **WHEN** an MDI form's designer header cites a record absent from its companion ([#7122](https://github.com/hexide-io/HexIDE/issues/7122))
- **THEN** the reader SHALL omit the citing line from the header used for rendering and preserve the other lines and their terminators
- **AND** the reader SHALL report the property and its owning control once
- **AND** the save gate SHALL still count the missing record and hold the form read-only

### Requirement: Known designer type names ignore case

The form reader SHALL match known control and visual-root type names without regard to case and
write their canonical root or library spelling on save, retaining the control's library identity.
VB6 SP6 measured `vb.label`, `VB.LABEL`, `vb.form` and `mscomctllib.progressbar` this way
([#824](https://github.com/hexide-io/HexIDE/issues/824), oracle PR #4517).

#### Scenario: A Label's type uses another case
- **WHEN** a form declares `Begin vb.label Label1` or `Begin VB.LABEL Label1`
- **THEN** the reader creates a Label whose Caption is readable by the running program
- **AND** the writer emits `Begin VB.Label Label1`

#### Scenario: The form root uses another case
- **WHEN** the root declares `Begin vb.form Form1`
- **THEN** the form loads and saves as `Begin VB.Form Form1`

#### Scenario: An in-box control's type uses another case
- **WHEN** a form declares `Begin mscomctllib.progressbar ProgressBar1`
- **THEN** the reader creates a ProgressBar
- **AND** the writer emits `Begin MSComctlLib.ProgressBar ProgressBar1`

### Requirement: Startup form names ignore case
The project loader SHALL match a `.vbp`'s `Startup=` form name with `OrdinalIgnoreCase`.
When that form is found, the project writer SHALL write the form's own spelling.
Measured source: [#823, VB6 SP6, oracle PR #4517](https://github.com/hexide-io/HexIDE/issues/823).

#### Scenario: Startup names the form in another case
- **GIVEN** a project with form `Form1` and `Startup="form1"` or `Startup="FORM1"`
- **WHEN** the project is loaded and saved
- **THEN** its startup form is `Form1` and its saved setting is `Startup="Form1"`

#### Scenario: Startup already uses the form's spelling
- **GIVEN** a project with form `Form1` and `Startup="Form1"`
- **WHEN** the project is loaded and saved
- **THEN** its startup form and saved startup spelling remain `Form1`

### Requirement: A project whose file names no startup object starts as VB6 starts it
With no `Startup=` line, a project SHALL start at the first form in the file, or at `Sub Main` where it has no form.
With a line that names nothing in the project, an empty name and `(None)` included, it SHALL start at `Sub Main`,
whatever forms it has. With no `Sub Main` there either, it SHALL have no startup object. This holds for a Standard EXE.
An ActiveX EXE SHALL do the same, except that one set to `(None)`, which VB6 wasn't measured with, has no startup object,
and nor has a library or control project. A project with a form that didn't load SHALL be left without one too, since that
form may be the one that starts.

Until somebody chooses the startup object, a save SHALL keep the file's own `Startup=` line, or its lack of one, for as
long as reading it again gives the same start. VB6 writes what it starts at on any save.
Measured source: [#8012, VB6 SP6, F5 and `/make`](https://github.com/hexide-io/HexIDE/issues/8012).

#### Scenario: A module and no form, with no startup line
- **GIVEN** a Standard EXE with a module that has a `Sub Main`, no form and no `Startup=` line
- **WHEN** the project is loaded, run and saved
- **THEN** it starts at `Sub Main`, and the saved file has no `Startup=` line

#### Scenario: A form beside a Sub Main, with no startup line
- **GIVEN** a Standard EXE with a `Sub Main`, then `Form2` and `Form1`, and no `Startup=` line
- **WHEN** the project runs
- **THEN** it starts at `Form2`

#### Scenario: The startup line names a form the project doesn't have
- **GIVEN** a Standard EXE with a `Sub Main`, `Form1` and `Startup="Form9"`
- **WHEN** the project is loaded, run and saved
- **THEN** it starts at `Sub Main`, and the saved file still has `Startup="Form9"`

#### Scenario: Nothing to start
- **GIVEN** a Standard EXE with `Form1`, no `Sub Main` and `Startup="Form9"`
- **WHEN** the project runs in the IDE
- **THEN** it is refused with "Must have startup form or Sub Main()"

#### Scenario: A form is added to a project that starts at an implied Sub Main
- **GIVEN** a Standard EXE with a `Sub Main`, no form and no `Startup=` line
- **WHEN** a form is added and the project is saved
- **THEN** it still starts at `Sub Main`, and the saved file has `Startup="Sub Main"`

### Requirement: Project groups retain membership and order
The reader SHALL treat `StartupProject=` as a member in file order and select it as startup.
It SHALL consume both `VBGROUP 5.0` and `VBGROUP 5.00` as headers and retain other unknown lines as before.
See the [VB6 measurements](../../../docs/vb6-fidelity-oracle/a-project-groups-file-as-vb6-writes-it.md).

#### Scenario: Startup is the second member
- **GIVEN** `Project=A\A.vbp` followed by `StartupProject=B\B.vbp`
- **WHEN** the group is opened
- **THEN** it contains A followed by B, with B as startup

#### Scenario: An older HexIDE group lists startup twice
- **GIVEN** `StartupProject=B\B.vbp`, `Project=A\A.vbp`, and `Project=B\B.vbp`
- **WHEN** the group is opened
- **THEN** it loads A followed by B once each, with B as startup, retaining the `Project=` positions

### Requirement: Project groups write the measured VB6 format
With a startup project, the writer SHALL emit `VBGROUP 5.0` and each project in group order, using
`StartupProject=` for startup and `Project=` for every other member, with CR LF line endings.
Groups without startup SHALL retain their prior output pending measurement.
Only `.vbp` paths SHALL be listed, case-insensitively; pathless members are skipped.
A mixed-group save SHALL refuse before any write, including a member's Save As in a saved `.vbg`.

#### Scenario: A group holds another project kind
- **GIVEN** a group holding A.vbp and Other.rdproj
- **WHEN** the group is saved, including its first save
- **THEN** the save refuses, naming Other with its file name and explaining VB6's code-module interpretation
- **AND** no file is written and the group retains its members, order and startup project
- **AND** a member's Save Project As to a non-`.vbp` path with a saved `.vbg` holder refuses the same way

Measured in [oracle PR #4308](https://github.com/hexide-io/HexIDE/pull/4308): VB6 opens other extensions
as code modules and refuses a trailing section in a `.vbg`. A separate mixed-workspace descriptor awaits #1206.

#### Scenario: Saving a group whose startup is second
- **GIVEN** projects A and B in order, with B as startup
- **WHEN** the group is saved
- **THEN** it writes only `Project=A\A.vbp` followed by `StartupProject=B\B.vbp` after the header
- **AND** any unknown lines follow as before

### Requirement: A loaded module takes its name from its file
A loaded `.bas` or `.cls` SHALL take its header's `Attribute VB_Name`, or its `.vbp` name if absent.
A `.bas` SHALL also use its `.vbp` name if the header name fails the identifier shape check and the
`.vbp` name passes. Loading SHALL show no warning or dialog for a mismatch. Save Project SHALL write
the loaded name into the project file and into the module whenever it writes that module. On a collision,
HexIDE SHALL keep the `.vbp` name and the module's code.

#### Scenario: The file and project line disagree
- **GIVEN** `Module=WName; Odd.bas` and a file with `Attribute VB_Name = "QName"`
- **WHEN** the project loads
- **THEN** the module is named `QName` and code can call `QName.Who()`
- **AND** Save Project writes `Module=QName; Odd.bas` and keeps the file's name `QName`
- **AND** a class file's name similarly determines the type available to `New`

#### Scenario: A module has no name attribute
- **GIVEN** `Module=WName; Odd.bas` and no name attribute in the file
- **WHEN** the project loads and the module's own Save runs
- **THEN** the module keeps `WName` and the saved file begins with `Attribute VB_Name = "WName"`

#### Scenario: A standard module has an illegal name in its header
- **GIVEN** `Module=WName; Odd.bas` and a file with `Attribute VB_Name = "x y"`
- **WHEN** the project loads
- **THEN** the module keeps `WName` and its code
- **AND** after an edit, Save Project writes `Module=WName; Odd.bas` and `Attribute VB_Name = "WName"`

VB6 SP6's IDE also kept the `.vbp` name when a `.bas` header named an existing form. In the collision
case it dropped the code, which HexIDE keeps by design.
[Oracle PR #6651](https://github.com/hexide-io/HexIDE/pull/6651)

### Requirement: Module name attributes are collected into the file header
The reader SHALL collect the first module-level `VB_Name` outside procedures into a `.bas` header.
For a `.cls`, it SHALL collect the `VERSION`…`END` block and the contiguous module-attribute run
containing the name. Other lines SHALL keep their body order. A rename SHALL rewrite the name in the
header when present, or in the code otherwise.

#### Scenario: Unmeasured name and attribute shapes
- **GIVEN** a dotted member attribute, a name inside a procedure, or a second name line
- **WHEN** a module is read
- **THEN** those lines stay in place
- **AND** separated class attribute runs and relocation of an unterminated final name retain their prior split pending measurement

#### Scenario: A name below a comment or blank line
- **WHEN** a module is loaded with a comment or blank line above its module name attribute
- **THEN** its next save writes the name in the header and the comment or blank line below it
- **AND** renaming it with its code window open or closed reaches the saved name attribute

#### Scenario: Text above a class VERSION line
- **WHEN** a class has text before its `VERSION` line
- **THEN** HexIDE preserves that text in order below the collected header
- **AND** it deliberately diverges from VB6's C1 result, which drops the text, to avoid losing user content

#### Scenario: Load normalises the composition without a user edit
- **WHEN** collecting the name changes the order of a file's lines at load
- **THEN** the load's render baseline keeps `hasUnsavedChanges` false until the model is edited
- **AND** Save Project leaves the original file on disk and the module's own Save writes the normalised file
- **AND** a breakpoint or bookmark saved before the load stays on the statement it marked

### Requirement: Project saves leave unchanged members at their existing paths

Save Project, Save Project As and Save All SHALL leave a form or module at its own existing file when
the close prompt's dirty check finds it unchanged. The source and any companion binary SHALL retain
their bytes and modification times. For a UserControl or PropertyPage the check SHALL include both code
and designer, including the companion. An omitted member SHALL stay clean and SHALL be excluded from
write checks and refusal reports.

#### Scenario: Only one member is edited
- **WHEN** the project or group is saved with one edited member
- **THEN** the edited member is written and the unchanged members stay on disk as read
- **AND** each project file and the group file are saved under their existing rules

#### Scenario: A member needs its own write
- **WHEN** the member's own Save or Save As runs, or a directory save copies the project
- **THEN** the existing write and refusal rules apply regardless of the member's dirty state
- **AND** a project save still attempts to write a missing member or companion file or a new or scratch member

[#6711](https://github.com/hexide-io/HexIDE/issues/6711)

### Requirement: Directory saves require replacement consent
HexIDE's SaveProjectToDirectory operation SHALL name existing source, binary companion and project
file destinations in one replacement question before writing any output. Only an explicit Yes SHALL
allow the operation to proceed. This requirement describes a HexIDE addition, not VB6 Save As behavior.

#### Scenario: A directory save would replace an existing file
- **WHEN** a directory save targets an existing source, companion or project file
- **THEN** the replacement question names that file
- **AND** No or cancellation leaves every destination and the project's document paths unchanged

### Requirement: A Save As SHALL NOT take another member's file
Where a Save As chooses a file that another form or module of the same project has, or that the same save writes for another, the
IDE SHALL refuse it before writing anything, in one message that names the file and that member (#8584). A designer's companion
SHALL count as its file. The refusal SHALL come after the question about replacing an existing file, as VB6's "already exists in
project" does. A file that another open project has SHALL stay a shared one, with its own questions.

#### Scenario: Module1 saved as Module2.bas
- **GIVEN** a project with Module1 and Module2, each with its file
- **WHEN** the user saves Module1 as `Module2.bas` and answers Yes to replacing it
- **THEN** one message says that `Module2.bas` is Module2's file, no file has changed, and Module1 keeps its own

#### Scenario: Two new modules given one name
- **WHEN** Save Project asks where to save two new modules, and the user gives both the same file
- **THEN** the save refuses it and writes nothing

### Requirement: New member save pickers suggest the measured directory
A save picker for a pathless form or module SHALL suggest its owning saved project's directory.
For an unsaved project (including internal scratch persistence), subsequent pickers in the same save
SHALL suggest the directory chosen by the previous picker. The first picker SHALL retain its platform
default. Where that picker opens is IDE interaction, which needn't follow VB6 (decided 2026-12-08), so VB6's own
default isn't measured.

Measured source: [document save oracle](../../../docs/vb6-fidelity-oracle/when-a-document-gets-a-file-and-what-a-dangling-startup-does.md).

#### Scenario: A new form in a saved project
- **WHEN** Save Project asks where to save a newly added Form2
- **THEN** it suggests the project's directory and Form2.frm

#### Scenario: A never-saved project
- **WHEN** the developer chooses a directory for its first member
- **THEN** its next member and project pickers suggest that directory
- **AND** a separate save operation does not inherit that choice

### Requirement: Preserve comments on unchanged designer values

When saving an enum or Boolean property read from a designer file, HexIDE SHALL keep the text
after the apostrophe if the saved value equals the value loaded from the file. The writer SHALL
use its usual spacing. When the value differs or the loaded value had no comment, the writer SHALL
use its usual English comment where one is defined. This is a deliberate divergence from English
VB6, which regenerates the comments on every save ([#6385](https://github.com/hexide-io/HexIDE/issues/6385),
[VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/an-enum-comment-in-another-language-on-save.md)).

#### Scenario: One of two commented properties changes
- **GIVEN** a form loaded with `BorderStyle = 1 'Fest Einfach` and `StartUpPosition = 3 'Windows-Standard`
- **WHEN** the user sets BorderStyle to 3 and saves
- **THEN** the writer emits `3  'Fixed Dialog` for BorderStyle and keeps `'Windows-Standard` on StartUpPosition

#### Scenario: An edited value returns to its loaded value
- **WHEN** the user restores a property to its loaded value before saving
- **THEN** the writer uses the loaded comment if the property is written

### Requirement: Content the IDE does not understand SHALL survive a round-trip
Where a file contains content the IDE has no model for — a property, a property block, an entire component
type, a project key, or a trailing extension section — that content SHALL be preserved and written back.

This is the whole point. A file format this old is defined as much by what accumulated in it as by what was
specified: every add-in, every third-party control, every tool that ever touched the project left something
behind. An IDE that keeps only what it recognises is not reading a project, it is rewriting it as its own
subset — and the developer discovers which parts by finding out what stopped working.

#### Scenario: A property on a component the IDE does model
- **WHEN** a component carries a property the IDE does not recognise
- **THEN** the property is written back with the component

#### Scenario: An entire component type the IDE does not model
- **WHEN** a file contains a component of a type the IDE has no model for
- **THEN** the component is written back in place rather than dropped

#### Scenario: VB6's saved Toolbar form (#1088)
- **WHEN** the form in `corpus/inbox-controls/saved/toolbar` is saved, including after a form-caption edit
- **THEN** its carried Toolbar blocks retain `ToolTips`, BorderStyle after `_Version`, HIMETRIC ButtonWidth/ButtonHeight,
  twips placeholder widths and nested ButtonMenus verbatim, and its ImageList companion retains every byte
- **AND** the separate runtime loader reads designed top-level Toolbar button/menu bags under their measured names,
  retaining numeric image indexes and binding the saved ImageList name after all controls are created, including a list
  appearing later in the file; designer editing/rewriting of these bags remains unsupported
- **AND** carried Toolbars SHALL remain view-only, excluded from the Properties component list, including their own
  scalar properties and Buttons, until those edits can be saved faithfully; editing a surrounding form property
  SHALL survive save and reload without changing the carried Toolbar blocks or companion bytes

#### Scenario: Runtime-only MonthView loading (#1095 A)
- **WHEN** a form contains a top-level, non-array `MSComCtl2.MonthView` block
- **THEN** its runtime SHALL create a MonthView with CurrentDate, date bounds and measured scalar settings loaded,
  interpreting StartOfWeek by its low word and exposing Value as its default member
- **AND** the designer SHALL retain the block verbatim and view-only, including the StartOfWeek high word,
  until its file-writing slice can save edits faithfully
- **AND** unsupported own members and saved properties SHALL refuse explicitly rather than supply invented values
- **AND** input, events, drawing, nested and arrayed instances remain pending subsequent slices

#### Scenario: A section left by another tool
- **WHEN** a project file ends in a section belonging to some other tool
- **THEN** that section is written back

#### Scenario: Companion content cited by content the IDE does not model
- **WHEN** a property, or a component type, the IDE has no model for cites a record in the binary companion
- **THEN** the record is written back with it, and the citation is rewritten, companion name included, to
  wherever the record lands

### Requirement: Preserved content SHALL be written back near where it was found
Content preserved verbatim SHALL be written back in a position corresponding to where it was read, as far as
the IDE's own additions and removals allow.

Position is not cosmetic in a format read by other tools: a key that has moved out of its section, or a
component that has moved out of its parent, is a key or component that has changed meaning. Approximating
the original position keeps the file recognisable to whatever wrote it, and keeps a diff readable — a save
that reshuffles a file is a save nobody can review.

#### Scenario: An unrecognised key among recognised ones
- **WHEN** an unrecognised project key sits between recognised keys
- **THEN** it is written back in approximately that position rather than collected at the end

### Requirement: A binary companion SHALL be named for the file it belongs to
Where a file's binary resources live in a companion file, that companion SHALL be named by the convention
belonging to that file's own type.

The convention differs per designer type, and the original product looks for the file the convention names —
nothing else. Writing every companion under one type's extension produces a file the original product does
not look for and one it cannot read, so the resources are lost even though they were written correctly.

#### Scenario: Saving a designer that is not a form
- **WHEN** a designer type with its own companion convention is saved with binary resources
- **THEN** the companion is written under that type's extension, not a form's

### Requirement: A failed save SHALL leave a form and its companion fitting each other
A designer file names each picture and longer text by its place in the companion, so neither is of use beside another version of the
other. A save SHALL have the designer file complete on disk before it replaces or deletes the companion. Where the designer file then
can't be replaced, the save SHALL give the companion back what it held, with the permissions a save keeps, or delete one that wasn't
there, and SHALL fail with the designer file's name (#9013). It SHALL try that again for a moment where another program has the
companion open. Where it can't be given back, and the designer file no longer fits it, a message about the failed save SHALL say so.

What another program has written to the companion since SHALL stay, and so SHALL the new companion where the designer file turns out to
be in place after all, as on a file server that lost its answer. A companion that leads to another computer SHALL be
replaced as ever, and can't be given back. One that can't be read ends the save before anything is replaced (#8945). An end of HexIDE
between the two replacements leaves the new companion beside the old designer file.

#### Scenario: A read-only form whose picture was changed
- **WHEN** a form's picture is changed and saved while its `.frm` is read-only, or open in a program that doesn't let it be replaced
- **THEN** the save fails, the `.frm` and the `.frx` hold what they held before it, and the edit is still unsaved
- **AND** a second save, once the `.frm` can be replaced, writes both

### Requirement: TextBox text in a form companion

A `VB.TextBox` SHALL load up to 65,535 bytes of supported `Text` from a companion record whose declared
length accounts for all of it: a one-byte length, `FF` and a two-byte length, or, after `$`, a four-byte
length, little-endian. A longer or otherwise unreadable record SHALL leave `Text` unset and keep the form
unsaveable, including on Save As ([#6724](https://github.com/hexide-io/HexIDE/issues/6724)).
The reader SHALL also leave `Text` unset and keep the form unsaveable when saving the decoded value
would write a NUL into the designer text ([#6750](https://github.com/hexide-io/HexIDE/issues/6750)).

Saves of text up to 65,535 bytes SHALL follow the forms measured in
[#5843](https://github.com/hexide-io/HexIDE/issues/5843) and
[#6686](https://github.com/hexide-io/HexIDE/pull/6686).
The reader and writer SHALL use the form's ANSI code page for text outside ASCII and count bytes for
the threshold and each length. Reads with no known ANSI code page, UTF-8 forms and byte-for-byte fallback
forms SHALL use ASCII only.
Invalid ANSI bytes SHALL keep the existing unreadable citation outcome and name the code page in the cause.
A save SHALL refuse companion text the form's code page cannot represent. The ANSI rule is measured at
1252 and 932 in [oracle PR #6794](https://github.com/hexide-io/HexIDE/pull/6794).
A CR or LF SHALL put text outside ASCII in a record whatever its length, as it does ASCII, holding the code
page's bytes with the line break, measured at 1252 and 932 in [oracle PR #7018](https://github.com/hexide-io/HexIDE/pull/7018).

#### Scenario: Saving multi-line text
- **WHEN** a multi-line TextBox holds non-empty encodable text within the supported range
- **THEN** the form writes a plain citation, with a one-byte length through 254 bytes and `FF` followed by a two-byte length from 255 bytes
- **AND** multiple records are laid out in control order

#### Scenario: Saving single-line or empty text
- **WHEN** a single-line TextBox holds encodable text within the supported range that has 131 or more bytes or contains a CR or LF
- **THEN** the form writes a dollar-prefixed citation with a four-byte length
- **WHEN** a single-line TextBox holds 130 or fewer bytes with neither CR nor LF, or a multi-line TextBox is empty
- **THEN** the text is quoted in the form and produces no companion record

#### Scenario: Round-tripping a line break in a single-line TextBox
- **WHEN** a single-line TextBox loads text containing CR LF, LF alone, or CR alone from a dollar-prefixed companion record within the supported range, in ASCII or in the form's ANSI code page
- **THEN** saving writes the line break's original bytes in the companion record

#### Scenario: A line break in text outside ASCII
- **WHEN** a TextBox in a form read with an ANSI code page holds text outside ASCII with a CR or LF that the code page can represent
- **THEN** the save writes a companion record of the code page's bytes, the line break included, whatever its length
- **AND** loading that record reads the same text back, and a run reads it whole

#### Scenario: Loading a form with an unreadable TextBox record at run time
- **WHEN** a run loads a form whose TextBox cites a companion record HexIDE cannot decode
- **THEN** form loading refuses and names the TextBox, its `Text` property and the cause, with [#6771](https://github.com/hexide-io/HexIDE/issues/6771) for an encoding refusal and [#6731](https://github.com/hexide-io/HexIDE/issues/6731) for other causes

### Requirement: Captions, tags, tooltips and ComboBox text in a form companion

Whole dollar-prefixed citations for `Caption` on forms, Labels, CommandButtons, Frames, CheckBoxes and
OptionButtons and menus, modelled `ToolTipText`, modelled non-menu `Tag` and editable ComboBox `Text` SHALL load up to
65,535 bytes of supported text when the record is well-formed and the text can be saved without quoting a NUL.
Menu captions from such records SHALL keep the longest prefix within 235 code-page bytes.
Saves SHALL use the single-line TextBox encoding for these strings.

#### Scenario: Loading text stored in a companion
- **WHEN** a supported property cites a whole dollar-prefixed record with a four-byte little-endian length and exactly that many supported bytes
- **THEN** the property holds the decoded text up to the menu caption limit where it applies. [Oracle PR #6699](https://github.com/hexide-io/HexIDE/pull/6699), [oracle PR #6747](https://github.com/hexide-io/HexIDE/pull/6747), [oracle PR #6794](https://github.com/hexide-io/HexIDE/pull/6794)

#### Scenario: Round-tripping a cited line break
- **WHEN** a supported property's dollar-prefixed record holds CR LF, LF alone or CR alone, with ASCII or with text in the form's ANSI code page ([oracle PR #7018](https://github.com/hexide-io/HexIDE/pull/7018))
- **THEN** the property holds the decoded text, including the line break
- **AND** the save writes a dollar-prefixed citation and a four-byte length followed by the original text bytes

#### Scenario: Saving a single-line value at the threshold
- **WHEN** a supported string value has 131 or more bytes and fits the supported range
- **THEN** the save writes a dollar-prefixed citation and a four-byte length followed by the text bytes
- **WHEN** the value has 130 bytes with neither CR nor LF
- **THEN** the save quotes it in the form

#### Scenario: A menu caption exceeds 235 bytes
- **WHEN** a menu's dollar-prefixed `Caption` record decodes to text whose byte count in the form's code page exceeds 235
- **THEN** the menu holds the longest whole-character prefix that fits in 235 bytes
- **AND** the save writes a dollar-prefixed record with a four-byte length followed by the prefix's bytes. [#7021](https://github.com/hexide-io/HexIDE/issues/7021)

#### Scenario: A short cited value saves quoted
- **WHEN** a supported property loads a dollar-prefixed record holding `abcd`
- **THEN** the property holds `abcd` and the save writes it quoted in the form with no record for it

#### Scenario: Accepting a decoded record that can be saved
- **WHEN** the writer can encode the decoded text as a companion record or quote it with no NUL
- **THEN** the reader loads the text
- **WHEN** the record cannot be decoded or when quoting the decoded text would write a NUL
- **THEN** a dollar-prefixed `Caption` or `Tag` stays unset and its line and record are carried through save
- **AND** an unreadable `ToolTipText` or ComboBox `Text` stays unset and keeps the form unsaveable
- **AND** a run refuses an unreadable `Caption` or editable ComboBox `Text` during form load and names the cause ([#6731](https://github.com/hexide-io/HexIDE/issues/6731))

#### Scenario: Reading a Tag from an unreadable citation
- **WHEN** a run loads a form whose `Tag` cites a record HexIDE cannot decode, including a carried dollar-prefixed record
- **THEN** the form loads and the read refuses with the control, property and cause, even under `On Error Resume Next`
- **AND** a Locals read shows the refusal as that property's error and leaves the run going

#### Scenario: Assigning a value before reading it
- **WHEN** a running program assigns `Tag` or `ToolTipText` before using the property with an unreadable citation
- **THEN** the assignment clears the mark and later reads or hovers use the assigned value

#### Scenario: Hovering over a control whose ToolTipText has an unreadable citation
- **WHEN** a pointer hover would show a marked `ToolTipText` in a running form
- **THEN** the run reports the same refusal as a property read and the tooltip stays closed

#### Scenario: A carried FlatScrollBar cites a Tag or ToolTipText
- **WHEN** a carried FlatScrollBar has a whole plain or dollar-prefixed citation for `Tag` or `ToolTipText`
- **THEN** the runtime marks the property unreadable because it does not read the record for this control
- **AND** a read or tooltip hover refuses with the control, property and cause until the program assigns the property ([#6782](https://github.com/hexide-io/HexIDE/issues/6782))

#### Scenario: A cited Dropdown List's Text
- **WHEN** a ComboBox with `Style = 2` cites a companion record for its `Text`
- **THEN** `Text` stays unset and the form is unsaveable, even when the style line follows the citation
- **AND** the running Dropdown List ignores the saved `Text`, as for quoted text in [#926](https://github.com/hexide-io/HexIDE/issues/926)

### Requirement: Refuse a save that would quote a line break or NUL

When HexIDE's VB6 designer writer would emit a CR, LF or NUL inside a quoted property value, the IDE
SHALL refuse the entire save or Make before writing any file. The refusal SHALL name every affected
form or designer module, control, and property, including the index of a control-array element and the
project name for duplicate form names. Save As SHALL check after the path is chosen. This save rule
protects the files until HexIDE writes these values as VB6 does, which the [measurements](../../../docs/vb6-fidelity-oracle/a-caption-tag-tooltiptext-or-combobox-text-in-the-frx.md) now describe. [#6687](https://github.com/hexide-io/HexIDE/issues/6687), [#6771](https://github.com/hexide-io/HexIDE/issues/6771)

#### Scenario: A line break beyond the companion codec's range
- **WHEN** a user saves a caption or TextBox text outside ASCII that contains a line break in a form read as UTF-8 or byte for byte, which has no ANSI code page for a record, so the text would be written quoted
- **THEN** the save refuses with the affected property's name and leaves the files untouched

#### Scenario: A line break in a menu caption
- **WHEN** a menu's caption contains ASCII text with CR or LF within the supported size
- **THEN** the save writes a dollar-prefixed companion record for the caption

#### Scenario: A quoted NUL
- **WHEN** a short caption or single-line TextBox value containing a NUL would be quoted
- **THEN** the save refuses and names its location

#### Scenario: A quoted NUL beside a companion record
- **WHEN** the designer renders a quoted NUL beside a companion citation for a dirty check, header refresh or recovery copy
- **THEN** the render preserves the quoted value and places the companion citation
- **AND** a save still refuses before writing either file

#### Scenario: A value that the writer does not quote
- **WHEN** a line break or NUL is written in a companion record, or an omitted property such as Dropdown List `Text` contains one
- **THEN** the quoted-text check allows the save

### Requirement: A save SHALL NOT be able to destroy the previous version
Writing a file SHALL be arranged so that the previous content survives intact until the new content is
complete. Where a designer file has a binary companion, the two SHALL be treated as one artifact: a save
SHALL write both halves or neither, and SHALL decide which before either is written.

Interrupted writes happen — a crash, a full disk, a killed process — and the file being written at that
moment is the one the developer cares about most. Writing in place means the interruption lands in the
middle of their source file; completing the write elsewhere first means the worst outcome is a leftover
temporary file next to an intact original.

A companion is not a separate file that happens to sit alongside. Each record's offset is simply where it
landed, and the designer file cites those offsets, so the citations are meaningful only against the exact
companion produced with them. Writing one half without the other leaves citations addressing a partition
that no longer exists — and because a file's faithfulness is re-derived from its own citations, the result
reopens as reproducible. The markers that would have flagged it are the ones that were overwritten.

Two halves cannot be committed to disk in one indivisible step, so the order SHALL be chosen for what an
interruption leaves behind. Writing the companion first leaves the previous designer file, whose citations
may overrun the new companion and be refused on the next load. Writing the text first leaves citations that
resolve inside the larger stale companion — to the wrong records, with nothing to indicate it. An
interrupted save SHALL fail towards the outcome the developer is told about.

#### Scenario: An interrupted save
- **WHEN** a save is interrupted before it completes
- **THEN** the file on disk is still the previous version, unmodified

#### Scenario: A file the IDE will not write
- **WHEN** a designer file cannot be written faithfully
- **THEN** neither it nor its companion is modified, and the developer is told which file and why

#### Scenario: An interrupted save of a designer file and its companion
- **WHEN** a save is interrupted between the two halves
- **THEN** what remains on disk is a pair whose mismatch is detected on the next load, rather than one that
  reads as correct

#### Scenario: A companion the designer file does not reference
- **WHEN** a save produces no binary content for a designer file that cited none
- **THEN** any companion beside it is left alone, because it holds content this file never referenced

#### Scenario: One record referenced by two properties
- **WHEN** more than one property cites the same companion content
- **THEN** it is written once, and both citations address the copy that was written

### Requirement: The IDE SHALL refuse to save a file it cannot reproduce
Where the IDE knows it would not reproduce a file faithfully, it SHALL leave the file on disk untouched and
SHALL tell the developer why, rather than writing a version it knows to be wrong. This SHALL hold wherever
that file would be written, **including a new location**.

Refusing is the honest response to an incomplete implementation, and it is what makes an incomplete one safe
to put in front of people. The alternative is a save that appears to succeed and produces a file the
original product cannot open — silent, discovered later, unrecoverable if it has been committed over the
original. A refusal is none of those things: nothing is lost, and the developer learns immediately what the
IDE cannot yet handle.

Saving to a new location is not a safe middle ground, and the IDE SHALL NOT treat it as one. The copy
carries the loss — content the IDE could not reproduce is absent from it — and because a file's
faithfulness is re-derived from the file itself, the copy then reads as reproducible. The very markers that
caused the refusal are what went missing, so nothing remains to raise it again: the copy opens without a
warning, edits freely, and saves over itself. A refusal the developer could have recovered from becomes a
file that looks correct and is not.

#### Scenario: Saving a file the IDE would not reproduce
- **WHEN** a save is requested for a file the IDE knows it cannot reproduce
- **THEN** the file on disk is unchanged and the developer is told which file and why

#### Scenario: Several such files in one save
- **WHEN** a save covers several such files
- **THEN** they are reported together rather than one prompt at a time

#### Scenario: A single file saved on its own
- **WHEN** one such file is saved outside a batch
- **THEN** the developer is told at that moment, and that refusal is not reported again during a later save

#### Scenario: Saving elsewhere
- **WHEN** the developer saves such a file to a new location
- **THEN** it is refused there too, and no destination is asked for, because the copy would carry the loss

### Requirement: A file the IDE will not save SHALL be presented as read-only
Where the IDE would refuse to save a file, its editing surfaces SHALL be read-only and SHALL state the
reason, while remaining open for viewing. It SHALL remain runnable unless it holds a control the engine
cannot create or a data-bound control, which is refused when it is run (see `interpreter-core`).

Discovering the refusal at save time means discovering it after the work is done. A developer who has spent
an hour on a form and is then told it cannot be written has lost the hour — and the refusal, which exists to
protect them, is what took it. Saying so up front turns the same limitation into something they can plan
around, and keeping the file viewable and runnable preserves the reason they opened the IDE at all.

The exception is a control the engine cannot create or a data-bound control (#859). Leaving out a control or
its binding runs a different program: an absent control is not found by code, and an unbound control shows
its design-time value instead of the current record. That is a
wrong result rather than a late error, so such a form is refused when it is run, and stays viewable
(hexide-io/HexIDE#857).

#### Scenario: Opening such a file
- **WHEN** a file the IDE would refuse to save is opened
- **THEN** its editors are read-only and state why

#### Scenario: An invisible UserControl has no complete recorded extents
- **WHEN** a form holds an InvisibleAtRuntime UserControl missing `_ExtentX` or `_ExtentY`
- **THEN** the designer opens read-only and the form records the missing-extents save-fidelity reason
- **AND** dirty checks and other read-only serialization do not throw
- **AND** saving is refused without changing the file or inventing extents

#### Scenario: Running a project containing one
- **WHEN** a project containing such a file is run, and the file holds neither a control the engine cannot create
  nor a data-bound control
- **THEN** it runs

#### Scenario: Running a form holding a control the engine cannot create
- **WHEN** a project is run whose form holds a control the engine cannot create or a data-bound control
- **THEN** that form is refused when it is built to run, naming the control, and it can still be opened and viewed

### Requirement: Round-trip fidelity SHALL be measured against real projects
Fidelity SHALL be assessed by reading and rewriting real VB6 projects and comparing the result against the
originals, not by tests over content the IDE authored itself.

A test written against the IDE's own output only proves it is self-consistent. Everything this capability
exists to protect — the accumulated content, the conventions nobody wrote down, the things the original
product emits but never documents — is present only in files the original product actually produced. The
sample projects shipped with VB6 are the accessible corpus of exactly that, which makes them the measure.

#### Scenario: Assessing fidelity
- **WHEN** round-trip fidelity is assessed
- **THEN** it is measured over real VB6 projects, comparing rewritten files against the originals

### Requirement: Structure the IDE does model SHALL survive a round-trip
Where a file expresses a hierarchy among the things the IDE models, the IDE SHALL write that hierarchy
back as a hierarchy. Reading a nested structure and writing a flat one SHALL be treated as data loss, not
as formatting.

The existing requirements cover content the IDE does *not* understand, which it carries verbatim. This is
the opposite case and the more dangerous one: the IDE understood the components perfectly well and lost
the relationship between them. A menu tree written back flat is not a cosmetic difference — every item
becomes a top-level menu, which is a different program.

#### Scenario: A nested menu
- **WHEN** a form whose menus are nested is loaded and saved
- **THEN** the saved file expresses the same nesting

#### Scenario: Depth beyond one level
- **WHEN** a menu contains a submenu which itself contains items
- **THEN** every level is written back at its original depth

### Requirement: The refusal gate SHALL narrow as reproduction improves
Where the IDE becomes able to reproduce a structure it previously could not, the refusal gate SHALL stop
firing for that structure, and SHALL continue to fire for the structures still unreproducible.

A gate that stays shut after the reason for it is fixed is as wrong as one that never closed — it holds
files read-only for a defect that no longer exists, and it teaches developers that the read-only state is
arbitrary. Narrowing it in the same change that fixes the underlying defect is what keeps the gate
meaningful.

#### Scenario: A form whose only nesting is menus
- **WHEN** such a form is loaded, once menu nesting round-trips
- **THEN** it is editable and saveable

#### Scenario: A form with a populated container
- **WHEN** such a form is loaded
- **THEN** it is editable and saveable

#### Scenario: A structure still not reproduced
- **WHEN** a form holds a control nested under a class that cannot contain one
- **THEN** it is presented read-only

### Requirement: A container's children SHALL be written back inside their container
Where a file expresses a control as a child of a container, the IDE SHALL write it back inside that
container rather than as a sibling of it.

The existing structure requirement was written for menus and is satisfied by them; this states the harder
half. It matters more than menu nesting because the original product does not defend against getting it
wrong: a file that nests a control under a class which cannot contain one is accepted without complaint and
the control is silently re-parented somewhere else. A flattened file therefore does not fail loudly in VB6 —
it opens, and the form is quietly a different form.

#### Scenario: A control inside a container
- **WHEN** a form with a control inside a container is loaded and saved
- **THEN** the saved file expresses that control inside the same container

#### Scenario: Containers within containers
- **WHEN** a container is itself a child of another container
- **THEN** every level is written back at its original depth

### Requirement: A child's position SHALL be interpreted relative to its container
Where a control is a child of a container, the IDE SHALL treat its stored position as measured from that
container's own origin, in every layer that reads or writes it.

The file measures a child from its container, and a container is free to move — the tab-switching idiom in
the original product's own templates parks a page off-screen and brings it back by assigning the container's
position. A layer that reads a child's stored position as a distance from the form therefore draws it in the
wrong place, and a layer that writes one back as such corrupts it. The two failures are the same mistake in
opposite directions, which is why no layer may hold the assumption privately.

#### Scenario: A child of a container parked off-screen
- **WHEN** a container is positioned outside the visible form and holds children
- **THEN** its children are drawn with it rather than at the equivalent distance from the form

#### Scenario: Moving a child in the designer
- **WHEN** the developer moves a control that is inside a container
- **THEN** what is written back is its position relative to that container

### Requirement: Unreproducible binary content SHALL hold a file read-only
Where a file cites binary content the IDE cannot reproduce, because the cited content did not reach the model,
the IDE SHALL treat that file as one it cannot reproduce. Content cited by a property or component the IDE
does not model is carried with it, so that alone is no longer such a case
([#60](https://github.com/hexide-io/HexIDE/issues/60)).

The reference is what is lost, not the bytes: the companion file is left alone by a separate guard, so the
image survives on disk while the property pointing at it does not. That is a save which looks successful and
silently strips a control's picture, which is the same class of failure as flattening. Recognising it widens
the refusal before the container work narrows it — the count of refused files gets worse before it gets
better, and that is the correct direction, because a refusal is recoverable and a silent strip is not.

Whether the citation was honoured SHALL be judged against **what the file itself cites**, not against what
the companion yielded. A count taken from the companion cannot see a companion that is absent — there is
nothing to count — nor one that is truncated, where the unreachable offset is dropped from both sides at
once and they agree at a number lower than the file actually cites. The citations are in the file being
opened, so they can be counted whatever became of the file beside it.

#### Scenario: A property the IDE does not model referencing a companion blob
- **WHEN** such a file is loaded and the cited content is in the companion
- **THEN** the property is carried with that content, and the file is not held read-only on that account

#### Scenario: A modelled property referencing a companion blob
- **WHEN** the referencing property is one the IDE does model and the cited content reached the model
- **THEN** the file is not held read-only on that account

#### Scenario: A citation that cannot be honoured
- **WHEN** a file cites companion content that did not reach the model, because the companion is absent or
  too short to hold the cited offset
- **THEN** the file is presented read-only, however ordinary the property carrying the citation

#### Scenario: Two properties citing one offset
- **WHEN** more than one property cites the same companion offset
- **THEN** it counts once, so sharing content is not mistaken for a shortfall

### Requirement: A carried file SHALL round-trip without becoming source
The deserializer SHALL recognise the project-file key for a carried file, and SHALL place such an entry in a
collection separate from the compiled modules. A carried file SHALL NOT appear among the modules under any
circumstance.

This is a structural guarantee rather than a defensive one. Every operation that could damage a non-code
file — execution, extension-based rename on save, the module header writer — iterates the module collection.
Absence from that collection is what makes the damage unreachable; a guard at each site is something a later
change forgets to add.

Because the key is now recognised rather than falling through as an unknown line, it SHALL be counted on read
and re-emitted through the same counter on write. A key promoted from unknown to known that is not counted on
both sides shifts the position of every unknown line after it.

#### Scenario: A project carrying non-compiled files is re-saved untouched
- **WHEN** a project holding carried files is read and written back with no change
- **THEN** the output is byte-identical to the input, including any unknown lines that followed a carried entry

#### Scenario: A carried entry names no member name
- **WHEN** an entry uses the key that carries a path but no name field
- **THEN** the member's name is derived from the filename

### Requirement: A non-source file on a code line SHALL be reclassified, and its line preserved
Where an entry on a module or class line names a file that is not VB6 source, the deserializer SHALL treat it
as a carried file, and SHALL preserve that entry's original line to be re-emitted verbatim.

Both halves are required and they answer different risks. Reclassifying prevents the file being treated as
source and rewritten with a module header on the next save. Preserving the line prevents the opposite fault:
reclassification is an inference about intent, and silently editing a developer's project file on the
strength of an inference is a larger liberty than declining to. The line SHALL change only when the project's
membership actually changes, or when the project file is written in another folder, where only its path changes
(see "A kept member's line SHALL name the same file from wherever the project file is written").

A file with no extension SHALL NOT be reclassified on read. The project already claims it is source, and
reclassifying something that cannot be classified is a guess stacked on a guess.

#### Scenario: A document on a module line
- **WHEN** a module or class entry names a file that is not VB6 source
- **THEN** it becomes a carried file, and re-saving emits its original line unchanged

#### Scenario: Source on a module line
- **WHEN** a module or class entry names VB6 source, or a file with no extension
- **THEN** it remains a module

#### Scenario: A file the developer adds
- **WHEN** a carried file joins the project through the IDE rather than by being read
- **THEN** it is written using the project file's own key for a carried file

### Requirement: A path inside a project file SHALL be a Windows path on every host
Paths held in a project file SHALL be read and written as backslash-separated regardless of the host the IDE
is running on. The serializer SHALL emit backslashes for every member path; the deserializer SHALL preserve
the value verbatim, and SHALL derive a member's name from it using backslash and forward slash as separators.
Conversion to the host's separator SHALL happen only where a path is resolved against the filesystem, and
SHALL NOT affect what is written back.

A project file is a Windows-native format. The host path API answers about the *host* filesystem, so it is
the wrong tool for these strings: where a backslash is an ordinary filename character, deriving a name yields
the whole path and a carried file is named after its own directory, while relativising on write yields
forward slashes that go into a file which must contain backslashes. Both faults are silent — each produces a
value that still looks like a path — and neither is reachable on a Windows development machine.

Tests covering this SHALL express their expectations about project-file content as literal backslashed
strings, never by composing them with a host path API. An expectation built from the host follows whichever
machine runs it, and so certifies the defect on the platform where it matters rather than catching it.

#### Scenario: A member in a subdirectory is written
- **WHEN** a project holding a member in a subdirectory is saved
- **THEN** the emitted path uses backslashes, whatever host performed the save

#### Scenario: A member in a subdirectory is read back
- **WHEN** a project file naming a member in a subdirectory is read
- **THEN** the stored relative path is the backslashed value exactly as it appeared in the file

### Requirement: A source file SHALL be written back in the encoding it was read in

The IDE SHALL record, for each VB6 source file it reads (`.vbp`, `.vbg`, `.frm`, `.bas`, `.cls`, `.ctl`,
`.pag`), the encoding it was read in, and SHALL write the file back in that encoding, including a UTF-8
byte-order mark when the file had one. It SHALL NOT change a file's encoding to accommodate an edit, and
SHALL NOT re-encode text that was not edited.

#### Scenario: Accented bytes that also form valid UTF-8 survive an unrelated edit

- **GIVEN** a module without a byte-order mark whose only non-ASCII bytes are `C3 A9`, read in Windows-1252
- **WHEN** an ASCII line is edited and the module is saved
- **THEN** the bytes `C3 A9` are written back unchanged

#### Scenario: A byte-order mark survives a save

- **GIVEN** a module that begins with a UTF-8 byte-order mark
- **WHEN** it is edited and saved
- **THEN** the saved file still begins with the byte-order mark

#### Scenario: A UserControl keeps its encoding whichever half is saved

- **GIVEN** a `.ctl` that begins with a UTF-8 byte-order mark
- **WHEN** it is saved from its designer, or with its project
- **THEN** the saved file still begins with the byte-order mark

### Requirement: A file the host's code page cannot read SHALL still load and save back unchanged

When a source file's bytes cannot be decoded in the host's ANSI code page, or would not encode back to the
same bytes, the IDE SHALL still load the file, reading each byte as the Latin-1 character with that value. It
SHALL warn, naming the file, and SHALL write the file back byte-for-byte when it is saved unedited. This SHALL
apply when a project is opened, when an existing file is added, and when a file changed outside the IDE is
reloaded.

#### Scenario: A Western file on a double-byte host

- **GIVEN** a host whose ANSI code page is 932, and a module containing the byte `E9` followed by a line break
- **WHEN** its project is opened
- **THEN** the module is part of the project, a warning names it, and saving it unedited writes the same bytes

#### Scenario: A byte-order mark over text that is not UTF-8

- **GIVEN** a module that begins with a UTF-8 byte-order mark followed by Windows-1252 text
- **WHEN** its project is opened and saved without edits
- **THEN** the module's header is recognised, and the saved file is byte-identical to the original

#### Scenario: A file recorded as UTF-8 is replaced by an ANSI revision

- **GIVEN** a module read as UTF-8, which an external tool replaces with bytes that are not valid UTF-8
- **WHEN** the IDE reloads it
- **THEN** the reload succeeds and shows the new content, and the next save does not write the old content

### Requirement: On Windows set to UTF-8, sources SHALL use the user locale's ANSI code page

On Windows set to code page 65001, the default for reading and writing VB6 sources SHALL be the user
locale's ANSI code page. If Windows supplies no usable user locale or that locale has no ANSI table, the
IDE SHALL use Windows-1252. Existing per-file encoding rules still apply. Saved List records in `.frx`
files SHALL use the source code page. The runtime still selects its own ANSI code page for operations
such as program file I/O. See the [#845 decision](https://github.com/hexide-io/HexIDE/issues/845) and the
[VB6 measurements](../../../docs/vb6-fidelity-oracle/vb6-on-windows-set-to-code-page-65001.md).

#### Scenario: A Japanese user edits a module on Windows set to UTF-8

- **GIVEN** Windows uses code page 65001, the user locale is `ja-JP`, and a module uses the default source encoding
- **WHEN** the module is opened, edited and saved
- **THEN** HexIDE reads and writes the module in code page 932

### Requirement: A project member that fails to load SHALL keep its line in the project file

When a form or module named in a project file cannot be loaded, for any reason, the IDE SHALL keep that
member's line and SHALL write it back on save, as it does for a member whose file is missing. Saving the
project SHALL NOT remove a member the IDE failed to load.

#### Scenario: A member that throws during load

- **GIVEN** a project whose module fails to load
- **WHEN** the project is opened and saved
- **THEN** the saved project file still names that module

### Requirement: A designer whose two names disagree SHALL open under its Begin line's name, with a warning

Where the designer block of a form, UserControl or PropertyPage names it differently from its `Attribute VB_Name`,
even in case alone, the IDE SHALL name it by the designer block, SHALL say so as the project opens, and SHALL make
`VB_Name` agree, leaving it edited so that its next save writes the agreement. This is what VB6 does.

#### Scenario: VB_Name names another form

- **GIVEN** a form whose designer block says `frmRenamed` and whose `VB_Name` says `Form1`
- **WHEN** its project is opened
- **THEN** the form is called `frmRenamed`, a warning names its file and that name, and its `VB_Name` says `frmRenamed`
- **AND** the form has unsaved changes until it is saved

#### Scenario: The names agree

- **WHEN** a form whose two names agree is opened
- **THEN** nothing is said and the form has no unsaved changes

### Requirement: A UserControl or PropertyPage SHALL be named by its designer block

The IDE SHALL name a UserControl or PropertyPage by its designer block's `Begin` line, whatever its file or its
`Attribute VB_Name` says, as VB6 does. A form that names the control as VB6 does SHALL find it, and one that names it
by its file SHALL NOT, as in VB6.

#### Scenario: A control whose file is named otherwise

- **GIVEN** `Gauge.ctl`, whose designer block names it `ctlDial`, in a project called `probe`
- **WHEN** the project is opened
- **THEN** the control is called `ctlDial`, and a form's `Begin probe.ctlDial` is that control
- **AND** a form's `Begin probe.Gauge` names no control, and is kept as the file had it

### Requirement: A kept member's line SHALL name the same file from wherever the project file is written

When a project file is written in a folder other than the one it was read from, each line the IDE keeps for a
member it did not load, each carried file's preserved original line, and the paths of a designer, the resource
file, the build folder and a reference's library SHALL name the same file from the new folder, in the line's own
shape. The help file's path SHALL be written as it was read, as SHALL every path in the folder it was read from,
and one that names a drive or starts at a root.

#### Scenario: Save Project As to another folder

- **GIVEN** a project, read from one folder, whose form's file is missing
- **WHEN** the project file is saved to another folder
- **THEN** the form's line names its file by a path from the new folder
- **AND** a later save from the new folder names it the same way

#### Scenario: A resource file and a help file

- **GIVEN** a project file holding `ResFile32="res\probe.res"` and `HelpFile="help\probe.hlp"`
- **WHEN** it is saved one folder deeper
- **THEN** it holds `ResFile32="..\res\probe.res"` and `HelpFile="help\probe.hlp"`

#### Scenario: Saved where it was read

- **GIVEN** a project holding kept member lines
- **WHEN** the project file is saved in the folder it was read from
- **THEN** each kept line is written exactly as it was read

### Requirement: A project's description SHALL be read from and written to its project file as VB6 writes it

The IDE SHALL read a project file's `Description` line into the project's description. It SHALL write a description
that is not empty as `Description="..."`, with a quote inside doubled, after `HelpContextID`, or after `Name` when
there is none, and SHALL write no line for an empty one. That is what VB6's own Save Project As writes (#42). A
file's own `Description` line SHALL stay where it was read.

#### Scenario: A description typed into a project read without one

- **GIVEN** a project file holding `Name="probe"`, `HelpContextID="0"` and `CompatibleMode="0"`, and no description
- **WHEN** a description `Orders` is set and the project is saved
- **THEN** the file holds `Description="Orders"` between `HelpContextID="0"` and `CompatibleMode="0"`

#### Scenario: A description with a quote in it

- **GIVEN** a project file holding `Description="He said ""hi"""`
- **WHEN** it is read and saved
- **THEN** the project's description is `He said "hi"`, and the line is written as it was read

#### Scenario: A description cleared

- **GIVEN** a project file holding a `Description` line
- **WHEN** the description is cleared and the project is saved
- **THEN** the file holds no `Description` line

### Requirement: A line of VB6 source SHALL end where VB6 ends it

Every reader of a module's or a form's lines SHALL end a line at `\r\n`, at a lone `\r` and at a lone `\n`, as VB6's
compiler and the code window do (#1020). That includes the header split, the `VB_Name` retarget, the read-only regions
and the guard. A save SHALL write every line of code it read.

#### Scenario: A module whose lines end with a lone CR

- **GIVEN** a `.bas` whose every line, its `Attribute VB_Name` line included, ends with a lone CR
- **WHEN** its project is opened and saved
- **THEN** the file holds every line it held, each ending CRLF

#### Scenario: A stray CR between two lines

- **GIVEN** a CRLF `.bas` whose `Attribute VB_Name` line ends with a lone CR, followed by `Option Explicit`
- **WHEN** it is saved
- **THEN** `Option Explicit` is still in the file, on a line of its own

#### Scenario: An attribute under a blank line made by a lone CR

- **GIVEN** `Public Sub Foo()` ending with a lone CR and then a CRLF, followed by `Attribute Foo.VB_Description`
- **WHEN** the code window reads the attribute line
- **THEN** it describes no member, as VB6 binds it to none

### Requirement: VB6 designer and project files SHALL save with CRLF throughout

The VB6 designer reader SHALL convert code line endings to CRLF when loading a `.frm`, `.ctl` or `.pag`.
The designer writer SHALL append the model's code verbatim. The VB6 writer SHALL use CRLF in designer
headers and `.vbp` output, including project extension sections. It SHALL retain quoted value contents
and companion record bytes. [#6858](https://github.com/hexide-io/HexIDE/issues/6858)

#### Scenario: An LF-only designer or project file is opened and saved

- **WHEN** HexIDE reads an LF-only `.frm`, `.ctl`, `.pag` or `.vbp`
- **THEN** the file opens without unsaved changes
- **AND** every line ending is CRLF when HexIDE saves it

#### Scenario: The developer is told that line ends changed

- **GIVEN** an open project with LF-only files
- **WHEN** a save first writes some of them, with CRLF
- **THEN** a message names those files and says why, after they are written (#8336)
- **AND** it comes once for a project, also when that is opened again in a later session
- **AND** a save on the way out, as the project or HexIDE closes, leaves it to another save
- **AND** an automation caller gets it in every such reply, and no message box

#### Scenario: A companion record contains an LF byte

- **WHEN** HexIDE saves a form with a companion record containing an LF byte
- **THEN** the record retains that byte

### Requirement: A project file SHALL NOT be written without a member that has no file

When an operation would write a project file while one of the project's forms or modules has never been saved
and is not saved by the same operation, the IDE SHALL refuse the whole operation before writing anything, and
SHALL name those members. A close that asked for the save SHALL leave the project open.

Such a member would be left out of the file. Were it the startup form, VB6 would build the file in silence
into a program that starts at `Sub Main` (#497).

#### Scenario: Closing with the project chosen and its new form not

- **GIVEN** a new project whose startup form `Form1` has never been saved
- **WHEN** it is closed, and only the project is chosen to be saved
- **THEN** nothing is written, the warning names `Form1`, and the project stays open

#### Scenario: A saved project that gains a form with no file

- **GIVEN** a saved project to which the Project Explorer has added `Form1`, which has no file yet
- **WHEN** it is closed, and everything the prompt lists is saved
- **THEN** the prompt lists the project as well as `Form1`, and the saved project file lists `Form1`

### Requirement: Files earlier versions of the IDE wrote as UTF-8 SHALL be read as UTF-8

Earlier versions of the IDE wrote a source file as UTF-8 without a byte-order mark exactly when its text held
a character above U+00FF. A file without a byte-order mark whose bytes are valid UTF-8 and decode to at least
one character above U+00FF SHALL therefore be read as UTF-8, and SHALL be written back as UTF-8 without a
byte-order mark. A file without such a character SHALL be read in the host's ANSI code page even when its
bytes are valid UTF-8.

#### Scenario: A module an earlier version saved with a curly quote

- **GIVEN** a module without a byte-order mark holding `“café”` encoded as UTF-8
- **WHEN** its project is opened
- **THEN** the module reads `“café”`, and saving it unedited writes the same bytes

#### Scenario: Accented text alone is not taken as UTF-8

- **GIVEN** a module without a byte-order mark whose only non-ASCII bytes are `C3 A9`
- **WHEN** its project is opened on a Windows-1252 host
- **THEN** the module reads `Ã©`, not `é`

### Requirement: A project SHALL record UTF-8 that detection cannot infer

When saving a project, a source member retained as UTF-8 without a byte-order mark whose text has no
character above U+00FF SHALL have a `path=utf-8` entry in a trailing `[HexIDE]` section of the `.vbp`.
The path SHALL be the path used by the member's project item line, including after Save As. No entry
SHALL be written for a member with a BOM, a character above U+00FF, or another encoding. Other tools'
trailing sections SHALL be preserved, and the section SHALL follow every standard project key.

A fresh open SHALL try that project's record after the encoding last read in and before the host's code
page. The record SHALL apply only if strict decoding and encoding reproduce the bytes. A shared member
SHALL follow the record of the project being opened. Source bytes SHALL NOT gain a BOM for this purpose.
Whether VB6's File → Save Project retains the section is unmeasured; `/make` accepting trailing sections
does not establish save behaviour.

The same trailing `[HexIDE]` section SHALL store a project's VBA7 target as `VbaBitness=32` or
`VbaBitness=64` (#4245). The loader SHALL expose it on the Core project definition. No key SHALL be
written for the default VB6 target, so an otherwise unchanged VB6 project retains its bytes. Changing
or clearing the target SHALL replace or remove its previous key while retaining encoding records and
unknown keys. A `VbaBitness` value other than 32 or 64 SHALL read as no target and SHALL be written back
verbatim. This is HexIDE metadata, not a claim about VBA's native project format.

The section SHALL also store `Targets=RDCore` when the project selects that predefined conditional
constants table ([#4821](https://github.com/hexide-io/HexIDE/issues/4821)). This key SHALL select the
predefined `#If` constants and RDCore's run-time additions to VB6
([#4967](https://github.com/hexide-io/HexIDE/issues/4967), interpreter-core), and SHALL NOT select the engine that
runs the project. An absent key SHALL retain the normal
VB6 or VBA7 selection. A known target SHALL survive a fresh open, and clearing it SHALL remove only that
key. The key SHALL be `Targets`, plural, and its value a list separated by `;`, so that naming several targets
needs no second key. A value naming exactly one known target SHALL select it; a list of more than one, an unknown
value, and the singular key `Target` SHALL read as no target and SHALL be preserved verbatim on save. Existing VB6
content outside the owned metadata SHALL retain its bytes, and encoding records SHALL remain intact.

The section SHALL NOT store a `Win64OnlySetOnWindows` setting
([#5036](https://github.com/hexide-io/HexIDE/issues/5036)). An existing line SHALL be ignored and
preserved verbatim as an unknown key, including its position, comments and surrounding order.
Constants SHALL follow the IDE-wide setting instead.

#### Scenario: A predefined constants target survives a fresh open
- **WHEN** a project with `Targets=RDCore` is saved and freshly opened
- **THEN** its run and default code-window greying use that target's table for the host
- **AND** the interpreter remains the run engine when it was selected before

#### Scenario: A VBA7 target survives a fresh open
- **GIVEN** a project whose VBA7 target is 64-bit
- **WHEN** it is saved and freshly opened
- **THEN** its trailing `[HexIDE]` section has `VbaBitness=64` and the project retains that target
- **AND** a project with no target writes no bitness key

#### Scenario: An edit removes the UTF-8 signature
- **GIVEN** a BOM-less UTF-8 module holding `' café 日本`
- **WHEN** its code becomes `' café` and the project is saved and freshly opened
- **THEN** its `.vbp` records its member path as `utf-8` and the module reads as `' café`
- **AND** its file remains UTF-8 without a BOM

#### Scenario: Detection becomes sufficient again
- **GIVEN** a member with an encoding record
- **WHEN** a character above U+00FF is added and the project is saved
- **THEN** the redundant record is removed

#### Scenario: An external editor replaces the recorded file with ANSI
- **GIVEN** a member recorded as UTF-8 whose bytes no longer decode strictly as UTF-8
- **WHEN** the project is freshly opened
- **THEN** decoding continues to the host's code page and the byte-for-byte fallback as before

### Requirement: An edit the file's encoding cannot hold SHALL be refused the same way on every save path

When a document holds a character its encoding cannot represent, the IDE SHALL refuse to save it rather than
convert the file or substitute the character, and SHALL name the document and its code page. It SHALL check
every file an operation would write before writing any of them. This SHALL hold for Save, Save As, Save
Project, Make, adding a new form or module, and saves requested through the automation server. An automation
caller SHALL receive the refusal in its reply, naming the document, the code page and the first character
that cannot be held, and SHALL NOT be left waiting on a dialog.

#### Scenario: Make with a form the code page cannot hold

- **GIVEN** a form whose caption holds a character outside the project's code page
- **WHEN** the project is made
- **THEN** no file is written, and the refusal names the form and the code page

#### Scenario: An automation save

- **GIVEN** a module read in Windows-1252
- **WHEN** an automation caller sets its content to text containing `→` and saves
- **THEN** the reply says the save was refused, naming the module, code page 1252 and `→`, and no dialog is shown

### Requirement: A save SHALL keep a file's permissions on Linux and macOS

Where a save replaces a file on Linux or macOS, the new file SHALL be made with the read, write and execute permissions of
the one it replaces, less what the account's umask takes from any new file (#8753). When it takes the old one's place, it
SHALL NOT have a permission the old one didn't have. A recovery copy SHALL be made in the same way from the file it's a copy
of. A file that wasn't there before SHALL have the account's defaults. The folders HexIDE makes for its own use, for a crash
backup, a project with no home yet and the sources File > Make packages, SHALL be for the account that runs it. A drive that
keeps no permissions SHALL NOT make a save fail.

#### Scenario: Save a module

- **GIVEN** a module's file with the permissions 640 on Linux, and the umask 022
- **WHEN** the user saves the module
- **THEN** the file has the new text and the permissions 640

#### Scenario: Save a file that belongs to another group

- **GIVEN** a module's file with the permissions 660, which belongs to a group other than the account's own, and the umask 022
- **WHEN** the user saves the module
- **THEN** the account's own group, which the new file belongs to, can't write to it

#### Scenario: A drive without permissions

- **GIVEN** a project on a drive that keeps no permissions
- **WHEN** the user saves it
- **THEN** it's written as on any other drive, and nothing is said

### Requirement: A save SHALL keep the rights a file has of its own on Windows

Where a save replaces a file whose access list isn't all inherited, the new file SHALL be made with that list (#8753), and
SHALL at no moment allow anybody but the user more than the old one did. So SHALL a recovery copy. A file whose entries are
all inherited SHALL be made as any new file. A list that can't be read or given, or that keeps the user from the file, SHALL
NOT make a save fail.

#### Scenario: Save a module that only its owner may open

- **GIVEN** a module's file that only its owner may open, in a folder that other users may read
- **WHEN** the owner saves the module
- **THEN** the file has the new text, and still nobody else may open it

#### Scenario: Save a module with its folder's rights

- **GIVEN** a module's file with no rights of its own
- **WHEN** the user saves the module
- **THEN** the file has the rights of any new file in its folder

#### Scenario: Save over a file that its user may not write to

- **GIVEN** a downloaded module whose file only lets its user read it, in a folder that lets them replace it
- **WHEN** the user saves the module
- **THEN** the file has the new text, its download mark and the rights it had

### Requirement: A document that can't be rendered SHALL be reported, and SHALL hold up nothing else

A save SHALL report any other failure that ends it as it reports a write the system refuses, naming the file (#8541). A
cancelled save, and a refusal with a message of its own, stay as they are. A document whose render fails SHALL count as having
unsaved changes, so closing asks first: Yes stops the close with that message, and No closes. Crash recovery SHALL go on copying
every other unsaved document.

#### Scenario: Save a form the IDE can't write

- **GIVEN** a form with a property the form writer fails on
- **WHEN** the user saves the form or its project
- **THEN** one message names the form's file and gives the failure's words, and no file changes

#### Scenario: Exit with such a form

- **GIVEN** the same form, and an unsaved edit to a module
- **WHEN** the user exits
- **THEN** the IDE asks about both; Yes shows the message and leaves the IDE open with both edits, and No closes it

#### Scenario: Crash recovery beside such a form

- **GIVEN** the same form, and an unsaved edit to a module
- **WHEN** crash recovery takes its copies
- **THEN** it has a copy of the module, and the log names the form it couldn't copy

### Requirement: A write the system refuses SHALL be reported on every save path

When the system refuses to write a file, as for a read-only file, one another program holds open, a folder without write
rights or a full disk, the IDE SHALL say so in one message that names the file and gives the system's reason (#8465). It SHALL
leave whatever was not saved open and marked as unsaved, and the file on disk as it was. This SHALL hold for Save, Save As, Save
Project, and the save a close, an exit or a reload offers; none of these SHALL go on after it. The message SHALL NOT say that nothing
was written, since a save of several files may have written the first. Make, and Make with VB6, SHALL report it in their own
message instead. An automation caller SHALL receive the failure in its reply, with no dialog. Linux and macOS let a new file take
the place of one that may not be written to, so there the IDE SHALL refuse a file the account has no right to write (#8758).

#### Scenario: Save on a read-only file

- **GIVEN** a module with an unsaved edit, whose file is read-only
- **WHEN** the user saves it
- **THEN** one message names the file and the reason, the tab stays marked as unsaved, and the file is unchanged
- **AND** that is so on Windows, Linux and macOS alike

#### Scenario: Exit with a file that can't be written

- **GIVEN** the same module
- **WHEN** the user exits and answers Yes to saving the changes
- **THEN** one message names the file and the reason, and the IDE stays open with the edit

#### Scenario: The second of two files fails

- **GIVEN** two edited modules, the second open in another program that lets nobody write it
- **WHEN** the user saves the project
- **THEN** the first is saved, the message names only the second, and the second stays marked as unsaved

### Requirement: A close SHALL NOT discard a change the save it offered left out

A close, an exit or a reload that offers to save SHALL NOT go on when a file the user chose to save was left out because the IDE
can't reproduce it (#8837). One message SHALL name it, and the project SHALL stay open with the change. Answering No SHALL still
go on without it.

#### Scenario: Closing a project whose form has lost its .frx

- **GIVEN** a form with a picture whose `.frx` is missing, and a change made in its designer
- **WHEN** the user closes the project and answers Yes to saving the changes
- **THEN** the other files are saved, one message names the form, and the project stays open with the change

### Requirement: Recognised project lines SHALL retain their read order

The writer SHALL preserve read line order on an unedited save. Once the References dialog
has been accepted for the project in the session, even unchanged, it SHALL save `Type=`,
then every `Reference=`, then read `Object=` lines, then members (#2274, SP6 IDE). Components added in the session SHALL
follow the last `Form=` line (#1103). Within the remaining lines, the writer SHALL retain the read order of recognised `.vbp` keys. A kept or reclassified item line SHALL
retain its source slot even when its path is rebased. Other lines SHALL take the next unclaimed slot of
their key, so a renamed form stays in its slot. A line with no remaining slot SHALL follow its predecessor
in the default writer sequence; unused slots SHALL be omitted. A project with no recorded slots SHALL use
the default writer sequence. Unknown lines SHALL retain their recognised-line count hints, rather than
being anchored to slots; adding or removing an item may therefore shift them.

#### Scenario: A form before a reference is renamed

- **GIVEN** a project whose `Form=` line precedes `Reference=`, with an unknown line between them
- **WHEN** the form is renamed and the project is saved
- **THEN** the renamed form retains its slot before the reference and the unknown line retains its hint

#### Scenario: References OK without a change

- **GIVEN** a project with references or read components after member lines
- **WHEN** References is accepted without changing a selection and the project is saved
- **THEN** references precede read components, followed by members
- **AND** cancelling References on a freshly loaded project preserves its read order

#### Scenario: A missing form precedes a loaded form

- **GIVEN** two `Form=` lines, the first naming a missing file and the second a loaded form
- **WHEN** the project is saved, including to another folder
- **THEN** the missing form's line remains first and both paths name the same files from the destination

#### Scenario: A middle kept member joins the live project

- **GIVEN** three kept member lines with recorded source slots
- **WHEN** the middle member's file is restored, added to the project and the project is saved
- **THEN** the other kept lines retain their own source slots and the restored member is named once

### Requirement: Missing control Font blocks inherit a load-time copy of the form font

When loading a `VB.Form` with a declared Font, the deserializer SHALL give each font-bearing
control without its own Font block a value copy of that form font, regardless of container depth.
An explicit control Font block SHALL remain authoritative. Subsequent changes to the form font
SHALL leave those control copies unchanged (measured for #2062; see
[the oracle](../../../docs/vb6-fidelity-oracle/form-font-inheritance.md)).

#### Scenario: A nested control omits its Font block

- **GIVEN** a form declaring Arial 12, a PictureBox declaring Courier New 9.75, and a Frame inside it without a Font block
- **WHEN** the form is loaded
- **THEN** the Frame and its CommandButton without a Font block have Arial 12
- **AND** the PictureBox retains Courier New 9.75

#### Scenario: The form font changes after loading

- **GIVEN** Command1 and Command2 inherited Arial from Form1 on load
- **WHEN** Form1's font name becomes Tahoma
- **THEN** both controls still read Arial

### Requirement: Unchanged inherited control fonts stay implicit on save

When saving a `VB.Form`, HexIDE SHALL omit an intrinsic control's copied Font block while both
the control and the form still have the font copied at load. It SHALL preserve an explicit control
Font block and write the control's current font if either font differs from the copy. The omitted
blocks were measured in [#5836](https://github.com/hexide-io/HexIDE/issues/5836) and
[oracle PR #5856](https://github.com/hexide-io/HexIDE/pull/5856).

When saving a loaded `MSComctlLib.StatusBar`, HexIDE SHALL also omit its inherited Font block while
both the control and the form still have the font copied at load. It SHALL write an explicit Font
block even when its value equals the default or the form's font. A Font block written for a loaded
StatusBar SHALL use GUID `{0BE35203-8F91-11CE-9DE3-00AA004BB851}` and follow the saved `Panels` block
when present. HexIDE SHALL preserve the seven fields of an unchanged Font block in their saved order.
If either font differs from the inherited copy, the block SHALL record the StatusBar's current font.
[#6554](https://github.com/hexide-io/HexIDE/issues/6554) and
[oracle PR #6560](https://github.com/hexide-io/HexIDE/pull/6560).

On a StatusBar, the writer SHALL emit `MousePointer`, `Enabled`, `Font`, `MouseIcon` and `OLEDropMode` in that order
after `Panels`, whenever those properties are written. A carried `MouseIcon` SHALL keep its line and picture record.
[#6861](https://github.com/hexide-io/HexIDE/issues/6861), [oracle PR #7019](https://github.com/hexide-io/HexIDE/pull/7019).

#### Scenario: A form is saved with unchanged inherited fonts

- **GIVEN** a form declaring Arial 8.25 bold and intrinsic controls without Font blocks, including inside a Frame or PictureBox
- **WHEN** the form is saved with its original font and the controls still have their copied font
- **THEN** the form keeps its Font block and the controls' blocks still omit Font

#### Scenario: An unchanged StatusBar inherits Tahoma from its form

- **GIVEN** a form with Tahoma 8.25 and a StatusBar without a Font block
- **WHEN** the form is saved and reloaded
- **THEN** the StatusBar has no Font block in the saved form and reloads with Tahoma 8.25

#### Scenario: A StatusBar explicitly uses MS Sans Serif on a Courier New form

- **GIVEN** a form with Courier New 9.75 and a StatusBar with an explicit MS Sans Serif 8.25 Font block
- **WHEN** the form is saved and reloaded
- **THEN** the StatusBar's Font block keeps its GUID and fields after `Panels`
- **AND** the StatusBar reloads with MS Sans Serif 8.25

#### Scenario: A StatusBar saves its own run after Panels in VB6's order
- **GIVEN** a StatusBar whose file puts `OLEDropMode`, `Enabled = 0` and a Font block before `_Version`, and `MousePointer = 99` and a `MouseIcon` citation after `Panels`
- **WHEN** the form is saved
- **THEN** the block reads `_Version`, `Panels`, `MousePointer`, `Enabled`, the Font block, `MouseIcon` and `OLEDropMode`, and the icon's record is unchanged

### Requirement: Make SHALL ask the project maker whether the type builds a program

File > Make and Make Project Group SHALL ask the registered project maker whether a project makes a program
before choosing its output path. When the maker reports that the type builds a library or component, the IDE
SHALL report the refusal and write nothing for that project. The refusal SHALL name the toolchain's Make command
only when the project's toolchain is installed (#6654).
The Basic provider SHALL give that answer for ActiveX DLL and ActiveX control projects.

#### Scenario: File > Make on a library project
- **WHEN** File > Make is chosen for an ActiveX DLL project
- **THEN** the IDE shows the refusal without opening the output picker

#### Scenario: File > Make on a library project without an installed toolchain
- **WHEN** File > Make refuses a library project whose toolchain is unavailable
- **THEN** the message says why nothing was made and omits the toolchain's Make command

#### Scenario: A project group contains a library and an executable
- **WHEN** both projects are selected in Make Project Group
- **THEN** Make reports the library as not made before choosing a path for it and continues to make the executable

### Requirement: A made program SHALL have a path distinct from its archive

The Basic provider's maker SHALL refuse an output path that matches its derived `.dll` archive path,
ignoring case on every host, before checking for the standalone runner. The IDE SHALL report the
path in a localized message and write neither output ([#6973](https://github.com/hexide-io/HexIDE/issues/6973)).

#### Scenario: The output path would also be the project archive
- **WHEN** the File > Make picker selects `Foo.dll` or Make Project Group's default options resolve to `Foo.DLL`
- **THEN** Make names the conflicting path and asks for a different extension
- **AND** any existing file at that path is preserved

### Requirement: A made program without its archive says which file is missing

A program HexIDE makes is two files, the program and its `.dll` project archive, where VB6 made one. Started without the
archive beside it, it SHALL say which file it needs and that the two stay together under the names they were made with, in a
box titled with the program's name ([#8319](https://github.com/hexide-io/HexIDE/issues/8319)). The names SHALL be shown
without control characters or characters that show nothing. A project named on the runner's command line that isn't there
SHALL still be reported by its path.

#### Scenario: Only the .exe was copied
- **WHEN** `Book.exe` is started in a folder with no `Book.dll`
- **THEN** a box titled `Book` says that `Book.exe` can't start because `Book.dll` isn't beside it
- **AND** it says to keep the two files together, and to extract the zip file first if they came in one, since Windows starts a program
  inside a zip file without the file beside it (#8651)

#### Scenario: A made program's other file is damaged
- **WHEN** `Book.dll` is there but can't be unpacked, or holds no project
- **THEN** a box titled `Book` says that `Book.exe` can't start because `Book.dll` is damaged, and to copy the two files again (#8648)

#### Scenario: Only the .exe was renamed
- **WHEN** `Book.exe` is renamed `Club.exe` and started beside `Book.dll`
- **THEN** the box names `Club.dll`, and says to keep the names the files were made with

#### Scenario: Both files were renamed
- **WHEN** `Book.exe` and `Book.dll` are renamed `Club.exe` and `Club.dll`
- **THEN** the program runs, from the one project that `Club.dll` holds, whatever that project's name (#8648)

### Requirement: Interpreter archive replacement consent

Interpreter Make SHALL ask before replacing an existing derived `.dll` project archive, naming that
file. Only Yes SHALL authorize replacement. Declining or dismissing the question SHALL leave both the
archive and executable untouched. The archive SHALL be staged and flushed through `AtomicFileWriter`.

#### Scenario: Decline replacement of a derived archive
- **WHEN** the executable picker selects a path whose derived `.dll` already exists
- **AND** the developer declines or dismisses the archive replacement question
- **THEN** Make is cancelled without replacing either output

#### Scenario: Agree to replace a derived archive
- **WHEN** the developer answers Yes to the question naming the existing derived archive
- **THEN** Make replaces the archive with a readable package of the current project

### Requirement: Made programs SHALL carry source text independently of the host code page

Make SHALL encode the package's project, form and module source copies as UTF-8 with a BOM, without
changing the source documents' encodings. The source-encoding refusal before Make SHALL still apply.
Standalone `--check` SHALL read project and form files with the IDE's source decoder.
A form's companion SHALL go into the package byte for byte. The package's project file SHALL name the code page its texts are in, for
each form, UserControl and property page, and the program SHALL read them with that one, on every machine (#9127).

#### Scenario: A package made from ANSI sources runs on another code page
- **WHEN** Make packages source text held in an ANSI document
- **THEN** each packaged source file declares UTF-8 with a BOM and preserves that text
- **AND** the original document retains its encoding

#### Scenario: Texts that a form keeps in its companion
- **GIVEN** a form saved with code page 1251, whose Label has a caption of Cyrillic letters in the `.frx`, and whose ListBox has such items
- **WHEN** Make makes a program of it, and that runs on a machine with another code page
- **THEN** the program shows the caption and the items as the IDE does

#### Scenario: Check reads an ANSI project from disk
- **WHEN** Standalone checks a project whose project or form files contain ANSI text
- **THEN** it decodes those files as the IDE does, including UTF-8 BOM declarations

### Requirement: Form save commands follow the active document
The shell SHALL enable Save Form and Save Form As when the active document supplies a focused form,
independent of keyboard focus. It SHALL delegate to that active designer's or form code editor's own save
method, including format-on-save for code. A focused-form change SHALL requery the routed commands without
requiring a keyboard-focus change. Documents without a focused form SHALL retain their own command routing.

#### Scenario: Saving while a tool window has focus
- **GIVEN** a form designer is the active document and a tool window has keyboard focus
- **WHEN** Save Form or Save Form As is invoked
- **THEN** the active designer saves through its own save method

#### Scenario: Saving from form code
- **GIVEN** a form code editor is active and format-on-save is enabled
- **WHEN** the Save keyboard gesture is pressed in the editor
- **THEN** the editor's formatting path runs before saving the form

#### Scenario: Saving a carried file
- **GIVEN** a carried-file editor is active and has keyboard focus
- **WHEN** the Save keyboard gesture is pressed
- **THEN** its own save binding handles the key

### Requirement: Made programs SHALL omit carried files

Make SHALL omit carried files and their item lines from the packaged project, including carried files
reclassified from another item key. The other project lines SHALL retain their relative order. Ordinary
project saves SHALL continue to include carried files; Make SHALL leave source membership unchanged.

#### Scenario: A project carries private notes
- **WHEN** Make packages a project with a carried file, whether added or read as RelatedDoc, Module or Class
- **THEN** the archive contains neither the carried file nor its project item line
- **AND** the other project lines retain their relative order and the source project retains the carried file

### Requirement: MSFlexGrid saves retain their own property run

The writer SHALL emit carried MSFlexGrid properties after the extents and version in the order recorded
by the VB6 saved-file oracle, preserving their raw values, comments and Font block. These carried own
properties SHALL remain unavailable for designer editing. A new toolbox grid SHALL write the measured
bare block, including its extender TabIndex, without adding own default-property lines or a companion.

#### Scenario: Editing a form with saved grids

- **GIVEN** the VB6-authored MSFlexGrid fixture in `corpus/inbox-controls/saved/msflexgrid/`
- **WHEN** the form is saved unchanged, or only its caption is edited
- **THEN** each grid's block remains byte for byte identical and no companion is produced

### Requirement: MSFlexGrid applies or refuses saved settings at runtime

At F5 the loader SHALL apply saved modelled MSFlexGrid settings, using the measured defaults when
omitted, and SHALL refuse unsupported saved properties by name with the not-implemented error.
Loading SHALL leave the carried lines unchanged for serialization. The designer SHALL retain its
preview without enabling edits to carried settings.

#### Scenario: Saved dimensions reach the running grid

- **GIVEN** a saved grid with Rows 4, Cols 3, FixedRows 2 and FixedCols 0
- **WHEN** the form runs
- **THEN** those values are read back, with Row/RowSel/TopRow 2 and Col/ColSel/LeftCol 0
- **AND** TextMatrix(0, 2) is accessible

#### Scenario: An unsupported saved setting prevents a misleading run

- **GIVEN** a grid carrying a saved Font or FormatString
- **WHEN** the form starts at F5
- **THEN** it refuses with the not-implemented error naming that property
- **AND** its saved property block still round-trips unchanged

### Requirement: ListView saves preserve read-only own properties

The serializer SHALL carry a loaded MSComctlLib ListView's own property runs and flat column blocks,
including repeated OLEDragMode/OLEDropMode lines and binary citations, while writing editable extender
properties from the designer model. A resize SHALL recompute extents from whole pixels. Own properties
and columns without an edit writer SHALL remain unavailable for designer editing. ImageList bindings
SHALL be preserved; saved Icons, SmallIcons and ColHdrIcons names SHALL resolve after runtime controls
are created, with column ImageIndex selectors validated against ColumnHeaderIcons. Unmeasured bindings
SHALL refuse rather than silently omit images.

#### Scenario: Saving a designed ListView without edits
- **WHEN** either saved ListView corpus form is loaded and saved without edits
- **THEN** its form text and companion bytes are unchanged

#### Scenario: Resizing a ListView with bound column images
- **WHEN** the designer resizes a loaded ListView and changes its Tag
- **THEN** its geometry, Tag and extents reflect the edits
- **AND** its column blocks, image binding strings and companion records survive unchanged

#### Scenario: Previewing bindings that the runtime cannot resolve
- **WHEN** a loaded ListView is displayed in the designer
- **THEN** the preview shows its name and optional checkbox without resolving ImageList bindings
- **AND** report headers are not displayed

### Requirement: Loaded ListViews use measured client edges

A loaded MSComctlLib ListView SHALL use a client inset of 2 pixels for Appearance 1 plus 1 pixel
for BorderStyle 1, including when the BorderStyle line is omitted and loads as 0. Drawing, hit testing
and MouseDown/MouseMove/MouseUp coordinates SHALL use that same inset. These four combinations are
measured in [#2730](https://github.com/hexide-io/HexIDE/issues/2730) (oracle PR #2732).

#### Scenario: Running the saved ListView forms
- **WHEN** either saved ListView corpus form runs without changing its saved properties
- **THEN** its ListViews load, including Appearance 1 with omitted BorderStyle
- **AND** its saved ImageList bindings resolve and the form can unload normally

### Requirement: PropertyPage saves distinguish HelpContextID from StandardSize
A PropertyPage designer SHALL expose HelpContextID as an editable integer property and save its value
in the `.pag`. A save SHALL omit StandardSize, including a carried line from a loaded file, because
VB6 rejects that property name in a `.pag` (#1631, issuecomment-6426450412). The unmeasured Small and
Large preset dimensions SHALL NOT be inferred from the StandardSize line.

#### Scenario: Edit a PropertyPage help context
- **WHEN** a PropertyPage loaded with HelpContextID 7 is edited and saved
- **THEN** its saved HelpContextID reflects the edit

#### Scenario: Save an invalid StandardSize file line
- **WHEN** a loaded PropertyPage contains `StandardSize = 1 'Small` and is saved
- **THEN** the `.pag` omits StandardSize and keeps its dimensions

### Requirement: Reference paths SHALL follow the measured save rules

The writer SHALL name a library on the project's drive relative to the saved project's folder,
including system libraries. Other-drive and UNC paths SHALL remain absolute. Without registry
resolution, HexIDE SHALL retain empty paths, diverging from VB6 for registered libraries.

#### Scenario: A system library on the project drive

- **GIVEN** an absolute reference path on the project's drive
- **WHEN** the project is saved
- **THEN** the reference names that library relative to the destination folder

### Requirement: CommonDialog scalar saves follow the measured VB6 layout
The serializer SHALL write MSComDlg.CommonDialog own scalar properties under their individual names in the
measured order, omitting defaults, and SHALL preserve the saved controls' order. Font properties SHALL remain
individual lines rather than a Font block. Missing lines SHALL retain the measured runtime defaults.

#### Scenario: VB6's four CommonDialogs are saved again
- **WHEN** the form in `corpus/inbox-controls/saved/commondialog/` is loaded and saved
- **THEN** its bytes are unchanged, including CommonDialog4 preceding the three existing controls

#### Scenario: Explicit defaults are read
- **WHEN** a CommonDialog own scalar property is read at its measured default
- **THEN** the writer omits that line

### Requirement: MSComctlLib ImageList picture persistence

The serializer SHALL preserve the measured MSComctlLib.ImageList format: extender properties, extents, BackColor,
ImageWidth, ImageHeight, MaskColor, UseMaskColor, _Version, then Images. BackColor and MaskColor SHALL be written even
at their defaults; the other own properties SHALL be omitted at their defaults. Each ListImage SHALL write Picture,
then Key (including an empty Key), then a nonempty Object.Tag padded as Tag. Picture records SHALL retain the
StdPicture CLSID, `lt\0\0`, the size and the inserted BMP/ICO file bytes.

#### Scenario: VB6's ImageList saves round-trip

- **WHEN** a form and its companion from `corpus/inbox-controls/saved/imagelist` are loaded and saved
- **THEN** the form text and companion bytes match VB6's saved files
- **AND** each saved image is available to the running program in index order with its Key, Tag and Picture

### Requirement: Missing project members share a localized load warning

The loader SHALL report a missing form, standard module, class module, UserControl or property page
with the same localized message, naming its path as recorded in the `.vbp`, and SHALL retain its project
entry for saving.

#### Scenario: A module is absent from a project subdirectory

- **GIVEN** a project containing `Module=Utilities; Code\Utilities.bas` whose file is absent
- **WHEN** the project is opened
- **THEN** the load warning names `Code\Utilities.bas` without prefixing the host project directory
- **AND** the module's item line remains available for saving

### Requirement: In-box corpus state consistency

The corpus gate SHALL reject a control folder present in both `corpus/inbox-controls/pending/` and `saved/`,
reporting both paths. It SHALL also reject byte-identical files at the same relative path in those states.
It SHALL NOT compare files across different control folders or outside this corpus. README folder rows SHALL
list each pending and saved control folder in its actual state.

#### Scenario: A merge leaves a control in both states

- **WHEN** both `pending/treeview/` and `saved/treeview/` exist
- **THEN** the guard fails and names both paths

#### Scenario: Different controls share a fixture

- **WHEN** a pending Toolbar and a saved ImageList have identical companion bytes
- **THEN** those shared bytes do not cause a duplicate-file failure

### Requirement: Reference locales SHALL use hexadecimal

The project reader SHALL interpret a reference's LCID as hexadecimal, accepting either case. The writer
SHALL emit lowercase hexadecimal without padding, as measured in VB6 SP6 (#2273).

#### Scenario: Reading and saving reference locales

- **WHEN** references with LCIDs `0`, `9`, `409`, `c0a` and `C09` are read
- **THEN** their model values are 0, 9, 1033, 3082 and 3081
- **AND** saving writes `0`, `9`, `409`, `c0a` and `c09`, respectively

### Requirement: Flushed replacement of saved files

Project source, companion, project and group file saves, carried-document saves,
Make archives and runners, resource and protocol exports (including automation), and project sidecars,
SHALL write a unique sibling temporary file and flush its bytes to disk before closing it
and replacing the target. The writer SHALL attempt temporary-file cleanup on failure
and propagate the original write error. This is a per-file operation, not an atomic
transaction across related files.

#### Scenario: A staged write fails
- **GIVEN** an existing saved file
- **WHEN** writing its replacement fails before the rename
- **THEN** the existing target bytes remain unchanged
- **AND** cleanup of the temporary file is attempted

#### Scenario: Publishing a standalone runner on Unix

- **WHEN** Make replaces its runner executable on Unix
- **THEN** the staged runner receives the source runner's Unix permissions before replacement
- **AND** a copy failure leaves the old executable unchanged

### Requirement: ActiveX EXE saves add Retained at the measured location

When saving `Type=OleExe` without a `Retained=` line, the writer SHALL insert `Retained=0`
between adjacent `Unattended=0` and `ThreadPerObject=0` lines (#2459). It SHALL preserve an
existing Retained line and SHALL leave other project types, missing neighbours and other orders
unchanged because their insertion behaviour has not been measured.

#### Scenario: The ActiveX Document Exe template lacks Retained

- **WHEN** an ActiveX EXE with no Retained line and adjacent Unattended=0 and ThreadPerObject=0 lines is saved
- **THEN** Retained=0 is inserted between those lines
- **AND** the remaining lines retain their order

### Requirement: New-project scratch files require user-chosen destinations

Save Project As and Save Project on a project still in its recorded scratch directory SHALL ask for
scratch members' destinations in member order, then the project's destination. The project file SHALL
be written last and name each member at its chosen path. Scratch files SHALL NOT count as user-saved.
All destinations SHALL be collected before any write or path change; cancelling any picker SHALL
cancel the whole save without writing files or marking edits saved. This follows the save workflow
recorded in [#2678](https://github.com/hexide-io/HexIDE/issues/2678).

Internal automation persistence SHALL write an existing scratch member to its scratch path without a
file picker. This SHALL NOT give it a user-saved status. Explicit Save and Save As commands and save
prompts SHALL still treat scratch members as needing a user-chosen destination. Automation's picker
guard SHALL agree with its persistence path: only a pathless member needs an armed picker answer.

#### Scenario: Save a new scratch project beside its first form

- **WHEN** a new scratch project's form and project destinations are chosen in one folder
- **THEN** the form picker precedes the project picker, both files are written there, and the project
  names the form as `Form1.frm` without a path back into the scratch directory

#### Scenario: Cancel a scratch member's destination

- **WHEN** any scratch member's save picker is cancelled
- **THEN** no file is written, all original paths remain, and unsaved edits remain unsaved

#### Scenario: Persist an automation edit to a scratch member

- **WHEN** automation persists a form or module with an existing scratch path
- **THEN** the edit is written to that path without a picker, and the member remains user-unsaved

### Requirement: Outside project edits require a save decision

HexIDE SHALL check a VB6 project file against the last read or write before replacing it (#3699).
If both disk bytes and the local project changed, it SHALL offer Reload, Keep My Changes and Cancel
through the existing cancellable file conflict dialog. If only disk changed, it SHALL preserve the
file without a question. An unchanged disk file SHALL save without a conflict question.

#### Scenario: Another editor changes the project
- **GIVEN** an opened `.vbp` with a local project edit and different bytes now on disk
- **WHEN** the user saves the project
- **THEN** the conflict dialog offers Reload, Keep My Changes and Cancel before any file is written
- **AND** Reload reopens the disk project with the existing member-unsaved-changes prompt
- **AND** Keep My Changes writes the local project
- **AND** Cancel leaves every file untouched

#### Scenario: Only the other editor changed the project
- **GIVEN** an opened `.vbp` with no local project edit and different bytes now on disk
- **WHEN** the user saves the project
- **THEN** the external project bytes survive without a conflict question

### Requirement: A save SHALL NOT write over another program's change to a project group unasked

A save SHALL treat a `.vbg` that changed since HexIDE read or wrote it as it treats a project's own file (#8848). Where HexIDE has
nothing of its own to write there, it SHALL leave the file as it is and say so in the status bar. Otherwise it SHALL offer Reload,
Keep My Changes and Cancel before any file is written. Reload SHALL open the group again, with unsaved work in its projects asked
about first, and a file that lists no project any more SHALL leave the open group as it is.

#### Scenario: Another program added a project
- **GIVEN** an open group with nothing changed in the group itself
- **WHEN** another program adds a project to the `.vbg`, and the developer edits a module and saves
- **THEN** the module is saved, the `.vbg` keeps the project the other program added, and the status bar says it was left

#### Scenario: Both changed the group
- **GIVEN** a group whose startup project the developer has changed, and whose `.vbg` another program has changed
- **WHEN** the developer saves
- **THEN** the question names the `.vbg`, and Cancel writes nothing at all

### Requirement: A save SHALL look at each file again just before it replaces it

A save asks about all its files first and then writes them one after the other. Just before it replaces or deletes one, it SHALL look
at what the file holds. Where that isn't what it held when the questions were settled, and isn't what is about to be written, the
save SHALL leave the file, and ask its questions again for that file and the ones after it (#8945). One that has gone SHALL be
written. One that can't be read then SHALL end the save with the reason. A form or module and its companion SHALL both be looked at
before either is replaced.

No question about a change covers a file picked in this save, unless another open project has it too. What counts for one SHALL be what
it held when it was picked, or when it was asked about, and one that holds something else by the time it's written SHALL end the save, by
name. Two projects picked onto one file SHALL be refused before anything is written.

The questions about a file changed outside SHALL name the files already saved, and no message
about that save SHALL say that nothing was saved once a file was. In a save the developer starts, so SHALL the status bar
where it ends before all are. What follows such a save SHALL come after the last file, also for the files written before it ended early,
and SHALL leave out a project that has been closed since. Another open project that shares a file it wrote SHALL still be offered the
new text.

The time between the look and the file's replacement remains. It's as long as the move of one file, or of two for a form with a
companion.

#### Scenario: A checkout while a project is being saved

- **GIVEN** a project whose Form1, Module1 and Module2 have unsaved edits
- **WHEN** another program changes `Module2.bas` while Save Project writes `Form1.frm`
- **THEN** Form1 and Module1 are saved, and the save asks about `Module2.bas`, naming both as already saved
- **AND** Cancel leaves the other program's `Module2.bas`, and Module2 keeps its edit

#### Scenario: A form's picture changes just before the form is written

- **GIVEN** an edited form with a `.frx`
- **WHEN** another program changes either of the two files while the save prepares them
- **THEN** neither is replaced before the question is answered

#### Scenario: A file picked in Save As appears meanwhile

- **GIVEN** a Save As to a name that no file has
- **WHEN** another program makes a file of that name before the save writes it
- **THEN** the save says that the file was changed, leaves it, and the module keeps its own file

### Requirement: A save asks before it writes over a form or module changed outside

A save SHALL ask, with the dialog a project file gets, before it writes an edited form or module whose file or companion holds other
bytes than HexIDE last read or wrote (#8538). A file it knows nothing about SHALL count as changed where the save would replace or
delete what it holds (#8595), and what it knows SHALL outlast the file's absence. It SHALL ask once for all of a save's files. It
SHALL NOT ask where the disk holds what it would write, or where another question covers the file. One with nothing unsaved SHALL be
left as it is on disk. Keep My Changes SHALL hold for the bytes the file held when it was asked about: that save SHALL NOT ask about
them again, and SHALL ask where the file holds others by the time it's written. The same SHALL go for a project file, and for a
file that several open projects share: a save SHALL repeat its checks after its questions, until none of them has anything to ask.

#### Scenario: Save during a run

- **GIVEN** a running program, and a module with an unsaved edit whose file another program has since changed
- **WHEN** the user saves it
- **THEN** the dialog offers Reload, Keep My Changes and Cancel before anything is written
- **AND** Keep My Changes writes the edit

#### Scenario: A second change before the write

- **GIVEN** a save that was answered with Keep My Changes, and then asks something else
- **WHEN** the file changes again while that question is open
- **THEN** the save asks about the file again before it writes it

#### Scenario: Names that differ only in case

- **GIVEN** a project on Linux with the edited modules `Werte.bas` and `werte.bas`
- **WHEN** the user saves it and answers each question with Keep My Changes
- **THEN** neither file is asked about twice, and each gets its own text

#### Scenario: A second change before the write

- **GIVEN** a save that was answered with Keep My Changes, and then asks something else
- **WHEN** the file changes again while that question is open
- **THEN** the save asks about the file again before it writes it

#### Scenario: A file that was gone comes back changed

- **GIVEN** a module with an unsaved edit, whose file was deleted by a switch to another git branch
- **WHEN** the file comes back with other contents, and the user saves before the file watcher has looked
- **THEN** the save asks about it before it writes

#### Scenario: A companion file that the form doesn't name

- **GIVEN** a form without pictures, and a `.frx` of its name beside it that it doesn't refer to
- **WHEN** the user edits the form's code and saves it
- **THEN** nothing is asked, and the `.frx` stays as it is

#### Scenario: The project file changes during a question about a module

- **GIVEN** an edited project whose save is asking about a module
- **WHEN** another program changes the `.vbp` before the user answers
- **THEN** the save asks about the `.vbp` next, and Cancel there leaves both files as they are

#### Scenario: A shared file changes during its own question

- **GIVEN** a module that two open projects share, whose save is asking whether to replace a version from outside
- **WHEN** another program changes the file once more, and the user answers Yes
- **THEN** the save asks again about the version that's there now

#### Scenario: Names that differ only in case

- **GIVEN** a project on Linux with the edited modules `Werte.bas` and `werte.bas`
- **WHEN** the user saves it and answers each question with Keep My Changes
- **THEN** neither file is asked about twice, and each gets its own text

#### Scenario: Cancel

- **GIVEN** two edited modules, one of them changed outside
- **WHEN** a save, a close or an exit asks, and the user cancels
- **THEN** neither is written, both keep their edits, and the close or exit stops
- **AND** the next save asks again

#### Scenario: Reload

- **WHEN** the user chooses Reload
- **THEN** the save writes nothing, and the changed files are read from disk
- **AND** while a program runs, that waits until the program stops, and leaves out a member that was edited meanwhile
- **AND** until it has happened the file watcher neither asks about that member nor reloads it
- **AND** when a save asks about the member again before that, the later answer counts

#### Scenario: HexIDE's own writes

- **WHEN** a document is saved again after a save, a Save As, a reload, or an answer of Keep My Changes
- **THEN** nothing is asked

#### Scenario: Automation saves over a change

- **WHEN** an automation caller saves a form or module changed outside
- **THEN** it is refused with the file's name, and nothing is written

### Requirement: A TabIndex in hex or octal is read, and an unquoted Tag is refused

The .frm reader SHALL read a `TabIndex` written as a short `&H` or `&O` literal as it reads one on an
enum property, use that value when it normalises tab order, and save it in decimal. It SHALL refuse a
`Tag` whose value isn't quoted, logging it as invalid. A refused `Tag` with no readable `Tag` line
before it SHALL keep its default and be saved as written. VB6 measurements:
[more-texts-a-frm-line-can-hold](../../../docs/vb6-fidelity-oracle/more-texts-a-frm-line-can-hold.md) (#4988).

#### Scenario: Hexadecimal TabIndex in a sequence

- **GIVEN** five controls with saved TabIndexes 0, 1, 2, `&H3` and 4
- **WHEN** the form is loaded and saved
- **THEN** the controls retain TabIndexes 0 through 4 and the save writes each in decimal

#### Scenario: An unquoted Tag is refused

- **GIVEN** a control with a single `Tag = abc` line
- **WHEN** the form is loaded and saved
- **THEN** the Tag keeps its default, the reader reports an invalid value, and the save preserves the raw line

### Requirement: Fractional control positions keep their source text until edited

The `.frm` reader SHALL turn a control's fractional `Left`, `Top`, `Width` and `Height` into whole twips by
the scale of the form, PictureBox or Frame it sits in, a Frame's always being twips. It SHALL convert to
Single, then round half to even in twips and truncate toward zero in any other scale. For a position loaded
by these rules, the writer SHALL preserve the source line while its value and container are unchanged.
Otherwise it SHALL write whole twips.

#### Scenario: A fractional position in a twips form

- **GIVEN** a CommandButton with `Left = 3.4999999` and `Width = 1215.5` in a twips form
- **WHEN** the form is loaded and saved without moving or resizing the button
- **THEN** the model holds 4 and 1216 twips and the save preserves both source lines
- **AND** after Left is set to 120 twips, the save writes `Left = 120` and preserves `Width = 1215.5`

The examples follow the [VB6 load measurements](../../../docs/vb6-fidelity-oracle/a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#a-fractional-position-in-twips-and-in-a-container-that-isnt-twips-2026-11-21-4988-make-sp6)
and [VB6 IDE save measurements](https://github.com/hexide-io/HexIDE/pull/5916) for #4988.

#### Scenario: A pixel PictureBox on a twips form

- **GIVEN** a CommandButton with `Left = 9.5` in a pixel PictureBox on a twips form
- **WHEN** the form is loaded
- **THEN** the button's Left holds 9 twips

#### Scenario: The saved position is outside the measured rules

- **GIVEN** a control on a UserControl's or PropertyPage's own surface, or in a container whose `ScaleMode` lines weren't measured
- **WHEN** the form is loaded and saved
- **THEN** the position retains its existing handling

### Requirement: A pixel form from another display scaling SHALL keep its size lines until it's resized

A form, UserControl or PropertyPage with `ScaleMode = 3` holds its `ScaleWidth` and `ScaleHeight` in pixels of the display it was
made on: 10 twips each at 150%, where 96 DPI has 15. While its size is unchanged, the writer SHALL keep each of the two that is a
whole number and gives the client's size at 3 to 15 twips a pixel. Once an axis is resized, the writer SHALL write that axis in
pixels of 15 twips. A running form SHALL NOT read either line for its size.

This differs from VB6 on purpose ([#8959](https://github.com/hexide-io/HexIDE/issues/8959)). VB6 rewrites the client and scale lines
at every save under another scaling, so two people who share a form change it back and forth.

#### Scenario: A caption changed at 96 DPI

- **GIVEN** a pixel form made at 150%, with `ClientWidth = 19090` and `ScaleWidth = 1909`
- **WHEN** its caption is changed and it's saved
- **THEN** both lines stand as they were, where VB6 writes 19095 and 1273

#### Scenario: One axis is resized

- **GIVEN** the same form, with `ScaleHeight = 1195`
- **WHEN** its width is set to 800 pixels and it's saved
- **THEN** the save writes `ClientWidth = 12000` and `ScaleWidth = 800`, and keeps `ScaleHeight = 1195`

### Requirement: A Left whose text only starts with a number reads as VB6 reads it

For a built-in control's `Left` whose text isn't a number, the `.frm` reader SHALL use the longest number the text starts
with, or 0 where it starts with none, in the shapes of text VB6 was measured on and where whole twips are measured. It SHALL
refuse any other shape, and any `Left` too big for a Single, keeping its line. While the position is unchanged, a save SHALL
write the text as it stood.

#### Scenario: A second decimal point

- **GIVEN** a CommandButton with `Left = 1.5.2` in a twips form
- **WHEN** the form is loaded and saved
- **THEN** the button's Left holds 2 twips and the save writes `Left = 1.5.2`

#### Scenario: Two signs

- **GIVEN** a CommandButton with `Left = --5`
- **WHEN** the form is loaded
- **THEN** the button's Left holds 0 twips and nothing is reported

#### Scenario: A shape VB6 wasn't asked about

- **GIVEN** a CommandButton with `Left = -5.5.5`
- **WHEN** the form is loaded and saved
- **THEN** the reader reports an invalid value and the save preserves the line

The examples follow the [VB6 measurements](../../../docs/vb6-fidelity-oracle/more-texts-a-frm-line-can-hold.md) for #4988. What
isn't measured is [#7893](https://github.com/hexide-io/HexIDE/issues/7893).

### Requirement: Missing saved size lines use measured VB6 load defaults

On a twips `VB.Form` without outer geometry, the reader and writer SHALL supply the measured
intrinsic defaults for omitted `Width` or `Height` lines in twips, including within scaled containers.
For a Dropdown List ComboBox in MS Sans Serif 8.25 at normal weight without italics, they SHALL supply an
omitted `Height` of 315 twips.
For a DriveListBox, DirListBox or FileListBox in that font, the defaults are 1200 twips for an omitted
`Width` and 480 twips for an omitted `Height`. On a twips form with a complete, readable client rectangle
and no outer geometry, the reader and writer SHALL fill each omitted line for these controls directly on
the form. On the other covered form shapes, these lists SHALL use the defaults when both size lines are
omitted. A plain, integral-height ListBox with an omitted `Height` SHALL also take its
measured default in Small Fonts 6.75, 5.25 or 3.75, or Times New Roman 18.
A control directly on a pixel `VB.Form` SHALL use the same twip defaults when the form has no outer
geometry, every `ScaleMode` line reads as 3, and all four client rectangle lines are present and
readable. A control directly on a twips `VB.Form` with outer geometry SHALL also use those defaults when
`ScaleMode` is absent or every `ScaleMode` line reads as 1, all four outer lines occur once and are readable, and
either all four `Client` lines occur once and are readable, or both client size lines are absent and
any client position lines are readable. The client rectangle default and duplicate-height recovery
apply only to the twips form without outer geometry.
If either client dimension is absent on a sizable form (`BorderStyle` 2 or 5) with a title bar and no menu, they
SHALL supply the default client rectangle, including for an MDI child. Other frames, a menu, a form with no title
bar and a checkbox ListBox, whose VB6 values differ, retain their existing handling for omissions.
The same default SHALL apply to a saved
`ClientWidth` of at most 1 twip or `ClientHeight` of at most 0 twips on forms eligible for that default.
The reader SHALL refuse a `VB.Form` whose client dimension is still negative after the default and any outer
geometry have been applied, identifying the form, property and saved value. Other designers SHALL load as before.
On a twips `VB.UserControl` in regular MS Sans Serif 8.25 without outer geometry, the reader and writer SHALL
supply the measured dimensions for the following direct children in that font. A ListBox with a
readable `Width`, and no `Height`, `Style`, `IntegralHeight`, `Columns`, `Appearance` or `MultiSelect` line,
takes 450 twips for its height. When both size lines are
omitted, a TextBox, CommandButton or Label takes 1200 × 480 twips, and a Dropdown List takes 1200 × 315.
A project UserControl directly on a twips `VB.Form` without outer geometry SHALL take 3000 × 1125 twips when
both size lines are omitted and its `.ctl` does not enable `InvisibleAtRuntime`, regardless of its client rectangle or saved extents.
Unmeasured omissions in other classes, roots and scales retain their existing handling. Other unreadable or refused
size lines follow the next requirement.

#### Scenario: A control has no saved height

- **GIVEN** a CommandButton with `Width = 1710` and no `Height` line on a twips `VB.Form`
- **WHEN** the form is loaded and saved
- **THEN** the button holds 1710 by 480 twips and the save writes both dimensions

#### Scenario: A control on a pixel form has no saved size

- **GIVEN** a pixel `VB.Form` with all four readable `Client` lines and no outer geometry, and a CommandButton directly on it with neither size line
- **WHEN** the form is loaded and saved
- **THEN** the button holds 1200 by 480 twips and the save writes both dimensions
- **AND** the form keeps its client and scale lines

#### Scenario: A control on a twips form with outer geometry has no saved size

- **GIVEN** a twips `VB.Form` with four readable outer lines and a complete readable client rectangle, and a CheckBox directly on it with neither size line
- **WHEN** the form is loaded and saved
- **THEN** the CheckBox holds 1200 by 480 twips and the save writes both dimensions
- **AND** the form retains its existing rectangle handling

#### Scenario: A form has no saved client width

- **GIVEN** a twips `VB.Form` with `ClientLeft = 60`, `ClientTop = 345` and `ClientHeight = 2010`, and no `ClientWidth` or outer geometry
- **WHEN** the form is loaded and saved
- **THEN** the client rectangle holds and saves `ClientLeft = 120`, `ClientTop = 465`, `ClientWidth = 4560` and `ClientHeight = 3015`

#### Scenario: A saved client dimension triggers the default rectangle

- **GIVEN** a standalone twips `VB.Form` without outer geometry eligible for the default client rectangle, with `ClientWidth` at most 1 twip or `ClientHeight` at most 0 twips
- **WHEN** the form is loaded
- **THEN** the whole client rectangle takes the same values as for an omitted size line
- **AND** `StartUpPosition = 0` opens the 4800 by 3600 twip window at the origin, while `StartUpPosition = 2` centres it

[VB6 runtime measurements for #7675](https://github.com/hexide-io/HexIDE/issues/7675).

#### Scenario: A negative client dimension has no measured default

- **GIVEN** a `VB.Form` with a negative `ClientWidth` or `ClientHeight` that neither the default rectangle nor its outer geometry replaces
- **WHEN** the form is loaded
- **THEN** the reader refuses the load and reports the form, property and saved value with [#6229](https://github.com/hexide-io/HexIDE/issues/6229)

#### Scenario: A Dropdown List on a twips UserControl has no saved size

- **GIVEN** a twips `VB.UserControl` without outer geometry and a direct Dropdown List child in regular MS Sans Serif 8.25 with neither size line
- **WHEN** the `.ctl` is loaded and saved
- **THEN** the Dropdown List holds 1200 by 315 twips and the save writes both dimensions

#### Scenario: A project UserControl has saved extents and no size lines

- **GIVEN** a project UserControl without `InvisibleAtRuntime` directly on a twips `VB.Form` without outer geometry, with `_ExtentX` and `_ExtentY` and neither size line
- **WHEN** the `.frm` is loaded and saved
- **THEN** the placement holds 3000 by 1125 twips and the save writes both dimensions and preserves the extent lines

[VB6 IDE measurements in oracle PRs #6226](https://github.com/hexide-io/HexIDE/pull/6226),
[#6236](https://github.com/hexide-io/HexIDE/pull/6236), [#6244](https://github.com/hexide-io/HexIDE/pull/6244)
[#6628](https://github.com/hexide-io/HexIDE/pull/6628), [#6648](https://github.com/hexide-io/HexIDE/pull/6648) and
[#6698](https://github.com/hexide-io/HexIDE/pull/6698),
[VB6 runtime measurements in oracle PR #7663](https://github.com/hexide-io/HexIDE/pull/7663),
[remaining cases #6229](https://github.com/hexide-io/HexIDE/issues/6229).

### Requirement: A measured outer window rectangle supplies the missing client rectangle

The VB6 form reader SHALL derive the client rectangle when a `VB.Form` has an absent `ScaleMode` or
every `ScaleMode` line reads as 1, each outer edge has one readable whole-twip line
(`Left`, `Top`, `Width` and `Height`), and all client position lines are readable.
The form SHALL have no menu and no `MDIChild` line read as true. The reader SHALL select the
frame below. An absent or readable empty `Caption` counts as empty. An unreadable `Caption`,
or an unreadable or repeated `BorderStyle`, supplies no frame. So does an unreadable or repeated
`ControlBox` in every row but the first, which does not read it.

| `BorderStyle` | `Caption` | `ControlBox` | Left and top insets, width and height deductions (twips) |
|---|---|---|---|
| Absent or 2 | Nonempty | Not read | 120, 465, 240, 585 |
| Absent or 2 | Empty | Nonzero or absent | 120, 465, 240, 585 |
| Absent or 2 | Empty | 0 | 120, 120, 240, 240 |
| 5 | Nonempty | Nonzero or absent | 120, 465, 240, 585 |
| 1, 3 or 4 | Nonempty | Nonzero or absent | 45, 390, 90, 435 |
| 0 | Nonempty | Nonzero or absent | 0, 0, 0, 0 |

Both client size lines SHALL be absent, except that the first row also accepts and ignores
one readable `ClientWidth` line when `ClientHeight` is absent.
The measured window bounds are nonnegative `Left` and `Top`, a width of 1800 through 28800 twips and
a height of 1200 through 18000 twips. The reader SHALL round each outer edge to a whole pixel at
15 twips per pixel (96 DPI) and apply the insets and deductions in the table. The rectangle takes precedence over any client
position lines. A save of the form SHALL write its `Client` and twip `Scale` dimensions without
outer geometry. A project or group save SHALL skip writing either file of a qualifying unchanged
form to its existing path when its source and any companion it would write still exist, using the
same dirty check as the close prompt.
The reader SHALL retain the existing offset handling if a derived client position exceeds the
reader's measurement limit.

#### Scenario: A twips form has only outer dimensions

- **GIVEN** a captioned sizable twips form with no menu, no client dimensions and outer `Left = 1200`, `Top = 1200`, `Width = 8000` and `Height = 5000`
- **WHEN** the form is loaded and saved from its own editor or designer
- **THEN** the client rectangle holds and saves `ClientLeft = 1320`, `ClientTop = 1665`, `ClientWidth = 7755` and `ClientHeight = 4410`
- **AND** the save writes `ScaleWidth = 7755`, `ScaleHeight = 4410` and no outer lines

#### Scenario: Save Project includes a clean outer-line form

- **GIVEN** a qualifying form whose file still has outer lines and whose model matches its render baseline
- **WHEN** its project or group is saved in place
- **THEN** the project's other save destinations proceed as usual and the form and its companion keep their bytes and modification times

#### Scenario: A fixed single frame has outer edges between pixels

- **GIVEN** a captioned form with `BorderStyle = 1`, outer position 1207 by 1207 twips and outer size 8001 by 5011 twips
- **WHEN** the reader derives the client rectangle
- **THEN** the rectangle is 1245, 1590, 7920, 4590 twips, and the form's Save writes matching client and scale dimensions

#### Scenario: A sizable form has no title bar

- **GIVEN** the first scenario's outer lines on a sizable form with an empty caption and `ControlBox = 0`
- **WHEN** the form is loaded and saved
- **THEN** the rectangle is 1320, 1320, 7755, 4755 twips, and the save omits the `Caption` line

#### Scenario: A captioned sizable form has only ClientWidth beside its outer lines

- **GIVEN** the first scenario's form with the added line `ClientWidth = 4800`
- **WHEN** the form is loaded and saved
- **THEN** the reader uses the outer lines to derive 7755 by 4410 twips, and the form's Save writes those client and scale dimensions

#### Scenario: An outer-line form has an unmeasured frame

- **GIVEN** a form with outer size lines, no client size lines and no applicable frame, such as a form with a menu
- **WHEN** the interpreter loads the form to run it
- **THEN** it SHALL refuse the run before loading the form's controls, naming the form, the unmeasured input and #6736
- **AND** resizing a held dimension SHALL keep the refusal, while a form holding only position lines SHALL remain runnable under the existing checks

[Oracle PR #6648](https://github.com/hexide-io/HexIDE/pull/6648),
[#6698](https://github.com/hexide-io/HexIDE/pull/6698), [#6712](https://github.com/hexide-io/HexIDE/pull/6712)
and [#6748](https://github.com/hexide-io/HexIDE/pull/6748).

### Requirement: Save preserves outer axes whose client measurements are absent

For a `VB.Form` outside the measured frames, save SHALL preserve a readable outer line without a matching
`Client` line and any corresponding scale line while that axis is at its load-time value. Axes with
both lines SHALL keep their offset. After a change to a held axis, Save and Make SHALL refuse the
operation, name the affected forms and ask the user to undo the size change.

#### Scenario: Save Project includes a form with held outer dimensions

- **GIVEN** a form with `BorderStyle = 1`, no caption, outer `Width = 8000` and `Height = 5000` and no client dimensions
- **WHEN** the developer saves the project
- **THEN** the form still has `Width = 8000` and `Height = 5000` and has no client dimension lines

#### Scenario: A held axis changes before a save

- **GIVEN** the developer resized a held axis in the untitled `BorderStyle = 1` form
- **WHEN** the developer saves the project
- **THEN** no destination is written and the warning names the form and #6736 and asks the developer to undo the size change
- **AND** the IDE's in-memory render shows the changed client measurement without that axis's outer line

#### Scenario: Undo restores a held axis

- **GIVEN** the developer undid a resize in the untitled `BorderStyle = 1` form and the axis again equals its load-time default
- **WHEN** the developer saves the project
- **THEN** the original outer line and any declared scale line for the axis remain in the file

[#6736](https://github.com/hexide-io/HexIDE/issues/6736).

### Requirement: Malformed designer property lines SHALL stop form load

The reader SHALL refuse lines with a missing assignment or an empty property name inside the
designer block, including inside property blocks and carried controls. Blank lines, comment lines
and block delimiters remain valid. A comment line SHALL be ignored even if it contains `=`. A block
keyword must end at a space, a comment, or the end of the line. `End` and `EndProperty` SHALL accept
only whitespace and a comment after the word. The reader SHALL strip a comment after a closing quote,
skipping doubled quotes inside the text. An opening quote without a closing quote on the same line SHALL
refuse load, on any property of any control. Text following the closing quote SHALL refuse load on one of
VB's own properties, a library control's `Tag` and `ToolTipText` included, and SHALL be ignored on a library
control's or a UserControl's own. A companion citation is exempt only if it takes up the whole value before any
comment. Comments SHALL contribute no companion offsets.

The first such error SHALL report the line number and property diagnostic. Save Project SHALL
keep the refused form's project entry and leave its files untouched. A member that did not load
SHALL keep any existing project encoding record.

#### Scenario: Older files and carried values still load

- **WHEN** a modelled text starts and ends with a double quote but has embedded double quotes written singly
- **THEN** HexIDE SHALL read the text and write its embedded quotes doubled on save
- **AND** an empty assignment, a carried name and a companion citation retain their existing handling

#### Scenario: A property block has an open text

- **WHEN** a text inside a property block, such as a tab's Caption, has an opening quote and no closing quote
- **THEN** the reader SHALL log it, and load the property empty
- **AND** a Font's Name SHALL load as MS Sans Serif on VB's own controls and as Arial on any other, at the saved size
- **AND** the form SHALL count as loaded with errors, so a save asks before it writes over the file
- **AND** a stray word after a closed text or a line with a missing assignment SHALL refuse the form and name the block

#### Scenario: A placed project UserControl has malformed text

- **WHEN** a project's own UserControl has an open quoted text on its placement
- **THEN** the reader SHALL refuse the form and name the property and instance
- **AND** text after a closing quote SHALL refuse the form for its `Tag` or `ToolTipText`, but the UserControl's own saved text ends at the closing quote

[VB6 SP6 measurements and compatibility decisions](https://github.com/hexide-io/HexIDE/issues/7916).

### Requirement: Damaged modelled property lines SHALL protect the original

The reader SHALL apply repeated modelled designer properties in file order, comparing names without
regard to case. Readable duplicates SHALL save as a single line holding the winning value. For a
repeated property of a type other than String or Boolean with at least one readable line, the reader
SHALL recover with `LoadedWithErrors` when a failed line has a quoted value, unrecognised letter-leading
text, or one of the words `True`, `False`, `NaN` or `Infinity`, compared without regard to case. A failed line
beginning with `&` SHALL also recover on Single and Double properties. A qualifying line can occur
anywhere among the duplicates. The reader SHALL retain the invalid-value diagnostic for each such
line, omit the recovered property's raw lines, and keep the last readable value. A recovered form
SHALL stay editable and require Save As. A `VB.MDIForm` SHALL write its original designer header,
including the refused lines (#5313). On the measured `VB.Form` shapes, exactly two qualifying unreadable
lines for `ClientHeight` or a CommandButton's `Height` SHALL also recover with `LoadedWithErrors`, each
line's diagnostic and the default size above. The recovered lines SHALL be omitted. Other unreadable
duplicates without a readable line SHALL retain the raw lines and mark the form unfaithful to save
with a cause naming the property (#4317). Recovery SHALL NOT clear an earlier hold. String and Boolean
properties retain their existing handling. [#6147](https://github.com/hexide-io/HexIDE/issues/6147),
[#6152](https://github.com/hexide-io/HexIDE/issues/6152).

Applying the measured shapes across properties and extending the measured words are reasoned
generalisations. Client-size pixel snapping remains unchanged.
[#4317](https://github.com/hexide-io/HexIDE/issues/4317),
[refused texts in oracle PR #4987](https://github.com/hexide-io/HexIDE/pull/4987),
[IDE load and refused words in oracle PR #6135](https://github.com/hexide-io/HexIDE/pull/6135),
[Save As in oracle PR #6145](https://github.com/hexide-io/HexIDE/pull/6145).

A twip measurement whose value converted to Single is at least 2^31 (except `Height` on a form's control),
or a negative `Height` on anything but a control of a form, SHALL be
left as if that line were absent and SHALL mark the form unfaithful to save with a cause naming the
property and value. Save SHALL refuse these forms before writing the original. These rules follow
[the #4096 measurements](https://github.com/hexide-io/HexIDE/issues/4096#issuecomment-6915523429);
the upper bound shares the reader's geometry path, while the negative rule applies only to `Height`.
VB6 keeps the form editable and opens Save As after load errors. HexIDE protects the original through
its existing read-only gate except for the recovered duplicates described above.
A negative `Width` or `Height`, or a `Height` whose Single value is at least 2^31, on a form's control
follows the next requirement instead (#4179, #4422).

#### Scenario: A readable duplicate

- **GIVEN** a form with a readable `ClientWidth` and `ClientHeigHt = 3000` followed by `ClientHeight = 4000`
- **WHEN** the form is loaded and saved twice
- **THEN** its height holds 4000 twips and each save writes one `ClientHeight` line
- **AND** the two saves are byte-identical

#### Scenario: A failed line does not replace a readable value

- **GIVEN** a form with a readable `ClientWidth` and `ClientHeight = 2000` followed by `ClientHeight = abc`
- **WHEN** the form is loaded
- **THEN** its height holds 2000 twips and the form is editable with load errors
- **AND** Save asks for a new path, writes one `ClientHeight = 2000` line there and leaves the original bytes unchanged

#### Scenario: A readable line follows a failed line

- **GIVEN** a form with a readable `ClientWidth` and `ClientHeight = abc` followed by `ClientHeight = 2000`
- **WHEN** the form is loaded
- **THEN** the reader logs one invalid-value diagnostic and the form remains editable with a height of 2000 twips
- **AND** Save asks for a new path, writes one `ClientHeight = 2000` line there and leaves the original bytes unchanged

#### Scenario: A refused duplicate leaves a readable fractional control size

- **GIVEN** a qualifying Simple Combo with `Width = 114.5` or a qualifying plain ListBox with `Height = 1000.5`
- **AND** the same property has a `False` line before or after the readable line
- **WHEN** the form is loaded
- **THEN** the reader logs the refused line and applies the control's size rule to the rounded readable value
- **AND** Save As writes one `Width = 390` or `Height = 840` line for that control ([oracle PR #7682](https://github.com/hexide-io/HexIDE/pull/7682))

#### Scenario: Two unreadable size lines recover with Save As

- **GIVEN** a twips `VB.Form` without outer geometry with `ClientHeight = abc` followed by `ClientHeight = xyz`, or with the same values on a CommandButton's `Height`
- **WHEN** the form is loaded
- **THEN** the reader logs both invalid-value diagnostics, drops both raw lines and keeps the form editable with load errors
- **AND** Save asks for a new path, writes the default client rectangle or the button's `Height = 480` there and leaves the original bytes unchanged

#### Scenario: No readable line for another repeated property

- **GIVEN** a CommandButton with `TabIndex = True` followed by `TabIndex = False`
- **WHEN** the form is loaded
- **THEN** the reader logs both invalid-value diagnostics, retains both raw lines and marks the form unfaithful to save
- **AND** the form is read-only and Save and Save As leave the original bytes unchanged

#### Scenario: A measurement cannot be set

- **GIVEN** a CommandButton with `Left = 2147483648`
- **WHEN** the form is loaded
- **THEN** the button's Left is left as if the line were absent
- **AND** the form is unfaithful to save and Save leaves the original bytes unchanged

### Requirement: A ScaleMode VB6 refuses SHALL be reported and SHALL protect the original

On a `VB.Form` or a PictureBox whose last `ScaleMode` line is a number from 8 to 100, the reader SHALL report "could not be
set" and keep the line. Where its only `ScaleMode` line is a negative number, a fraction or a word, the reader SHALL report "had
an invalid value" and a save SHALL leave the line out. Either SHALL load the form editable, marked `LoadedWithErrors`, so a
save asks for a new file (#7791).

The examples follow the [VB6 measurements](../../../docs/vb6-fidelity-oracle/a-forms-scalemode-lines-and-the-numbers-they-save.md).
A value VB6 can't read was measured on a form only. A line it can't read beside another, a number above 100, and any other
text, such as `3,5`, weren't measured: the reader says nothing of them and keeps their lines.

#### Scenario: A number VB6 has no scale for
- **WHEN** a form's file gives `ScaleMode = 99`
- **THEN** the load reports "Line 2: Property ScaleMode in Form1 could not be set.", and saving asks for a new file
- **AND** the new file holds `ScaleMode = 99`

#### Scenario: A value VB6 can't read
- **WHEN** a form's file gives `ScaleMode = Bogus`
- **THEN** the load reports "Property ScaleMode in Form1 had an invalid value.", and saving asks for a new file
- **AND** the new file holds no `ScaleMode` line

#### Scenario: A good line after a refused one
- **WHEN** a form's file gives `ScaleMode = 99` and then `ScaleMode = 5`
- **THEN** the load reports nothing, as VB6 does

### Requirement: Recover negative control sizes without overwriting the source

On a `VB.Form`, negative control sizes and control `Height` values whose Single value is at least 2^31
SHALL load as zero with a Begin-line diagnostic, keeping forms editable and runnable. Saves MUST protect the source and use Save As until a new file has been written.

Source: [VB6 SP6 IDE measurements, oracle PR #4350](https://github.com/hexide-io/HexIDE/pull/4350),
[#4179 revised decision](https://github.com/hexide-io/HexIDE/issues/4179), and
[#4422 scope and measurements](https://github.com/hexide-io/HexIDE/issues/4422).

#### Scenario: Opening a negative size
- **WHEN** a Label or CommandButton has Width or Height -150 in a form file
- **THEN** that size reads zero and the localized diagnostic is `Line {0}: Property {1} in {2} could not be set.`, naming the property, control and one-based Begin line
- **AND** the form opens for editing

#### Scenario: Opening a too-large Height
- **WHEN** a control on a form has a Height whose Single value is at least 2^31
- **THEN** Height reads zero with the same Begin-line diagnostic and the form remains editable
- **AND** the form is marked loaded with errors, requiring Save As rather than held unfaithful to save
- **AND** other refused measurements, including those on UserControls and PropertyPages, retain the read-only hold

#### Scenario: Running without opening the designer
- **WHEN** F5 runs that project, whether or not its designer was opened
- **THEN** Form_Load reads the recovered sizes as zero without a host exception

#### Scenario: Saving the recovered form
- **WHEN** Save, Save Project or Save Project Group would overwrite that form's source
- **THEN** the form's Save As picker asks for a new path
- **AND** accepting a new path writes zero there and leaves the original untouched
- **AND** later saves use the new path without another picker

#### Scenario: Cancelling or saving without a picker
- **WHEN** the picker is cancelled
- **THEN** nothing is written for that form
- **WHEN** a noninteractive save would overwrite its source
- **THEN** it refuses with an English sentence naming the form

#### Scenario: Zero sizes and negative positions
- **WHEN** a form contains zero or positive control sizes, or negative Left/Top positions
- **THEN** loading retains the existing behaviour without a size-load diagnostic

### Requirement: Designer text declared as a code module
A code module recognized as designer text SHALL retain its whole source without splitting a header and
carry `DesignerFileAsModule`. All write and edit paths SHALL refuse it without changing its declared kind.
Its localized refusal SHALL name the file and the project or add-in that declared it
([#4459](https://github.com/hexide-io/HexIDE/issues/4459)).

#### Scenario: A contributed project lists a form as a module
- **WHEN** a contributed module starts with a non-blank `VERSION n.nn` line without `CLASS`, then zero or more `Object = ` lines, then `Begin ` (ignoring blank lines)
- **THEN** its code window shows the original source, read-only, and Save, Save As, typing, server workspace edits, project-wide replacement and automation writes refuse it, leaving its bytes unchanged

#### Scenario: A VB6 project lists a designer file as Module
- **WHEN** a `.vbp` lists a designer file under `Module=`
- **THEN** its write and edit paths refuse it without reclassifying it as a form

#### Scenario: An ordinary class module
- **WHEN** the first non-blank line is `VERSION 1.0 CLASS`
- **THEN** the existing module header split and writable save path remain available

### Requirement: A Control project saves a PropertyPage as exposed

When writing a PropertyPage in a project whose type is Control, the IDE SHALL replace an existing
`Attribute VB_Exposed = False` in its leading attribute run with `Attribute VB_Exposed = True` in
its module code, any open code buffer and saved file. Every other line in that leading run SHALL remain unchanged. This applies to
an unedited page and a new page’s first save; creating a page SHALL retain the existing code defaults
until saving (#1661, [measurement](../../../docs/vb6-fidelity-oracle/a-usercontrols-and-a-propertypages-own-events.md)).
Other project types, a missing exposure attribute and UserControl exposure SHALL retain existing behaviour.

#### Scenario: Save an unedited PropertyPage in a Control project
- **WHEN** a PropertyPage loaded with `Attribute VB_Exposed = False` is saved with its own Save without editing
- **THEN** the file and module code contain `Attribute VB_Exposed = True`
- **AND** the other attribute lines are unchanged

#### Scenario: A UserControl keeps its exposure
- **WHEN** a UserControl in a Control project is saved with `Attribute VB_Exposed = False`
- **THEN** that attribute remains False

### Requirement: A TextBox's MultiLine is a modelled property

HexIDE SHALL model a TextBox's `MultiLine` as a Boolean property that the Properties window lists and the designer
sets. The reader SHALL model a single line whose number is whole, as VB6's `-1` is, and keep any other spelling's
line as written. The writer SHALL write `MultiLine = -1 'True` for a multi-line box and no line for a single-line
one ([#6775](https://github.com/hexide-io/HexIDE/issues/6775)).

#### Scenario: Loading the line VB6 writes
- **WHEN** a TextBox's block holds `MultiLine = -1 'True`
- **THEN** the property reads True, the box is multi-line, and the save writes the line between `Left` and `TabIndex`

#### Scenario: A spelling VB6 does not write
- **WHEN** a TextBox's `MultiLine` line holds `0.5`, `1&`, `True` or `NaN`, or the block holds two `MultiLine` lines
- **THEN** the lines are saved as written, and the box is multi-line where the first line with a number has one other than 0

#### Scenario: Making a drawn TextBox multi-line
- **WHEN** the designer sets a TextBox's `MultiLine` to True
- **THEN** the save writes `MultiLine = -1 'True`, and the box's `Text` is saved by the multi-line rule
- **WHEN** it is set back to False
- **THEN** the save writes no `MultiLine` line

### Requirement: Form file numbers save with invariant formatting

The `.frm` reader SHALL read integers invariantly, including Boolean and enum values and control-array
indices. Only saved indices from 0 through 32767 SHALL start a control array. A Font block's `Size`
and a Line's `X1`, `X2`, `Y1` and `Y2` SHALL accept a period or the program locale's decimal separator,
with group separators and non-finite values refused. Other numerical properties SHALL retain their
English-locale interpretation under every locale. The reader SHALL report unreadable Font sizes and
undefined `StartUpPosition` values as load errors and retain the source text. The writer SHALL format
modelled numbers in the invariant culture and write Font sizes without an exponent.

#### Scenario: Loading and saving a form under a different host culture
- **WHEN** a form with `MultiLine = -1 'True`, `ClientLeft = -60` and Font `Size = 9.75` is loaded and saved under ar-SA
- **THEN** its typed properties and saved text match the result under the invariant culture

#### Scenario: A font size uses the program locale's decimal separator
- **WHEN** a form with Font `Size = 9,75` is loaded under de-DE
- **THEN** the font size reads as 9.75 and a save writes `9.75`
- **WHEN** the original form is loaded under en-GB
- **THEN** the load reports that `Size` in `Font` had an invalid value and a save retains the original Font block

#### Scenario: A Line coordinate uses the program locale's decimal separator
- **WHEN** a Line with `X1 = 100,5 'a comment` is loaded under de-DE and saved without an edit to `X1`
- **THEN** the save writes `X1 = 100.5 'a comment` and retains the original spacing
- **WHEN** the original form is loaded under en-GB
- **THEN** the load reports that `X1` had an invalid value and the save retains the original line

See [#7644](https://github.com/hexide-io/HexIDE/issues/7644),
[locale measurements](../../../docs/vb6-fidelity-oracle/more-texts-a-frm-line-can-hold.md#a-decimal-comma-by-the-builds-locale-7644) and
[save measurements](../../../docs/vb6-fidelity-oracle/a-property-named-twice-and-a-measurement-vb6-cant-set-in-a-frm.md#what-vb6s-ide-writes-for-a-fractional-value-under-a-comma-decimal-locale-2026-12-22-7671-ide-sp6).

#### Scenario: A saved index is outside the control-array range
- **WHEN** a single control holds `Index = -1` or `Index = 32768`
- **THEN** its saved index does not create a control array

The [VB6 measurements](../../../docs/vb6-fidelity-oracle/control-arrays.md#what-a-frm-may-hold-for-index-and-loads-bounds-2026-11-16-2701)
record a load error for these indices.

#### Scenario: An undefined startup position in a saved form
- **WHEN** a form with `StartUpPosition = -1` is loaded
- **THEN** the load reports that `StartUpPosition` in the form had an invalid value, keeps the line, and leaves the enum unset

See the [startup-position measurements](../../../docs/vb6-fidelity-oracle/a-forms-startupposition-when-its-file-has-no-line.md#a-saved-startupposition-out-of-range-and-a-client-size-under-one-pixel-2026-12-22-7622-7645-sp6).

## Out of Scope
- **Interpreting preserved binary content.** Binary resources the IDE has no model for stay opaque; they are
  carried, never read.
- **Reproducing the original product's omissions.** The original product omits properties left at their
  default; the IDE writes what it holds. The result is semantically equal and slightly larger, but only where
  the IDE's default for a property is the original product's. Where it is not, a line the IDE leaves out
  reads back as something else: `StartUpPosition` was the measured case, a missing line meaning 0 to the
  original product and 3 to the IDE (#932), which is why the IDE's default is now 0.
- **Preserving the original layout of modelled form/control properties.** These properties are written in the
  IDE's own order and spacing. This does not include recognised `.vbp` lines, whose read order is retained.
