# Design — the policy decisions were made by Jen on 2026-10-26 (#459)

## Context and limits

*Written 2026-10-26. The manifest half has shipped since (schema 2, #2853), and the host has gained most of the routes in
"Every route". The host checks are what is left.*

Add-ins run in-process with the user's privileges. Host checks make cooperative use attributable;
they cannot prevent direct filesystem, process, network or reflection access by malicious code.
Signing identifies the publisher and binds its declaration; revocation is the deterrent. Neither this
proposal nor the consent text may describe the declaration as a sandbox or containment guarantee.

## Candidate vocabulary

Categories are independent: declaring one does not implicitly declare another. Scope is all loaded projects, matching
today's multi-project host API. "Every route" below says what each one gates.

| Identifier | What the add-in declares it will do | Proposed one-line consent description |
|---|---|---|
| `project.read` | Inspect source, selections, project paths/file lists and diagnostics, including lifecycle metadata | Read source code and project information from your open projects. |
| `project.write` | Change editor content or create/change files in an open project | Change source code and create or change files in your open projects. |
| `program.run` | Start/stop the startup project or launch a program | Run your project or start programs on your computer. |
| `ui.contribute` | Add IDE controls, commands, templates and settings, or navigate a document | Add menus, windows, controls and templates, and navigate your code. |
| `languageServer.contribute` | Supply a language server which receives documents for its configured languages | Provide a language server that receives source code for its configured languages. |

### Every route

Added 2026-12-22, from a reading of the whole add-in host at c0ee1f7b4. A route that needs two capabilities is refused
without either. Every check is made when the add-in calls, or registers, so a contribution is never half working.

| Route | Needs |
|---|---|
| `Editor`: `GetActiveDocument`, `GetSelection`, `TryGetDocument` | `project.read` |
| `Editor`: every `SetContent`, `TrySetContent`, `ApplyEdits`, `TryApplyEdits` | `project.write` |
| `Editor`: every `NavigateTo`, `TryNavigateTo` | `ui.contribute` |
| `Project` and `Diagnostics`: every member | `project.read` |
| `Events`: the project and file events | `project.read` |
| `Events`: `RunStarted`, `RunStopped` | nothing |
| `RunProject`, `StopProject` | `program.run` |
| `Menus`, `ToolWindows`, `Options`, `RegisterCommand` | `ui.contribute` |
| `RegisterComponent`, `RegisterToolboxItem`, `RegisterControlLibrary`, `RegisterObjectBrowserLibrary` | `ui.contribute` |
| `RegisterResources`, `RegisterLanguagePacks`, `RegisterLook` (#7491) | `ui.contribute` |
| `RegisterDesignerPictures` (it is handed the form's controls) | `ui.contribute`, `project.read` |
| `RegisterProjectTemplate` (it writes a project's files, decided 2026-10-26) | `ui.contribute`, `project.write` |
| `RegisterLanguageServer` | `languageServer.contribute` |
| `RegisterLanguageServer` with a `WorkspaceArtifact`, which writes a file into the project (#455) | also `project.write` |
| The server connection it returns: every member | nothing more |
| `RegisterDebugLaunch` (it is handed the project, and names a program that a run starts) | `project.read`, `program.run` |
| `RegisterProjectType` (it is handed the project's file) | `project.read` |
| `RegisterProjectType` with `ProjectFile`, `Format`, a `Maker`, or `Forms` that render, so that HexIDE writes what it returns (#3666, #3698) | also `project.write` |
| `RegisterToolchain`, `RegisterRunEngine` (each is handed the project, and builds or runs it) | `project.read`, `program.run` |
| `RegisterDesignPositions` (it is handed a form, and its answers are saved in it) | `project.read`, `project.write` |
| `RegisterLanguageEditing` (it is handed source text, and changes none) | `project.read` |
| `ServerChatTools` (also kept for HexIDE's own add-ins, #4257) | `project.read` |
| `ReportFailure`, `Registry.GetAll`, `Registry.GetStatus`, disposing or unsubscribing anything | nothing |
| `Registry.SetEnabled`, `Registry.RevokeConsent` | always refused, see below |

- **No sixth capability.** `IHexIdeHost`'s documentation says the debug launch and the project type each need a name of their
  own, and #3186 suggested `program.debug` and `project.type`. The five already describe what happens to the person: a
  program starts, a project is read. Another name would add a line to the dialog and no information. Those remarks change
  with the implementation.
- **The server connection needs nothing more.** Its edits, renames and jumps work only while a command the user chose is
  running, and the server can ask for the same through its own protocol (`workspace/applyEdit`, `window/showDocument`).
  `languageServer.contribute` already covers that. Its consent line doesn't mention edits, so #460 should add them.
- **The registrations only granted owners may make** (`RegistrationGrants`) keep their grant and need the capability too.
- **The provider HexIDE composes itself** has no package, so no manifest. It holds all five for as long as it is composed,
  which no manifest can claim (#6215). As a package it declares its own (#3411).
- **An add-in that serves automation** lets its clients do anything a person can, so it declares all five, and still needs
  its own grant.

Run-state event subscriptions carry no source/path data and need no capability. `Registry` remains
available for add-in identity/status discovery; it must not become a route to another add-in's privileged
host. Disposal/unsubscription is always allowed. Reading source to prepare an edit needs both read and
write declarations. Language-server contribution does not authorize direct editor reads or arbitrary
program launches; the host may start the contributed server and send its configured documents as that
capability's stated consequence. A separate arbitrary launch needs `program.run`.

The broad UI category includes template materialization and control execution as existing contribution
consequences. It does not grant a general workspace writer. Template creation also needs
`project.write`, since it writes project files (decided 2026-10-26). Network access and reads outside loaded projects are not assigned
new identifiers in this draft; the in-process limitation must remain visible, and extending the
vocabulary requires a versioned review rather than implying that undeclared direct access is impossible.

## Manifest and signing

Propose schema 2 with a required top-level array adjacent to `entry` and `files`:

```json
{
  "schema": 2,
  "capabilities": ["project.read", "ui.contribute"]
}
```

This is a field excerpt, not a complete loadable manifest. An explicit empty array means no declared
capabilities. Proposed validation rejects null, non-arrays, non-string entries, duplicates and unknown
case-sensitive identifiers before assembly loading or consent. Order carries no meaning, but the existing
raw-byte signing and hashing are preserved: even reordering changes the manifest hash. Packer output
should use a stable order, emit the field and schema 2, and validate before touching output.

The field is inside `addin.json`, not an unsigned sidecar or assembly attribute. The publisher signs
those exact bytes, including the declaration and `files[]`; file hashes transitively cover payload files.
Changing a declaration without re-signing fails verification. Re-signing changed bytes produces a new
manifest hash, so `ConsentStore` finds no earlier grant even if id and publisher are unchanged.
Re-verification after consent must still match the hash shown. No id-keyed grants are introduced.

Schema-1 hosts reject schema 2 under #310, including in developer mode, rather than silently ignoring
these declarations. A schema-2 host must explicitly handle the older-schema policy below; merely adding
a deserialized property would leave the omission hole open. A known capability with no host API yet is
still a declaration, not a promise that the feature is implemented.

## Missing declarations and older manifests — alternatives for decision

| Option | Missing field and older-schema behaviour | Consequences |
|---|---|---|
| A: deny all host capabilities (**decided**) | Schema 2 without the field is incompatible. Schema 1 and older load only after existing trust/consent checks, with no capability grants. A stray capability field on an old schema does not grant anything. | Existing add-ins may initialize but their privileged host calls fail until repacked. No silent inherited full access. Direct in-process access remains possible. Publishers must migrate. |
| B: explicit legacy full trust | Schema 2 still requires the field. Older schemas without a declaration may load only after a separate, prominent legacy full-trust disclosure in the unified flow. | Preserves old add-ins but offers no declared limits. Show that capabilities are unknown, never an empty safe-looking list. Legacy is a compatibility state, not a new capability identifier. |

Under B, a historical hash-only Allow cannot establish that the legacy disclosure was seen. A consent
record migration/version marker must force that decision once while retaining manifest-hash keying;
#460 would own the flow. No automatic legacy grant based on id, signature or an earlier generic Allow.
**Decided 2026-10-26: A.** Jen chose deny-by-default on #459. B is rejected: it would keep a full-trust path
with no declared limits for as long as old add-ins exist, and with few third-party add-ins published, moving
them costs least now. The consent-migration paragraph above applies only to B, and is kept as the record of
what was rejected.
An explicit schema-2 empty list differs from an omitted legacy declaration in either option.

## Host checks and attribution

Every loaded add-in already has a host of its own, `AddinOwnedHost`, which knows whose it is. The checks go there, against
the capabilities in that build's verified manifest.

Decided 2026-10-26: first-party packages declare their own capabilities in their manifests, as any other
package does, and unsigned developer packages are enforced the same way.

### What a refused call looks like (task 1.5, proposed 2026-12-22)

1. **A method whose result carries a reason returns the refusal there:** `TryGetDocument`, `TrySetContent`,
   `TryApplyEdits`, `TryNavigateTo` and `TryGetFor`.
2. **Every other route throws `AddinCapabilityException`,** before anything is read, changed or called back. It is an
   `InvalidOperationException`, which is what a refused grant throws today, and names the route and the capability.

**Why not a quiet refusal.** The older methods have no way to say no. An empty list from `Diagnostics.GetAll` means "no
errors", one from `GetProjects` means "nothing is open", and `SetContent` would finish as if it had worked. Jen's decision
rules that out.

**A refusal must never close HexIDE.** Today nothing catches an exception thrown inside an add-in's command, menu item or
window, so a refusal there would end the process and lose unsaved work. So:

- **While the add-in is starting,** the registry already catches it. The add-in fails to load and what it registered is
  taken out.
- **Wherever HexIDE calls the add-in,** it catches this one exception type right there: commands, menu items, tool windows,
  options pages and event handlers. It logs it and carries on. Further up, the exception would already have cut short what
  HexIDE was doing, such as telling the other listeners (the supervisor's review, 2026-12-22).
- **Anywhere else on the UI thread,** such as a button in the add-in's own window, HexIDE's dispatcher handles it as the last
  resort. Both are safe for this type alone, because the host threw it before doing anything.
- **Only HexIDE can make one.** Its constructor is internal. An add-in that could throw it could have its own faults quietly
  swallowed.
- **On a thread the add-in started itself,** nothing can catch it. In a `Task` it is harmless.

**The person is told.** The first refusal of each capability appears on the add-in's Options page, where a failure it
reports itself already appears: what it tried to do, and that its publisher has to declare it. Every refusal is logged.

**The publisher finds out first,** because an unsigned package in developer mode is refused the same way.

**Rejected:** results only, since that needs a new version of every older method, and leaves the old ones lying. Checking
the whole package before it loads isn't possible, since nothing says which routes its code calls.

### An add-in that isn't running holds nothing

An add-in that has been turned off, has lost consent or was revoked holds no capabilities, whatever it declared. Its code
stays loaded until HexIDE restarts, and today its reads and `RunProject` still work. Its registrations are refused too.
Today they succeed and are taken out at once, which is the quiet success this design rules out. Its event handlers are #7803.

### Nothing the host returns may be shared

`Registry`, `Editor`, `Project` and `Diagnostics` are handed over today as the IDE's own objects. Each becomes a wrapper that
implements only its public interface. That is needed for the checks, and it closes two side doors:

- **The registry object is also `IAddinLoader`,** a public interface. An add-in can cast to it, and load or dispose every
  other add-in. The diagnostics object is also `IDisposable`, and disposing it stops diagnostics for everyone.
- **`Registry.SetEnabled` and `RevokeConsent` act on any add-in,** so one can turn another back on after the user turned it
  off. No capability describes that, so the wrapper refuses both. Options uses the registry itself, and no add-in in this
  repository calls them.

**If an add-in can't be given a host of its own, it isn't started.** Today it gets the shared one.

An in-process add-in can still reach all of this by reflection. The checks make honest use visible and attributable. They
are not a sandbox.

### Add-ins already published

- **AI Chat** (read in v0.11.0) declares four, and every route it calls is covered by them.
- **RDCore's six releases** declare `languageServer.contribute` only. The newest, v0.4.0-alpha, also registers a project
  type and a debug launch, and listens to project events (read from its source, not run). So it needs `project.read` and
  `program.run` too. It draws its own dialogs, without the host, and no capability covers that.
- **All of them have to be packed again for the new root anyway** (#4109). A package that declares everything it uses then
  needs no second release when the checks arrive.

## Consumers: #460 and #462

#460 can use one immutable verified request containing manifest hash, identity, declaration list and
legacy state for every consent entry path. It displays host-owned localized descriptions, not publisher
prose. Proposed consent is one decision for the exact build's complete declaration, not per-capability
toggles, decided 2026-10-26. Revocation and enablement remain separate existing controls.

#462 can display declared capabilities separately from observed host-mediated use, associated with that
same build hash. A successful host operation or subscription delivery can report the capability used;
refused attempts must be labelled refused. No observed use means only that none was recorded through
the host, not that the add-in never accessed files or ran code. Retention, reset, event granularity and
presentation belong to #462 and are not decided here. No source text, paths or arguments need be retained
to identify a category's use. Neither consumer should infer new grants or key them by add-in id.

## Validation plan

After approval, add tests proving validation precedes loading, manifest tampering fails, correctly
re-signed declaration changes re-prompt, old hosts refuse schema 2, and every facade route checks the
right add-in's capabilities before returning data or mutating state. Exercise legacy overloads and
cleanup as well as modern methods. Prove each changed-behaviour test fails on the pre-change product.
Live consent and disclosure checks belong to their implementing issues; this draft adds no UI.
