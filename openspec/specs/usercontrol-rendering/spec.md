# usercontrol-rendering Specification

## Purpose
Define what a project's own UserControl looks like when it has been placed on a form: how it is drawn, how
it behaves as part of the host form, and what is drawn when it cannot be rendered properly.

The forcing requirement is that the form must open at all. A form referencing a UserControl the designer
does not understand used to fail to load, leaving the developer with a project they could not edit because
of a control they had not touched — the worst possible response, since it makes one unrecognised type take
out the whole form.
## Requirements
### Requirement: A form referencing a project UserControl SHALL open, with the control in place
Loading a form that hosts a UserControl defined in the same project SHALL succeed, and the control SHALL
occupy its saved position and size.

An unrecognised control type is a reason to draw something different, never a reason to refuse the form.
Keeping the geometry matters as much as loading: a control drawn at the wrong size silently misrepresents
the layout, and any arrangement the developer does around it is done against a false picture.

#### Scenario: Opening a form that hosts a UserControl
- **WHEN** a form referencing a project-defined UserControl is opened
- **THEN** the form loads and the control appears at its saved position and size

### Requirement: A hosted UserControl SHALL be drawn from its own definition
A hosted UserControl SHALL be drawn showing the child controls its definition contains, so it appears on the
host form as it will at run time. Where its definition holds those controls inside containers, they SHALL be
drawn inside those containers.

The point of placing a composite control is that it looks like the thing it is. A generic box conveys
position and size but nothing about whether the layout around it is right, which is the question the
developer is actually asking while arranging the form.

That argument applies with more force to a UserControl built out of containers, which is what a composite
control usually is. Drawing its contents flat would not merely lose the frames — it would pile controls that
belong in different containers on top of each other near the corner, which looks less like the control than
an empty box does.

#### Scenario: A UserControl containing child controls
- **WHEN** a UserControl containing child controls is hosted on a form
- **THEN** those children are visible within its bounds on the host form

#### Scenario: The UserControl's definition changes
- **WHEN** the UserControl's own definition is changed and the host form is opened again
- **THEN** the host form shows the updated appearance

#### Scenario: A UserControl whose children are held by containers
- **WHEN** a UserControl whose definition holds controls inside a container is hosted on a form
- **THEN** those controls appear inside that container, positioned as its definition places them

### Requirement: A hosted UserControl SHALL behave as one control on the host form
On the host form the UserControl SHALL be selectable, movable and resizable as a single control, and its
children SHALL NOT be individually selectable or movable there. Opening the control itself SHALL be
available from the host form.

The children belong to the UserControl's own definition, not to the form. Allowing them to be selected on
the host would invite edits with nowhere to be saved — the host form has no place to record a change to
another file's internals. Treating the control as opaque and offering a way into its own designer keeps
every edit in the file that owns it.

#### Scenario: Clicking a hosted UserControl
- **WHEN** the developer clicks a hosted UserControl on the form
- **THEN** the whole control is selected, not one of its children

#### Scenario: Editing the control itself
- **WHEN** the developer opens the hosted control from the host form
- **THEN** the UserControl's own designer opens, where its children can be edited

### Requirement: Where a UserControl cannot be drawn from its definition, a labelled placeholder SHALL be drawn
Where the definition cannot be resolved — including a UserControl hosted inside another and a circular
reference between definitions — a placeholder SHALL be drawn at the control's position and size, identifying
the type it stands for, and the form SHALL still open.

There will always be a case the renderer cannot resolve, and a circular reference has no correct rendering
at all. A placeholder answers the two questions that survive not knowing what the control looks like — how
much room it takes and what it is — while keeping the promise that the form opens. Labelling it is what
separates a deliberate fallback from a rendering bug.

#### Scenario: A UserControl hosted inside another UserControl
- **WHEN** a UserControl contains another project UserControl
- **THEN** the inner one is drawn as a labelled placeholder and the outer one still renders

#### Scenario: Definitions that reference each other
- **WHEN** two UserControl definitions reference each other
- **THEN** the cycle is detected, a placeholder is drawn, and no form fails to load

### Requirement: Properties the designer does not model SHALL survive a save
Properties on a hosted UserControl that the designer does not recognise SHALL be preserved and written back
unchanged when the form is saved.

A hosted control carries properties belonging to the control's own type, which the designer has no model
for. Dropping what it does not recognise would mean opening a form and saving it — with no edit at all —
silently stripped the control's configuration. Preserving them verbatim costs nothing and is the difference
between a designer that is incomplete and one that is destructive.

#### Scenario: Saving a form with a hosted UserControl
- **WHEN** a form hosting a UserControl is opened and saved without being edited
- **THEN** every property of the hosted control is written back unchanged, including those the designer does not model

#### Scenario: A project UserControl has saved properties after its extents
- **WHEN** a project save writes a hosted project UserControl with raw properties following its `_ExtentY` line
- **THEN** the writer SHALL emit the sorted extender properties and the extents first
- **AND** the writer SHALL emit the carried own properties afterward in their file order

Both orders of the control's own properties were measured in [VB6 SP6](../../../docs/vb6-fidelity-oracle/a-usercontrols-own-propertybag.md#the-order-a-forms-save-writes-a-project-usercontrols-instance-in-2026-11-28-5844-ide-sp6).


### Requirement: A placed UserControl SHALL expose its configured extender members
At run time a placed UserControl SHALL refuse TabIndex, TabStop, SetFocus, CausesValidation and
HelpContextID when its `.ctl` sets CanGetFocus False, except that ForwardFocus True retains TabIndex.
ForwardFocus True SHALL remove TabStop, SetFocus, CausesValidation and HelpContextID. Enabled and Data*
SHALL be absent from the extender regardless of that setting. MousePointer, KeyPreview and RightToLeft
SHALL also be absent. An early-bound refusal SHALL use the interpreter's existing method-or-data-member
compile-error path; a late-bound missing member SHALL raise 438. [VB6 SP6 measurements](../../../docs/vb6-fidelity-oracle/a-pictureboxs-and-an-images-picture-and-dragicon-and-a-forms-picture.md#a-placed-usercontrols-extender-mousepointer-keypreview-and-righttoleft).

InvisibleAtRuntime True SHALL leave Name, Index, Parent and Object as members; Left and Top reads SHALL
raise 393, and other extender members SHALL be absent. A windowed hWnd SHALL be explicitly unimplemented, with
no fabricated value; a windowless hWnd SHALL be absent, per #1631's supervisor decision. Recognised
members without runtime bindings (Parent, Container, CausesValidation and HelpContextID) SHALL
be explicitly refused as unimplemented rather than reported as missing.

Parts A–C of #1631 cover member availability, focus, keys, containers, drawing and lifecycle. Designer
property editing remains separate work.

#### Scenario: A late-bound non-focusable control
- **WHEN** a program reads TabIndex or calls SetFocus through an Object holding a UserControl with CanGetFocus False and ForwardFocus False
- **THEN** the statement raises 438

#### Scenario: An invisible extender
- **WHEN** a program reads Left on a UserControl with InvisibleAtRuntime True
- **THEN** the statement raises 393
- **AND** reading Width instead is refused as a missing member

#### Scenario: Native handles are never invented
- **WHEN** a program reads hWnd on a windowed UserControl
- **THEN** HexIDE refuses the operation as not implemented
- **AND** a windowless UserControl instead refuses hWnd as a missing member


### Requirement: A placed project UserControl SHALL expose its Public members to its container

The interpreter SHALL resolve the extender's names first. Other Public properties, procedures and
module-level variables, including a control's own Enabled, SHALL run on the particular placed instance.
Private and Friend members SHALL be hidden from the container. The container SHALL be able to reach
the Public members by the control's name, through Object, Control or the declared UserControl type,
and on an element of a control array. The extender's Object property SHALL return the placed instance,
giving access to its own members even when they share a name with the extender. A placement without
an attached instance SHALL refuse Object as unimplemented. The caller SHALL receive errors raised by those members with
their original number and description. TypeName SHALL return the UserControl's module name.
[VB6 SP6 measurements in oracle PR #6559](https://github.com/hexide-io/HexIDE/pull/6559).

#### Scenario: Saved properties are read from separate instances
- **WHEN** Form_Load reads Shade from two instances saved with Shade 4 and 9
- **THEN** it reads 4 and 9 respectively

#### Scenario: The extender answers Tag
- **WHEN** a control declares a Public Tag getter and the placed instance has Tag saved as "saved"
- **THEN** reading Tag by the control's name or through an Object returns "saved"
- **AND** reading Tag through the extender's Object property returns the control's own Tag

#### Scenario: A placed control lacks an extender property
- **WHEN** a form reads MousePointer, KeyPreview or RightToLeft on a placed UserControl that declares none of those members
- **THEN** an early-bound read uses the missing-member compile error and a late-bound read raises 438
- **AND** `CallByName` with `VbGet` also raises 438

#### Scenario: A late-bound member is missing or hidden
- **WHEN** an Object holding a placed project UserControl reads a missing, Private or Friend member
- **THEN** the interpreter raises 438, "Object doesn't support this property or method"

#### Scenario: The container calls a missing or hidden method through the extender's Object
- **WHEN** the container makes a late-bound statement call to a missing, Private or Friend method through the extender's Object
- **THEN** the interpreter raises 438 before the method can run

This applies the rule measured for an Object assigned from the placed control to the extender's Object.
[Oracle measurements](../../../docs/vb6-fidelity-oracle/a-form-using-a-project-usercontrols-own-members-and-events.md).

### Requirement: A placed UserControl SHALL receive and forward focus keys
Tab SHALL skip CanGetFocus False, ForwardFocus True and InvisibleAtRuntime controls, while a windowless
UserControl and a child of a ControlContainer SHALL be separate stops. Controls without TabIndex SHALL
leave holes; out-of-range file indices SHALL take free positions in form order.

AccessKeys SHALL require Alt. A normal UserControl SHALL receive AccessKeyPress with the lower-case
letter before taking focus. ForwardFocus SHALL send the key to the next focusable control in tab order;
CanGetFocus False SHALL send it to the first. A UserControl receiving another control's access key,
including a Label's, SHALL receive AccessKeyPress for that key even without AccessKeys of its own.

#### Scenario: Access key forwarding
- **WHEN** Alt+Z activates a CanGetFocus False UserControl whose AccessKeys is z
- **THEN** the first focusable control takes focus
- **AND** if that destination is a UserControl it receives AccessKeyPress 122

### Requirement: DefaultCancel SHALL route Enter and Esc to the UserControl
DefaultCancel True SHALL expose Default and Cancel, initially False. Default True SHALL make
Ambient.DisplayAsDefault True and raise AmbientChanged with DisplayAsDefault. With Default and Cancel
True, Enter from a TextBox SHALL raise AccessKeyPress 13 on the UserControl without TextBox KeyPress,
and Esc SHALL raise 27. CommandButton focus SHALL make DisplayAsDefault False; Enter SHALL click that
button. Each placed control SHALL execute its handlers on its own instance using the program's shared
interpreter and event queue.

#### Scenario: Enter in a TextBox
- **WHEN** a TextBox has focus and a DefaultCancel UserControl has Default True
- **THEN** the UserControl receives AccessKeyPress 13
- **AND** the TextBox receives no KeyPress for Enter

### Requirement: UserControl containers and drawing SHALL follow measured settings

At run time Container assignment into a ControlContainer UserControl SHALL preserve Left and Top;
assignment into a plain or InvisibleAtRuntime UserControl SHALL raise 425. ContainedControls.Count
SHALL count the placed children, and its items SHALL be those controls, the one in front first (#9085). An index
with no control SHALL raise 381. A control put into it at run time SHALL lie in front of the others there. Alignable SHALL expose Align initially as Integer 0 and Negotiate
reads SHALL raise 393. Align 2 SHALL span the form width at its bottom, preserving the control height.
BackStyle 0 SHALL show the underlying form rather than paint the UserControl BackColor.

#### Scenario: Moving a control into a ControlContainer
- **WHEN** a program assigns a CommandButton's Container to an eligible UserControl
- **THEN** Container identifies that UserControl and Left and Top retain their values

### Requirement: UserControl events SHALL follow the measured order

Focus entry SHALL raise EnterFocus, the form's instance GotFocus, then the control's GotFocus;
a windowless instance SHALL raise the form's GotFocus first. Leaving SHALL raise the control's
LostFocus, ExitFocus, then the form's instance LostFocus. Between UserControls, the new EnterFocus
SHALL precede the old LostFocus and ExitFocus, before the form's old LostFocus and new GotFocus and
the new control's GotFocus.

Startup SHALL raise Initialize, ReadProperties and Resize in form order with windowless instances
last. Show SHALL follow Form_Load and precede Form_Activate. Unload SHALL raise Hide then Terminate
per control. InvisibleAtRuntime instances SHALL raise only Initialize, ReadProperties and Terminate.

#### Scenario: An invisible instance loads and unloads
- **WHEN** its form starts and subsequently unloads
- **THEN** Initialize and ReadProperties run before Form_Load and Terminate runs on unload
- **AND** Resize, Show and Hide do not run

### Requirement: Placed UserControls SHALL deliver their own events to the form

A placed project UserControl SHALL deliver its own events synchronously to its form's
`<name>_<event>` handler from Form_Load on. An array element SHALL pass its Integer Index first.
Raises during Initialize, ReadProperties or Resize as the control loads SHALL be lost, including
during Load of an array element. Measured in VB6 SP6 native and p-code in
[oracle PR #6559](https://github.com/hexide-io/HexIDE/pull/6559).

#### Scenario: A placed UserControl raises an event as its form loads
- **WHEN** the control raises its own event in Initialize, ReadProperties or Resize during load
- **THEN** the form's handler does not run

#### Scenario: Placed UserControls raise an event in Show
- **WHEN** single controls and two array elements raise their own events in Show after Form_Load
- **THEN** the form's handlers run synchronously in Show order before Form_Activate
- **AND** the array handler receives each element's Index first

#### Scenario: An array element raises an event after Load
- **WHEN** a new array element raises its own event after Load has returned
- **THEN** the form's handler runs synchronously with the new element's Index first

### Requirement: A project UserControl SHALL run the placed UserControls it contains

At run time, a UserControl containing project UserControls SHALL start them after its
Initialize and before its ReadProperties. Each inner control SHALL run Initialize, ReadProperties and
Resize before its events connect to the outer instance. The outer control SHALL receive subsequent
events synchronously in its `<name>_<event>` handlers, with an array element's Integer Index first.
Measured in VB6 SP6 native and p-code in [#6584](https://github.com/hexide-io/HexIDE/issues/6584).

#### Scenario: A saved project contains nested UserControls
- **WHEN** the project is opened, or the outer `.ctl` is read again in the IDE
- **THEN** the placement SHALL use the inner control's definition regardless of `.vbp` order
- **AND** a placement that would close a cycle SHALL be carried for save and refused at run time

#### Scenario: A saved placement exceeds HexIDE's cross-file limits
- **WHEN** a form or UserControl is read or reread
- **THEN** a UserControl type SHALL be at most 24 UserControl levels tall, including its own level
- **AND** each form or UserControl SHALL admit at most 10,000 controls made by expanding project UserControls, counting each copy and the controls it contains
- **AND** rereading a `.ctl` in place SHALL account for its placements in already loaded forms and UserControls
- **AND** each placement beyond either limit SHALL be carried for save and refused at run time
- **AND** when a reread's ordinary controls alone exceed the budget of an existing ancestor, the reread SHALL keep those controls and the runtime SHALL refuse the oversized expansion

These are HexIDE's limits. VB6's limits across files are unmeasured ([#7570](https://github.com/hexide-io/HexIDE/issues/7570)).

#### Scenario: The outer control loads and shows
- **WHEN** the outer control calls an inner control from ReadProperties
- **THEN** the inner control's saved properties have been read and its events reach the outer handler
- **AND** the inner controls' Show events run before the outer control's Show, after Form_Load and before Form_Activate

#### Scenario: The outer control loads and resizes inner controls
- **WHEN** the outer control loads an inner array element that contains no project UserControls
- **THEN** the element's Initialize, ReadProperties and Resize run during Load and their raises do not reach the outer handler
- **AND** subsequent raises reach the outer handler with the new element's Index
- **AND** changing a placed inner control's Width raises its Resize during the assignment

#### Scenario: The form unloads
- **WHEN** the form unloads with placed and runtime-loaded inner controls
- **THEN** each outer element runs Hide and Terminate in index order before its inner controls run Hide and Terminate
- **AND** the outer instance no longer receives events raised during its inner controls' Terminate

#### Scenario: Loading an array element that contains project UserControls
- **WHEN** a program uses Load to create an array element that itself contains placed project UserControls
- **THEN** the inner controls run Initialize, ReadProperties and Resize between the new outer element's Initialize and ReadProperties
- **AND** the inner controls read their saved `.ctl` properties and start at their saved positions
- **AND** the inner controls run Show before the outer element when it first shows

Measured in [#6685](../../../docs/vb6-fidelity-oracle/a-usercontrols-extender-read-from-inside-it.md#a-usercontrol-array-element-holding-a-project-usercontrol-6685).

### Requirement: Placed UserControl Ambient reads

A running UserControl SHALL read BackColor, ForeColor and Font from the form or from the UserControl
whose `.ctl` contains it. Intermediate containers in the measured placements SHALL pass those values through.
The other Ambient reads SHALL follow
[#4149](https://github.com/hexide-io/HexIDE/issues/4149), [#7581](https://github.com/hexide-io/HexIDE/issues/7581)
and [#7699](https://github.com/hexide-io/HexIDE/issues/7699).
Design-time UserControl execution remains unavailable.

#### Scenario: Reading the form font during startup
- **WHEN** a UserControl reads Ambient.Font in ReadProperties on a form with Arial 12 Bold
- **THEN** the object reads Name Arial, Size 12, Bold True and Italic False

#### Scenario: Reading colours and Font through a container
- **WHEN** a UserControl reads Ambient.BackColor, Ambient.ForeColor and Ambient.Font on an SSTab page or in a Toolbar on a form
- **THEN** it reads the form's colours and Font
- **AND** a UserControl drawn in another UserControl's `.ctl` reads the outer UserControl's colours and Font

#### Scenario: Reading Ambient in a Toolbar on an MDIForm
- **WHEN** a UserControl in a Toolbar on an MDIForm reads Ambient
- **THEN** BackColor reads the MDIForm's BackColor, ForeColor reads &H80000008, and Font reads MS Sans Serif 8.25
- **AND** DisplayName reads its instance name, UserMode reads True, ScaleUnits reads "Twip", TextAlign reads 0, UIDead reads False and Palette reads an empty Picture

#### Scenario: Reading Ambient in a ControlContainer directly on a form
- **WHEN** a UserControl is placed in the `.frm` directly inside a ControlContainer UserControl that is itself directly on the form
- **THEN** BackColor, ForeColor and Font read the form's values
- **AND** DisplayName reads its instance name, UserMode reads True, ScaleUnits reads "Twip", TextAlign reads 0, UIDead reads False and Palette reads an empty Picture

#### Scenario: Reading UIDead in a Toolbar on a form
- **WHEN** a UserControl in a Toolbar on an ordinary form reads Ambient.UIDead
- **THEN** it reads False

#### Scenario: Reading Palette
- **WHEN** a running UserControl reads Ambient.Palette
- **THEN** it receives a Picture object with Handle 0 and Type 0
- **AND** each read gives another object, so `Ambient.Palette Is Ambient.Palette` is False
- **AND** as a value it reads its handle, so VarType is 3 and IsNumeric is True ([#7699](https://github.com/hexide-io/HexIDE/issues/7699))
- **AND** TypeOf is True for Picture, StdPicture, IPictureDisp and Object
- **AND** KeepOriginalFormat, Attributes and CurDC raise 438

#### Scenario: Reading the Palette's hPal directly
- **WHEN** a UserControl reads `Ambient.Palette.hPal` directly
- **THEN** it raises -2147467259 with description "Method '~' of object '~' failed"

#### Scenario: Reading the instance name and mode
- **WHEN** a running UserControl reads Ambient.DisplayName, Ambient.UserMode and Ambient.ShowHatching
- **THEN** it reads its instance name, True and False respectively, except where the next scenario refuses ShowHatching

#### Scenario: Reading an unmeasured member
- **WHEN** a UserControl reads the Palette's hPal through an Object variable holding the Palette or Ambient, writes hPal, calls Render or uses TypeOf with an unmeasured type
- **OR** the UserControl reads RightToLeft or UIDead inside another UserControl's `.ctl` or on an SSTab page, or RightToLeft in a Toolbar
- **OR** a UserControl in a Toolbar on an MDIForm or in a ControlContainer directly on a form reads LocaleID, MessageReflect, SupportsMnemonics, ShowGrabHandles or ShowHatching
- **OR** a child placed in the ControlContainer reads RightToLeft or DisplayAsDefault
- **THEN** the operation is explicitly refused as unimplemented ([#7699](https://github.com/hexide-io/HexIDE/issues/7699))

#### Scenario: Reading RightToLeft on a right-to-left form
- **WHEN** a UserControl on a right-to-left form reads Ambient.RightToLeft
- **THEN** the read is explicitly refused as unimplemented ([#7589](https://github.com/hexide-io/HexIDE/issues/7589))

#### Scenario: Reading Ambient on an unmeasured host
- **WHEN** a UserControl reads Ambient while placed in a Frame inside the holder, in a holder inside a Frame,
  or in a holder inside another UserControl's `.ctl`
- **THEN** the read is explicitly refused as unimplemented ([#7699](https://github.com/hexide-io/HexIDE/issues/7699))

#### Scenario: A refusal while the form loads its controls
- **WHEN** a UserControl's Initialize, ReadProperties or Resize reads a member HexIDE refuses
- **THEN** the refusal is reported as one in any event procedure is, rather than ending the run unreported

### Requirement: Ambient.LocaleID SHALL answer only where it was measured

On a host where Ambient.LocaleID was measured, a running UserControl's Ambient.LocaleID SHALL read 1033 whatever the
user locale where Windows' system locale and interface languages are US English, as measured (#4266). Which of those
it follows is unmeasured, so it SHALL refuse explicitly where any of them differs, and off Windows
([#7699](https://github.com/hexide-io/HexIDE/issues/7699)).

#### Scenario: An en-GB user locale on US English Windows
- **WHEN** a UserControl reads Ambient.LocaleID with the user locale en-GB and the system locale and interface
  languages US English
- **THEN** it reads 1033

### Requirement: A loaded UserControl array element SHALL run its own code

Loaded array elements SHALL attach their own module instance and run Initialize, ReadProperties and
Resize inside Load, skipping InitProperties. They SHALL start hidden and take their geometry and Tag
from the live template. Show SHALL be deferred, and form teardown SHALL include loaded elements in
index order. The order applies when Initialize leaves Extender alone. An Extender read there still
refuses as unimplemented ([#6898](https://github.com/hexide-io/HexIDE/issues/6898)).
Measured in [#6800](https://github.com/hexide-io/HexIDE/issues/6800) and [the #4337 oracle correction](../../../docs/vb6-fidelity-oracle/loading-an-element-of-a-usercontrol-array.md#a-correction-this-order-comes-from-reading-the-extender-in-initialize-2026-12-12-6701).

#### Scenario: Loading a hidden array element
- **WHEN** a program loads a new UserControl array element
- **THEN** the live template's WriteProperties runs with a fresh PropertyBag before the element's Initialize
- **AND** ReadProperties reads that bag with zero Left, Top, Width and Height and the template's current Tag
- **AND** the element takes the template's live Left, Top, Width and Height before Resize runs
- **AND** the element stays hidden throughout Load

#### Scenario: Bringing a loaded element to the front in its creation Resize
- **WHEN** a UserControl array element calls `Extender.ZOrder 0` in its Resize during Load
- **THEN** a windowless element SHALL remain at the front of its plane after Load returns
- **AND** a windowed element SHALL finish Load below its template

Measured in [#7641](../../../docs/vb6-fidelity-oracle/what-zorder-does-at-run-time.md#zorder-in-a-loaded-elements-own-resize-2026-12-22-7641-make-native-and-p-code-sp6).

#### Scenario: Transferring properties from the template
- **WHEN** the template writes into the fresh Load bag
- **THEN** the bag stores Integer, Long, String, Boolean, Single, Double, Currency, Date and Null as written
- **AND** Byte becomes Integer, Empty becomes an empty String, and Fonts and Pictures are copied at the time of writing
- **AND** Nothing and values equal to their write defaults are omitted, and the last stored write for a name wins
- **AND** Integer and Boolean names are converted to strings, and an empty name raises 5 on write or read
- **AND** writing an array raises 328 and reading during WriteProperties raises 425
- **AND** a missing name returns the read default if supplied, or raises 327

Measured in `docs/vb6-fidelity-oracle/what-a-usercontrols-writeproperties-hands-to-load.md` (#6848, #6857).

#### Scenario: Showing loaded elements before the form appears
- **WHEN** loaded elements are made visible before the form shows
- **THEN** Show runs in index order with the other elements before Form_Activate

#### Scenario: Showing a loaded element on a visible form
- **WHEN** the program sets the loaded element's Visible to True on a showing form
- **THEN** Show waits until that statement has returned

#### Scenario: Unloading the form with loaded elements
- **WHEN** a program executes Unload Me
- **THEN** Form_Unload runs before each element's Hide and Terminate, in index order

#### Scenario: Unloading a runtime-loaded element on its own
- **WHEN** a program executes Unload on a runtime-loaded UserControl array element
- **THEN** a shown element SHALL run Hide and then Terminate, and an element left hidden SHALL run Terminate alone
- **AND** an element made visible in Form_Load and unloaded before Show SHALL run Terminate alone
- **AND** when a shown element contains a shown UserControl, the inner control SHALL run Hide and Terminate after the outer element's Terminate
- **AND** WriteProperties SHALL not run during Unload

Measured in [#7560](../../../docs/vb6-fidelity-oracle/loading-an-element-of-a-usercontrol-array.md#unloading-an-element-on-its-own-2026-12-22-7560-sp6) and [#7710](../../../docs/vb6-fidelity-oracle/loading-an-element-of-a-usercontrol-array.md#an-element-shown-and-unloaded-before-its-form-shows-2026-12-22-7710-sp6).

### Requirement: A running UserControl SHALL read and set the measured members of its own Extender

Bare and UserControl-qualified Extender SHALL identify the same placement after Initialize and support
the measured reads and assignments below. Unmeasured members, assignments and method calls SHALL
refuse explicitly as unimplemented
([#6899](https://github.com/hexide-io/HexIDE/issues/6899)).
Measured in [VB6 SP6](../../../docs/vb6-fidelity-oracle/a-usercontrols-extender-read-from-inside-it.md).

#### Scenario: Reading the placed control
- **WHEN** a placed UserControl reads its Extender
- **THEN** Name, Left, Top, Width, Height, Tag, TabIndex and TabStop read the placement's values in the measured configurations
- **AND** Parent and Container identify its form or enclosing UserControl
- **AND** ToolTipText is empty, and HelpContextID, WhatsThisHelpID and DragMode are zero when left at their defaults

#### Scenario: Reading Index
- **WHEN** the instance is an element of a control array
- **THEN** the read gives its index
- **AND** the read on a standalone placement raises 343

#### Scenario: Reading local visibility
- **WHEN** a visible placement runs ReadProperties while the form is loading
- **THEN** its Extender.Visible reads True even though the form-side read in Form_Load is False
- **AND** a hidden element created by Load reads False until shown
- **AND** Hide during form unload reads False

#### Scenario: Reaching the instance's public members
- **WHEN** a placed UserControl reads or assigns a public property or reads a public function through Extender
- **THEN** the matching Property Get, function or Property Let runs on the instance
- **AND** Extender.Object gives that instance and TypeName gives its class
- **AND** a public Enabled Property Get or Let runs once per access, including with the Enabled procedure ID
- **AND** the form can read that getter through CallByName
- **AND** both reading and assigning Enabled raise 438 when the control exposes no Enabled

#### Scenario: Reading the other measured extender members
- **WHEN** Show reads the Extender of a control saved with no DragIcon and with DefaultCancel off
- **THEN** DragIcon gives a Picture
- **AND** Cancel, Default, DataField, DataMember, DataChanged, DataSource and DataBindings raise 438
- **AND** other missing names continue to raise 438

#### Scenario: Assigning to the placement from Show
- **WHEN** Show assigns Left, Top, Width, Height or a String Tag through Extender
- **THEN** the placement has the new value
- **AND** a change in Width or Height runs Resize inside the assignment

#### Scenario: Calling the measured extender methods
- **WHEN** Show calls Extender.Move with Left and Top, or with Left, Top, Width and Height
- **THEN** the control's Move applies the supplied coordinates and preserves omitted dimensions
- **AND** ZOrder with no argument or with 0 uses the control's ZOrder
- **AND** ShowWhatsThis and Drag 0 return successfully

#### Scenario: Calling a shown placement's extender
- **WHEN** the code of a placed UserControl calls its Extender after the form has shown it
- **THEN** SetFocus uses the placement's SetFocus
- **AND** ZOrder 1 uses the placement's ZOrder, and ZOrder 5 raises error 5

#### Scenario: Changing a placed control's visibility
- **WHEN** a program changes the Visible property of a UserControl placed directly on its shown form
- **THEN** changing to False runs Hide inside the assignment and changing to True posts Show for the next event pump
- **AND** a Boolean assignment through the control's Extender takes the same path and reads back immediately
- **AND** hiding or showing only the form raises neither event

Measured in [#6899](https://github.com/hexide-io/HexIDE/issues/6899) and
[the VB6 SP6 methods probe](../../../docs/vb6-fidelity-oracle/a-usercontrols-extender-read-from-inside-it.md#methods-with-their-arguments-a-control-array-element-and-resize-2026-12-22-6899-make-native-and-p-code-sp6).

#### Scenario: Unloading a form with a pending Show
- **WHEN** the form starts tearing down after its unload handlers permit it
- **THEN** pending visibility-driven Show events for its controls SHALL be dropped, including when a Hide or Terminate handler pumps events
- **AND** the extender's Boolean Visible assignment, SetFocus, and ZOrder 1 or 5 SHALL refuse from that point on

### Requirement: Form ambient changes reach placed UserControls

The runtime SHALL raise UserControl_AmbientChanged synchronously on each UserControl, in file order, when
its form's colour changes or font is assigned. Unchanged colours SHALL be silent; unchanged font assignments SHALL notify.
PictureBox- and Frame-hosted controls on a form SHALL read the form's ambients. Notifications SHALL run during Form_Load
without Paint.

#### Scenario: Colour assignments

- **WHEN** a form changes BackColor or ForeColor
- **THEN** each UserControl receives the corresponding property name before the next statement, reading the new value
- **AND** assigning the current colour raises nothing

#### Scenario: Font assignments

- **WHEN** the form's FontName, FontSize or FontItalic is assigned, even its current value, or Font.Bold is set True,
  or Set Font assigns a shared font, or that font is subsequently mutated
- **THEN** each UserControl receives "Font" before the next statement
- **AND** Caption, PictureBox and Frame colour/font changes raise no ambient event

#### Scenario: PictureBox containment

- **GIVEN** UC2 inside Picture1 precedes UC11 in the form file
- **WHEN** the form changes an ambient during Form_Load or later
- **THEN** UC2 receives the event before UC11 and both read the form's new values, regardless of Picture1's values

#### Scenario: Frame containment

- **GIVEN** a UserControl inside a Frame
- **WHEN** the form changes an ambient, or the control reads one
- **THEN** the control is notified with the others and reads the form's values, regardless of the Frame's

Measured native and p-code in [#4448](https://github.com/hexide-io/HexIDE/issues/4448) (oracle PR #4630).
