## 1. Measure (phase 1)

- [x] 1.1 Read every product assembly's references into the provider at `6d421e942`, from the built DLLs' metadata and from the source, and post the report and the slice list on #3411.

## 2. Separate in the tree (phase 2)

Each slice removes its rows from the guard's list. Sizes and owners are in the phase 1 comment on #3411.

- [x] 2.1 The guard: a test fails on a product reference into a provider assembly that its list doesn't name, and on a listed one that has gone (#5388).
- [x] 2.2 The run engine behind an interface that `ProjectRunnerService` calls, with `DISetup`'s debugger wiring (slice 2 folded in: its other uses already go through Core's interface).
- [x] 2.3 The running controls: the eight files that use them.
- [x] 2.4 A provider-fed designer: the component registry and Toolbox, "is this a form" checks, the designer's preview, and the Object Browser's in-box members.
- [x] 2.5 The VB6 file formats and code-window text: the text policy, path helpers, the project file format, and the designer's `.frx` helpers.
- [x] 2.6 Language helpers through the language registration.
- [x] 2.7 VB6 value types and the provider's resources in the IDE.
- [x] 2.8 Make and Make with VB6 as the VB6 project type's offer: the provider registers VB6's maker, with Start with VB6 (#5621).
- [x] 2.9 The provider's strings into a pack area of its own, under the parity guard.
- [x] 2.10 A neutral default profile.
- [ ] 2.11 #3663: move the provider's test files, and split the test files that test both sides, except those that compose the real provider (#3663's slice G), which are 3.1b.
  A split test that checks both sides splits where a Core-held contract can be stated once: the IDE half runs against a
  stand-in, the provider half goes to `HexIDE.Runtime.Tests`, and both assert against the same Core-held data. One
  end-to-end case per contract stays in 3.1b's composition set, and a test with no such contract stays whole in 3.1b.
  Decided by the supervisor on 2026-11-30 (#3663 issuecomment-7282129602).
- [ ] 2.12 Core's remaining internals. `SourceLines` and `ControlLibraryReferences` are public in Core (#5810).
  The runtime's library order has called `ControlLibraryReferences` since #5610.
  The project's target and predefined constants move to the Basic provider in 2.12a (#5404).
  RDCore's server greys a contributed `.rdproj` project's modules in 2.12b (#5813). Core's grant to
  `HexIDE.Runtime` cannot go before 3.1: the provider reaches about 20 Core internals (#5810), including three registrations
  that 3.1 moves.
- [x] 2.13 The composition point: one provider entry type, started from one `HexIDE.Desktop` file, registering through the host interface, with tests that a colliding registration is refused and that a provider can't reach a consent dialog's strings. Built with 2.7, whose resources are the first registration; security work, reviewed by the supervisor before merge.
- [ ] 2.14 Phase 2's exit check: the guard's list holds only rows that later phases remove, each named here with the
  task that removes it. Desktop's three references to the provider become Debug-only in 3.1, as a bridge for builds
  without the first-party key, and go at 3.3. From 3.1.6c, Release keeps one build-only reference to `HexIDE.Runtime`
  (`ReferenceOutputAssembly` false), only so `PackBasicProvider` has a build to pack; nothing of the provider reaches
  Release's output beside the IDE (#6392). Its reference to the VB6 language server stays in Release until 3.3, where
  the server moves into the package (the supervisor's ruling 1 on 3.1.6): the provider names the server by its id and
  the host completes its entry (3.1.6a), so the host ships the server, which the reference fills Desktop's output with:
  `HexIDE.VbLspServer`'s .exe, .dll, .deps.json and two runtimeconfig files (a Debug build, measured 2026-12-03;
  #6215). With no provider in Release, Desktop also copies the server's parser runtime, `Antlr4.Runtime.Standard.dll`,
  which only the provider brought before (measured 2026-12-07: without it the server answers `initialize` and parses
  nothing). Core's internals
  grant to `HexIDE.Runtime` goes in 3.1, after 2.12, as 2.12's note says; its grants to `HexIDE.Runtime.Tests` and
  `HexIDE.Runtime.Integration.Tests` are expected to go with it, but that isn't measured. The IDE test projects'
  references into the provider, `HexIDE.Tests` and `HexIDE.Integration.Tests` to `HexIDE.Runtime` and
  `HexIDE.Standalone`, and the provider's internals grants to both, go in 3.1b. As first worded, "only the composition
  point's rows", it couldn't close in phase 2. Corrected on 2026-12-01 (#3411 issuecomment-7314177649; the bridge is
  decision 1 in issuecomment-7314451980).

## 3. Later phases (the supervisor sequences them)

- [ ] 3.1 Phase 3: VB6 registers as a bundled first-party add-in, and the registration grant switches from the Desktop composition's origin to a first-party signature with the `hexide.basic` id. The language editing registration moves from Core's internal `ILanguageEditingRegistration` onto `IHexIdeHost` then, with the contracts it reaches baselined as add-in API: about 9 types and 125 lines, measured on 2026-11-25 (#5403). Once third-party code can register, a reader the code window calls on the UI thread needs a time budget or moves off that thread, and its answers are checked before they're used. The run engine's registration moves from Core's internal `IRunEngineRegistration` onto `IHexIdeHost` then too, with the engine and debugger contract it reaches baselined as add-in API (#5616, #5619), the designer's `IDesignerRunEngine` among them (#5633). The maker's internal registration (#5621) moves onto the project type's registration, `AddinProjectType`, with its baseline.
- [ ] 3.1b #3663's slice G: split the 237 test files that compose the real provider (`BasicProvider`, `RuntimeLibrary`,
  `IDebugGate`, `InterpreterRunEngine`), counted on main at `2748593f9` (#3411 issuecomment-7314425607); the first
  count, 225, was from `cf8de131f`. Their IDE halves need #3411's slice 11, "No provider installed", which is 3.1.1 in
  phase 3's plan (#3411 issuecomment-7314177649; #3663 issuecomment-7267706691, line 18; #3411
  issuecomment-6755162979). Measure first the 17 files that bind only the composition types, with no VB6 text
  flagged in the sort's detail. Each contract's one end-to-end case is an IDE-side test that loads the packed provider,
  after 3.1.6, on decision 1's throwaway-chain test seam. Decided by the supervisor on 2026-11-30 (#3411
  issuecomment-7270680514), and the end-to-end cases' home on 2026-12-01 (decision 4, #3411 issuecomment-7314451980).
- [ ] 3.2 Phase 4: the namespace renames the proposal names, in one mechanical PR, announced as a breaking API change.
- [ ] 3.3 Phase 4: the repository split.
