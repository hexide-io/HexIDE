# Separate the Basic provider inside the tree, under a guard (#3411)

## Why

HexIDE is moving its interpreter, its forms engine and the bundled VB6 language server out to a provider,
`HexIDE.Basic`, loaded as an add-in like any other ([#3411](https://github.com/hexide-io/HexIDE/issues/3411)). Jen
confirmed this as the first goal for the week of 2026-11-23. The epic's decisions are all recorded on #3411:
- `Components/` and `Serialization/` leave, and the designer is provider-fed (2026-11-10);
- the bundled language server goes with the provider (2026-11-20);
- the running controls, Make and Make with VB6, a neutral default profile, and the provider's strings all go
  with the provider (2026-11-22).

Two rules set the order:
- **No release may open VB files as plain text** (2026-11-20).
- **The first-start offer (#2904) and the marketplace aren't live.**

So every release this month still carries the provider. The move therefore means building `HexIDE.Basic`
separately and loading it as a bundled first-party add-in. It doesn't mean deleting it from the default install.

## What changes

The supervisor's move plan on #3411 (2026-11-23) has four phases, each leaving `main` releasable. This change
records the first two, which hexide-int leads.

1. **Measure.** Done on 2026-11-23 at `6d421e942` (v0.7.0). The full report is the phase 1 comment on #3411.
   - Read from the built DLLs' metadata, `HexIDE.dll` references 109 types in `HexIDE.Runtime` and
     `HexIDE.Desktop.dll` 13; no other product assembly references the provider.
   - `HexIDE.Core` holds 54 files under `HexIDE.Runtime.*` namespaces, and the provider uses four of Core's
     internal members.
   - The IDE's two test projects hold 262 test files that test both sides and 38 that test only the provider.
2. **Separate in the tree, under a guard.** The code stays where it is, and only the references change, so
   nothing needs freezing.
   - First, a test pins every reference from a product assembly into a provider assembly in a list that can
     only shrink (#5388).
   - Then one slice per group of rows, each removing them: the run engine with its debugger wiring, the running
     controls, the designer's component model, the VB6 file formats and code-window text, the language helpers,
     VB6 value types and resources, Make, strings, a neutral default profile, #3663's test files, and Core's
     internals.
   - The slice list, with sizes and owners, is on #3411. The tasks below follow it.
3. **Flip registration** (the supervisor sequences this). VB6 stops being compiled into the IDE's composition
   and becomes a bundled first-party add-in, signed under the shipped root once #4109's point release is out.
4. **Split the repository** (the supervisor sequences this). The provider's folders move, with history, to
   `hexide-io/HexIDE.Basic`, and HexIDE's release builds a pinned commit of it and bundles the result.

## Impact

- **Phase 2 changes no behaviour.** Each slice moves a dependency behind a contract in `HexIDE.Core` or into the
  provider. A user sees the same IDE, and the guard's list gets shorter.
- **No freeze.** In-tree separation doesn't need one. The only freeze is phase 4's repository split, and the
  pool scripts will enforce it.
- **Lanes:** the mechanical slices go to lanes with cited briefs on the Week of 2026-11-23 milestone.
  - hexide-frm takes the running controls and the designer;
  - hexide-mcp takes the debugger and the automation tools;
  - hexide-gen takes profiles and strings;
  - hexide-int takes the rest and reviews the whole.

## Considered and rejected

- **A source-level guard, sorting files with Roslyn as `ProviderTestSort` does.** It compiles without source
  generators, and `HexIDE` depends on Pure.DI, `[Notify]` and compiled AXAML. Each built DLL's `TypeRef` table
  is exact, includes generated code and AXAML, and costs a fraction of the time. It names types, not files;
  each slice's brief finds the files.
- **A long freeze before anything moves.** It would idle the lanes in the week the runtime fixes are landing,
  and phase 2 doesn't need one. (Supervisor, on #3411.)
- **Splitting the repository first.** Every reference would break at once across two repositories, with no
  build to tell a missed one from a moved one. (Supervisor, on #3411.)
- **Dropping the provider from this month's releases.** It contradicts the rule that no release opens VB files
  as plain text. (Supervisor, on #3411.)

## The composition point

When `HexIDE` stops naming the provider, something still has to start it. Today `App.axaml` merges the provider's
resources, and `DISetup` wires its engine. In phase 2 that becomes one file in `HexIDE.Desktop`:
- **One entry type in the provider** registers what it contributes through calls shaped like `IHexIdeHost`'s: its
  resources, component registry, designer pictures, run engine and project type.
- **The Desktop file** creates that type and passes it the host. It's the only product file left naming the
  provider. The guard's list ends phase 2 with its rows, and with a `HexIDE.Desktop` → `HexIDE.Runtime` project
  reference in place of `HexIDE`'s.
- **In phase 3,** loading the bundled add-in replaces that one direct call. Nothing else changes.

Phase 3 turns these registration points into add-in API, so they're designed as add-in API now, not as a private
seam made public later (supervisor, 2026-11-23):
- **They only add.** A registration that collides with a key the IDE or another provider holds is refused and
  logged, naming both owners. Provider resources never supply `Str.*` keys, theme keys or anything the consent and
  trust dialogs read, which is what keeps a third-party provider from rewording a "Verified publisher" prompt.
- **They're reachable only through the host interface an add-in receives after consent.** The bundled provider gets
  no back door the third-party route lacks.
- **Phase 2 tests both:** a second registration of an existing key is refused, and a provider can't reach a consent
  dialog's strings. The delta's requirements say so, so phase 3's security review checks them rather than
  discovering them.

**One exception: the language editing registration is internal in phase 2 (#5403).** It's `ILanguageEditingRegistration`
in Core, implemented by the owned host an add-in receives and refused by the IDE's own. On `IHexIdeHost` it would bring
about 9 Core types and 125 baseline lines into the SDK, measured on 2026-11-25, which is small. But one of them,
`ConditionalConstants`, has the VB family's shape: its arguments are VB Integers, its built-ins come from the VB6, VBA,
RDCore and twinBASIC targets, and two of its flags are twinBASIC's rules. Publishing it would make that every language's
`#If` contract while one implementation exists. In every other way it's built as add-in API. It's checked against the
owner's grant where it's implemented, it only adds, it's tracked so a disabled owner's helpers are withdrawn, and a helper
that throws is contained. Task 3.1 moves it onto `IHexIdeHost` (supervisor, 2026-11-25).

**Moved in 3.1.2 (#6179).** `IHexIdeHost.RegisterLanguageEditing` is public and baselined: 131 lines, as measured. The grant still
names only `hexide.basic`, and each answer is copied and checked before the IDE uses it. `ConditionalConstants` went out
with the VB family's shape, documented as that family's inputs, and takes another shape when a second family's owner is
granted language editing (supervisor, 2026-12-02). Helpers have a time budget since #6180, but a stuck one is only waited
for, not stopped, so a guard test still keeps the grant to the Basic provider: another owner's is reviewed first.

**A second exception: the run engine's registration is internal in phase 2 too (#5616).** It's `IRunEngineRegistration` in Core,
implemented by the owned host an add-in receives and refused by the IDE's own. On `IHexIdeHost` it would bring the
whole engine and debugger contract into the SDK: 31 Core types and 418 baseline lines, measured on 2026-11-24, for an
engine only the composed provider registers. In every other way it's built as add-in API. It's checked against the
owner's grant where it's implemented, so reflection gains nothing. It's one at a time, and tracked, so a disabled
owner's engine is withdrawn. Its code is contained. Task 3.1 moves it onto `IHexIdeHost` with that baseline, and #5619
publishes the contract once a second engine, RDCore's, registers (supervisor, 2026-11-24).

**Moved in 3.1.4 (#6206), in two parts** (supervisor, 2026-12-02). Part a put the 11 debugger and cursor types under the
RS0016 guard, 162 baseline lines. Part b baselines the other 21, the engine and program-host contracts, in 247 lines, and
moves `RegisterRunEngine` onto `IHexIdeHost`, so `IRunEngineRegistration` is gone. That's 32 types and 409 lines, as
measured, against the 31 and 418 estimated. `RunningProgram` and `EmptyRunningProgram`, which the API doesn't reach, move
out of the guarded `IRunningProgram.cs`. A guard test keeps the `RunEngine` grant to the Basic provider, naming what
changes before another owner's: one engine serves every project, and its questions run on the UI thread with no time
budget (#5619). #6180 budgeted the editing helpers only.

**The designer asks the engine too (2.4e-2, #5633).** Previewing a form and saying which carried controls run are facts
about the engine, so an engine answers them through `IDesignerRunEngine`, an optional contract beside `IRunEngine`. Like
it, it's public and unbaselined, so 2.12's list doesn't grow. The forwarder calls it with the engine's containment, and the
engine closes its previews when it's withdrawn. `UnmodelledControl` moves to Core with it, recording only what its block
holds, and the designer asks the engine whether it runs the control (supervisor, 2026-11-25).

**A third exception: what makes a project type's programs registers internally in phase 2 (#5621).** It's
`IProjectMakerRegistration` in Core, the same shape as the run engine's: implemented by the owned host an add-in
receives, refused by the IDE's own, checked against the owner's grant where it's implemented, one maker per project
type, contained, and withdrawn without waiting. On `IHexIdeHost` it would add 6 types and 31 baseline lines, measured at
`fe98ad6d3`, and 14 of those are VB6's toolchain. Task 3.1 moves it onto the project type's registration,
`AddinProjectType`, which the provider registers VB6's type with (#5625), with that baseline (supervisor, 2026-11-25).

**Moved in 3.1.3 (#6188).** A maker now comes on `AddinProjectType.Maker`, and `IProjectMakerRegistration` is gone. The
registry decides the type a maker makes, from the owner's id or the identity its grant reserves, so `IProjectMaker` no
longer names one. A type whose maker is refused is refused whole, and withdrawing the type withdraws its maker. The
baseline grew by 115 lines, as measured, not 31: `IProjectToolchain.Diagnostics` reaches `Diagnostic` and three types
beside it, which move unchanged into `AddinMessages.cs`. `IProjectToolchain` goes out with VB6's toolchain's shape. It
takes another when a second type's owner is granted a maker, and that owner's captions then come from its own granted
language-pack keys, never HexIDE's own (supervisor, 2026-12-02). Until then a guard test keeps the maker grant to the
Basic provider. `--no-vb6` leaves VB6's maker out with its type.

**Slice 2.7 builds it,** with resources as the first registration (`App.axaml`'s merge of the provider's dictionaries), and the other slices add theirs. That adds an `IHexIdeHost` member on the add-in trust boundary, so it's security work: built by a Claude session and reviewed by the supervisor before merge.

**The provider's strings register the same way** (slice 2.9). Its language packs are embedded in its own assembly, and the IDE reaches them through a pack area the entry type registers, which is no `TypeRef`. So the guard can't see that dependency, but the entry type's own row covers it, and phase 3 removes that row.

**Rejected: finding the provider's entry by assembly name.** Phase 3 replaces it anyway, and reflection hides the
dependency from the guard.

## Namespace renames, in phase 4's window

**Core's 54 files under `HexIDE.Runtime.*` namespaces are renamed in phase 4's window** (supervisor, 2026-11-23). Once the runtime has gone, those names would mislead every reader and every add-in author, and 0.x is the cheapest time to change them.
- **The names are decided here,** so phase 4 only applies them.
- **One PR does it,** generated mechanically. It's reviewed as a diff of `namespace` and `using` lines, so a reviewer can trust it without reading every file.
- **The names fold into the IDE's existing `HexIDE.<area>` scheme.** At `6d421e942`, none of the three named targets declares a type that clashes with a Core type moving in.

| Core folder | Today | Becomes | On the add-in contract? |
|---|---|---|---|
| `ProjectElements/` (18 files) | `HexIDE.Runtime.ProjectElements` | `HexIDE.Projects`, the IDE's 22-file namespace | **Yes:** 11 files are under the public API guard (`IDE/HexIDE.Core/.editorconfig`, #4609). `IAddinProjectTemplate.Create` returns a `ProjectDefinition` |
| `Debugging/` (2) | `HexIDE.Runtime.Debugging` | `HexIDE.Debugging`, the IDE's 13-file namespace | No |
| `Serialization/` (2) | `HexIDE.Runtime.Serialization` | `HexIDE.Serialization`, which already holds `ReadableJsonEncoder` | **Yes:** `IDeserializeErrorSink` and `SerializedProjectGroup` |
| `Components/` (10; 25 at `fe1cbe1a9`) | `HexIDE.Runtime.Components` | `HexIDE.Components`, all of them (decided 2026-11-30, below) | **Yes:** `ComponentInstance`, `EventClass`, `IComponentClass` and `PropertyClass`. `IHexIdeHost.RegisterComponent` takes an `IComponentClass` |
| `BuiltinTypes/` (22; 26 at `fe1cbe1a9`) | `HexIDE.Runtime.BuiltinTypes` | `HexIDE.Components` too, staying in Core (decided 2026-11-30, below) | No |

**Three of these are on the add-in contract,** so renaming them breaks the build of every add-in that names them. That makes the rename an API change:
- the RDCore team hears about it through rdcore's desk before the release that carries it;
- the changelog records it as breaking;
- the rename PR updates Core's public API baseline (`IDE/HexIDE.Core/PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt`) as the analyzer requires.

The contract was read from HexIDE's own public API guard, not from any add-in's source. The provider's own `HexIDE.Runtime` namespaces are a separate question for phase 4.

## Decided since this record merged

Agreed while slicing phase 2. Each is confirmed by the supervisor unless it says otherwise.

- **Registration is deny-by-default.** An owner-keyed grant in the IDE's source decides which owner may register
  resources (#5396), a language pack area (#5394), or a component beyond a plain control. In phase 2 the grant names the
  Desktop composition's origin, which isn't first-party-signed. Phase 3 switches it to a first-party signature with the
  `hexide.basic` id. Task 3.1 says so. The delta's requirements "A registration beyond a plain control needs the
  provider's grant" and "A granted registration still only adds" pin it.
- **Designer roles (2.4a, #5478).** `IComponentClass` gains `IsContainer` and a role: `Control` by default, then `Form`,
  `Menu` and `Line`. Both are default interface members, so a component that names neither is a plain control.
- **Component registration (2.4c).** This was agreed with hexide-frm, and the supervisor reviews the draft.
  - `RegisterComponent` becomes owned, a toolbox item may be registered only by its component's owner, and
    `ComponentRegistry` starts empty.
  - Control libraries are first-party in phase 2, because a library writes `Object=` lines into users' files.
    **The third part (#5599) registers them.** `IHexIdeHost.RegisterControlLibrary` registers a library and, lazily,
    what it offers. The grant table names the type-name namespaces each owner keeps, `VB` and the provider's libraries'
    names, and a namespace a grant keeps is refused to every other owner whoever registers first.
  - `IControlLibrary` is public in Core. Designer-time hooks go on the designer contract, not on `IComponentClass`.
  - **Its second part (#5594) owns the components and the toolbox.** The provider registers its Form, its controls and
    their toolbox items through the owned host, with `IHexIdeHost.RegisterToolboxItem` new for the items. The control
    libraries register the same way in a third part.
- **The Object Browser's in-box members (2.4d, #5610).** Agreed with the supervisor, as two PRs.
  - **Its first part reads members through Core.** `IComponentMemberTable.MembersIn(IControlLibrary?)` is optional and
    library-aware, because Common Controls 5.0 and 6.0 offer the same class with different members. Its
    `ComponentMemberKind` is named apart from the type library's `MemberKind`. Whether a member is written in a `.frm`,
    and whether HexIDE implements it, stay with the runtime.
  - **A listing generated before the change pins it.** Every member the Object Browser lists for an in-box class or
    library, with its kind and HexIDE-only note, must stay the same through both parts.
  - **Its second part takes a library's classes and references from the registered libraries.** `IControlLibrary`
    gains `Version`, because a `Reference=` line names a library by GUID and version both. What a library declares
    beyond its registered controls is optional, as `IControlLibraryContents`. The order a project's libraries are
    read in moves to Core over `IControlLibrary`, so the runtime and the Object Browser share it (#2265).
- **Designer pictures (2.4b).** This was agreed with hexide-frm, and the supervisor reviews the draft.
  - `RegisterDesignerPictures` is one service per host and is grant-gated, since it draws every form's controls. A
    third-party component is drawn by that service through its own `IComponentClass`.
  - **A Line's bounds come from a Core helper, and its units from a registered positions service** (supervisor,
    2026-11-26, on #3411). This first said that the picture reply carries a Line's bounds and that the designer
    contract gains no unit member. But the designer lays a Line out from its bounds before any picture exists
    (`ComponentInstanceViewModel.cs:281` to `:300`), the picture request is sized from that layout
    (`ControlRenderer.cs:171`), and `MoveLine` (`ComponentInstanceViewModel.cs:376`) writes a move back in the
    container's scale. So the bounds are worked out in Core (2.3b, #5680), and the designer asks the provider for
    the units (2.4f-6).
  - **The precondition:** each in-box control renders byte-identically under the provider's host and under
    `ControlRenderer`, with Skia at scaling 1 and 1.5.
  - **Its second part (#5591) registers the drawer and keeps where it draws.** The designer lends the drawer its
    `ControlRenderer` through Core's `IDesignerDrawingSurface`, so each control is drawn where it always was. A Line's
    units and a host of the provider's own, with the precondition above, come in a later part.
- **The designer's preview, caption and carried controls (2.4e, #5633).** Agreed with the supervisor as two PRs, both
  security drafts.
  - **The first adds two optional component-class contracts, as add-in API.** `IDesignerCaption` gives a root window's
    title-bar icon, and `IDesignerDrawnDefaults` a drawn control's starting values. The designer asks only its root for a
    caption. A throw or a null answers as a class without the contract does, and is logged. The icon is decoded by the
    `.frx` decoder, as a form's own pictures are. `PreservedControlText` moves to Core as public, since the designer and
    the VB6 form reader both read it.
  - **The second puts the preview and the carried-controls rule on the run engine,** as an optional
    `IDesignerRunEngine`, public and unbaselined as `IRunEngine` is, forwarded with the engine's containment (#5645).
- **A container's pages (2.4f-4, #5742).** An optional component-class contract, `IDesignerPages`, carries SSTab's eight
  designer members as add-in API, with numbers where SSTab took Avalonia's `Point` and `Size`. Only a container's class
  is asked, since a container needs the provider's grant to register and a plain control doesn't. The designer and
  automation contain each call as the designer does 2.4e-1's contracts. Automation refuses a page switch the class
  throws checking or counting, and doesn't save one it throws making.
- **Where a double-clicked control goes (2.4f-3, #5681).** An optional component-class contract,
  `IDesignerAddedPlacement`, gives the bounds a double-clicked control takes and whether Align to Grid moves it, as add-in
  API. The Basic provider's StatusBar, FlatScrollBar and ImageList answer through it. The designer contains it as it does
  2.4e-1's contracts, and bounds it can't place and save answer as a class without the contract.
- **New forms, designer roots and menu items (2.4f-2, #5723).** `IProjectFileFormat` gains two add-in members, both
  null by default: the class of a new root for a type name, and the class of a new menu item. Null means the format
  can't make one, and the IDE refuses the add, as it does for a class in another role. VB6's format answers for its
  three roots and the menu. The XAML previewer keeps a stub form class of its own.
  - **Templates.** Agreed with the supervisor on 2026-11-26: `IAddinProjectTemplate.Create(name, format)` is one more
    add-in member, defaulting to `Create(name)`. On main at `3c13eac72`, `ProjectManager.NewProject` calls the template
    (`ProjectManager.cs:131`) before `RecordTemplateHeaders` gives the project its format (`ProjectService.cs:272-276`).
    So the Standard EXE template is told the format and doesn't ask the project.
- **The picture decoders get a product assembly of their own (2.5b, #5474),** which the IDE, the provider and
  `HexIDE.Standalone` reference.
  - After phase 4 it stays in HexIDE and is consumed by HexIDE.Basic as Core is, so a decoder fix ships in HexIDE's
    release.
  - A program built with File > Make carries the decoder in its runner, so a decoder security fix reaches it only when
    the program is made again. A changelog entry for such a fix says so.
- **A library control's library (2.4f-5, #5749).** An optional component-class contract, `IDesignerLibraryControl`,
  typed on `IControlLibrary`, gives the library a control is in and records the library it was placed from, as add-in
  API. The library's header line goes into the user's form, so the designer declares only a library the registry lists
  as offering the control's class, which a library's owner registers under its grant. The designer contains each call as
  it does 2.4e-1's contracts.
- **VB6's scale rules come from a registered positions service (2.4f-6, #5758).** Agreed with the supervisor on
  2026-11-26. `IHexIdeHost.RegisterDesignPositions` is public and baselined, as `RegisterDesignerPictures` is, so 2.12's
  list of Core internals doesn't grow. It's grant-gated by `RegistrationGrant.DesignPositions`, which only the provider
  holds, and one at a time per application.
  - **Each call is contained, and each answer is checked.** A value or pixels that aren't finite, a Width or Height below
    zero, a unit outside the eight VB6 shows, and a Line unit that isn't finite and above zero all count as no answer.
  - **Without an answer, nothing is written.** A position is shown as the model holds it, and a typed one is refused.
    A Line is laid out in twips but isn't moved, because a move written in twips would be wrong in any other scale.
  - **A scale the provider can't run is an answer.** A Line in one is still laid out and drawn in twips. This slice left
    its move in twips as it was. Since #5759, the designer refuses the move and leaves the endpoints as stored.
- **Text and editing helpers go where 11-16's rule puts them:**
  - `ReadOnlyRegions` and `SourceLines` go to Core (2.5a, #5440), and so do the project file's keys and path helpers (2.5c, #5521);
  - keyword casing and block auto-close go to the IDE (2.6, #5405);
  - the `#If` reader, the bracket reader and the declaration collector stay with the provider and register per language
    (2.6, #5403). The provider registers them for `vb6`, the code window's id for every VB-family project's members, and
    for `twinbasic`, which a twinBASIC container's sources have in the archive view. A language with none registered gets
    no greyed branches, no coloured brackets and no declarations.
- **The project's target stays private to the Basic provider (2.12a, #5404).** The provider derives it from the
  contributed project's path or the `.vbp`'s `[HexIDE] Targets=` line. The code window asks the registered
  conditional-code reader for the default preview target and passes the selected preview id back to it.
  RDCore's server reporting inactive branches belongs to 2.12b.
- **Core's `Components/` and `BuiltinTypes/` both become `HexIDE.Components`, in phase 4's rename (supervisor,
  2026-11-30, on #3411).** This settles the two rename-table rows left to slices 2.4 and 2.7.
  - **`Components/`:** all 25 files are the component contract. 2.4 moved what the designer needed into it rather than out.
  - **`BuiltinTypes/`:** its 26 files stay in Core, which uses them itself (`VBProperties`, `PropertyClass`, `PropertyText`,
    `LineControlBounds`, `FormDefinition` and `IRunningProgram`). None is on Core's API guard or in its baselines.
  - **One namespace, not two.** The two folders share no type name (29 against 37, measured at `fe1cbe1a9`), and the `VB`
    prefix already marks VB6's value types. A sub-namespace would have to be explained to every add-in author, and would
    only earn its keep in a phase that hasn't come yet.
  - **2.7's code was already done:** #5396 moved the provider's resources to a registration, and no product file outside
    the provider names the three extension classes 2.7 listed. So 2.7 ticks with this decision.
