# Make and Run route to providers' toolchains: design (#6812)

Read on main at `01e6fc9a1`, 2026-12-14, unless marked. Paths are under `IDE/` unless they start with `docs/` or
`openspec/`. Options marked **Jen's** go to her on `q-6812-make-run-shape-1214`. The rest are engineering
recommendations for the supervisor's review.

## What main has

### The maker and its toolchain

- **A project type's maker is given with the type.** `AddinProjectType.Maker` (`HexIDE.Core/Addins/AddinProjectType.cs:135`)
  goes through `IHexIdeHost.RegisterProjectType` (`HexIDE.Core/Addins/IHexIdeHost.cs:127`). Its contracts:
  - `IProjectMaker` (`HexIDE.Core/IDE/ProjectMaker.cs:24-50`) answers where a program goes, why it can't be made, and
    what's written beside it, and makes it.
  - It holds at most one `IProjectToolchain` (`:49`), with `IsInstalled`, `BuildAsync` and `Diagnostics(output, project)`
    (`:83-105`).
  - The toolchain's own remarks say "This is VB6's toolchain's shape (#6188)", to change when a second type's owner is
    granted a maker. Its captions are then to come "from the language-pack keys that owner's grant names, never from
    the IDE's own" (`:74-81`).
  - All of it is still in `HexIDE.Core/PublicAPI.Unshipped.txt` (`:148-158`), so it can still be reshaped.
- **Only a granted owner may give a maker.** `ProjectMakers.Register` (`HexIDE/Projects/ProjectMakers.cs:54-85`) checks
  the grant's `MakesProjectTypes`, deny by default, and allows one maker per type. The only grant is `hexide.basic` for
  `hexide.vb6` (`HexIDE/Addins/RegistrationGrants.cs:171-172`).
- **#6983 (merged in batch 689)** added `IProjectMaker.RefusedProgramType` for #6654: a library project makes no program.

### The VB6-named surfaces

- **`IVb6ToolchainService`** (`HexIDE/IDE/IVb6ToolchainService.cs:11-18`): `IsAvailableFor`, `MakeWithVb6Async` and
  `RunWithVb6Async`. It's called only from `MainViewViewModel.cs:2103` and `:2106`.
- **The commands:**
  - `MakeWithVb6Command` and `RunWithVb6Command` (`HexIDE/ApplicationCommands.cs:101-102`), whose default gesture is Alt+F5;
  - menu entries `file.makewithvb6fallback` and `run.startwithvb6` (`HexIDE/Menus/MainMenu.json:110-113`, `:1057-1059`),
    pinned by `HexIDE.Tests/Infrastructure/MainMenuPlacementIds.txt:19,175`.
- **The strings:**
  - `Str.Menu.File.MakeWithVb6Format` ("Make {0} with VB6..."), its Fallback, and `Str.Menu.Run.StartWithVB6`;
  - `Str.ProjectConsents.Make` and `.Run`, and `Str.Dialog.NetworkOutput.Make` and `.Run`, all naming VB6.

  These are the IDE's own keys, in every shipped pack.
- **Keymaps:** `Keymaps/Packs/Default.json:55` binds `RunWithVb6Command` to Alt+F5. `Keymaps/CommandDisplayNames.cs:102`
  and `:125` name both commands.
- **Automation:** no tool is dedicated to them. `invoke_menu_item` and `interact`'s `invoke_command` reach them by name,
  and the demo skill does (`.claude/skills/demo-hexide-mcp/SKILL.md`, its Preconditions).

### Run's general pattern already exists, for debug launches

- "Start Once With" and "F5 Runs" (`MainMenu.json:1017-1030`) are filled by `RunWithMenuViewModel`
  (`HexIDE/Forms/ViewModels/RunWithMenuViewModel.cs:47-78`). It lists the debug launches add-ins register
  (`IHexIdeHost.RegisterDebugLaunch`, `IHexIdeHost.cs:97-111`) whose `Claims` accepts the project. The engine appears
  as "In the IDE". RDCore's add-in fills these today.
- **F5's choice** (`HexIDE/Debugging/DebugLaunchService.cs:107-118`) goes in this order:
  1. the per-project stored choice;
  2. the profile's `defaultRunner`;
  3. the project add-in's first launch.

  With none of them, the engine runs it.
- **The stored choice is in the user's profile, by project path,** "never in the project's user sidecar, which a download
  can carry (#5922)" (`HexIDE/Debugging/RunChoiceStore.cs:5-9`).
- **Start with VB6 is neither an engine nor a launch.** It never takes part in F5's choice.
- **One engine serves all projects** (`IHexIdeHost.cs:325-336`), to be keyed by project type "when a second owner is
  granted an engine". #6805 reshapes the engine's start as `PrepareAsync(RunRequest)`.

### Consent

- **`NetworkOutputConsent`** asks only when the program's folder is on another computer
  (`HexIDE/Projects/NetworkOutputConsent.cs:91-104`). It's keyed by use, project file and folder, not by toolchain
  (`:58-70`).
- **`CodeTrust`:** Run with VB6 asks it, because "VB6 runs the code it makes" (`HexIDE/IDE/Vb6ToolchainService.cs:222-225`).
  Make with VB6 doesn't.

### HexIDE's own File > Make

`ProjectService.MakeProjectInternal` (`HexIDE/Projects/ProjectService.cs:2252` on) is generic around the maker: it
refuses, shows the picker, writes the sources and reports. It hard-codes the project file's name as `.vbp` (`:2321`).
The Basic provider's maker copies `HexIDE.Standalone` in as the program, with the sources archived beside it
(`HexIDE.Runtime/Making/Vb6ProjectMaker.cs:61-77`).

### A prior design

`docs/wip/choosing-the-compiler.md` (2026-10-13) proposed the same end state for Make: one command, the project naming
its toolchain, a one-off choice, toolchains as providers, and Alt+F5 as "Start with…". It predates the polyglot
direction, profiles and grants. Where this design differs, it says so. Two of its points carry over here:
- **#399 (open): Build, Rebuild and Clean in place of Make.** This design keeps the name Make, and leaves the rename and
  the two new verbs to #399. They fit section 2's toolchain without changing it.
- **An unavailable toolchain never switches silently.** When a project's stored default isn't available, such as VB6's
  compiler on a machine without it, File > Make refuses, names it and why, and offers Make With's other entries. It
  never makes with another toolchain on its own.

## The rules every option keeps

- **No IDE string names a language, a toolchain or a provider.** The IDE keeps every dialog and template. A toolchain's
  name comes from its provider's own pack, under a key its grant names (`ProjectMaker.cs:79-81` already says so).
- **Where a toolchain is installed comes from the machine, never from a project** (`Vb6Toolchain.cs:248`). A step a
  provider declares runs from that provider's own install, never from whatever is first on `PATH` (#6448).
- **Per-project choices live in the user's profile, never in the project or its sidecar** (#5922's rule).
- **With no provider for a project, Make and F5 grey, and nothing names a language** (#5649).
- **The keep-list stays** (Jen, 12-08): its shortcuts and flows keep VB6's names and keys. The keep-list is in a
  maintainers' document this clone doesn't have, so which of File > Make, F5 and Alt+F5 it names isn't checked
  here. The recommendation keeps File > Make and F5 as they are, and moves only Alt+F5.

## 1. The shape (Jen's)

**Jen chose A on 2026-12-18** (`q-6812-make-run-shape-1214`), and confirmed the Run recommendation below the same
day, in the card's thread.

**Make.**
- **A (recommended): one Make, plus a "Make With" submenu.** File > Make makes the focused project with its toolchain.
  "Make With ▸" lists every toolchain offered for that project, each captioned from its provider's pack. Choosing one
  makes with it once. A per-project default is kept in the user's profile, as F5's choice is. Make Uses sits beside
  Make With, as F5 Runs sits beside Start Once With, and checks the toolchain File > Make uses (filled in
  for the deltas, 2026-12-15).
  - It mirrors Run's Start Once With and F5 Runs, which already work this way for launches.
  - It needs no new add-in menu API.
- **B: one Make, with the toolchain chosen only in Project Properties,** stored in the project file's `[HexIDE]`
  section, as `choosing-the-compiler.md` proposed.
  - The choice travels with the project.
  - It writes into a file VB6 also reads. Whether VB6 keeps an unknown section on save isn't measured.
  - A choice that travels can be set by whoever sent the project, which is the case #5922 kept F5's choice out of.
  - There's no one-off choice.
- **C: providers add their own items,** #5649's mechanism: the Basic provider adds "Make {0} with VB6...".
  - Every toolchain is a menu item.
  - It needs add-in menu contributions on the main menu, a new security surface, and the menu grows per toolchain.

**Run (recommended under every option; Jen confirmed it on 2026-12-18).** "Start with VB6" folds into the existing pattern. A
toolchain that can start what it made is listed in Start Once With and F5 Runs as "Make and start with {toolchain}",
beside the engine and the launches.
- **The consequence:** F5's stored choice can then name it, so F5 itself can make a program with that toolchain and
  start it, for a project where the person chose that.
- The Run menu has no VB6 item. Alt+F5, today Start with VB6, opens Start Once With.

**A and B replace #5649's mechanism,** the provider adding its own VB6-named items, which Jen chose on 11-25 when the
shape wasn't yet decided. #5649's intent stays: with no provider, nothing names VB6, and Make and F5 grey.

**Recommendation: A.** It's the pattern the Run menu already has, it keeps the project file untouched, and it adds no
menu API. B's choice can come later, as Project Properties writing the same per-user default.

## 2. How a provider offers a toolchain

- **A toolchain is registered on its own,** not only as part of a maker, keyed by the project types it builds. It's
  granted by a new `BuildsProjectTypes` list, deny by default, **for types its owner registers.**
- **Checked against a real second toolchain:** twinBASIC's compiler, for its own project type. #1178's step 5 plans to
  "integrate twinBASIC with the proposed per-project toolchain provider design, diagnostics and output". Its build
  and run semantics aren't established yet, so this checks the seam's shape, not a measured build.
- **Open: a toolchain for a type another owner registered,** such as a second compiler for VB6 projects. No provider
  that exists needs it today, so the first shape doesn't grant it. It would need the grant to name types the owner
  doesn't own, and a consent that says so.
- **The interface becomes:**
  - an id;
  - a caption key from its provider's pack;
  - availability, as a reason the IDE words (installed, not installed, unsupported platform), never free text;
  - the bitness of what it builds (section 7);
  - `BuildAsync`, which returns structured diagnostics (document, range, severity, message) and the files it wrote;
  - optionally, whether it can start what it made;
  - what it builds from: the project in place, or a copy the IDE packages. In place is the default, and what a value the
    IDE doesn't know means, since that make checks the program's name and folder (#5622, #5930). HexIDE's runner builds
    from File > Make's packaged copy. VB6's compiler builds in place, because it writes AutoIncrementVer back into the
    project file and registers an ActiveX output where it builds (the supervisor, 2026-12-18, #7448).
  - **In place still builds what the editor shows** (#749, supervisor's review 2026-12-22). With work unsaved, the request's
    `ProjectFile` is a hidden copy the IDE writes beside the project's own and removes after the build. The program and the run
    record stay the project's, and `CopiedMembers` lets the toolchain report an error in the member's own document. A project
    with `AutoIncrementVer=1` builds its saved files instead, once the developer agrees, until #749's third slice.
- **Diagnostics come back structured,** not as text for the IDE to parse. The VB6 log parsing moves inside the Basic
  provider's toolchain, where `Diagnostics(output)` already is. That fits the other real compiler HexIDE talks to: the
  external compiler bridge already publishes LSP-shaped diagnostics (`openspec/changes/compiler-bridge/design.md`,
  "Message by message").
- **HexIDE's own make** (section 4) is the Basic provider's first toolchain, through the same interface.

## 3. Captions, consents and trust prompts

- **Captions:** IDE templates with a placeholder for the toolchain's caption, such as "Make {project} with {toolchain}".
  The placeholder is filled from the provider's key. These replace the VB6-named keys, so every pack needs new values,
  not a mechanical rename.
- **Network-folder consent:** `NetworkOutputConsent`'s prompts and the Options page's labels name the toolchain through
  the same placeholder. The key stays per project and folder. Recommended: add the toolchain's id to the key, so a Yes
  for one compiler doesn't cover another writing to the same folder.
- **Running the project's code** (security review):
  - A toolchain declares whether building runs the project's code, and the declaration fails closed: one that doesn't
    say, or says something the IDE doesn't know, counts as running it (the supervisor's review, 2026-12-15). VB6 might do this for UserControls at make; that's
    not measured, so the Basic provider declares that it does, until a VB6 probe says otherwise.
  - A build that runs the project's code asks `CodeTrust` first, as F5 and Run with VB6 do.
  - Starting a made program always asks it.

## 4. HexIDE's own File > Make

It becomes the Basic provider's default toolchain, "HexIDE runner", through section 2's interface. Two IDE hard-codes go:
- the `.vbp` project file name (`ProjectService.cs:2321`). Make names the packaged project file from the owning
  type's own declared file names (`FileNames`, `HexIDE/Projects/ContributedProjects.cs:390-411`), not from a new
  member on the project file format. That's add-in API, and a default there would bake `.vbp` in (hexide-frm's
  review, 2026-12-14);
- `ProjectOffers.Makes`'s VB6 wording (`HexIDE.Core/ProjectElements/ProjectOffers.cs:21`).

## 5. A program to start when debugging a library

- **A per-project setting for every language:** a program, its arguments and its working directory, started when F5
  runs a project that builds no program. A library is one #6983's `RefusedProgramType` refuses as a program.
- **Stored in the user's profile, by project path,** beside F5's stored choice, never in the project or its sidecar. A
  downloaded project can then never name a program for F5 to start.
- **VB6's own setting:** VB6's Debugging tab can start a program for an ActiveX DLL. The `.vbp` stores it, as
  `DebugStartupOption=2` and `DebugStartupComponent=` with the program's path, and the `.vbw` holds none of it (measured
  2026-12-22, VB6 SP6; oracle, "What a project's Debugging tab saves"). So HexIDE offers that value for the user to accept,
  and never starts it from the file alone.
  - **The offer is a security prompt** that names the program by its full path. A path on another computer goes through the
    reach check first (the supervisor, 2026-12-22).
  - **A Yes is kept in the user's profile for that one program.** So a file that later names another is asked about again. A
    start program the user sets in HexIDE is used in place of the file's, with no question.
  - **The supervisor's review of the delta (2026-12-22) added:**
    - the path is judged at every start, so one that comes to lead to another computer is asked about again;
    - a program marked as downloaded is asked about as downloaded code is, whatever answer is kept;
    - only a full path that ends in `.exe` is offered, started directly and in its own folder. .NET takes
      `C:\Tools\host.exe /x` as a full path, so asking for a full path alone wouldn't keep arguments out;
    - after a No, the status bar says why F5 started nothing.
  - **Not carried over:** the tab's component and browser options. A URL from a project file would open without anyone
    choosing it, and nothing here needs one.
  - **Not measured:** whether VB6 asks before it starts the program, arguments after the path, and a relative path. HexIDE
    offers neither of the last two.
- **What sets it off:** the setting being set. F5 passes it to whichever target it routes to, and each target says
  whether it can use it, with a reason the IDE words when it can't. F5 doesn't refuse a library today: the
  interpreter's `RefusesToStart` checks only the startup object (`HexIDE.Runtime/Running/InterpreterRunEngine.cs:176-180`).
  What F5 does for a library with no start program set stays as it is. #6654 covers Make and Run with VB6.
- **Every target receives it:**
  - **the engine,** in `RunRequest`: #6805's change (#7000, merged in batch 695) lists it as "a member of the run request (decision
    9)";
  - **an add-in's debug launch,** as an input to the configuration it creates (`AddinDebugLaunch.CreateConfigurationAsync`);
  - **a toolchain's make-and-start** (section 1), which makes the library, then starts the program in its place.
- **The status bar names the program F5 started,** so it's never invisible.

## 6. Migration

- **Commands:** `MakeWithVb6Command` and `RunWithVb6Command` are retired.
  - Default's Alt+F5 binds to Start Once With.
  - A user keymap naming either old command gets a one-time notice, and the binding moves to the new command for one
    release (`Keymaps/KeymapPack.cs:39,107`, `CommandDisplayNames.cs:102,125`).
- **Menu ids:** `file.makewithvb6fallback` and `run.startwithvb6` go, and `MainMenuPlacementIds.txt` is updated. Profiles'
  menu visibility doesn't name them.
- **Strings:** the VB6-named keys are replaced by templates (section 3), and every pack translates them.
- **Automation** (hexide-mcp, read on main, 2026-12-14):
  - **Nothing of the automation surface names the two commands.** Only the demo skill does, and it changes.
  - **Every toolchain's make records its outcome.** `MakeReply` already follows any make that calls `MakeOutcomes.Begin()`
    (`HexIDE.Desktop/Server/HexIdeTools.cs`, `invoke_menu_item`). Today only `ProjectService`'s makes do, which is why
    Make with VB6 gets a bare "Invoked". The reply names the toolchain by the same caption as the entry invoked, as in
    "Made X.exe with {caption}". A make that can't start says why, and names the caption.
  - **"Make and start" records the program it starts as a launch,** as the interpreter's `Shell` does
    (`VB6BuiltIns.Shell.cs`). Then `get_process_windows` lists its windows, and the reply gives its PID.
- **Recents, layouts and stored F5 choices are unaffected** (reasoned).

## 7. Bitness

#6805 owns the runner's bitness per project. A toolchain declares the bitness of what it builds: VB6's compiler always
builds 32-bit programs (reasoned), and HexIDE's runner follows #6805's rule. "Make With" shows the bitness where a
project has more than one toolchain.

## 8. A provider that prepares a workspace on open (#6448)

- **A claim, per project file:**
  - A provider may claim a project file it doesn't own, only where the file names that provider, in its `[HexIDE]`
    section (`HexIDE.Core/ProjectElements/HexIdeProjectSection.cs`). That section reaches add-ins read-only and
    marked untrusted (#6223).
  - **The claim gets a key of its own, not `Targets`.** `Targets` selects the predefined `#If` constants, and "SHALL
    NOT select the engine that runs the project" (`openspec/specs/serialization-round-trip/spec.md`, "A project SHALL
    record UTF-8 that detection cannot infer"). Its name is for the spec delta. A provider's debug launch may still read
    `Targets` for its own `Claims`, as RDCore's add-in does to offer its F5 run (a live check by the rdcore session, 2026-12-14:
    HexIDE v0.10.0 with the add-in v0.4.0 and RDCore 0.4.1). That offers a choice, and doesn't claim the file.
  - **Only a `.vbp` carries one, never a `.vbg`.** VB6 refuses a whole group whose file has a trailing section
    (`docs/vb6-fidelity-oracle/a-project-group-naming-a-file-that-isnt-a-vbp.md`, rows G4, H2 and H3).
  - **VB6's own Save Project keeps the `[HexIDE]` section** (measured for oracle PR #7038 by hexide-frm, VB6 SP6,
    2026-12-14). On Save Project, everything from the blank line before the first section to the end of the file came
    back byte for byte, in the order written, with `[MS Transaction Server]` before or after it. Save Project As, and a
    save after Add Module, kept it as written: its lines were read back the same, but their bytes weren't compared. Not measured: Save Project Group, an ActiveX project, and a section with
    no blank line before it.
  - Claiming is a new grant capability, deny by default.
- **The step:** "prepare a workspace". The IDE runs it when the project opens, shows its report, and knows nothing about
  the provider's tools. #6448's rules carry over, two of them sharpened:
  - never overwrite a file HexIDE didn't make;
  - **run it again only over a file HexIDE derived itself, and that is unchanged since.** HexIDE records a hash when it
    derives the file. A provider's own server may edit the file afterwards, and a re-run would replace those edits.
    RDCore's re-import, for one, replaces the module list from the `.vbp` (RDCore.SDK's
    `RDCore.SDK/Workspace/VbpProjectImporter.cs`, `Into`, at `v0.4.0-alpha`). So a changed file gets a prompt saying
    what a re-run would drop, not a silent re-run;
  - say when a file is written;
  - **one project file per folder, as a skip, never a block.** A folder holding several `.vbp`, such as a group's
    projects or a test harness beside the main one, is common in VB6. So the step is skipped with a notice that names
    the rule, and the project still opens;
  - run it from the provider's own install.
- **HexIDE's own checks don't follow links** (#6908's lesson). The before-and-after comparison of the folder and the
  derived file's hash list the folder without following links, and a derived file that is a link or reparse point is
  refused. What the provider's tool follows, once it has the folder, is its own reach. HexIDE's checks don't rely on
  it refusing a path.
- **Trust before the step runs** (security review). Opening a project runs none of its code. But prepare-on-open hands a
  project's files to the provider's tool before anyone has been asked. That's #6907's shape for language servers.
  Recommended: a project holding files from outside this computer waits for its code-trust answer before its step
  runs. #6907 asked the same question for language servers, and #7605 answered it with this rule: a language server
  not HexIDE's own waits for the code-trust answer (`untrusted-code`, "A language server not HexIDE's own SHALL NOT
  start for, or be told about, a held project"). Section 8's delta takes the same rule under #6448, after security
  review.
- **Consent:** the first time a step would write into a project's folder, the IDE says which file it'll write, and asks.
  The answer is kept per project, in the user's profile. The step itself is the add-in's code, already under its
  consent (package-format A3's scope).
- **One model for Make, Run and open:** a step a provider declares, the IDE runs, captioned from the provider's pack,
  with consent keyed by provider, step and project, and a report the IDE shows. Make (section 2), "make and start"
  (section 1) and prepare-on-open are its three kinds.
- **Checked against RDCore**, at its public tag `v0.4.1-alpha` (located by the rdcore session, 2026-12-14):
  - **Its import writes exactly one file, the `.rdproj` beside the `.vbp`,** and leaves the `.vbp` unwritten
    (`RDCore.CLI/App/Commands/ImportProjectCommand.cs`; `docs/vb6-projects.md`).
    - Given the folder, it refuses one with no `.vbp`, or several. So the step passes the folder, never a `.vbp` path.
    - It keeps an existing `.rdproj` without `--force`, but exits 0 either way. So the step compares the folder before
      and after rather than trusting the exit code.
  - **The report:** RDCore's command line prints it as text. Its language server's `rdcore.importProject` returns it
    structured, but asks the person itself before replacing a file (`RDCore.LanguageServer/Workspace/ImportProjectCommand.cs`).
    So HexIDE's consent stays the only prompt only if the step never asks the server to overwrite.
  - **The install:** RDCore for HexIDE resolves RDCore's platform root (its `README.md` at `v0.4.0-alpha`), and `rdc`
    is at that root (the release's `release.json`, `entryPoints`). So the step runs from that install, as the rule
    requires.
  - The add-in fills the step, and nothing of RDCore's is designed here.

## For the supervisor's security review

1. Section 2: the `BuildsProjectTypes` grant, for owned types only, and the cross-owner case left open.
2. Section 3: whether a build runs the project's code, and the toolchain id in the network-folder consent's key.
3. Section 5: the start program kept per user, never from a project file.
4. Section 8: the claim grant, its own `[HexIDE]` key, the step's write consent, link-safe checks, and waiting for
   the code-trust answer before a step runs over files from outside this computer.

## Sizes (T-shirt), once a shape is chosen

| Slice | Size |
|---|---|
| The toolchain interface, its grant, and the Basic provider's two toolchains | M |
| Make and Make With, with the per-user default | M |
| Make-and-start in Start Once With and F5 Runs | M |
| Captions and consent templates, in every pack | S |
| Retiring the two commands, with keymap migration | S |
| The library start program, in `RunRequest` | S, after #6805 |
| The claim grant and prepare-on-open step | M |
