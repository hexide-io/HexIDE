## ADDED Requirements

### Requirement: A retired command's binding SHALL move to its replacement for one release
Default SHALL bind Alt+F5 to opening Run > Start Once With. A keymap pack or personal override that binds a retired
command SHALL have that binding moved to the command that replaced it, for one release after the retirement, and the
user SHALL be told once which binding moved and to what. Make with VB6's command SHALL move to opening File > Make
With, and Start with VB6's command to opening Run > Start Once With.

#### Scenario: Alt+F5 under Default
- **WHEN** Default is in force and the user presses Alt+F5 with a project open
- **THEN** Run > Start Once With opens

#### Scenario: A personal override naming Start with VB6
- **WHEN** a user's override binds Ctrl+Shift+M to Start with VB6's retired command, in the release after it was retired
- **THEN** Ctrl+Shift+M opens Run > Start Once With, and a notice says once that the binding moved and to what
