## ADDED Requirements

### Requirement: A retired command's binding SHALL be dropped, and named once
The built-in keymaps SHALL bind Alt+F5 to opening Run > Start Once With. A keymap pack, profile or personal override that binds
Make with VB6's or Start with VB6's retired command SHALL have that binding dropped, not moved, so the shortcut means
what it means without it, and the user SHALL be told once which shortcut was retired and where its action lives now:
File > Make With, or Run > Start Once With (#7635).

#### Scenario: Alt+F5 under Default
- **WHEN** Default is in force and the user presses Alt+F5 with a project open
- **THEN** Run > Start Once With opens

#### Scenario: A personal override naming Start with VB6
- **WHEN** a user's override binds Ctrl+Shift+M to Start with VB6's retired command
- **THEN** Ctrl+Shift+M does what it does without that binding, and a notice says once that the shortcut was retired
  and that the action is under Run > Start Once With

#### Scenario: A retired binding on another command's key
- **WHEN** a user's override binds F9 to Start with VB6's retired command
- **THEN** F9 toggles a breakpoint, as Toggle Breakpoint's default

#### Scenario: A retired binding with a malformed gesture
- **WHEN** a user imports a keymap file that binds a retired command to a gesture that can't be read
- **THEN** the import is refused as a whole, as for any command, and the staged shortcuts are unchanged
