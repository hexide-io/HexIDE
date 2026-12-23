# Make and Run route to the toolchains a project's providers offer (#6812)

## Why

Jen decided on 2026-12-12 that VB6 gets no special treatment in the IDE (`a-polyglot-direction-1212`). "Make {0} with
VB6..." on the File menu and "Start with VB6" on the Run menu came with the upstream fork. They don't fit an IDE that
routes analysis, debugging and compilation to providers. [#6812](https://github.com/hexide-io/HexIDE/issues/6812) asks
for a design pass that comes back with options. This is it. Jen hadn't chosen a shape by `q-6812-make-run-shape-1214`'s
default time, 2026-12-15 at 06:05Z, so its default, A, applied: one Make, plus a "Make With" submenu. The Run
recommendation came with it. The deltas specify A. On 2026-12-18 Jen chose A herself, and confirmed the Run
recommendation in the card's thread.

## What this covers

The issue's eight questions:
1. the shape of Make and Run;
2. how a provider offers a toolchain;
3. captions, consents and trust prompts;
4. HexIDE's own File > Make;
5. a program to start when debugging a library;
6. migration;
7. bitness;
8. a provider that prepares a workspace when a project is opened (#6448).

design.md answers each against main at `01e6fc9a1`, with options where the choice is Jen's and a recommendation where
it's an engineering call.

**Where it stops.** Agreed with hexide-int on 2026-12-14: this design ends at the call into the chosen provider's run
engine, `IRunEngine.PrepareAsync(RunRequest, CancellationToken)`, which #6805's change defines (its decision 9).
Everything behind that call is #6805's: the runner process, its bitness, IPC, debugging across the boundary, forms and
automation in the runner, and packaging. This design says only that the library start program (question 5) travels in
`RunRequest`.

## Decisions this rests on

- **Jen, 2026-12-12** (`a-polyglot-direction-1212`): no language gets special treatment in the IDE, the automation
  surface included. VB6 behaviour lives in the Basic provider, behind a seam another provider could use, checked
  against a provider that exists.
- **Jen, 2026-12-08** (`q-ux-fidelity-line-1208`): IDE interaction needn't follow VB6, but shortcuts and flows on the
  muscle-memory keep-list stay as VB6 has them.
- **Jen, 2026-11-25** (`q-3411-no-provider-menus`, #5649): with no provider installed, nothing names VB6, and File >
  Make and F5 grey.
- **Jen, 2026-12-12** (#6448's recast): a provider may prepare a workspace for a project file it doesn't own, designed
  here, under one security review with Make and Run.
- **White-label (#2042):** no IDE string names a language or a provider.

## What changes

Shape A, by default, as spec deltas for the supervisor's security review:
- **`main-menu-model`:** File > Make makes with the project's toolchain; Make With makes with another once; File >
  Make Uses keeps the user's choice per project, in the user's profile; an unavailable toolchain refuses, never
  switching on its own; no IDE menu text names a language, toolchain or provider.
- **`addin-system`:** a toolchain registers on its own under a `BuildsProjectTypes` grant, for types its owner
  registers; it describes itself in terms the IDE words, returns structured diagnostics, and runs from its provider's
  install. HexIDE's own make is the Basic provider's first toolchain.
- **`dap-client` and `run-engine`:** a toolchain that can start what it made is listed in F5 Runs and Start Once With
  as "Make and start with" its caption, and never reaches a run engine. The stored F5 choice's requirement now says
  the user's profile, as `RunChoiceStore` already does (#5922), where it said the sidecar.
- **`project-file-format`, `user-sidecar` and `untrusted-code`:** Make with VB6's and Run with VB6's requirements apply
  to every toolchain. The network-folder consent is kept per toolchain, and a Make asks the code-trust question where
  its toolchain's build runs the project's code, which the Basic provider declares for VB6's compiler until measured.
- **`contributed-projects`:** a contributed project is made only with a toolchain offered for its type.
- **`hexide-mcp-server`:** a Make's reply names the toolchain, and a make and start's program is readable as a
  `Shell` program's is.
- **`keymap-packs`:** Alt+F5 opens Start Once With, and a binding to either retired command is dropped and named once.

**Not yet specified:** section 5 (a library's start program) waits for the VB6 probe of the `.vbp`'s start program,
and section 8 (prepare-on-open) for its delta under #6448, which takes #7605's trust rule for language servers
(#6907). Both stay in design.md and in tasks.md. `profiles` isn't touched: "the user's profile" in these deltas is the
user's settings, not a profile bundle.

## Impact

Design records and spec deltas first (#7007). The code follows in the slices `tasks.md` lists, each briefed on its own with
its strings, packs and changelog fragment; slice 1 is the toolchain interface, its grant and the Basic provider's two
toolchains.
