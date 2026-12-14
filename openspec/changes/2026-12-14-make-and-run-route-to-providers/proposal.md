# Make and Run route to the toolchains a project's providers offer (#6812)

## Why

Jen decided on 2026-12-12 that VB6 gets no special treatment in the IDE (`a-polyglot-direction-1212`). "Make {0} with
VB6..." on the File menu and "Start with VB6" on the Run menu came with the upstream fork. They don't fit an IDE that
routes analysis, debugging and compilation to providers. [#6812](https://github.com/hexide-io/HexIDE/issues/6812) asks
for a design pass that comes back with options. This is it. Jen hasn't chosen a shape, so this change records options
and recommendations, and specifies nothing yet.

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

Nothing yet. The change has `skip_specs: true` until Jen chooses a shape on `q-6812-make-run-shape-1214`, or until
that card's default (A, from 2026-12-15 at 06:05Z) applies. Then the chosen option becomes spec deltas to `main-menu-model`, `run-engine`, `contributed-projects`, `addin-system` and
`profiles`, in this change, for the supervisor's security review before anything is briefed.

## Impact

Design records only. No code, strings, packs or changelog fragment.
