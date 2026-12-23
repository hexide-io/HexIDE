# IDE looks: control themes under add-in trust, and a retro look for the VB6 build (#7491)

## Why

A colour theme can recolour HexIDE's chrome, but it can't change a control's shape: its bevels, borders, scroll bars,
tabs and menus. The maintainer decided on 2026-12-19, on the Team Desk, to build a Windows 98/2000-era look for the
IDE itself before v1. It comes from Classic.Avalonia's MIT control themes, with original icons, and it ships in the
`hexide.basic` bundle as that bundle's look. The core gains only the mechanism, so no language is special in the core.

That reverses a recorded intent. CLAUDE.md says Classic.Avalonia's theme is not loaded, and that removing the VB6
chrome was intended. The change keeps the core's own chrome as it is: the retro look is the bundle's, and the
CLAUDE.md line changes with this design under the two-key rule (design.md §9).

A control theme isn't data. A template loaded at run time can create any type, so a look can't ride a colour or icon
pack, whose parsers must keep refusing templates. The era-skins note (#1138) kept packs as data and left templates
open. This change answers that: a look is code, registered by a first-party signed add-in through a grant HexIDE's
own source names. So this is security work.

## What changes

- **A look registration:** a first-party owner holding the new look grant registers a look. That's an id, a
  display name, a dictionary of control themes and an optional icon set (design.md §1-§3).
- **Where a look applies:** the IDE's chrome only. The form design surface, a running program, the runtime's own
  dialogs and the standalone runner draw as they do now (§4).
- **What a look may set:** presentational properties only. A theme that sets a command, visibility, enablement or
  content is refused at registration (§2).
- **What a look never reaches:** every security prompt, every security indicator (the automation status and its
  Stop), the trust and consent views, the add-in rows that disable a package, and the setting that turns a look
  off. These stay in the core look (§5).
- **Selection:** a setting holding a look id. A profile may name it. It takes effect at the next start, and only
  when the owner is installed, trusted and passes the checks (§6, §7).
- **Failure and recovery:** a look that fails its framework check, fails to load, or whose owner is disabled or
  revoked leaves the core look in place, with a notice. Recovery mode loads no look (§7).
- **Accessibility:** a high-contrast palette suspends the look (§8).
- **Coverage:** every control the chrome draws gets a render test under each shipped look, at 100%, 125% and
  150% scaling (§10).
- **The first look:** the retro look, inside `hexide.basic`, built on the core's own copy of Classic.Avalonia's
  theme package, with an original period-style icon set and the system's fonts (§11, §12).

## What doesn't change

- The core look: SimpleTheme with the Classic, Dark and Abyss colour packs, and the deterministic theme variant.
- Colour themes. A look reads its colours from the active theme, and colour packs stay data.
- A program's appearance, its system colours, and the form design surface's fixed light scope.

## Impact

- **New capability:** `ide-looks` (the delta in this change).
- **Live specs to revise when this is approved:**
  - `addin-system`'s "A registered dictionary SHALL NOT change what the IDE shows" gains the look grant's exception;
  - `icon-system`'s "Icons SHALL follow the active theme without per-theme artwork" gains a look's icon set;
  - `theme-packs`' "Changing theme SHALL take effect immediately" gains the note that a look waits for the next start.

  This draft adds requirements only, and design.md §13 lists the revisions.
- **Code, when built:** a grant family in `IDE/HexIDE/Addins/RegistrationGrants.cs`, a look seam on the owned
  host, look scoping in the main window and `WindowManager`, a core-look scope control, a setting and its Options
  page, and render tests. The look itself is code in `hexide.basic`.
- **Depends on:** #3411's move of the Basic provider into the first-party `hexide.basic` package, for the grant to
  match a signed package rather than the composed owner. For a built-in profile to name the look, it also needs
  #2904's built-in folder index.
