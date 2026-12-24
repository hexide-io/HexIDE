# Design: IDE looks (#7491)

Status: approved for building, 2026-12-22. Drafted 2026-12-20. Read at main `edccd6ba9`. The spikes in tasks.md 1.1, 1.1b, 1.2 and 1.4 ran
on 2026-12-21, on the scratch branch `spike/7491-scope` (§4, §7, §10). Everything else is reasoned, not built, and
where a line says so, a later task checks it. hexide-gen advised on
packaging and signing (§2, §6, §7, §11), from the package-format change and `RegistrationGrants.cs`. The supervisor's
security review (2026-12-21) added the setter allowlist (§2) and the security indicators (§5). hexide-gen's review of
§2, §5 and §7 (on the PR, 2026-12-21) added the per-dialog prompt rule and the icon re-supply (§5), the version rule,
the shared-assembly note and the crash-loop guard (§7).

## 1. What a look is

A look is a set of control themes and an optional icon set that restyles HexIDE's chrome. It has an id, such as
`hexide.basic/retro`, and a display name taken from its owner's text.

- **It's code.** Its control themes are compiled AXAML in its owner's assembly, loaded through an `avares://`
  address.
- **Colour stays the theme's.** Its templates take their colours from the active colour theme's keys, as the core's
  chrome does, never from literals. A look and a colour theme are chosen separately.
- **One look at a time.** With no look selected, the core look applies: SimpleTheme and the colour theme, as now.

## 2. The grant

`RegistrationGrants` (`IDE/HexIDE/Addins/RegistrationGrants.cs:149`) is HexIDE's own list of what each owner may
register. It denies by default, and a package can't grant itself anything. Looks get a family of their own.

- **`Looks`:** a new grant member listing the look ids an owner may register. Only HexIDE's own add-ins hold it
  ("Grants SHALL be held only by the owners HexIDE names").
- **Until #3411's phase 3,** that's the Basic provider HexIDE composes, whose look is as trusted as the rest of
  HexIDE's own code: only `BasicProviderComposition` makes a composed origin. The look grant sits with the provider's
  others and moves with them when it becomes the signed `hexide.basic` package. A package that takes the provider's id
  before then holds nothing.
- **The look's name** is a text key the same grant gives the owner, so a look can't show the IDE's own words, or another
  look's, beside the setting that turns it off.
- **What a look's dictionary may key:**
  - control themes keyed on the types in one allowlist that HexIDE's source keeps, `LookThemeTypes`: the chrome's
    own controls, the Avalonia, Dock and AvaloniaEdit types the chrome uses, and HexIDE's chrome controls (§10);
  - icon images keyed on the core's icon keys (§12).
  A look gets no string keys other than those, no `Str.*` key, and no key the trust and consent views read.
- **Don't widen `ResourceTypeAssemblies`** (`:28`). That member lets an owner theme its own types, and a look themes
  core and framework types, so the two stay apart and `RegistrationGrantsTests` keeps checking each.
- **The look grant's exception** to "A registered dictionary SHALL NOT change what the IDE shows": a look's
  dictionary is the one registration that may hold keys the IDE holds, and only those in `LookThemeTypes`. It is
  never merged into the application's resources (§4).
- **What a look's themes may set: presentational properties only.** A control theme keyed on `Button` could set
  `Command`, `IsEnabled`, `IsVisible`, `Content` or `DataContext` on every IDE button the look reaches, not just its
  shape. First-party-only makes that an accident rather than an attack, but an accident that disables Stop or blanks
  a dialog is still a security outcome. So:
  - **Every setter is read at registration,** in each theme and under each nested selector (`^:pointerover`,
    `/template/ …`), and its property must be on `LookSetterProperties`, an allowlist HexIDE's source keeps. It starts
    small: `Template`, the brushes, `BorderThickness`, `CornerRadius`, `Padding`, the font properties, the content
    alignments, `MinWidth` and `MinHeight`. Anything that can hide, disable, retarget or replace content is left off:
    `IsVisible`, `IsEnabled`, `Opacity`, `Width`, `Height`, the maximum sizes, the command and content properties,
    `DataContext`, `ToolTip`, `ContextMenu`, `Focusable`, `IsHitTestVisible`, transforms and `ZIndex`. Task 2.1
    settles the list.
  - **A setter's value** is a constant or a reference to a colour theme key. Any other binding is refused, so a setter
    can't reach a view model. Only a colour may be a reference; a size, a font or an alignment is a constant.
  - **A theme that would draw nothing is refused:** one with no template of its own or its base's, since a theme for a
    type replaces the core's whole, and one whose `Foreground` is transparent or null.
  - **The one base that isn't read:** a theme may be based on the core's own theme for the same type, matched by
    reference. What the core's theme sets is what the core look sets already, such as a text box's Cut, Copy and Paste
    menu or a scroll bar's context menu, which a look can't set and shouldn't lose. Only what the look sets over it is
    checked. The core's theme for another type is refused as a base.
  - **One refused setter refuses the whole look,** and the log names the selector and the property, as a refused key
    does. A test registers a look that sets `Command` on `Button`.
  - **The limit, stated plainly:** a template is compiled code, and what its parts do can't be read at registration.
    A template can still drop a part or leave its content unpresented. The setter check catches the easy accident.
    The guarantee is §5, which keeps the trust surfaces and security indicators out of a look's reach altogether, with
    first-party trust and §10's render and path tests behind it.

## 3. The registration seam

The owned host gains `RegisterLook(id, nameKey, dictionaryAddress, iconsAddress?)`, returning a disposable
registration as `RegisterResources` does. The IDE's own host refuses it, as it refuses `RegisterResources`. The
call records the look, and it activates nothing: activation happens at start-up, from the setting (§6, §7).

Registering checks the grant, reads every key in the dictionary and its merged dictionaries, and every setter in
every theme (§2). It refuses the whole look on one refused key or setter, and logs which. The key reading is the same
as `RegisterResources`', against the look's allowlist.

## 4. Where a look applies

**Not the application's resources.** VB6's controls set `StyleKeyOverride` to their base Avalonia type, so a
type-keyed `Button` theme at application level would also restyle:
- a running program's controls;
- the designer's pictures of controls, which are real controls rendered inside the IDE's tree;
- the runtime's own `MsgBox` and `InputBox`.

That would break theme-packs' "The form design surface SHALL NOT follow the IDE theme" and "A program's system colours
SHALL be its own". Reasoned, not checked: those requirements govern colours, and a template would change shapes too.

**Allowlisted roots instead.** The IDE merges the active look's dictionary into the resources of:
- the main window;
- each IDE dialog `WindowManager` opens, from an allowlist of dialog kinds, the Options window included;
- each window that floats tools out of the main one.

No look is applied when the IDE hosts programs inside its own window (`Static.SingleView`), because a look given to that
window would reach them.

A running program's windows aren't IDE dialogs, so they never get it, and neither does the standalone runner, which
loads no look. The runtime's `MsgBox` and `InputBox` are opened by the runtime, so they never get it either.

**Inside an allowlisted root, a pin to the core look.** `CoreLook.Pinned` is an attached property that gives an element
the core's control themes in its own resources, so it and its subtree draw as with no look. It pins:
- the form design surface, on its `ThemeVariantScope`, which stays (CLAUDE.md);
- every trust surface inside a window that gets the look (§5).

It was going to be a control wrapped around each surface, `CoreLookScope`. A property puts nothing in the tree, so no
automation path moves, and it can pin one menu item, which a wrapper can't. Three things a list of the core's themes
alone would miss:
- **a type the core has no theme for,** such as `Thumb` outside a scroll bar: the pin holds an empty theme for it, or the
  search would go on to the look's;
- **what comes down by inheritance:** a look's theme on a control around the surface can set a font or a text colour,
  so a pin binds the six inherited text properties to the window's own, unless the surface sets its own;
- **an element given new resources in markup,** which drops what the pin put there: it's put back as the element is
  attached, before its contents are.

A pin set after the element was shown would hold nothing, so it throws, as giving a look to a window that already has
content does.

**Checked by the spike** (tasks.md 1.1, 2026-12-21): four headless tests on Avalonia 12.1.6, all passing,
`LookScopeSpikeTests` on branch `spike/7491-scope`. They use a stand-in look theme for `Button`, not Classic.Avalonia's,
because the question is precedence, not drawing. Classic.Avalonia's own theme is task 1.2's. Three of the tests show:
1. a look theme in a window's resources reaches that window's buttons;
2. a scope holding the core's own `Button` theme keeps it for its subtree;
3. the same holds for a control keyed on its base type, as VB6's controls are;
4. another window, as a running program's is, is untouched.

Deleting the scope's core theme fails the two tests behind 2 and 3, so they have teeth. The fourth test pins a
finding: a look added to a window after its content attached isn't picked up. Implicit themes are resolved when a
control attaches and are not looked up again. Two rules follow:
- the look is merged into a root's resources before its content attaches, and a pin is set before its element is shown;
- a look can't switch live without re-attaching the chrome, which §7 already rules out.

**Popups and menus, checked too** (tasks.md 1.1b, 2026-12-21): three more headless tests, all passing. Here the stand-in
look is the core theme plus a marker setter, so menus still open under it:
- a context menu opened from a control inside a scope keeps the core theme, both the menu and its items, while one
  outside the scope takes the look;
- a menu item that holds the core's `MenuItem` theme in its own resources keeps it, and so does its submenu;
- a menu item pinned only by setting its `Theme` keeps the core theme itself, but its submenu takes the look.

Removing the scope or the item's resources fails the first two. One more finding, which bears on coverage (§10): a
top-level menu item takes the `Menu`'s `ItemContainerTheme`, not the implicit `MenuItem` theme. So a look that themes
`MenuItem` alone doesn't reach the menu bar, and a scope that re-supplies `MenuItem` alone doesn't pin it. Containers
themed through a parent's `ItemContainerTheme` need the parent's theme too, in a look and in a scope.

## 5. What a look never reaches

A look must not be able to restyle or hide Allow and Block, nor hide its own off switch. These keep the core look,
whatever look is active. The set comes from the code, so nobody has to remember it when they add one:
- **every security prompt,** by `ISecurityPrompt`. A message box is one per instance, when it's opened with
  `MessageBoxLayout.SecurityPrompt`, as the network-folder consent is. So message boxes can be on §4's allowlist, and one
  that asks a security question pins itself;
- **every add-in's tool window,** because an add-in can ask a security question in its own, as AI Chat's approvals do, and
  its assembly can't name the pin. `AddinToolWindowView`, which hosts them all, is pinned. Letting a look into the rest of
  such a window is a later decision. The test reads every shipped project's source for a prompt whose view the IDE doesn't
  choose, and asks what pins it;
- **every view that shows a trust verdict,** by `BrandText.TrustVerdictKeys`, HexIDE's own list of trust wording: the
  consent and trust-chain views, the revocation notice and Options' Add-Ins pages today;
- **every control that changes a security grant,** by `AutomationGuard.IsSecurityGrant`, which `SecurityInventoryTests`
  already requires on each control bound to a `[SecurityGrant]` member. The mark pins the control, so none can be added
  without it. Options → Environment → General's Start Automation box is pinned that way, and the rest of its page takes
  the look;
- **the pages where trust is taken back,** which hold neither: project consents, workspace files and the server chat
  tools. This list is written out in the test;
- **the look setting itself,** when it's built (tasks.md 3.6);
- **every indicator:** what tells the person that something is driving the IDE. Today that's three:
  - the status bar's automation section with its Stop (`AutomationPipeSection`, #6941), whose Stop is in a context menu;
  - the Debug build's server section (`AutomationStatusSection`);
  - Tools → Stop Automation (#6971), a single menu item, pinned with its submenu.
  Each is marked with `CoreLook.Indicator`, which pins it. The test finds the sections as the controls that hold the
  automation state.

**The notice that unsigned add-ins may load needs no pin.** It's part of the main window's title, which the platform
or the UI framework draws, not the chrome. A test keeps it so: no window type is on `LookThemeTypes`, the main window doesn't draw its own title bar, and the
notice's text is used nowhere else.

**What a pin re-supplies:** themes and inherited text now, and icons when a look can replace them (§12, tasks.md 3.8).
Otherwise the Add-Ins pages and the look setting would draw the look's warning and shield images.

**The test** opens each surface inside a window with a look that themes every type a look may, and marks what it reaches.
Nothing in a pinned surface may be marked or take the look's font. It checks that each indicator is visible with non-zero
bounds once its parent is open, because a look's template for a parent, such as `Menu` or the status bar's panel, could
otherwise hide a pinned child.

## 6. Selection

- **The setting:** `activeLook`, a look id, or none for the core look. It's chosen in Options → Environment, and it
  lists the core look and each look a loaded owner registered.
- **Profiles:** a profile may name a look id as a setting default. It is an allowed profile setting, unlike
  `printedDocumentsFolder`, because an id can only select a look a trusted package already registered. The
  classification test (`ProfileBundleTests.EverySettableSettingIsAllowedOrExcludedWithAReason`) gets the row.
- **Packaging, per hexide-gen:** the look rides the suite that carries its owner. A profile names that suite through
  #2904's `suites` member and selects the look by id. An id whose owner isn't installed, trusted and loaded selects
  nothing, and the core look applies.
- **Today's limit:** a built-in profile can't name a suite yet (`IDE/HexIDE/IDE/Profiles/ProfileCatalog.cs:72-73`),
  until built-ins become indexed resource folders (#2904, its design §1). Until then, the vb6 profile can name the
  look id but not the suite that brings it.

## 7. Activation, checks and fallback

**At start-up only.** Add-ins load and register, the setting is read, and the selected look activates before the
main window first shows. The main window already holds its content by then, so the look is given to it by taking the
content out, adding the look, and putting it back, which attaches every control anew. Measured on 2026-12-22: every
control a look styles took it, and the window's view model never left the content. A change in Options applies at the next start, and the page says so. Switching looks live
is out of scope: it would re-template every open control, a larger and less certain change.

**The checks,** in order, each one falling back to the core look with a notice in Options and a log line naming
the look and the reason:
1. Its owner holds the grant, is installed, trusted and enabled, and registered the look this run.
2. **The framework version.** A look built against another major version of Avalonia can kill the process on the
   render thread, where nothing can catch it (CLAUDE.md, under "Anything compiled against Avalonia 11 fails only at
   render time"). What to compare was measured on 2026-12-21 in a Debug build of the integration tests:
   - Avalonia 12.1.6 stamps its full version as the assembly version: `Avalonia.Base` and `Avalonia.Controls` are
     12.1.6.0;
   - the core's own `Classic.Avalonia.Theme` 12.0.1-beta1 references `Avalonia.Base`, `Avalonia.Controls`,
     `Avalonia.Markup.Xaml` and `Avalonia.Dialogs` at 12.0.1.0, and runs on 12.1.6.

   So an exact match would refuse the core's own dependency. The rule: for every assembly the look's owner ships,
   every reference to an `Avalonia*` assembly has the host's major version and isn't newer than the host's. The
   same rule applies to its reference to `Classic.Avalonia.Theme` against the core's copy, since that's what
   crashed before. A reference to a newer version is refused because it can call members the host lacks.
3. **Classic.Avalonia's theme package isn't carried by the owner.** The load context shares only `HexIDE*`,
   `Avalonia*` and the framework (`IDE/HexIDE/Addins/AddinLoadContext.cs:108-116`). A package carrying its own copy
   would load a second assembly under the core's `avares://` name. So a look binds to the core's pinned copy, the
   one `ClassicBorderDecorator` already comes from, and the packer and loader refuse a look package that carries one.

   **How it binds, named for review.** `MustShareWithHost` doesn't list `Classic.Avalonia.Theme`, and this design
   doesn't add it. A name a package doesn't carry falls to default resolution (`AddinLoadContext.cs:133-135`, "Not in
   the package ⇒ default resolution"), which finds the copy the host has loaded. So refusing a carried copy is enough
   to bind every look to the core's copy. Nothing about the trust boundary changes, because any add-in can already
   resolve a host assembly that way (hexide-gen concurs, 2026-12-21). The default context won't bind a request for a
   newer version than the host has, and check 2's "not newer" refuses that case first, so it surfaces as a refusal
   with a reason rather than a load failure.

   **Checked by the spike** (tasks.md 1.4, 2026-12-21): four tests, all passing. They use an `AddinLoadContext` for a
   package that doesn't carry `Classic.Avalonia.Theme`, with `MustShareWithHost` unchanged:
   - a request for `Classic.Avalonia.Theme` binds to the host's assembly;
   - so does a request for an older version;
   - a request for a newer version throws, as hexide-gen expected;
   - a package that carries its own copy gets a second assembly of the same name, which is why the packer and loader
     refuse one.

**A crash-loop guard.** A look that passes every check can still crash on the render thread, and then the IDE would
die at every start. Someone who just installed a bundle won't know about `--profile none`. So the IDE writes
"activating look X" to the profile before the first frame, and clears it once the first frame has rendered. At the
next start, a mark still there means the look crashed the last start. Each start holds a file of its own open, so
another IDE still starting on the same profile isn't taken for a crash, and closing as asked before the first frame isn't
one either. The IDE skips it, starts with the core look,
and says so in Options until the person picks a look again.

**The way out:** `--look none` starts in the core look with the person's settings, so Options can turn the look off. Recovery
mode can't: it was tried live on 2026-12-23, and it neither reads nor saves the settings, so the look came back at the next
start. The mark covers only the first frame, which is why a way out is needed at all.

**Recovery:** `--profile none` (`Static.IsRecoveryMode`, `IDE/HexIDE.Desktop/DesktopStartup.cs:25`) loads no look,
so a broken look can't lock anyone out. Disabling the owner, or revoking its consent, also leaves the core look at
the next start.

## 8. High contrast

When a high-contrast palette is active, whether the user chose it or it follows the platform, the look is suspended
and the core look applies. theme-packs' high-contrast requirements, from "Selectable high-contrast palettes" to
"Disabled radio button captions use GrayText", were met on the core look's templates, and a look's bevels and grey
surfaces are what high contrast replaces. The Options page says the look is suspended and why.

## 9. CLAUDE.md, under two keys

This branch doesn't edit CLAUDE.md. When the design is approved, admin and the supervisor change the Avalonia
section's `Classic.Avalonia.Theme` paragraph. Proposed wording:

> `Classic.Avalonia.Theme 12.0.1-beta1` is kept as a **controls-only** dependency of the core (`ClassicBorderDecorator`,
> `ClassicBorderStyle`). **The core never loads `<ClassicTheme />`.** Its chrome is SimpleTheme with the colour
> packs, as decided in 2026. A *look* registered by a first-party package under the look grant may restyle the
> IDE's chrome with Classic.Avalonia's control themes (#7491). The first is `hexide.basic`'s retro look, and its
> rules are in `openspec/specs/ide-looks`. A look never reaches the form canvas, a running program or a trust
> surface. Do not pin the package back to 11.3.0.3: that build was compiled against Avalonia 11, …

The rest of that paragraph stays as it is.

## 10. Coverage

**Inventory:** the element types in the IDE's 95 AXAML files on `edccd6ba9`, by count. These are the types a look
must theme, or deliberately leave in the core look:

| Group | Types |
|---|---|
| Common | `Button` (201), `MenuItem` (91), `CheckBox` (55), `TextBox` (40), `Separator` (35), `ComboBox` and `ComboBoxItem` (47), `ListBox` (21), `TabControl` and `TabItem` (20), `ScrollViewer` (12) and its scroll bars, `TreeView` (7), `RadioButton` (6), `Expander` (5), `ToggleButton` (4), `NumericUpDown` (4), `GridSplitter` (4), `ProgressBar` (2), `ContextMenu` and `MenuFlyout` (11), `HeaderedContentControl` (20), tool tips |
| No Classic theme to borrow | Dock's controls (the dock layout, tool and document tabs), `DataGrid` (4), `ColorPicker` (2), AvaloniaEdit's `TextEditor` (6) |
| HexIDE's own | `IdeRadioButton` (18), `MDICaptionButtons`, `MDIHostPanel`, `PropertyFontBox`, `PropertyEnumBox`, `MenuEditorButton`, `MenuEditorCheckBox`, `ProcedureAttributesCheckBox` |

**What the second and third groups mean.** Classic.Avalonia's Dock, DataGrid and ColorPicker sub-packages were
removed from the core. So the retro look draws those in its own templates, or leaves them in the core look. A look
that leaves some in the core look is a mixed look. The first look's tasks list each type, with which way it goes.

**What the retro look leaves in the core look** (task 5.3, decided 2026-12-22):

| Types | Why | Test |
|---|---|---|
| Dock's tabs and tool window title bars, `DataGrid`, `ColorPicker`, `TextEditor` | They aren't among the types a look may theme (`LookRules.ThemeTypes`). The document tab and the tool windows' title bars are what most sets the retro IDE apart from VB6's, so they're the first to add, which widens what a look is trusted with. | `RegisterLookTests`: a theme for a type outside the list refuses the whole look |
| `MDICaptionButtons`, `MDIHostPanel`, `PropertyFontBox`, `PropertyEnumBox` | The same. The two property boxes are made of text boxes, lists and buttons, which get the look, but for the font box's button: it names a theme of its own. | The same |
| `DropDownButton`, `SplitButton`, `TabStrip`, `TabStripItem` | A look may theme them, but the IDE shows none by itself. The two colour pickers on Options' formatting page are each made of a `DropDownButton`, and stay in the core look whole. | `RetroLookTests.What_it_leaves_in_the_core_look_is_on_a_list` |
| `ScrollViewer`, `Thumb` | A scroll viewer draws nothing but its scroll bars, and a scroll bar gives its thumb a template of its own. | The same |
| `Expander` | Windows 95 had nothing like it to draw. | The same |

**Colours a view gives its own content.** An icon and greyed text name a colour of the theme's, made for the core
look's pale rows. On a solid highlight neither can be read, and a disabled button's icon doesn't turn grey as its text
does. So while a row is on the highlight, or a button is disabled, the look's templates give those names the colour of the
part's own text, for what's inside that part (`Ink.IsOfText`). It's in the templates because §2's checks let a setter name
only what draws the control itself. It changes colours alone, never what's shown, or how strongly.

`IdeRadioButton`, `MenuEditorButton`, `MenuEditorCheckBox` and `ProcedureAttributesCheckBox` take the theme of the control
they're made from, so they get the look with no theme of their own.

**Container themes.** Some controls take their theme from a parent's `ItemContainerTheme` rather than by their own
type. A top-level menu item takes the `Menu`'s (§4), and other item containers may do the same. So the inventory is
made by parent as well as by type. For each parent with an `ItemContainerTheme`, the look themes the parent, and its
`ItemContainerTheme` setter names the look's own container theme. A setter whose value is a control theme passes §2's
checks only if that theme passes them too. Task 5.2's list says which parents these are, measured, not assumed.

**Tests:** under each shipped look, every type the look themes gets a case in `ClassicRenderTests` that renders it
for real under Skia, at 100%, 125% and 150% scaling.
- **The 1-pixel bevels:** at 125% and 150% a 1-pixel line falls between device pixels. The test samples each bevel
  edge's pixels and fails on a blended colour, so layout rounding and pixel snapping must hold.

  **Checked for a button by the spike** (tasks.md 1.2, 2026-12-21). Classic.Avalonia's own theme was rendered for
  real under Skia, with the window's render scaling set, and captured as the compositor draws it:
  - at 100%, a 75 by 23 button's box holds four colours: the bevel's FFFFFF, 808080 and 404040, and the D4D0C8 face;
  - at 125% and 150%, placed both at a whole and at a fractional left edge, it holds no other colour;
  - an unsnapped one-pixel `Border` at 150% does show blended colours, so the check can fail.

  **That didn't show what it seemed to** (hexide-gen, 2026-12-22). Those edges were crisp because `ClassicTheme`'s own
  window template turns antialiasing off for everything in it. A look doesn't style `Window`, and no setter can do the
  same. Outside that window the decorator's edges blend at 125% and 150%, and at 100% with `Sunken` at a thickness of 1,
  which the status bar uses. So the look draws its edges with a control of the core's, `Bevel`, in an assembly of its
  own, `HexIDE.Chrome`, which rounds them to device pixels as Avalonia's `Border` does. `Bevel` also frames the menu, the
  toolbars and the status bar in the core look, so a look's theme for it may set its edges' colours and nothing else.
  Text wasn't sampled, and other controls are task 5.2's.
- **Text:** the same tests render the chrome's small text with the look's font settings.

## 11. Where the code lives

Recommended: an MIT assembly of its own, `HexIDE.Basic.Look`, inside the `hexide.basic` package, registered by the
provider at start-up. It holds no reference to the interpreter.

hexide-gen's licence point applies: the look runs in-process, and HexIDE releases don't bundle non-MIT code. So
the look assembly is MIT whatever else the bundle holds, and so is its Classic.Avalonia dependency, which is MIT.

The alternative is a separate first-party add-in that the bundle pins. That's cleaner to disable alone, but it's a
second package and a second grant holder. The maintainer chose the assembly inside the package (§15).

## 12. Icons and fonts

**Icons.** An original period-style set (16x16 and 32x32, low colour), drawn from written descriptions under the
era-skins note's clean-room checklist (#1138), with each drawing's provenance recorded. Nothing is traced or extracted
from Microsoft's art. The set ships as a data `icons` contribution in the same package (the package-format change's
data contributions), keyed on the core's icon keys. A key the set lacks keeps the core icon. Under high contrast the
core icons apply (§8). icon-system's "IDE icons SHALL be keyed vector geometries" and "Icons SHALL follow the active theme without
per-theme artwork" both need
revising (§13). They are raster images per scale (§15).

**Fonts.** No Microsoft font is shipped. The look names the system's own fonts, with fallbacks. Bundling an
OFL-licensed font needs a licence-policy decision, since OFL isn't in `scripts/package-licences.tsv`'s allowlist.
The maintainer chose the system's fonts (§15).

## 13. Live specs to revise once approved

| Spec | Requirement | Revision |
|---|---|---|
| `addin-system` | A registered dictionary SHALL NOT change what the IDE shows | The look grant's exception, §2 |
| `addin-system` | Grants SHALL be held only by the owners HexIDE names | Name the look grant, first-party only |
| `icon-system` | IDE icons SHALL be keyed vector geometries; Icons SHALL follow the active theme without per-theme artwork | A look's icon set replaces icons by key |
| `theme-packs` | Changing theme SHALL take effect immediately | A look applies at the next start; colour themes still apply at once |
| `profiles` | Every setting has an explicit profile-default policy | `activeLook` joins the allowed names |

## 14. Alternatives considered

- **Load Classic.Avalonia's whole theme app-wide behind a switch.** Rejected. It would restyle running programs, the
  designer's pictures and the trust dialogs (§4, §5), and it would make the core load a VB-era look, which would
  make one language special in the core.
- **A data-tier "look" pack kind,** per the era-skins note. Rejected, per hexide-gen. The package format's kinds are
  a closed set with fixed tiers, and its `theme` and `icons` kinds are data whose parsers refuse templates. A
  code-tier look kind would need a schema change and a parser that can't make AXAML safe. Under an add-in, trust,
  consent, revocation and lifecycle are what the add-in already has.
- **The era-skins note's parameterised skins** (bevel styles, metrics and colour tables as data). Deferred. One
  look comes first, and parameters can be drawn from what two looks share. #1137 stays the epic for that.

## 15. The maintainer's answers

Asked on the Desk and answered on 2026-12-21, recorded on #7491. All four follow the recommendations.
1. **The VB6 build's default:** the retro look is on by default under the vb6 profile, and can be switched off in Options.
   Other profiles keep the core look.
2. **Where the look's code lives:** its own MIT assembly, `HexIDE.Basic.Look`, inside the `hexide.basic` package (§11).
3. **Icons:** raster sets per scale, 16 and 32 pixels at 100%, 150% and 200%, drafted with Claude Design from written
   descriptions and reviewed by the maintainer (§12).
4. **Fonts:** the system's own only. A bundled OFL font would need a licence-policy change, and can come later (§12).

## 16. Risks

- **Classic.Avalonia's only Avalonia 12 build is a prerelease.** Its Avalonia 11 build once killed the process on
  render. Mitigated by §7's version check and §10's render tests, and fixes go out to Classic.Avalonia, never in.
- **The core-look scope** (§4) is the design's load-bearing assumption. The spike confirmed it with a stand-in theme
  (tasks.md 1.1), and for popups and a pinned menu item (1.1b). Classic.Avalonia's own button kept unblended bevels
  at 125% and 150% (1.2). The other controls, and text, are still to measure.
- **Automation paths.** hexide-mcp's reading (reasoned, not checked): most paths survive a swapped template.
  - **Why they hold:** the control view collapses template parts that have no name, id, focus or scrolling. Chrome's
    names and ids come from styles in `IDE/HexIDE/Automation/AccessKeyNames.axaml`, which outrank a control
    theme's setters.
  - **Three ways they break:**
    1. A template adds, drops or reorders a part with its own automation peer, such as a scroll viewer, a
       ComboBox's drop-down button, or Dock's close and pin buttons. Every path below it moves.
    2. That file localises the base theme's scroll bar buttons by their template part names (`:38` on). A look
       that renames those parts loses the names, silently.
    3. A kept part with no automation name shows its `x:Name` in its path segment, so renaming the part
       changes the path.
  - **What the design does about it:** a look changes no control-view path. The `ide-looks` delta makes that a
    requirement, and a test compares dumps of the main window, a Dock tool and Options under the core look and
    under each shipped look.
  - **Measured** (tasks.md 1.3, 2026-12-22) with the retro look's own themes, before it shipped: all 172 paths and names in
    the main window are the same with and without it. So are those of every type a look may style, filled with content,
    but for one part it had renamed inside the scroll bar's thumb. Open menus, open drop-downs and Options weren't
    covered then, and `LookPathTests` covers them now.
- **A mixed look** where Dock, DataGrid, ColorPicker or the editor stay in the core look could look unfinished. §10's
  task list makes that a decision for each type, not an accident.
