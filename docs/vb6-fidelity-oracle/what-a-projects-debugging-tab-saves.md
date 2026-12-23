## What a project's Debugging tab saves (2026-12-22, #6812, IDE, SP6)

**The question.** Project Properties' Debugging tab says what happens when an ActiveX project starts: wait for components to
be created, start a component, start a program, or start a browser with a URL. Is the choice kept in the `.vbp`, in the
`.vbw`, or somewhere else?

**The probe.** VB6.EXE 6.00.9782 (SP6) in the Win10 oracle guest, at 96 dpi, culture en-GB. An ActiveX DLL project with one public class was opened in a fresh vb6.exe, one option was set on the
tab, and the project was saved with File, Save Project. "Start component" is disabled for a project whose only component is a
class, so that row used an ActiveX Control project with one public UserControl. That option is already chosen there, so
Use existing browser was unticked to give the save something to write. VB6 was then closed, the saved `.vbp` was
opened in another fresh vb6.exe without its `.vbw`, and the tab was read back.

| Option | Lines in the saved `.vbp` | The tab, reopened |
|---|---|---|
| Wait for components to be created, a DLL's default | `DebugStartupOption=0` | the same |
| Start component, a Control project's default | `DebugStartupOption=1`, `DebugStartupComponent=UCX` | Start component, UCX |
| Start program: `C:\Windows\notepad.exe` | `DebugStartupOption=2`, `DebugStartupComponent=C:\Windows\notepad.exe` | the same |
| Start browser with URL: `C:\hexoracle-gen\page.htm` | `DebugStartupOption=3`, `DebugStartupComponent=C:\hexoracle-gen\page.htm` | the same |
| the same, with Use existing browser unticked | those two, then `UseExistingBrowser=0` | the same, unticked |

- **The `.vbp` carries it.** The lines come last in the file, after `MaxNumberOfThreads=1`. The `.vbw` held only the class
  window's position, and the reopened projects had none.
- **`DebugStartupComponent` holds whatever the option starts,** a program's full path or a URL as well as a component's name.
- **The value isn't quoted,** where `HelpFile=""` and `Title="Project1"` beside it are.
- **Use existing browser is on by default,** and only its being off is written.
- **OK is refused with "Start program" chosen and no program given:** a box titled "The Start Program cannot be NULL".

**So a project file can name a program for VB6 to start.** Whether anything asks before it does, when the project is run in
VB6's IDE, wasn't measured.

**Not measured:** command-line arguments after the program; a relative path; a Standard EXE's tab, where these rows don't
apply; and what `/make` does with the lines.
