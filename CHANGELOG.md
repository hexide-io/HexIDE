# Changelog

All notable changes to HexIDE are recorded here.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). The leading `0.` is the stability promise:
there isn't one yet. Anything may change between 0.x releases.

## [Unreleased]

New entries are written one file per change in [`changelog.d/`](changelog.d/README.md), and gathered here at
each release by `scripts/changelog-gather.sh` (#1375).

## [0.12.0] — 2026-12-28

### Added

- **Ctrl+. opens the quick fixes for the line the caret is on** (#8899), on a Mac too. Before, they were only in the code window's
  right-click menu, and the caret had to stand inside the problem. They come from a language server that offers them; HexIDE's own
  VB6 server has none. If you've given Ctrl+. to another command, it stays there.

- **Edit and Continue through a debug adapter that applies saved edits** (#7616, #7502). A launch file, or an add-in's
  launch, can set `appliesSavedEditsOnResume`. While such a session is stopped, an edit lands without the reset prompt,
  and before each resume HexIDE saves the modules edited at that stop, as Save does, and says so in Immediate. A module
  it can't save without asking holds the resume, and so does a No to running code from outside this computer, which is
  asked about before anything is saved or sent. An adapter's refusal of the edits leaves the program stopped and asks
  the reset prompt.

- **Run engines can offer Edit and Continue at individual stops** (#7615). Breakpoints follow
  edited lines when execution resumes. Immediate names any procedures the engine restarts or explains why
  an edit was refused. The reset prompt then lets you end the run or stay paused, keeping your edits either way.

- **A retro look for the IDE** (#7491). Choose Retro under Options → Environment → Look, and at the next start HexIDE's own buttons,
  menus, lists, boxes and scroll bars have the raised and sunken edges Windows 95 gave VB6. It goes with any colour theme, and shows
  best on the two new greys below. Document
  tabs, tool windows' title bars, grids and the code editor keep the standard look for now. So does everything that asks whether to
  trust something, and the forms you design and run don't change. If a look ever makes the IDE unusable, start it with `--look none`.
- **Two new colour themes, Classic 2000 and Classic 95** (#7491): the Classic colours over the grey of those versions of Windows.
  Choose one under Options → Environment → Theme.

- **Make and start with a toolchain from the Run menu** (#7482). Use Start Once With for one run, or F5 Runs
  to keep the choice for this project in your profile. If the toolchain becomes unavailable, HexIDE keeps
  the choice and F5 uses the IDE's run engine where available.

- **File > Make remembers the project's toolchain** (#7448). Choose it under **Make Uses**, or build with any
  offered toolchain for one build under **Make With**. HexIDE keeps the choice in your profile.

- **Automation is told which procedures a run was started without** (#7297). F5 starts a program that has a syntax error
  inside a procedure's body, and the error waits for that procedure's first call. `run_project` now lists each such
  procedure with its module, line and error, so the halt isn't a surprise. The IDE itself still says nothing, as VB6
  doesn't. A run engine can report the list through the new `RunStart.DeferredUntilFirstCall`.

- **`With New` supports ordinary forms** (#7121). The block creates a separate instance and releases its
  reference at `End With`. A form that was loaded stays in `Forms` until it is unloaded.

- **`HexIDE.Standalone --headless` says where a program stopped** (#6609). After the line saying what the error was, it writes
  a second one: `at: module Module1, procedure Main, line 4`. The first line hasn't changed. Where HexIDE doesn't know the place,
  it says so.

- **The log says which revocation list HexIDE started with,** the bundled one or the last one it fetched, and when it was
  issued (#308).

### Changed

- **Make with VB6 stops when an `ExeName32` or `Path32` line comes after a section heading, and says which line** (#8458). VB6
  writes both above the first heading, so a project file that it saved builds as before.

- **Make with VB6 stops when a project file's lines can't be read for certain, and says which line** (#8426). A project file
  that VB6 saved builds as before.

- **A made program that has lost its `.dll` says so** (#8319). HexIDE makes a program as two files, such as `Book.exe` and
  `Book.dll`, and it needs both. Copied without the second, it now names the missing file and says to keep the two together.
  Before, it said only "Couldn't find any project in" and a path.

- **A save changes only the lines you edited, as VB6's does** (#8260). Format on Save is now off. It used to
  re-indent the rest of the file on the first save, and strip the spaces from its blank lines. Updating turns it
  off too, unless your settings file already has it on: 0.1.0 and 0.2.0 wrote it there without being asked. To
  turn it on or off, use **Format on Save** in **Tools > Options > Editor > General**. Format Document
  (Shift+Alt+F) works as before.

- **In Debug builds' automation server, a reply about an open security prompt names the first five files and says how many there
  are** (#8048). It named every one, which was a very long reply for a big project. The prompt still lists them all.

- **Language servers and debug adapters no longer find programs in the project's folder**
  ([#7867](https://github.com/hexide-io/HexIDE/issues/7867)).
- **Arguments HexIDE fills in are quoted.** `{workspaceDir}` and `{workspaceUri}` each reach a server as one argument, whatever the
  project's folder is called. A few folder names stop a server that starts through a shell, with a reason that says what to change.

- **Building with VB6 asks first when the project file gives its compiler or linker switches that HexIDE doesn't know**
  ([#7834](https://github.com/hexide-io/HexIDE/issues/7834)). It shows them as written, before every build. The ones it knows name
  no file, such as `/LARGEADDRESSAWARE` and `/SUBSYSTEM:CONSOLE`, are passed on as before.

- **Make Project Group, and making or starting a program with VB6, ask before they make a program outside the project's
  folder** ([#7834](https://github.com/hexide-io/HexIDE/issues/7834)). They
  make it where the project file says, and now show the full path first. Folders inside the open group's folder aren't asked
  about, and a Yes is remembered for that project and folder until you forget it in **Tools > Options > Outside project
  folders**. Make Project Group also asks before it replaces a file that HexIDE didn't make there itself, in the same question,
  before the first program is built.

- **The add-in packer refuses an id the package format doesn't allow** (#7823). An id is one to four parts separated by dots, such as
  `com.acme.tools`, each in lower case. The packer says which part is wrong, and signs nothing.

- **A module that isn't a VB6 file can't be renamed in HexIDE** (#7797), because nothing in it says its name. Add Module is refused
  in a project that holds only such files, because nothing says what a new one looks like. Adding an existing file still works.

- **Alt+F5 opens Run → Start Once With** in the Default and VB6 keymaps (#7635), while it has a choice that can run.
  Make with VB6 and Start with VB6 are retired. A saved shortcut for either is dropped, so the key does what it does
  without it, and the status bar says once that it was retired and where the action is now: File → Make With or
  Run → Start Once With. Both submenus display their active shortcut.

- **The interpreter reports a refused fix in Immediate** (#7615). If a deferred procedure still cannot
  compile after an edit, or the edit changes something the interpreter cannot apply, the debugger stays
  paused and offers the reset prompt. Undoing the refused edit restores the original compile error.
  Continue, steps, and Run To Cursor in automation report the reason and where the program is still
  paused. While a step runs, further typing asks the usual reset question. A refused Run To Cursor no
  longer leaves its target to stop a later resume.

- **The IDE's own frames are drawn by a bevel of HexIDE's own** (#7491). Nothing moves. The fill of a frame that has one, such as
  the status bar or the monitor in the Form Layout window, now starts on a whole pixel instead of a blended one, so its edge can
  differ by a pixel. `HexIDE.Chrome` holds the control, for a look that will draw its edges.

- **One in-place build at a time** (#7482). While a toolchain builds a project in place, HexIDE refuses a
  second Make with VB6, Start with VB6 or make and start with a status bar message. F5, where it makes and
  starts, and Start Once With's make and start entries are greyed until the first build has started its program.

- **The interpreter explains why a native `Declare` call stops** (#7132). The refusal names the procedure, its library and any alias. An unresolved unqualified call also explains when an unread reference may supply the procedure.

- **An add-in signed under a HexIDE root that has been retired says what will fix it** (#6360). It's still refused. The
  message now says its publisher needs to sign it again and release a new version, where before it suggested checking a
  newer HexIDE.

- **The first F5 asks which launch to use when only add-in launches can run the project and at least two do** (#6238).
  The chooser shows the applicable launches and selects the project's own add-in's first eligible launch when offered.
  F5 remembers the answer. A single default launch's status notice stays visible as the adapter starts.

- **Packages are now format 3, the `schema` in `addin.json`** (#5897). The number rises with the v1 signing root
  (#4109). HexIDE v0.3.0 and later, given a package in a newer format than they know, say the add-in needs a newer
  HexIDE instead of calling it untrusted. A publisher who repacks with this packer should raise the minimum HexIDE
  their release notes give. `PackageFormatTests` pins the files and record fields each format number covers.

- **AI Chat uses a provider's own key variable only with that provider.** `ANTHROPIC_API_KEY` is for
  `https://api.anthropic.com`, and `OPENAI_API_KEY` for `https://api.openai.com`. For any other service, set
  `HEXIDE_AI_API_KEY`, or `apiKey` in `chat-settings.json`.
- **AI Chat shows a redirect from a service as an error** and doesn't follow it. If a service has moved, put its new address
  in `chat-settings.json`.

- **HexIDE's own questions keep HexIDE's own words, whichever profile is chosen.** So do its messages about them and the settings
  beside them. Your own translations still apply, and so does a product's own name.

- **The question about compiler switches names the project on a line of its own and counts the switches.** The question about where
  programs go counts its programs and files too, and says when files would be replaced as well.

### Fixed

- **A program that goes on after its project was closed no longer opens that project's code when it stops** (#8983). What was typed there was
  lost when HexIDE closed, unless you had pressed Ctrl+S: nothing asked about it, and the crash backup didn't have it.

- **HexIDE starts with a profile that brings a theme** (#8818). On Windows and Linux, such a profile ended HexIDE before its
  window opened. A profile's theme needs a `name`, and a profile whose theme has none is refused with a message that names the
  file. The signing keys in About have HexIDE's own colours under any theme that doesn't come with HexIDE.

- **Saving keeps a file's permissions** (#8753). On Linux and macOS that's except for what your account's umask takes away from any new
  file, and for an access list of the file's own. On Windows it's the rights that a file has of its own. The same goes for a recovery copy.

- **HexIDE no longer closes when you go back to a code tab whose file has got shorter** (#8746). It happened if you had text
  selected near the end, and another program, or a Replace All over the whole project, shortened the file while another tab was
  in front. The selection is now cleared if it no longer fits the text.

- **Recover Unsaved Work no longer replaces changes you haven't saved** (#8722). If you chose Decide Later, typed on, and
  restored the backup afterwards, what you had typed was gone. A file with unsaved changes now keeps them, HexIDE names it,
  and the backup stays listed. Save the file, and you can restore it.

- **Recover Unsaved Work no longer loses edits in a project that was never saved** (#8639). A form or module you had added from
  disk came back without its unsaved edits if you had renamed it or its file was gone, and the backup was deleted. The edits
  now come back. If something can't be restored, HexIDE names the file and keeps the backup.

- **A form with git's conflict marks in its designer part is no longer read as if they weren't there** (#8613). HexIDE opened it, or took it over
  the form you had open, and the next save dropped the marks and one side of the merge. It now says the form can't be read and leaves the file
  alone. The same goes for a UserControl and a property page. Marks in the code stay as they were.

- **Switching git branches no longer throws away an unsaved module** (#8607). If you had an unsaved edit in a module or class, and
  switched to a branch that doesn't have that file and back again, HexIDE read the file again without asking, and the edit was gone.
  It now asks whether to reload the file or keep your changes. A module without unsaved edits now takes the version that came back even
  when its window is closed.

- **A program made with File > Make is asked before Windows shuts down or signs out, and on Quit on a Mac** (#8606). Its forms'
  `QueryUnload` and `Unload` run as they do in VB6, so it can offer to save. It used to close at once, and what it hadn't saved was
  lost.
- **A made program keeps all it printed to a file it still has open** (#8606), when Windows shuts down and when an error it doesn't
  handle ends it. The last lines, often the ones that say what went wrong, used to be lost.

- **Undo no longer freezes HexIDE when a box selection covers a member's folded attribute lines** (#8598). Typing in the other half of a split
  window froze it too, and a rename or a reload from disk could end it. The box now becomes a plain caret before such a change.

- **Find Next after Ctrl+A no longer leaves all the code selected** (#8577). The match wasn't selected, so the next letter you typed replaced the
  whole module. Any long selection with a match near the end did the same, and Replace changed nothing.

- **HexIDE no longer closes when a copy or a changed shortcut can't be kept** (#8566). While another program holds the
  clipboard, Copy in the Object Browser, the Protocol Inspector, the Language Servers report and the trust chain now says so in
  the status bar, and copying or pasting in a running program's RichTextBox does nothing. When the shortcuts file can't be
  written, Options stays open on the Keymap page with the reason, and nothing else in the dialog has been changed.

- **A program made with File > Make brings its project's resource file along** (#8564). `LoadResString`, `LoadResPicture`
  and `LoadResData` failed with error 326 in a made program once it was on another computer. If the resource file is
  missing or can't be read, Make stops and says so, and a program made earlier stays as it was. **Make your program again** if it
  uses a resource file.
- **After saving a project in another folder, its resource file is still found** (#8564), without opening the project again.

- **Ctrl+Z in a file you've just opened from the project no longer empties it** (#8559). In a README or any other file the project carries,
  undoing with nothing typed took the file's own text away, and a save then wrote an empty file.

- **A form file that's been cut off, or lacks an `End`, no longer opens without its code** (#8558). HexIDE opened such a form with its controls
  and without its first procedures, or with no code at all, and saving it lost them for good. It now says the form can't be read and leaves
  the file alone, as VB6 does. When another program writes such a file over a form, a UserControl or a property page that's open, HexIDE
  keeps the one it has.

- **Printing no longer ends a program that can't print** (#8551). Where no font can print the text, or the document can't be
  saved, the program gets VB6's error 482, "Printer error", and its own handler runs. It used to stop, and what it hadn't saved
  was lost. A document that can't be saved stays open, so a handler that tries again gets 482 again rather than taking it as
  printed. A program made with File > Make can't save a printed document yet, so it always gets 482 when it has printed.
- **Printing works where Arial isn't installed, as on most Linux machines** (#8551). The page is drawn in the font its text
  was already measured in: Liberation Sans, or what the system gives for it.

- **A form you've saved is reloaded without a question when another program changes it** (#8548), such as VB6 with the same
  project open. If the form had been edited in the designer, HexIDE said it had unsaved changes. Choosing **Keep My Changes**
  and saving again then wrote over the other program's work. UserControls and property pages did the same. An edit you
  haven't saved still gets the question.

- **A save HexIDE itself fails at now says so** (#8541). When HexIDE couldn't write a form, Save, Close Project and Exit all did
  nothing you could see, and crash recovery stopped keeping copies of your other unsaved files too. A message now names the file,
  closing asks first as it does for any unsaved file, and the other files keep their copies.

- **Undoing a control's Tag leaves a form that can still be saved** (#8541). Undo threw an error, and from then on nothing
  designed on that form could be saved or backed up, and nothing said so. An Undo now puts a property back to "not set" where
  nothing had set it, so the form's file is the one from before the change, for every property.

- **A save asks before it writes over a file that changed on disk** (#8538). If you switched the git branch or saved a form or module
  in another editor while your program was running, Ctrl+S wrote HexIDE's version over it without a word. HexIDE now asks: Reload from
  Disk, Keep My Changes, or Cancel. It also
  notices a file that another editor saves by renaming the old one away, which it used to miss.

- **A made program finds what it saved beside itself** (#8525). In a program made with **File > Make**, `App.Path` is now
  the folder the program is in, as in VB6. It was a temporary folder, a new one at every start, so a file saved there was
  never found again. Make your programs again to get this. What an older one saved may still be in your Temp folder, in
  folders named like `tmpa1b2c3.tmp`.

- **After a run, what you type goes where the caret is** (#8517). Pressing Enter higher up in the code than the caret was as the
  run started made the caret jump back down, and the next thing typed went into another procedure.

- **A property you are still typing is no longer lost** (#8501). Typing a button's caption and pressing Ctrl+S saved the form without
  it, and closing HexIDE then didn't ask. Enter, or a click elsewhere, avoided it. Now a save, a close and an exit count what you
  have typed so far, and so do Start and Make.

- **Making a DLL or control project says where to build it: File > Make With > VB6 compiler** (#8474). The message still named
  the menu command from before.

- **A save Windows refuses now says so** (#8465). When a file was read-only, or another program had it open, or its folder
  couldn't be written in, Save did nothing you could see, and Exit with Yes left the window open without a word. One message now
  names the file and the reason. Your edit stays open, as it did before.

- **A procedure that takes an interface can be given a variable declared as the class** (#8422): `Render sq`, with `Sub Render(s As IShape)` and
  `sq As Square`. `s.Draw` raised error 461. When Square had a public `Draw` of its own, that one ran instead of `IShape_Draw`.

- **An Enum can use a member of an earlier Enum that's built on a `Const`** (#8398), as VB6 allows: `Third = Second + 1`, where `Second` follows
  `First = WM_USER + 1`. The program was refused with "Constant expression required".

- **A watch on a local variable shows its value** (#8397). Add Watch and Quick Watch start on the procedure your caret is in, as
  in VB6. They started on "(All Procedures)" before a run, where a local variable has no value.
- **The Watches window's Value column is wide enough to read** (#8397). It cut off `<Expression not defined in context>`.

- **A form can close while a `WithEvents` variable of its own still holds a control** (#8378), such as one made with `Controls.Add`. The program stopped
  with "is used after Form1 has unloaded", at `Set Form1 = Nothing` or as it ended.

- **A form with a menu shows whole in the designer** (#8376). The menu bar covered the form's last 20 pixels, so a button at
  the bottom was cut in half. The form is now drawn taller by the menu bar, as in VB6.
- **A form takes the size you drag it to** (#8376), as in VB6. It went to the grid, up to 7 pixels smaller. Controls still go to the grid.

- **A class or a form that listens to a form hears its events** (#8368), as in VB6. With `Private WithEvents frm As Form` and `Set frm = Form1`,
  `frm_Resize`, `frm_Load`, `frm_QueryUnload` and the rest never ran, and nothing said so. So a resizer written as a class moved nothing.

- **Double-clicking a form in the designer opens its code** (#8356), at `Form_Load` for a new form, as in VB6. It did nothing
  unless you double-clicked a control. If the form or control already has an event procedure, that one opens, and no other is added.

- **AI Chat reads its settings each time you send** (#8344), so a key you've just put in `chat-settings.json` is used without
  closing the panel. A message that couldn't be sent goes back in the box.
- **A mistake in `chat-settings.json` stops AI Chat from sending, and it says where** (#8344). The same goes for a
  setting it doesn't know, such as `baseurl` for `baseUrl`.

- **AI Chat's New starts a new conversation** (#8343). It emptied the panel, but the next message still sent everything
  said before, and the old conversation was back at the next start. A reply still arriving is now stopped first, and the
  old conversation is kept in a file of its own, `chat-history-` with the date and time, in HexIDE's settings folder.
- **A conversation in AI Chat belongs to the service it was held with** (#8343). When the settings come to name another
  service, your next message starts a new conversation, as New does. A model on your own computer can go on with any
  conversation, and a change of model doesn't start one.

- **AI Chat's Apply asks before it replaces a file** (#8342). Applying a code block takes the place of everything in the
  file, and a reply often shows just one procedure. The question names the file, and the block goes to that file even if
  you've moved to another tab since. After a no, nothing is written and the assistant is told.

- **A running list shows whole letters** (#8332). In VB6's default font, a ListBox, a DirListBox, a FileListBox and a Simple
  Combo cut the bottoms off letters such as g, p and y.

- **A Timer stops when it's turned off** (#8328). If it came due while the code that sets `Enabled = False` was running, it ticked once more,
  so a stopwatch could show the wrong time when it was stopped.

- **After a program ends, you can type straight away** (#8308). The keyboard went nowhere, or to the Properties window, so
  what was typed after End, the Stop button or closing the form was lost. It now goes back to the code window with the caret
  where it was, as in VB6. The Immediate window and the Project Explorer keep it if they had it.
- **Cancel in the reset prompt gives the code window the keyboard back** (#8255), as other message boxes over the IDE now do.

- **A larger module's procedures are listed.** When HexIDE took more than two seconds to read a module, its procedure
  list held only `(Declarations)`, and Outline and Go to Definition stayed empty, until you edited the module. They now
  fill in as soon as the module has been read.

- **Typing and pasting work straight after you redo a cut or a delete** (#8301). They did nothing until you moved the
  caret, and so did Backspace and Delete. Select All and then typing or pasting works in a module with no code yet, too.

- **Cut, Copy, Paste, Undo and Redo on the toolbar work when you click them** (#8293), in the code window and the form
  designer. The click used to take the keyboard focus away from what the button was meant to act on, so nothing happened
  and the buttons went grey. No toolbar button takes the focus now.

- **You can type straight after clearing a code window with Ctrl+A and Delete** (#8291). The caret was left in the
  protected `Attribute` line at the top, so nothing typed went in until it was moved. Backspace and Cut did the same.

- **Pressing End and then Enter no longer swaps the word just typed for another one** (#8290). With the completion list open,
  End went to the last entry in the list, and Enter put that entry in. Home and End now close the list and move the caret,
  as in VB6. Tab no longer replaces a word that the list doesn't know.

- **In the Menu Editor, Next puts the caret in Caption** (#8287), as VB6 does, so you can type a whole menu without the
  mouse. It stayed in Name, and the next item's caption became its name.

- **A project file's tab can no longer be lost by floating it** (#8286). Closing the floated window took the tab and its
  unsaved text away, and it couldn't be opened again. Editors now stay in the main window, as code windows already did.
- **Signing out of Windows waits for unsaved project text and twinBASIC sources too** (#8286), as it does for forms and
  modules.

- **HexIDE asks before it closes a README or other carried file with unsaved changes** (#8285). Closing the tab, closing
  the project or leaving HexIDE used to throw the changes away without a word. The tab now asks whether to save, and
  the file is listed with your forms and modules when you close the project or leave. If the save fails, HexIDE says why
  and keeps the tab open. A carried file's tab no longer offers **Float**: closing the floated window lost the tab.

- **Undo works straight after you delete a control in the form designer** (#8284). So do Paste after Cut, and a second
  Undo after the first. The control that went took the keyboard focus with it, so Ctrl+Z and Ctrl+V did nothing and the
  toolbar's buttons were grey until you clicked the form.

- **A form with a control that has no property lines runs** (#8275), as in VB6. `Begin VB.Timer Timer1` straight before its `End` was a "Syntax error"
  for the whole form.

- **On Windows, Ctrl+Break stops a loop that never calls `DoEvents`** (#8263). HexIDE freezes while such a loop runs, and
  Ctrl+Break used to do nothing, so the only way out was to end HexIDE and lose any unsaved edits. Now it pauses inside the
  loop, as in VB6, and HexIDE answers again. The Break button still can't be clicked during such a loop, and on a Mac or
  Linux the loop still can't be stopped.

- **`Refresh` works on a Label, a TextBox and the other controls that draw themselves** (#8259). `Label1.Refresh` used to
  end the program, so a long calculation that shows its progress in a label couldn't run. On an Image, a Shape, a Line or
  a transparent Label it raises the form's or PictureBox's `Paint`, as in VB6. `CallByName` takes it too.
- **`Refresh` works on a FileListBox, a DirListBox and a DriveListBox too** (#8259). It lists what the disk has now, so a program can
  show a file it has just written. It used to end the program.

- **`True` stored in a `Byte` is 255, as in VB6** ([#8238](https://github.com/hexide-io/HexIDE/issues/8238)). `b = True`, `flags(i) = (x > 3)` and
  `CByte(True)` raised error 6, and a `Const` declared `As Byte = True` stopped its module from loading.
- **A number past the last date, stored in a `Date` or given to `CDate`, is error 13 when it comes from a `Variant`**
  ([#8238](https://github.com/hexide-io/HexIDE/issues/8238)). It was error 6 for a `Currency` or a `Long`, and always for `CDate`.

- **Code that unchecks or greys a CheckBox raises its Click** (#8237), as VB6 does for every change of its `Value`. Only checking an
  unchecked one did, so what a program does in `Check1_Click` was skipped after `Check1.Value = 0`.

- **Text with the currency symbol is a number** (#8231). `CCur("£12.50")`, arithmetic, a comparison or a store raised 13 for it,
  except into a Long, and `IsNumeric` said False. The symbol is the one in the computer's regional settings.
  Where those settings give money its own separators, as Swiss French ones do, either pair is read, and a space counts where the
  thousands separator is a no-break space. Text is read up to its first NUL, so a part-filled fixed-length String is a number too.

- **MouseDown, MouseUp and MouseMove on a DirListBox and a FileListBox give X and Y from inside the control's edge** (#8228), as VB6 does,
  and so does a flat ListBox. They were up to 45 twips too large.

- **`k.F!Command1.Caption` is the button's caption** (#8210), read or set. HexIDE skipped a `!` anywhere but after the first name, so it
  read and changed the form's own caption. `Form1.Controls!Label1.Tag` works too (#7617).

- **A Type's Variant field takes any value after it has held an array** (#8203). `rec.Data = 6` ended the program with "Can't assign to array".

- **An optional argument declared `As Object`, `As Form`, `As Control` or `As Collection`, or as a class or form of the project's, is
  Nothing when it's left out, as in VB6** (#8198). It was treated as missing, so `Set mParent = Parent` raised error 424, passing it on
  to another procedure ended the program, and `IsMissing` said True.

- **A procedure can change an element of an array inside a Variant** (#8197). After `Swap x(0), x(1)(1)`, one value was there twice.

- **A twinBASIC project's linked files are safe to have open in HexIDE** (#8157). twinBASIC BETA 1064 can keep a
  file outside the `.twinproj`, which then holds only its path. HexIDE showed that path as if it were the source,
  and saving an edit to it broke the link in twinBASIC. 0.11.0 has this fault. A linked file now opens empty and
  read-only, and says where it's kept. HexIDE doesn't open the file itself yet. Editing the project's other
  sources leaves every link as it was. Synchronizing the source folder leaves linked files out, and says so.

- **Going back to a twinBASIC source's tab no longer closes HexIDE** (#8151). Opening two sources from a
  `.twinproj` and clicking back to the first closed the IDE, and unsaved work with it. An Office module's tab
  and a project file's text did the same. 0.11.0 has this fault.

- **A click just above or below the text of a combo box puts the caret down again** in a running program. It opened the list, because the part you type in was only as high as its line of text. Only the button opens the list now, as in VB6 ([#8140](https://github.com/hexide-io/HexIDE/issues/8140)).

- **A ListBox scrolls by whole rows, as VB6's does** (#8139). The selected row could stop one row too low, partly hidden, with
  `TopIndex` one less than VB6's and no Scroll event. The mouse wheel now moves 3 rows a notch, or 3 columns. A list with
  `MultiSelect` answers its scroll bar, and raises Scroll.
- **Letters typed into a ListBox find what they find in VB6** (#8139). Pressing one letter again and again goes from item to
  item. In a sorted list, letters typed within two seconds of each other look for an item that starts with all of them. The
  item found is scrolled into view, and Click comes even when it's the item already selected.
- **A ListBox with `IntegralHeight` False can scroll to its last row** (#8139), and a click on a row cut in half shows the whole row.

- **A program run with `--headless` reads a picture's real size** (#8123). Every loaded picture was one pixel by one, so an `Image` shrank
  to nothing and `Picture.Width` was wrong. On a Linux machine without `libfontconfig1`, where no picture can be read, a program that
  loads one now says which library is missing.

- **`Len(Text1)` is the length of the text, not 40** (#8112). A control given to a function, a condition, a `Select Case`, a loop, a subscript or a
  typed parameter now stands for its default property, as in VB6: a TextBox's `Text`, a CheckBox's `Value`, a Label's `Caption` and so on.
  Most of these worked on the control's internal type name instead, and said nothing, so `If Len(Text1) = 0 Then` was never true.
- **An object variable that holds `Nothing` is error 91 where a value is wanted** (#8112), and a form is 450. `Len` of `Nothing` was 0, `Trim`
  of it an empty string, and two object variables that were both `Nothing` were equal under `=`.

- **`Set box = Nothing` in a procedure given `Text1` no longer takes `Text1` off the form** (#8106). Nor does setting `box` to another
  control, or anything else a procedure does to its own parameter. `Me` stays as it is too.
- **An object put in a parameter goes when the call ends** (#8106), as in VB6, whatever the caller gave. When that was a control or a number, its
  `Class_Terminate` never ran.
- **`P (c)` gives P the value of c's default member** (#8106), and raises 438 when its class has none, as in VB6. HexIDE gave it `c`. What
  a Variant holds is still given as it is, as in `For Each v In shapes: Draw (v)`.
- **A procedure whose parameter is declared as an interface can be given a function's result** (#8106). The program stopped at the first member it used.
- **`ReDim` lets go of what the variable held** (#8106): an object in a Variant, or the objects in an array. Their `Class_Terminate` never ran.

- **A sorted ListView orders newly added items before a program reads one by index or key** (#8101).
  A program can change `SortOrder` or `SortKey` while `Sorted` is True. The change sorts the list
  immediately once it has painted since the last add.

- **HScrollBar and VScrollBar raise `Scroll` as their thumbs move** (#8082). Programs can read the new
  `Value` during the drag, and `Change` runs once on release if the value differs from the start.

- **A number, date or True can go in an MSFlexGrid's cell** ([#8079](https://github.com/hexide-io/HexIDE/issues/8079)).
  `Grid1.TextMatrix(1, 1) = 5` ended the program, since only text got through. A cell now holds any value as `CStr` writes
  it, as in VB6, and a row or column can be given as `"1"` or `1.5`.

- **A program can set and call another form's controls with `!`** (#8075). `f!Command1.Caption = "x"` raised 424.

- **ListView columns accept widths such as 1500 twips.** `ColumnHeaders.Add` and `Width` assignment use the
  measured VB6 rounding, and `Left` sums the resulting widths. [#8071](https://github.com/hexide-io/HexIDE/issues/8071)
- **`For Each` walks ListView items, column headers and subitems, and TreeView nodes in Index order.** Adding or
  removing an item in the loop raises error 35606 at `Next`, as in VB6, and `Clear` ends the loop. [#8071](https://github.com/hexide-io/HexIDE/issues/8071)

- **A flat TextBox's `MouseDown`, `MouseUp` and `MouseMove` give the right X and Y** (#8067). Both were 30 twips too small.

- **A startup form that hides itself in its Load stays hidden** (#8066), as in VB6: `Me.Hide` or `Visible = False` there, or in
  Initialize. Such a program starts in the background, or behind its splash form. The form came up anyway before.
- **A Timer ticks on a form that's loaded but not shown** (#8066). It waited for the form's first `Show`.
- **`Me.Show` in a form's own Load no longer runs its Activate and GotFocus there** (#8066). They come once Load has ended, or at a
  `DoEvents`, as in VB6.
- **A Timer stops with its form** (#8066): after `Unload` and a new `Load`, `Controls.Remove`, or `End`. It could tick on.

- **Escape and Enter work in a running form's open menu when the form has a Cancel or a default button** (#8065). Escape pressed Cancel, which on
  most dialogs closes the form, and Enter pressed OK. The menu stayed open. After a menu was opened by mouse, a second Escape
  pressed Cancel too.

- **Fixed stray underscores in the Font and Size labels in Options → Editor → Formatting** (#8060). In English, Alt+F and Alt+S now focus the corresponding fields.

- **Tab passes a ListBox or an editable ComboBox whose `TabStop` is False** (#8058), whether that was saved in the form or set
  in code. Tab went to the items or the edit box all the same.
- **Tab and Shift+Tab leave a combo you can type in, and a ListBox, with one press** (#8026). Tab stayed in a Simple Combo that
  showed its items, and Shift+Tab stayed in either kind of editable combo. Shift+Tab into a
  list with nothing selected works with the arrow keys too.

- **In Debug builds' automation server, `press_key` and `type_text`'s keyboard mode type no text for a key the window handled**
  (#8048), as a person's key press doesn't. A menu that took a letter also had it typed into the text box behind it.

- **`GoTo` reaches a label inside a loop from the same loop** (#8047). `If skip Then GoTo NextOne`, with `NextOne:` on a statement further down
  the loop, stopped the program with "Label not defined". It works now in every kind of loop, and in an `If`, a `Case` or a `With`, and so
  does a jump out of an inner loop to a label in the one round it.
- **`Resume NextOne` goes back into the loop that raised the error** (#8047), and carries on from the label.
- **A jump into a block from outside it says so** (#8047). HexIDE doesn't support that yet (#8062), and it said "Label not defined" about a label you could see.

- **A procedure given a Type's array, such as `Sort rec.Items`, now changes that array** (#8045). It worked on a
  copy, so what it stored, or a `ReDim` or `Erase` it did, was lost with no error.

- **A letter pressed in a running form's open menu chooses the menu's item** (#8037). With the menu opened by mouse, it could click a button on
  the form that had the same letter.
- **Opening a menu no longer raises `LostFocus` and `GotFocus`** (#8037). In VB6 a menu never takes the focus.

- **Running programs can read and set `ToolTipText` on ProgressBar, Slider, ListView, TreeView, TabStrip, Toolbar and placed
  UserControls** (#8034). ListView, TreeView and placed UserControls now show quoted tips saved in the form. A Slider
  keeps the program's hover tip separate from its drag tip, and Toolbar buttons still show their own tips.

- **Tab into a text box no longer selects its text** (#8025). The next letter typed used to replace everything in the box. It now goes in at the
  caret, as in VB6.
- **A text box keeps its selection when the focus leaves** (#8027), so a Copy button that reads `Text1.SelText` gets the text. The selection
  isn't drawn meanwhile unless `HideSelection` is False.
- **Clicking a Toolbar's button leaves the focus where it was** (#8030), so `ActiveControl` in `ButtonClick` is the box being worked in. A click on an UpDown does too.
- **A first click into a combo box's edit box selects all its text** (#8032), as Tab already did.

- **A module's own Private Types and Enums are used everywhere in it** (#8021, #7981). A Type's field, a Function's result and
  `MyEnum.Member` took another module's declaration of the same name, whichever was loaded last, with its wrong types and values.
- **A Type's field or a Function's result can name another module's Type, or a library's Enum** (#8021), as in
  `As Module2.Point` and `As VbMsgBoxResult`.

- **`Randomize` with a String uses the number in it** (#8020), as in VB6. `Randomize Text1.Text` gave the same sequence
  whatever was typed.

- **A control you cut and paste keeps its name, so its code still runs** ([#8013](https://github.com/hexide-io/HexIDE/issues/8013)).
  `cmdOK` came back as `Command1`, which left `cmdOK_Click` with nothing to run it, and a Frame's buttons could come back with
  each other's names. A control pasted into another form keeps its name there too, unless it's taken. An element of a control
  array keeps its Index, or takes the lowest free one.

- **A project whose file doesn't say where to start runs from its `Sub Main`, as it does in VB6**
  ([#8012](https://github.com/hexide-io/HexIDE/issues/8012)). That's a project with a module, no form and no `Startup=` line,
  or one whose `Startup=` names a form it no longer has. HexIDE refused to run either. A save leaves the line as it was.

- **Undoing a control drawn or pasted in a Frame, a PictureBox or an SSTab takes it out of the saved form too**
  ([#8009](https://github.com/hexide-io/HexIDE/issues/8009)). It left the canvas but was still saved, and drawing another gave
  the form two controls of one name.

- **`FileCopy` gives the copy the source file's date** (#8005), over a file that's there already and from a read-only source too. It
  gave the time of the copying.
- **`Kill`, `MkDir`, `RmDir`, `ChDir`, `ChDrive`, `SetAttr`, `FileCopy`, `Name` and `FileDateTime` raise 94 for a Null path** (#8005), and
  `Kill` 13 for an Empty one, as in VB6. With a folder's path that ends in a backslash, `FileCopy` raises 76, `FileLen` and
  `FileDateTime` raise 53, and `Name` can give a folder its new name.

- **`Format` follows VB6 on masks with text in them** (#8001). `Format(5551234567#, "(000) 000-0000")` is
  `(555) 123-4567`, `Format(5, "0 metres")` is `5 metres` and `Format(Now, "hh:nn:00")` is the time. They printed
  `(5551234567`, `5 me+0` and `hh:nn:46379`.
- **`Format` of Null or Empty is an empty string** (#8001), and text that isn't a number comes back as it is:
  `Format("n/a", "Currency")` is `n/a`. Both raised error 13.
- **`Format` handles empty sections, and numbers that round to zero, as VB6 does** (#8001). `Format(-5, "$#,##0;;zero")` is
  `-$5`, where it printed nothing, and `Format(-0.001, "0.00")` is `0.00`, not `-0.00`.
- **`Format`, `FormatNumber`, `FormatCurrency` and `FormatPercent` write numbers of any size** (#8001). A large one could
  stop the program, and a scientific mask was ignored past about 7.9E+28.

- **`Array` starts at 1 in a module with `Option Base 1`** (#7999), as in VB6. It started at 0, so `a(1)` was the second
  element. `VBA.Array`, `Split` and `Filter` still start at 0, as VB6's do.

- **Parameters and results declared as in-box enums or OLE Automation scalar types now use the
  declared type** (#7994). An omitted optional argument gets that type's default. Return assignments
  and ByVal arguments convert to it. Variables typed by `DefObj` now read object members late-bound,
  including variables created on first use.

- **An Error value given where a library function takes a number is error 13** (#7992), as in VB6. `UBound(b, CVErr(1))`
  gave the array's bound, and `RGB`, `QBColor`, `Partition`, `StrComp`, `InStr`, `Filter`, `Error`, `FormatNumber` and
  `FormatDateTime` used the Error value's number too.

- **A colon at the end of a block's last line no longer makes a program slow to start** (#7988). One `x = 1:` before
  an `End Sub`, `End If`, `Next` or the like made HexIDE read the whole module twice. A module of 3,600 lines took
  7 seconds to load, and now takes under one.

- **Date literals are read as VB6 reads them** (#7986). `#2 Jan#` was 1 January 2002, and is 2 January of this year. `#10.30#` was a
  day in October, and is 10:30. `#10:30 P#` and `#2 Sept 2003#` were refused, and work. A weekday, as in `#Tue, Jan 2, 2001#`, was
  accepted, and is a syntax error as in VB6.

- **A plain decimal String stored in a Currency keeps all four decimal places** (#7985). It rounds ties to even like `CCur`
  and accepts both ends of the Currency range. A hexadecimal or octal String stored in an Integer uses
  the Integer width, so `"&HFFFF"` and `"&O177777"` store -1.

- **A program can read a file into an array or a Type** (#7977). `Line Input #1, lines(i)` and `Input #1, rec.Name` stopped it before.

- **`\` and `Mod` raise error 6 for a value too big for a Long** (#7972). `9000000000 Mod 7` gave 5 and `1E30 Mod 3`
  gave 1, where VB6 raises Overflow. The smallest Long or Integer `Mod -1` is 6 too, unless it's in a Variant, and the
  smallest Integer in a Variant `\ -1` is now a Long 32768.
- **A minus sign before a Decimal keeps it a Decimal, with every digit** (#7972). `-CDec("79228162514264337593543950335")`
  became a Double and lost its last 14 digits.

- **In `Kill` and `Dir`, `?` no longer matches a dot** (#7971). `Kill "???.txt"` deleted `a.b.txt`, and `Kill "????????"` deleted
  `log1.txt`, which VB6 keeps. On Linux, `Kill "readme"` no longer deletes `README` as well when both are there.

- **A menu item's `Enabled` is its own, whatever the menu above it is** ([#7970](https://github.com/hexide-io/HexIDE/issues/7970)). It read False under a disabled menu,
  and a menu's or a Timer's read False on a disabled form. Setting `Checked` to False on a menu with sub-items no longer raises
  an error, and setting it to True on a menu on the bar does, as in VB6.

- **A call that comes after a colon is no longer skipped** (#7969). In `Case vbKeyF1: ShowHelp: KeyCode = 0`,
  HexIDE took `ShowHelp:` for a line label and never called it, with no message. The same went for the first call
  after `Else:`, `Do:`, `While …:`, `With …:` or `For …:`, and for one that ended its line with a colon. It's now a
  label only at the start of a line, as in VB6.
- **`Else:` on a single line is no longer read as part of the statement before it** (#7969). `If x Then Bar Else: Foo`
  gave `Else` to `Bar` as an argument, ran `Foo` when x was True, and ran nothing when it was False. `Else` is no longer
  taken for a value or an argument anywhere, as in VB6.

- **A negative `Width` or `Height` is error 380** ([#7967](https://github.com/hexide-io/HexIDE/issues/7967)). A TextBox, PictureBox,
  Frame, ListBox and most other controls took it as their smallest size and said nothing. Now the size stays as it was and
  the program sees "Invalid property value", as in VB6. A CommandButton, a Label and a form already did this.
- **`Form_Resize` runs once when a program makes a form smaller than Windows allows**
  ([#7967](https://github.com/hexide-io/HexIDE/issues/7967)). It ran twice, first with a `ScaleWidth` of 0. The form now takes its
  smallest size first, as in VB6.

- **`Kill` with a folder and no file name no longer deletes the folder's files** (#7956). `Kill App.Path & "\" & sName` with an
  empty `sName` deleted every normal file in the program's folder, with no error. Under F5 that's the project's folder. It now
  raises 53, "File not found", as VB6 does, and touches nothing.

- **`Load Text1(1)` puts the new control last in the tab order** ([#7954](https://github.com/hexide-io/HexIDE/issues/7954)). It took the first element's `TabIndex`, so the
  Tab key visited the controls in the wrong order. A loaded TextBox also keeps the first one's `MaxLength` and `Locked`.

- **A click raises `MouseDown` before `LostFocus` and `GotFocus`** (#7948), as in VB6. They came the other way round. `ActiveControl` is
  already the new control in the old one's `LostFocus`.
- **A `GotFocus` handler that selects a text box's whole text keeps it selected through a click** (#7948). The click used to clear it.

- **A control's `Validate` event runs** (#7947). It's raised before a person leaves the control by a click, Tab, an arrow or an
  access key. Setting `Cancel` keeps the focus there, and what they clicked does nothing: a button, a Toolbar's button, a tab or a list.
  `CausesValidation` works in the form file, and in code on the standard controls, so a Cancel button with it off skips the check.
  `ValidateControls` works too, and raises error 380 when a check cancels. Closing a form never asks.
- **Alt and a button's letter moves the focus to the button** (#7947), and to a CheckBox or an OptionButton the same way.
- **Tab no longer goes into a running form's menu bar** (#7947).

- **`Select Case` uses the right types for `Collection.Count`, expression results and numeric Variants** (#7946).
  It could take the wrong branch for division against text, `Chr` concatenation, or Currency and Single values
  compared with Double. Multiplying `Collection.Count` or a typed comparison result now raises Overflow where VB6 does.

- **Saving a form no longer moves an OLE container ahead of its Labels** ([#7943](https://github.com/hexide-io/HexIDE/issues/7943)).
  VB6 keeps an OLE container with the Labels, Images, Shapes and Lines, under every control that has a window. HexIDE
  counted it as having one, so a save put it first in the file, and the designer and a running form drew it on top.

- **Typing £, € or an accented character raises KeyPress in a running program** (#7939), with the code VB6 gives it. A handler
  can refuse the character with 0 or change it. Before, such a character went in without KeyPress. Not on a machine with a
  double-byte code page, such as Japanese, where it's as it was.
- **A TextBox inside a UserControl does what its KeyPress says** (#7939). A character set to 0 or changed there was typed as it
  came. The form's `KeyPreview` now also sees a control of the form's placed in a UserControl.

- **Opening and saving an SSTab form preserves its saved tab pictures and `.frx` offsets** (#7937).
  The designer adds an empty picture for a tab only once you show another tab, or draw the SSTab.

- **A form with a great many toolbars or deeply nested property blocks no longer takes minutes to open, nor a `.vbp` with a
  long `ExeName32` line to make** ([#7932](https://github.com/hexide-io/HexIDE/issues/7932),
  [#7933](https://github.com/hexide-io/HexIDE/issues/7933), [#7934](https://github.com/hexide-io/HexIDE/issues/7934)).
  An ordinary project was never slow, and each is read as it was.

- **`ComboBox.Clear` also empties the displayed text** (#7931). It clears the list and selection without raising `Change` or `Click`, as measured in VB6.

- **`Picture1.Picture = LoadPicture(...)`, without `Set`, loads the picture** (#7928). It stopped the program. An Image's works through
  its form and through a variable too, and so does `DragIcon` for both.

- **Functions and property getters declared as an Enum return a `Long`** (#7927).
  Assignments to the return name use `Long` conversion, so `2.6` becomes `3` and the procedure
  can catch a conversion error in its own error handler.

- **A project's own function or property getter wins when a library constant has the same name** (#7925).
  A bare `vbRed` calls an in-scope `Function vbRed()` and a class can read its own `Property Get Color`
  by its bare name.

- **A procedure can change a variable you pass it with its module's name** (#7920). `Bump Module2.G` passed a copy, so whatever
  `Bump` did to its ByRef parameter was lost with no error, where `Bump G` worked. The same goes for a String, an array or its
  element, an object variable, a Type and a Type's field.
- **A Type's field passed ByRef stays that field when the whole record is replaced** (#7920). With `Fix R.X`, where `Fix` does
  `R = Other`, the parameter went on naming the old record, and what was stored through it was lost.
- **`Bump R.X&` changes the field** (#7920), as `Bump R.X` does. The type character made it a copy.
- **`Get #1, , o` and `Put #1, , o` are VB6's compile error for a variable declared `As Object`** (#7920), as they were for one
  declared as a class. `Get` could leave a number in an object variable.
- **`Module1.G` no longer reads another module's `G`** (#7920) when Module1 has none, and `Project1.G` no longer reads the
  procedure's own `G` when two modules export one. Both are VB6's compile error.

- **Very large Currency literals report "Syntax error"** (#7914). The interpreter now gives the same
  diagnostic for `1E+30@` as it does for smaller values outside Currency's range.

- **`ReDim` and `Erase` of a variable that isn't an array are refused, as in VB6** (#7913). `ReDim n(3)` with
  `Dim n As Long` ran and set `n` to 0. It's now "Expected array", and nothing is changed. Through an untyped
  parameter it's error 13, and the caller's variable keeps its value. `Erase` of a Variant that holds no array is
  error 13 too, which a program can trap.

- **Comparing a Date with a number no longer stops the program** (#7912). `If d = 0 Then`, the usual test for a Date that was
  never set, raised error 13, and so did a Date beside a Boolean or Empty. A Date now compares by its serial, as in VB6. `Null < 5`
  and the other ordering comparisons with Null give Null, as `=` already did, where they raised 13 too. A Date's negative and its
  `Abs` stay a Date, and a Date read as a Currency or a Decimal keeps its value, where `CCur(d)` and `c = d` gave 0.

- **Moving an undersized control at run time applies its measured minimum size** ([#7911](https://github.com/hexide-io/HexIDE/issues/7911)).
  This covers TextBox, CommandButton, CheckBox, HScrollBar and the default ComboBox, even when assigning
  Left or Top to its current value. A TextBox saved at 81 twips wide on a Pixel form reads 5.4 pixels
  on load and 10 pixels after it moves.

- **Using a member a class doesn't have, through an `Object` or a Variant, raises VB6's error 438** (#7910). Reading one was a
  compile error that ended the program, even under `On Error Resume Next`. Setting or calling one raised 461.
- **A class's Private variables and Friend properties can't be reached through an `Object` or a Variant** (#7910). They raise 438 too,
  and used to be read and set in silence.
- **Storing to a class's property that has no `Let` uses what its `Get` returns** (#7910), as VB6 does: the returned object's default
  member takes the value. A Function works the same way. It raised 461 and stored nothing.
- **`Call .Method` inside a `With` finds the object** (#7910). It raised 91.
- **`c.Name` no longer reaches another module's variable called `Name`** (#7910) when the class has none. It's VB6's compile error, as
  setting or calling a member that isn't there now is.

- **A Label's and a Frame's access key works on a running form** (#7908). Alt+N on `&Name:` moves the focus to the next control the
  Tab key would stop at, as in VB6, and clicks it if that's a CommandButton or a CheckBox. It did nothing before.
- **A control answers to every letter its caption marks** (#7908): Alt+O and Alt+W on `&One &Wide`, and Alt+K on `Hex_&Kit`. A letter
  that two controls share goes from one to the next and clicks neither, as in VB6.
- **A CommandButton's or CheckBox's own access key gives it the focus after its Click** (#7908), as in VB6.

- **"Not modified" no longer counts as a revocation check that worked when HexIDE had asked for the whole list** (#7905). A
  broken proxy can answer that way. Options now says the check failed, and the list in use stays.

- **An add-in that couldn't be checked at start is listed in Options with the reason** (#7904). It used to go missing, with only
  a line in the log. One locked file could do that to every add-in from another publisher until HexIDE was restarted. Now it
  affects only the add-ins checked while the file is locked.

- **An add-in's mistake no longer ends HexIDE** (#7890). An exception in an add-in's menu item, command or event handler
  closed HexIDE, with any unsaved work. Now HexIDE catches it and carries on, and the add-in's page in Options says what
  failed. The same goes for an add-in's project templates, and for its tool windows when HexIDE asks them for their width.

- **A `For` loop can count in an array's element or a field of one** (#7884): `For k(1) = 1 To 3` and `For a(1).N = 1 To 3`, closed by
  `Next`, `Next k(1)` or a list such as `Next k(1), i`. The form or module with such a loop didn't load, and the editor marked it
  as an error. Each `Next` steps the element its index names at the time, as in VB6.

- **Ordinary AutoRedraw forms keep drawing beyond the client area** (#7862). `Point` reads the kept pixels, and resizing
  reveals them. PictureBoxes keep their largest client area and discard drawing beyond it. Assigning
  `BackColor` wipes the drawing, as VB6 does: on a PictureBox always, and on a form when the colour changes.
- **A PictureBox's `Picture` stays when `Cls` clears the drawing over it** (#7862). The background colour used to
  cover it.

- **`Set Form1.Picture1.Picture = LoadPicture(...)` sets the picture** (#7858). `Set` of a control's `Picture`, `Font` or
  `DragIcon` through its form, `Me` or `Form1.Controls(...)` raised error 91 and changed nothing. Only the control's own name
  worked.
- **`LoadPicture("")` clears a picture** (#7942), and so do `LoadPicture(vbNullString)` and `LoadPicture` of an empty Variant. They
  stopped the program.

- **The Properties window keeps its selected property** (#7855). It stays selected when another control is
  selected, and while the list is filtered. The first click in the window, coming from the designer, is no longer lost.

- **A language server's command is announced once, not again on later starts**
  ([#7851](https://github.com/hexide-io/HexIDE/issues/7851)). HexIDE remembers the commands it has announced
  in `lsp-servers-seen.json`, but the startup load, the Language Servers window and the add-ins' servers each wrote back only
  what they knew, so whichever saved last dropped the others' records.

- **The Properties window shows which property is selected** (#7844). The selected property's name is drawn in
  the highlight colours, as VB6 does. A read-only value stays grey.

- **`Select Case` compares the result of `Round`, `RTrim`, `StrConv`, `MidB`, `DateDiff` and five more functions as VB6
  does** (#7843). `Select Case RTrim("10")` with `Case Is > 9` took the Else.
- **`Load Form2.Cmd(1)` and `Unload Form2.Cmd(1)` use Form2's control array** (#7852). In a form with a `Cmd` array of its
  own, they loaded into that form or unloaded from it. In a standard module they stopped the program.
- **An Open or Save dialog moves the program's current folder to the file's, as VB6's does** (#7870). `Open
  CommonDialog1.FileTitle For Output` wrote the file in the project's folder, whatever folder was picked.
- **`Next` adds the step to what the loop's body left in the counter, whatever the counter's type** (#7845). A Double, Single,
  Currency or Date counter ignored a change the body made, so the loop ran the wrong number of times.
- **`WeekdayName` starts the week where the regional setting does, as VB6 does** (#7846). `WeekdayName(1)` was Sunday
  everywhere. `vbUseSystemDayOfWeek` is no longer read as Sunday either. `TimeSerial` and `DateSerial` raise Overflow for a
  part past an Integer.
- **`DatePart("ww")` and `Format(…, "ww")` use `FirstDayOfWeek` and `FirstWeekOfYear`** (#7877). They counted from Sunday
  and 1 January whatever the program asked for, so an ISO week number was wrong on Sundays, and in some years on every day.
- **`Space`, `String` and `Mid` raise error 5 for a negative count or length** (#7874). They gave an empty String. So does
  the `Mid` statement for a negative length, and `Abs` of the smallest Integer or Long raises Overflow.

- **A program can move and resize an MDI child form** ([#7839](https://github.com/hexide-io/HexIDE/issues/7839)). `Left`, `Top`, `Width`, `Height` and `Move` work from the MDI form's corner, and a new size raises Resize during the statement, on a hidden child too.
- **An MDI child with a fixed border, or none, opens at the size it was saved with,** and with its own frame ([#8146](https://github.com/hexide-io/HexIDE/issues/8146)). It was given a sizable form's.

- **`Shell` with a command that starts with a Tab raises 5, as VB6 does** (#7829). It used to skip the Tab and run the
  program. A command now ends at a NUL. A form given as the command raises 450, and an empty name in quotes, a program that needs
  elevation and a command line past Windows' limit raise 5, where each stopped the program as not implemented.

- **Storing an Error value, such as `CVErr(5)`, where it doesn't fit is error 13, which `On Error` can handle**
  ([#7827](https://github.com/hexide-io/HexIDE/issues/7827)). It stopped the program for a typed variable, array element, field,
  parameter or function result, for a control's or a form's property, and for `CVDate`. As in VB6, what was there before is kept.
- **A control's `Move` moves nothing when one of its arguments is wrong** ([#7827](https://github.com/hexide-io/HexIDE/issues/7827)).
  `Text1.Move 200, "abc"` moved the control to 200 before it raised error 13. `Null` for `Top`,
  `Width` or `Height` is now error 13 there, instead of 94.

- **An add-in you turn off stops hearing about your projects, files and runs at once** (#7803), as does one whose consent you
  withdraw. It used to go on hearing until HexIDE restarted.

- **An add-in's project opens when no VB6 support is loaded** ([#7798](https://github.com/hexide-io/HexIDE/issues/7798)). Its modules
  open as plain text, and can be edited, saved, reloaded and recovered.

- **An add-in's project keeps each file's own text** ([#7797](https://github.com/hexide-io/HexIDE/issues/7797)). HexIDE read every
  module an add-in listed as a VB6 file, so saving one in another language wrote a VB6 line into it, and an accented letter typed
  into a UTF-8 file was saved in the Windows code page. A module is now a VB6 file only where its text begins as one does, or its
  add-in says so. Any other is plain text: UTF-8 where it's valid UTF-8, and otherwise saved as it was read. A UTF-16 file opens
  read-only, with a reason.

- **A form whose `ScaleMode` VB6 refuses, such as `99`, now says so as it opens, and a save asks for a new file**
  ([#7791](https://github.com/hexide-io/HexIDE/issues/7791)). VB6 logs an error too, and won't build it. HexIDE opened it without
  a word and saved over the original.

- **A control in a UserControl no longer draws past the UserControl's edge** (#7790), whether it was saved there or
  moved there with `Set .Container`. It was drawn over whatever was beside it. VB6 clips it at the edge.

- **Escape closes the IDE's own message boxes** (#7776). It answers as the close box does: Cancel where there is one, or OK
  on a box with nothing else. A Yes/No box still waits for an answer. Before, only a program's own boxes did this.

- **A control in a Frame loads a fractional position or size as whole twips**, as VB6 does
  ([#7771](https://github.com/hexide-io/HexIDE/issues/7771)).
- **A ListBox in a Frame or a PictureBox fits whole rows when it loads, and so does one saved 2 to 7 pixels high**
  ([#7772](https://github.com/hexide-io/HexIDE/issues/7772)). VB6 fits both. HexIDE kept the file's height.
- **A form whose file gives its ScaleMode twice, or one VB6 doesn't have, loads its controls' fractional positions as VB6's
  IDE does** ([#7773](https://github.com/hexide-io/HexIDE/issues/7773)).

- **Saving a form measured in characters, inches, millimetres or centimetres no longer changes its ScaleHeight and ScaleWidth
  when nobody resized it** ([#7769](https://github.com/hexide-io/HexIDE/issues/7769)). After a resize they are written with
  three decimals, as VB6 writes them.

- **Options → Add-Ins no longer calls a refused add-in's publisher "Unsigned (developer build)"** (#7757). It now says "Not
  verified", since such an add-in can be signed, only not under a root HexIDE trusts.
- **The consent prompt's warning is true of every unverified add-in** (#7787). It said an add-in was not signed even when
  the line above named the root it was signed under. It now says HexIDE can't verify who made the add-in.

- **Queued focus events from an unloaded form no longer reach it after a reload** (#7748). Both
  ordinary forms and MDI children discard the old window's posted LostFocus and Deactivate, so
  those handlers can no longer change a freshly loaded form's caption. The reloaded form's own events run.

- **Restoring unsaved work in a project that was moved after a crash warns when its files have changed on disk since**
  ([#7739](https://github.com/hexide-io/HexIDE/issues/7739)). HexIDE looked for them in the old folder, so it never warned.
  It also warns about a form's binary file when the add-in that reads the project was off as the backup was taken.

- **Automation is told when a Make waits on the question about code from outside this computer** (#7715).
  `invoke_menu_item` used to give no reply until the caller gave up. It now says a security prompt is open and names the
  files, as `run_project` does. It does the same for the question about a program folder on another computer. A Make
  refused because another such question was already open no longer says that the developer declined it.

- **A checkbox or two-column ListBox, or one in another supported font, fits whole rows when its saved Height is fractional**,
  as VB6 does ([#7707](https://github.com/hexide-io/HexIDE/issues/7707)). So does one on a form whose scale isn't twips. Only
  a plain list in the default font on a twips form did.
- **A fractional position or size on a form or PictureBox measured in points, characters, inches, millimetres or centimetres
  loads as whole twips**, dropping the fraction as VB6 does ([#7707](https://github.com/hexide-io/HexIDE/issues/7707)).

- **F5's runner notices fit at 800 DIPs, including beside the automation indicator** (#7706). The status bar
  shows the unavailable profile runner first, then names the default launch and points to Run > F5 Runs.
  Each notice gets 10 seconds. A newer status message, a different startup project, a stored F5 choice
  or the launch's withdrawal can cancel the pending default notice.

- **`run_project` lists a project's runners once when F5 would ask which to use** (#7705). For a project no run engine
  runs, the refusal listed them twice, in two different orders, and said twice to pass one as `runner`.

- **F5 can start an add-in's project when the IDE's run engine declines it** (#7702). The usual default is the
  owning add-in's first debug launch that claims the project, and Run > F5 Runs checks that launch.

- **UserControls read the measured Ambient values in an MDIForm's Toolbar and inside a ControlContainer on a form** (#7699).
  Toolbar-hosted UserControls also read UIDead. A direct read of Ambient.Palette.hPal raises the VB6 automation
  error, and VarType and IsNumeric read the zero handle of a Picture made with an empty LoadPicture().

- **`Date` and `Time` assignments read control defaults and report VB6's errors** (#7696).
  A whole user-defined Type raises a compile error. A default member that needs an argument
  raises error 449 before it runs. A callable default Sub runs once, then the assignment
  raises error 13.

- **Animation, Toolbar and MonthView now read `Enabled` as False under a disabled container** (#7691).
  A MonthView also honours Boolean `Enabled` assignments. Once its containers are enabled, the control
  reads back its own setting.

- **`run_project` reports an add-in launch that ends during startup as ended** (#7683).
  When the adapter refuses to launch, the reply includes its error message.

- **Cancel at the reset prompt restores the code when a completion snippet was being filled in** (#7678). The snippet's
  linked fields used to rewrite what had just been restored. In either pane of a split code window, Cancel now ends the
  snippet first. After OK, the snippet can still be filled in.

- **A form's own variable or property that holds a control reads late-bound through `As Form`** (#7677), as the
  form's named controls do. With `Public AliasLabel As Label` in `Form1` and `Dim fm As Form`, `fm.AliasLabel.Tag`
  is a Variant. Through `As Form1` it stays early-bound.
- **`Form1.Controls!Label1.Tag` reads the control's `Tag`** (#7617, #7677) instead of raising error 438.

- **A saved form can recover its default size from an undersized client dimension** (#7675). A sizable, titled
  twips form with no menu or outer geometry uses the whole default client rectangle for `ClientWidth` of 1 twip
  or less or `ClientHeight` of 0 twips or less. A negative client dimension outside that case reports a load error
  that names the form, property and saved value.

- **Crash recovery warns when a designer's companion file changed on disk** (#7668). The warning names
  the form, UserControl, or property page even when its designer text stayed the same.

- **No completion list or snippet choice list is left open over the code after VB6's reset prompt** (#7654). Typing
  while a program runs closes them when the prompt opens, in either half of a split code window, and a completion that
  was still being fetched is dropped.

- **Running programs use Windows decimal and grouping separators on Windows** (#7648). Under ar-SA,
  `CStr(1.5)` writes `1.5` and `CDbl("1.5")` reads it back as 1.5, matching VB6.

- **A form whose saved `StartUpPosition` isn't a whole number, such as `99.0`, refuses to run** (#7645).
  It was reported at load, and then ran as if the line were missing. VB6 doesn't load such a form.

- **Form files read and save numeric properties across locales** ([#7644](https://github.com/hexide-io/HexIDE/issues/7644)).
  Loading keeps saved integers such as `MultiLine = -1` typed. Only a Font block's `Size` and a Line's
  `X1`, `X2`, `Y1` and `Y2` accept the program locale's decimal separator as well as a period.
  An unreadable font size or an undefined startup position produces a load diagnostic and keeps its source text.
  Saves write modelled numbers with a period and an ASCII minus sign, and write font sizes in fixed-point form.

- **Windowless UserControl array elements keep `Extender.ZOrder 0` from their creation Resize** (#7641).
  The element starts at the back of its plane and can move to the front of that plane during `Load`.

- **Toolchains with the same caption now have distinct menu entries** (#7638). Make With, Make Uses, Start Once With and
  F5 Runs add each one's id, or its add-in's name when they come from different add-ins. Automation reaches each by the
  header it shows, slashes included.

- **`TypeName` and `VarType` of an array of controls or forms are `Object()` and 8201, as in VB6** (#7633).
  They were `Variant()` and 8204.

- **A `Type` can hold a control or one of the project's forms in a field of that class** (#7624, #3924). Fields such as
  `lb As Label` or `f As Form1` used to stop the program as not implemented. They now take `Set` and read
  early-bound, however the object arrived. An object of another class raises error 13, and only `OLE` fields still refuse.
- **`Set` works into a `Type`'s array field declared with `VB.`** (#7624), such as `c(0) As VB.Control` or
  `l(0) As VB.Label`. It used to raise error 13.
- **`CallByName` with call type 3 returns a Variant, as it does with `VbGet`** (#7624, #7677). This covers a
  ComboBox's `List` and a class's public field, and a Label's `Tag` can now be read with 3 as well.

- **Forms saved with an out-of-range `StartUpPosition` now report which form and value stopped the run** (#7622).
  Retrying F5 leaves no stray window. Desktop and single-view forms also close if window setup fails after allocation.

- **`run_project` respects F5's make-and-start choice** (#7614). When the chosen toolchain is installed, the
  tool leaves the project idle and points to its Start Once With menu item and the available debug runners.
  When the toolchain is unavailable, the tool reports the choice by name and falls back to the IDE's engine
  where available.

- **The Debug-build automation server shows configured language servers before they connect** (#7608).
  `get_lsp_capture_state` lists each server's state and any last-step detail, and `list_lsp_messages` explains
  when a server is configured but has no connection. The automation server is absent from release builds.

- **Carried UpDown and DTPicker controls read supported layout property names in any case** (#7596).
  A form with `left` or `top` applies the saved position when it runs. UpDown also applies `visible`
  and `orientation` in any case.

- **A carried control saved in a Toolbar's control that can't hold it refuses instead of running on the form**
  (#7594). An UpDown inside a CommandButton on a Toolbar, for example, is now named with its saved container
  before anything is placed, as it already was outside a Toolbar. VB6's designer doesn't write such a file.

- **ImageList and FlatScrollBar accept more property assignments from running programs** (#7588).
  ImageList accepts a form's Icon in ListImages.Add and treats keys as case-sensitive. FlatScrollBar
  accepts a form's Icon as MouseIcon and raises trappable error 450 when a late-bound Refresh call
  supplies an argument. The remaining conversion and control-member refusals are tracked in #7700.

- **Running VB6 programs can change a form's or intrinsic control's font through its Font object** (part of #7585).
  Assignments to Size, Bold, Italic, Underline, Strikethrough, Weight and Charset support the measured values.
  Changes reach every control sharing that Font. Assigning Nothing with Set to a form's Font raises error 380.
- **`Font.Size = 9` and `Font.Size = 12` give a size the font has, as `FontSize` does** (part of #7585). In MS Sans Serif, 9
  now reads 8.25. It read 9, a size VB6 never gives that font.

- **A parameterless project `Left` declared `As String` no longer blocks a call to the library's `Left` or `Left$` with two positional arguments** (#7582). A bare `Left` still calls the project's function, and one with no `As` clause raises error 13 given arguments, as in VB6.
- **In-box constants retain their fixed types** (#7582). `Select Case` now compares `FormatDateTime` results as text when a typed date is formatted with `vbShortDate` or `vbLongDate`, just as it does with a literal format.

- **A running UserControl reads Ambient colours and Font from its host** (#7581).
  A UserControl drawn in another UserControl's `.ctl` reads its host's values. On an SSTab page or in a
  Toolbar on an ordinary form it reads the form's values. `Ambient.Palette` returns a Picture with a zero
  handle. Unmeasured Ambient reads still refuse (#7699).

- **`ObjPtr`, `StrPtr` and `VarPtr` support more VB6 operands** (#7577). They now handle the measured
  Variant cases, String conversions, array strides and Type field offsets, and report the measured
  errors for invalid calls. `VarPtr` keeps a ByRef field's identity across whole-record assignments,
  and releases local Type identity ranges when the call returns. The returned Long identities remain
  synthetic. Remaining unmeasured cases are tracked in [#7708](https://github.com/hexide-io/HexIDE/issues/7708).

- **The References dialog shows each library's language and region** (#7576). For example, a German
  type library reads `German/Germany`. When a library's LCID cannot identify a locale, the dialog shows
  the hexadecimal LCID.

- **`CallByName` works on every in-box control HexIDE runs, and on a form's own Public members** ([#7569](https://github.com/hexide-io/HexIDE/issues/7569)).
  It stopped the program for anything but a TextBox, ListBox, ComboBox, PictureBox or form. It now gives VB6's answer, or VB6's
  error for a name the control doesn't have. A few members, such as `Refresh`, still stop the program with a message.
- **`o.Caption = True` through an `Object` or `Control` stores `-1`, as in VB6** ([#7569](https://github.com/hexide-io/HexIDE/issues/7569)). It stored `True`. The
  same goes for every text property, and giving one `Null` that way is now error 13 instead of 94.

- **Timers and scroll bars report VB6's errors for members they don't have** (#7568). A method call on a
  Timer, an absent Timer member, and a scroll bar's `BackColor` or `ForeColor` raise error 438, which a
  program can trap; they used to stop it as not implemented. `Set` on a Timer's `Parent` raises 383
  through an object variable, and on its other properties 438.

- **Let into a standard-module Variant property with no Let now reaches the returned object's default member** (#7567).
  A parameterless Get used without indexes, given a value that isn't an object, follows the measured assignment and
  run-time errors of an `Object` variable. An object on the right stays refused (#7692).

- **Saved SSTab tab bitmaps appear at run time, in the form designer, and in Preview Form** (#7566).
  They draw at their own size beside the caption. Preview Form reports any saved tab picture it
  cannot draw.

- **Unloading a runtime-loaded UserControl array element runs its lifecycle events** (#7560, #7710). A shown
  element raises Hide before Terminate. An element left hidden or unloaded before its first Show raises Terminate
  alone. UserControls it contains tear down after the outer element.

- **`Date` and `Time` assignments raise VB6's errors for more operands** (#7557). A class with
  no default member raises 438, a Form or Collection raises 450, and a default returning a type
  other than Date or String raises 13. The statements read the measured control defaults, convert
  odd-byte Strings by their complete characters, and raise 13 for Missing and additional numeric
  Variant types. A value that converts raises 70 (Permission denied).

- **Crash recovery restores changes held only in a designer's companion file** (#7553). This includes edits to a form, UserControl or property page whose designer text stayed the same.

- **Running forms read their saved `Tag`** (#7551). Ordinary forms, MDI children and MDI parent
  forms can read it during their load event and afterwards.

- **File > Make reports the outcome of in-place builds to automation** (#7550). The `invoke_menu_item`
  reply names the program and its size, explains why nothing was made, or says which file Make is asking to replace.

- **A form refused during preparation now closes its window** (#7544). This covers desktop and
  single-view startup forms and forms opened by a running program.

- **Run → F5 Runs offers In the IDE when a run engine supports the startup project** (#7540).
  A stored In the IDE choice stays visible and checked if the engine becomes unavailable.

- **Assigning a control’s `Tag` stores a String** (#7539). For example, `Label1.Tag = 5` reads back as
  `"5"` and `TypeName(Label1.Tag)` returns `String`.
- **Early-bound reads of a control’s String properties keep their declared type** (#7539, #7564).
  `Select Case Label1.Caption` and `Select Case Label1.Tag` compare as they do for a String variable.
  TextBox text and selected text, and ComboBox and ListBox text and items use the same rule.
- **Late-bound member reads return Variants** (#7539, #7564). This includes `As Object`, `As Control`,
  and `As Variant` variables, controls read through `Controls(name)`, `Controls.Item(name)`, `!name` on a held `Controls` collection, or `For Each`,
  and named or indexed controls through `As Form`. Control-array groups follow the binding of their lookup.
  `ByVal` parameters and Function results declared `As Control` or `As Form` carry their declared view, as do
  `As Control` fields and array elements and `As Form` array elements passed `ByRef`.
  A control-array group held as `Object` or `Variant` reads late through both its default index and `.Item`.
  `CallByName` with `VbGet` returns a Variant, including ComboBox text, indexed list items and
  class members declared as Integer.
- **Object member reads use the binding of the slot’s declaration** (#7539). A variable, parameter,
  field, array element or Function result declared as a specific class reads early-bound, including
  `As New`, `WithEvents` and omitted optional parameters. Reads through `Object`, `Variant`, `Control`,
  a ParamArray element or a Collection item are late-bound, as are named controls reached through
  `As Form`. Indexing a Function's array result directly also reads late-bound, regardless of the
  declared element class.
  A read whose declaration HexIDE does not recognize keeps its earlier binding. Assigning a
  Variant that holds a `Label()` to an `As Object()` Function is tracked in
  [#7677](https://github.com/hexide-io/HexIDE/issues/7677).
  A Variant holding an object array copies into any declared dynamic object array, including a
  field in a `Type`. The copy uses the destination's binding and unset elements copy as `Nothing`.
- **Some code that ran now raises an error, as it does in VB6** (#7539):
  - A control or form reached late-bound takes no named arguments, so `Controls("Text1").Move Left:=100` raises
    error 448. Through a variable declared `As TextBox` it works.
  - `If Label1.Tag = 1` raises error 13 when `Tag` holds text such as `"True"`, because `Tag` is a String.
  - `Set` of a form into an `As Control` array element raises error 13.

- **An UpDown or a FlatScrollBar reads `Enabled` as False under a disabled container** (#7537), including
  during `Form_Load`. Once every container above it is enabled, the control reads back its own setting.

- **Overlapping carried controls stack in saved file order on ordinary running forms** (#7536). When
  the controls load in their saved container, the first block is on top within its plane. Project
  UserControls saved as windowless stay behind windowed controls, so an overlapping UpDown or
  CommandButton receives the click.

- **A form refuses to run when a placed project UserControl's `.ctl` did not load** (#7534). The refusal
  names the control and its project-qualified type before the form's Initialize event runs. On an MDI form,
  its MDI-shape refusal still comes first. The designer still
  shows the placeholder.

- **Carried controls use their saved containers on MDI children and inside aligned PictureBoxes on MDI forms** (#7528).
  They keep their container-relative positions and return the saved owner from `Container`. A load refusal names
  the saved container when HexIDE cannot create the control there. During Load, contained controls raise their
  events in the declaring form, including the buddy TextBox's Change before the UpDown's.

- **Carried controls run inside their saved containers on ordinary forms** (#7504). They draw at their
  saved offsets, move and hide with the container, and expose it through `Container`, including in
  containers inside a Toolbar. Saved controls raise events in the declaring form's code during `Form_Load`
  and after `Set Container` moves them into a project UserControl. Windowed controls read `Visible` as
  `False` until the form is shown, including when their container's child host is still being set up.
  If a saved container cannot host its carried controls, the form names each affected control and its
  immediate container before placing anything. Winsock and Inet refusals name their saved containers
  and point to #6394 and #6395.

- **Unmodelled controls carried directly on an MDI form use the ordinary form loader when `Align` is absent or `0`**
  (#7500). If HexIDE cannot create the control, the refusal names the control before Initialize.

- **A running VB6 MDI child's menus take over the MDI form's menu bar while the child is active** (#7499).
  If the child hides all its menus, the bar disappears and the workspace gains the space at the next message.
  Menu commands and shortcuts run in the active child's module.
  [VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/blob/main/docs/vb6-fidelity-oracle/menus-at-run-time-and-the-menu-bar.md#an-mdi-childs-menu-bar-2026-11-21-4946-sp6).

- **MDI forms run with a StatusBar alone on the top, left or right edge** (#7495). A bar without a saved
  `Align` goes on top. A side bar keeps its saved width and follows the edge as the form resizes.
- **MDI forms load with a PictureBox on the right edge** (#7495). It fills the height left by a top and a
  bottom box, or stands alone. The boxes must be empty. Three boxes can be saved in right–bottom–top or
  top–bottom–right order.
  Resizing isn't implemented for these forms yet (#7725). A size assigned by code refuses. A person who resizes or
  maximizes the form finds it put back, and the Immediate window says why once in a run.

- **Running MDI forms can load supported controls such as ProgressBar and ListView inside aligned PictureBoxes** (#7494).
  The controls keep their saved positions relative to the PictureBox, and their Click handlers run in the MDI form.

- **`run_project` follows F5's runner choice** (#7492). If F5 would ask, the tool lists the runners and accepts a
  `runner` name for one start. Successful replies name the runner. This affects the embedded automation server in
  Debug builds only. Release builds exclude this server.

- **Opening a form no longer warns about a runnable Toolbar holding controls at Align 0, 3 or 4** (#7467).
  MDI child forms and unsupported layouts identifiable from the saved properties still warn.

- **Left- and right-aligned VB6 Toolbars on ordinary forms can wrap buttons and be hidden or shown**
  (part of [#7432](https://github.com/hexide-io/HexIDE/issues/7432)). Measured layouts include captioned
  buttons, flat styling, one overflowing row with wrapping disabled, and a side Toolbar below an empty
  top Toolbar. Changes that would leave those layouts refuse before moving either bar or changing its buttons.

- **The question about code from outside this computer says what it comes before** (#7413, #6914). Before a Make whose
  build may run the code, it asks whether to build, and says that a Yes also lets the code run for the session. A
  member whose path leads off this computer is listed as not checked, where it used to be listed as marked as
  downloaded, though nothing had read a mark.

- **`Load` and `Unload` work for an element of a Toolbar control array on an ordinary form** (#7400). A new element starts
  hidden and joins the outside of the stack on its edge, top or bottom. `Load` still refuses a template whose buttons have
  wrapped or changed, or which has images. A hidden element can be shown again beside a visible one,
  unless two on that edge have been hidden at once.

- **A wrapping Toolbar reports the measured separator and placeholder rows after a form narrows**
  ([#7399](https://github.com/hexide-io/HexIDE/issues/7399)). In the measured 120-pixel layouts, a separator or
  placeholder inside the second row takes a short row of its own. A last separator that overflows the first
  row stays on it. Layouts VB6 wasn't measured in refuse. Button positions and bar height follow the
  [VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/pull/7682).

- **Empty flat MSCOMCTL Toolbars on ordinary forms load at the measured sizes** (#7268). Bars with
  26-, 32-, or 48-pixel saved button heights report their measured `Height` and `ButtonHeight`.
  A lone bottom-aligned bar with a saved 22-pixel button height meets the bottom of the client area.
  Unmeasured sizes draw two pixels taller than the rounded saved button height from 26 pixels up.
  Any other shape still refuses these reads: an array element, a bar holding a control or sharing its edge, or
  one on a form that isn't in twips.

- **MDI child forms can be hidden and shown again** (#7256). `Hide` and `Visible = False` leave the
  child loaded and give activation to the most recently active visible child. Showing it again
  raises Resize and returns it to the end of the Window list. A few cases VB6 wasn't measured in still
  refuse (#7744).

- **Tabs in VB6 source strings and bracketed bang keys expand to eight-column tab stops** (#7252).
  This also applies to `Declare` library and alias names and conditional compilation literals.
  A tab after a multibyte character on the same line raises a not-implemented error (#7687), and so does one
  inside a literal typed in the Immediate window or a watch.
  The interpreter and language server now end an adjacent `![...]` key at the first closing
  bracket, even between double quotes.

- **A `With New` block inside a single-line `If` releases its object at `End With`** (#7121). `Class_Terminate` ran
  only once the whole line had finished.

- **In Debug builds' automation server, `interact expand` raises a context menu's `Opening` event** (#7068).
  An add-in can fill the menu before it opens. If its handler cancels, the menu stays closed and the reply says why.
  This server is exclusive to Debug builds.

- **Crash recovery reads a form's companion text outside ASCII as opening its project does** (#6953).

- **More of a UserControl's Extender works at run time** (part of #6899). It calls the control's own
  Enabled property, returns a Picture for the default DragIcon, and accepts Move, ZOrder,
  ShowWhatsThis and Drag 0. Missing Cancel, Default and data-binding members report error 438.

- **A StatusBar's MouseIcon and Enabled save where VB6 writes them** (#6861). After the Panels block the order is
  MousePointer, Enabled, Font, MouseIcon and OLEDropMode, as VB6 SP6 saves them. A carried MouseIcon used to move
  to the start of the block, and Enabled went before Panels.

- **Debug builds' automation server marks unreadable form properties read-only** (#6798).
  `get_form_controls` keeps any carried file text, otherwise shows the Properties window's `(binary)`
  value, and explains which properties could not be read from the form's companion file.
  `set_control_property` refuses those properties without changing the form. Release builds exclude this server.

- **Text outside ASCII with a line break loads, runs and saves in a form's `.frx`** (#6771). A caption,
  tooltip, tag, ComboBox text or TextBox text holding one goes to a record of the form's code page bytes,
  as VB6 does, where HexIDE used to stop the run and refuse the save.

- **MultiSelect ListBoxes fit their loaded height to whole rows, and Simple Combos widen when their width
  rounds below 26 pixels** (Part of [#6665](https://github.com/hexide-io/HexIDE/issues/6665)). This applies to
  form-level controls on twips forms in MS Sans Serif 8.25 with a 3-D border. ListBoxes fit rows with
  `Columns = 0` and `IntegralHeight` enabled. Simple Combos apply the minimum on load and on direct
  Width assignments. At load, both size rules use the last readable line rounded to whole twips. A size the
  rule changes saves in whole twips, by Save As after a refused duplicate; one it leaves keeps its line until
  edited, as any fractional position does.
- **Single-select ListBoxes now fit fractional heights to whole rows too** (Part of
  [#6665](https://github.com/hexide-io/HexIDE/issues/6665)). A plain list with the same settings loads
  and saves `Height = 1000.5` as 840 twips.

- **VB6 UserControls load and save measured sizes when geometry lines are omitted** (#6229).
  The measured controls directly on a twips UserControl get their default dimensions, and a project
  UserControl placed directly on a twips form defaults to 3000 × 1125 twips when both size lines are absent.

- **A module that stalls HexIDE's reading of it no longer hangs the code window** (#6180). A short but deeply nested `#If`,
  such as one with 100 calls inside each other, kept the window from answering for more than 20 seconds as the module opened.
  HexIDE now waits up to 10 seconds, then goes on without greying that module's inactive branches. The same limit covers
  colouring brackets by depth and listing a module's declarations. What was skipped is tried again at an edit once a minute
  has passed.

- **Add-ins in folders that differ only in case are told apart wherever the add-ins folder tells them apart**
  ([#6094](https://github.com/hexide-io/HexIDE/issues/6094)). HexIDE went by the operating system, so on a case-sensitive
  macOS volume or Windows folder, turning off a refused duplicate in `addins/a` turned off the loaded add-in in `addins/A`.

- **Sorted ListBox and ComboBox items now sort when the form runs** (#5132). ItemData follows its
  item in a ListBox and stays at its saved index in a ComboBox. Designer previews show file order.

- **A control whose saved `Left` only starts with a number, such as `1.5.2` or `5-`, sits where VB6 puts it**
  ([#4988](https://github.com/hexide-io/HexIDE/issues/4988)). HexIDE put it at the left edge. The text is kept until the control
  moves.
- **A `Left` too big for VB6, such as `-1e39`, is reported and left unset**
  ([#4988](https://github.com/hexide-io/HexIDE/issues/4988)). HexIDE put the control there.

- **Running TextBoxes raise more of their measured keyboard events** (#2325). Punctuation sends
  KeyDown and KeyUp, and additional Ctrl+letter and Ctrl+punctuation chords send writable KeyPress.
  Ctrl+Enter sends KeyPress 10 before the line break in a multi-line TextBox, even when the form has a Default button.
  Shift+Enter and Shift+Esc raise their key events, and Ctrl+Tab raises KeyDown and KeyUp while
  keeping the TextBox focused, including on an SSTab page. [TextBox measurements](https://github.com/hexide-io/HexIDE/blob/main/docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md), [SSTab measurements](https://github.com/hexide-io/HexIDE/blob/main/docs/vb6-fidelity-oracle/in-box-controls-the-sstab.md#events-with-real-input)

- **Top-aligned AutoSize PictureBoxes keep the form's width** (#922). On ordinary forms their height
  fits the picture at load and when refitted by code, and the aligned layout moves with it.
  `Set Picture = Nothing` clears the picture and preserves the box's size.

- **Making or starting a project with VB6 builds what the editor shows** (#749), from File > Make, Make With, F5 and
  Start Once With. With anything unsaved, a hidden copy of the project file is written
  beside it for the build, holding the unsaved forms and modules, and removed afterwards. Nothing of yours is written, and
  an error in an unsaved module marks its own line. A project set to increase its version at each build asks first, then
  builds its saved files.

- **A model or a language server on this computer is reached directly when a proxy is set.** It used to fail. This is for AI
  Chat with an address such as `http://localhost:11434/v1`, and for a language server at a `ws://localhost` address.

- **A program made with File > Make unpacks into a new folder of its own at each start.**

- **A project that names very many files opens its code windows sooner,** where you've added a language server for its language.

- **A form whose tab count is out of range opens at once,** and a program with a grid of any number of rows starts at once.

### Security

- **Building someone else's project could write outside its folder without asking.** A VB6 project file names the folder and
  the file its program is made as, and HexIDE followed it without showing you.

  - **Make Project Group, in 0.8.0 to 0.11.0,** on Windows, macOS and Linux. With its default options, it made each program
    where the project file said and replaced whatever was there. So a group you had downloaded could replace any file you're
    able to write, or put a program somewhere Windows starts it when you sign in, such as your Startup folder. In 0.10.0 and
    0.11.0 it did ask first when the folder was on another computer.
  - **Make with VB6 and Start with VB6, in every version up to 0.11.0,** on Windows. They could make a new program outside
    the project's folder without asking. Up to 0.6.2 they didn't ask before replacing a file either. A project file can also
    hold switches for VB6's compiler and linker, and a switch can name another file for the build to write or replace. HexIDE
    passed them all on without showing them.

  Opening a project or a group did none of this by itself. It took one of these builds.

  **HexIDE 0.12.0 asks first, with No as the default.** It shows the full path before it makes a program outside the
  project's and the open group's folders. Make Project Group asks before it replaces a file that HexIDE didn't make there
  itself. Building with VB6 shows any compiler or linker switch HexIDE doesn't know, and asks before every build that has
  one. VB6 also reads some project files differently from HexIDE, so a crafted one could have VB6 write its program somewhere
  other than where HexIDE expected. HexIDE now stops at any line like that, and says which.

  **What to do:** update to 0.12.0. If you've used one of these commands on a project that came from someone else, open its
  `.vbp` files in a text editor:

  - `Path32` and `ExeName32` name the program's folder and file.
  - `LinkSwitches` and `C2Switches` hold the switches.
  - If a name is there twice, VB6 used the last one. If a line looks broken, or a name in it holds an odd character, don't
    build the project.

  If one of them names a place you didn't expect, look at what's there now. On Windows, look in your Startup folder too:
  press Windows+R and enter `shell:startup`. HexIDE kept no copy of a file that Make Project Group replaced, so that has to
  come from a backup.

  Opening a project in 0.12.0 doesn't check these lines. HexIDE checks them when you make or start it with VB6, before
  anything is built.

- **A project's folder could decide what HexIDE ran when it started a language server (0.2.0 to 0.11.0).** This was possible
  with a server that you or an add-in had added, set up in either of two ways:

  - **On Windows, a server that starts from a `.cmd` or `.bat`,** as most installed by npm do. HexIDE runs a server in the
    project's folder, and Windows looked there for the programs the `.cmd` needs before it looked on `PATH`. So a project
    holding a `node.cmd` or a `node.exe` had it run in place of Node. A debug adapter that starts from a `.cmd` or `.bat` had
    this fault too, from 0.3.0.
  - **On Windows, macOS and Linux, a server whose arguments use `{workspaceDir}` or `{workspaceUri}`,** where HexIDE fills in
    the project's folder. With `{workspaceDir}`, part of the folder's own name could be read as another argument. With either
    one, for a `.cmd` or `.bat`, or a server started through a shell such as `sh -c`, part of the name could be read as a
    command to run.

  **What could happen:** something that came with a project could run with your rights as soon as the server started, which
  can be as soon as you open a file, and HexIDE didn't warn you. You could be affected only if you had a server or an adapter
  set up in one of those ways, and opened a project from someone you don't trust. The VB6 server that comes with HexIDE isn't
  affected. We found this ourselves, and we don't know of anyone using it.

  **What 0.12.0 does now:** programs are no longer looked for in the project's folder, and the folder reaches a server as one
  argument, whatever it's called. Where a shell could still misread the folder's name, HexIDE doesn't start the server, and
  says why.

  **What to do:** install 0.12.0. Most people have nothing to change. If a server that used to start now doesn't, the reason
  HexIDE gives names the folder: rename it, or change the server's command as [the language server
  guide](https://github.com/hexide-io/HexIDE/blob/v0.12.0/docs/language-servers.md) describes. To see whether you had a
  server like this, look at the command and arguments of each one in **Tools > Language Servers...**.

  **If you can't update yet:** switch such a server off before you open a project from someone you don't trust. In 0.11.0,
  open **Tools > Language Servers...**, press **Edit** beside the server, type `false` in the box called **enabled**, press
  **Save**, and restart HexIDE. If an add-in set the server or adapter up, select that add-in in **Tools > Options...** and
  press **Deactivate** instead.

- **Somebody else's profile could make "No" mean Yes.** A profile is a folder that sets up HexIDE: its theme, its keys, and
  any of its texts. You use one by starting HexIDE with `--profile`. It could change the words of HexIDE's own security
  questions, and the words on their buttons too. So a profile made for the purpose could turn "Code that came from the
  internet or another computer is about to run" into something harmless, and swap Yes and No. You'd press No, and the code
  would run.

  - **Which versions:** 0.5.0 to 0.11.0. In 0.5.0 it was the question about trusting an add-in. That one has been safe since
    0.7.0, but the newer questions weren't: running downloaded code, trying out a language server, saving outside the
    project's folder, making a program on another computer, and AI Chat's requests for permission.
  - **Who it may have touched:** you, if you've started HexIDE with a profile from somebody else. HexIDE never picks one up
    by itself, not from a project either, and the four it comes with change no texts. We know of no profile that did this.
  - **What to do now:** update to 0.12.0. If you did use somebody else's profile and don't fully trust it, look at what you
    agreed to. Options → Outside project folders lists what your projects may do outside their folders, and Options → Add-Ins
    the add-ins you allowed.
  - **In 0.12.0,** a profile can't change the words of any question that only you should answer, nor what the buttons say,
    the settings in Options that allow something, what HexIDE says when it won't open or start something for your safety, or
    what tells you that a program is driving the IDE. AI Chat's texts are HexIDE's own too. Your own translations still work.

- **A project made for the purpose could freeze HexIDE as it opened (0.4.0 to 0.11.0).** A form file with an impossible
  number of tabs in its SSTab was enough. HexIDE had to be forced to close, and unsaved work was lost with it. Nothing was
  read, sent or run. In 0.12.0 the project opens.

- **If you gave a language server a password or key** in its address or its arguments, and shared a HexIDE log, a protocol
  export or a copied server card, change that password or key. HexIDE 0.11.0 and earlier wrote them there. 0.12.0 doesn't.

- **AI Chat could send an old conversation to a different AI service.** AI Chat keeps one conversation, and each message went
  out with everything said before it, to whichever service the settings named by then. So if you talked with a model on your
  own computer, or with one company's service, and then set another service in `chat-settings.json`, your next message took
  the earlier conversation with it: what you wrote, the replies, and the code that the assistant had read. **`New` didn't
  prevent it.** It emptied the panel, and the old conversation was still sent.

  - **Which versions:** all of them, from 0.1.0 to 0.11.0. From 0.7.0, HexIDE asks before your first message to a service,
    but the question didn't say that earlier messages would go too. If your last yes was to that service, it didn't ask
    again.
  - **Who it may have touched:** you, if you've changed `baseUrl` after using AI Chat. If you've only ever used one service,
    nothing went to any other service, with one exception: a mistake in `chat-settings.json`, or a misspelled `baseUrl`, made
    AI Chat go on with Anthropic's address. If you had a key set by then, your messages and the open file went there. From
    0.7.0 that needed a yes to Anthropic, and none to another service since. If the service was a model on your own computer
    and a proxy was set, what you said, and your key if you had set one, may have gone to the proxy: that's the next part,
    below.
  - **What to do now:** update to 0.12.0. The new AI Chat comes with it, in HexIDE's `addins` folder, so don't copy that
    folder over from an older version. If you did change the service, take it that the new one received everything you'd said
    until then. Change any password or key that was in that code, and delete the conversation at the service if it lets you.
    `chat-history.json`, in HexIDE's settings folder (`%AppData%\HexIDE` on Windows, `~/.config/HexIDE` on Linux and macOS),
    shows what was said. Once 0.12.0 has started a new conversation, look in the file there whose name is `chat-history-`
    with a date.
  - **A key could go to the wrong service too.** AI Chat used `ANTHROPIC_API_KEY` or `OPENAI_API_KEY`, if one was set on your
    computer, for whichever service you had chosen. If you had one of them set, without `HEXIDE_AI_API_KEY`, and used AI Chat
    with a different service, change that key where you got it.
  - **In 0.12.0,** a conversation belongs to the service it was held with. Your first message to another service starts a new
    one, and so does `New`. The old conversation stays on your computer, in a file of its own that AI Chat never reads or
    sends. `ANTHROPIC_API_KEY` goes only to Anthropic and `OPENAI_API_KEY` only to OpenAI; for any other service, set
    `HEXIDE_AI_API_KEY`. A mistake in `chat-settings.json` stops AI Chat from sending, and it says where, instead of going on
    with Anthropic's address. A redirect to another address isn't followed.

- **With a proxy set, AI Chat could send what you said to a model on your own computer to the proxy instead.** If your
  computer is set to use a proxy, as many are at work, HexIDE asked that proxy even for addresses on your own computer, such
  as `http://localhost:11434`. The message went to the proxy in plain text: the conversation, the file you had open, and your
  key, if you had set one. The model never got it, so you'd have seen an error, but by then it had been sent. HexIDE didn't
  ask first, because it took the address to be on your computer.

  - **Which versions:** all of them, from 0.1.0 to 0.11.0.
  - **Who it may have touched:** you, if all of these are true:
    - you used AI Chat with a model on your own computer, at an `http://localhost` or `http://127.0.0.1` address;
    - a proxy was set, by `HTTP_PROXY` or in Windows' settings;
    - nothing told it to leave local addresses alone. In Windows' settings that's "Don't use the proxy server for local
      (intranet) addresses". With a variable, it's `NO_PROXY`.

    A proxy set in macOS's own settings normally leaves local addresses alone, and HexIDE doesn't read a Linux desktop's
    settings, so on those it takes the variable.
  - **If AI Chat with your local model worked, this didn't happen to you.** It always ended in an error.
  - **Who could see it:** whoever runs the proxy, and anyone able to listen on the network between you and it. At work that's
    usually your own company.
  - **What to do:** update to 0.12.0. If you saw AI Chat fail this way, change the key you had set in `HEXIDE_AI_API_KEY`,
    `ANTHROPIC_API_KEY` or `OPENAI_API_KEY`, or in `chat-settings.json`, and any password that was in the open file.
  - **Language servers had a smaller form of it.** For one at a `ws://localhost` address, the proxy was given the address and
    port. Your code and any key in the address went only to a proxy that agreed to pass the connection on, and then answered
    as a language server itself. Few would. This is for servers you set up yourself with the `websocket` transport, and not
    for the one that comes with HexIDE.
  - **In 0.12.0,** HexIDE never uses a proxy for an address on your own computer. What's elsewhere still goes through your
    proxy, as it should. For AI Chat that's always `https`, so a proxy can't read it unless your company has set up your
    computer to let it. The same goes for a language server at a `wss://` address, but not at a `ws://` one.

- **Programs you made with File > Make: make them again if you've given them to people.** Both faults below are in the made
  program, so installing 0.12.0 doesn't mend one you made before. Programs built with the VB6 compiler aren't affected.

  - **A made program could name the folders your project is kept in (0.5.0 to 0.11.0).** `Book.dll` holds a copy of the
    project file. If your project file names a resource file (`ResFile32`), a folder for VB6's own program (`Path32`), or a
    form that wasn't there, the copy held the whole way to it, such as `D:\Work\Customer name\Book\res\Book.res`. Anybody you
    gave the program to can read that. To see whether yours has one, open the `.dll` with a zip tool and read the `.vbp` in
    it. In 0.12.0, the `.vbp` in there holds only what the program uses, and names no folder.
  - **On a Linux computer that several people have accounts on, others could read a made program's source, and might have
    been able to change it before it ran.** The program unpacks itself into the Temp folder when it starts, and that folder
    was open to them. We've seen this in 0.11.0, and haven't checked earlier versions. We know of nobody who did it. On Linux
    and the Mac, 0.12.0 makes that folder for the person who starts the program alone.

- **Saving a project could let other accounts on the same computer read its files (0.1.0 to 0.11.0).** When HexIDE saves a
  file, it writes a new one and puts it in the old one's place. The new one had the permissions of any new file there, not
  those the old one had:

  - **On Windows,** a file you had closed to others had its folder's permissions again after a save.
  - **On Linux and macOS,** with the usual settings, a file that only you could read (`600`) could be read by everyone
    (`644`).

  **Which versions:** 0.1.0 to 0.11.0. We saw it in 0.11.0 on Windows, and on Linux in a build from just before 0.12.0. In
  the code, each of these versions saves the same way. In 0.1.0 and 0.2.0, a module you saved by itself kept its permissions.

  **Who it may have touched:** you, if you had closed a project's file to other accounts, on a computer that others use too.
  If you had closed the folder, others couldn't get at the file in it. That goes for a project in your own user folder on
  Windows or your home folder on Ubuntu too, as both are closed to others.

  **What to do:** update to 0.12.0. Then look at those files' permissions, and set them again: updating doesn't put them
  back. On Windows they're under **Properties > Security** of the file. On Linux and macOS, `ls -l` shows them.

  **In 0.12.0,** a save keeps a file's permissions. On Windows that means those you set on the file and those it gets from
  its folder. A few things still change:

  - **On Windows, a file you moved out of a closed folder** to another folder on the same drive looks closed, but it has no
    permissions of its own: Windows left it those of the old folder. After a save it has those of the folder it's in now. If
    it should stay closed, close that folder, or set permissions on the file itself.
  - **On Windows, a file whose own permissions keep even you from moving it** keeps them, but later changes to its folder's
    permissions may no longer reach it.
  - **On Linux and macOS,** your account's `umask` still takes away what it takes from any new file, and the file's group
    becomes your own. If others work with it through a shared group, give it that group again with `chgrp`.
  - **On Linux and macOS, an access list on the file itself,** set with `setfacl` or `chmod +a`, doesn't come along on a
    save. So somebody it kept out can read the file afterwards, if its other permissions let them, and somebody it let in
    can't. On Linux, the file's group may be able to read it too. To keep somebody out for good, close the folder to them, or
    give the folder an entry that new files take over.

  As before, a file belongs to whoever saved it last.

- **The question about making a program on another computer shows the folder's real name** (#7965). Characters that hide or
  reverse text are left out, so a project can't make one folder read as another.

- **A downloaded designer, UserDocument or resource file is asked about before VB6 builds it** (#7964). HexIDE doesn't open
  these, and used to leave them out of the question. A language server or an external debugger you've attached waits for the
  answer too. HexIDE's own F5 runs no code from them, so it doesn't ask.

- **The question before downloaded code runs shows every file it covers, however many** (#7962). It now says what a Yes does
  and how many files it covers first, and then lists them. A long list scrolls, and Yes and No stay in view.

- **Six more places check where a path leads before they touch it** (#7922). Each could contact another computer through a
  link, or a path that names one: the question about downloaded code, a project's `Reference=` paths and its `ResFile32=`
  file, saving one file of a project that has no project file yet, the error for a profile's refused link, and a path with
  `..` after a link. A resource file that's off this computer, and off the share its project was opened from, is no longer
  read.

- **The Language & Debug Servers window no longer shows a password written into a server's WebSocket address**
  ([#7917](https://github.com/hexide-io/HexIDE/issues/7917)). The server's row reads `<redacted>` in its place, and a password
  holding a `/`, `?` or `#` is hidden there and in the log, the protocol capture and an exported conversation.
- **The question before opening an address a language server asks for shows the host in ASCII**
  ([#7917](https://github.com/hexide-io/HexIDE/issues/7917)), so a host in look-alike letters doesn't read as the one it imitates.

- **An add-in folder that is a link to another computer is no longer opened at every start, on Windows**
  ([#7882](https://github.com/hexide-io/HexIDE/issues/7882)). The add-in is refused, and its row in Options says where the link leads.
  A link to a folder on this computer still loads.

- **More characters that show nothing are caught** ([#7835](https://github.com/hexide-io/HexIDE/issues/7835)): the Hangul fillers, the
  variation selectors and a few others, wherever HexIDE leaves out or refuses hidden text, such as a publisher's name. The fillers stay
  allowed inside a syllable spelled out in letters, and a variation selector after a character Unicode gives other forms.

- **A theme can no longer hide HexIDE's trust warnings** ([#7825](https://github.com/hexide-io/HexIDE/issues/7825)). Every
  colour in those dialogs came from the active theme, so one from somebody else could make "This add-in is NOT signed" the
  colour of its background while Allow still worked. Under a theme HexIDE didn't ship, whatever asks about trust, shows it or
  says the IDE is being driven now uses HexIDE's own light or dark colours. Add-in windows, AI Chat's
  included, do the same under such a theme, because they can ask for approval too. A theme's borders are also limited to 8
  wide.

- **A web link in a hover shows its address and asks before the browser opens it** (#7807). It used to open at once, and a
  hover shows only the label the language server gave it. The question now shows the address that will open, so a language
  server can't hide part of it, reorder it or add a line of its own.

- **An add-in package holding a link is refused before any of its files is read** (#7804). HexIDE already refused one whose
  entry or assemblies were links, but only after reading the package, which reached whatever the link named. This
  happened at every start, for refused packages too.
- **A theme, keymap or translation file that is a link is no longer opened** (#7804), as in a profile bundle. The log names
  it. If you keep such files elsewhere and link to them, link their folder instead, or copy the files.

- **Text that shows nothing can't hide in what HexIDE asks you or gives AI Chat** (#7800). Checks for invisible characters
  missed the tag characters, which a person doesn't see and a language model reads. The question that asks whether AI Chat
  may call a language server's tool now shows them as escapes. A language server's text reaches the assistant without them,
  its reason for a failed call included. The code-trust questions leave them out, and a branded build's names and a
  publisher's name are refused if they hold one.

- **Offering or restoring a crashed project's unsaved work no longer follows a new link to another computer**
  ([#7737](https://github.com/hexide-io/HexIDE/issues/7737)). If a folder the work came from has since become a link to a
  share, HexIDE no longer reads through it to compare files, nor writes the recovered files to it. The work is still kept.

- **A control library can only put its own reference in your project**
  ([#7735](https://github.com/hexide-io/HexIDE/issues/7735)). HexIDE now checks a library's GUID, version and file name once, as it
  registers, and writes the project's and the form's `Object` lines itself. Before, it copied whatever line the library gave. Only
  HexIDE's own libraries can register today.

- **A language server asking about a device or a file stream by a short folder name, or about anything below a file HexIDE
  refused to open, gets no answer and causes no read** ([#7713](https://github.com/hexide-io/HexIDE/issues/7713)). #7658
  settled this only for a path spelled as the project file had it.

- **F5 never takes another add-in's launch for the project's own, or for the one you chose** (#7702). An add-in whose id
  began with the owner's id and a `/` could be started as the project's default, and two add-ins' launches could share one
  remembered choice. The add-in's id and the launch's title are now compared separately. A choice kept earlier that could
  name either launch is forgotten, and F5 asks again.

- **A language server asking about a path that is itself a refused device or file stream no longer has HexIDE read
  it** ([#7658](https://github.com/hexide-io/HexIDE/issues/7658)). The answer expanded the path first, which read
  its attributes wherever the path held a `~`. The path stayed on this computer, so no other computer was contacted.
  A path that names a refused one is now judged by its text alone. One test class now loads refused paths of every kind
  through a project, a group, an add-in's project, crash recovery, code trust and the language-server reach, and
  checks that no read it can see names one.

- **A credential in a language server's endpoint or command line no longer reaches the IDE's log** (#7652). A
  WebSocket endpoint's user name, password and parameter values read `<redacted>` wherever HexIDE names it: the
  log, the Language & Debug Servers window, the protocol capture and an exported conversation. A launched server's
  arguments are logged at Debug only; the log is kept at Information unless `HEXIDE_LOG_LEVEL` says otherwise.

- **Code crash recovery puts back from a backup stays downloaded code** (#7619). A downloaded module edited and not
  saved when HexIDE stopped, whose file was gone by the restore, came back as local code: it ran without asking, and
  its save wrote no mark. A backup now records whether each file's code was to keep its mark, and code put back from it
  is asked about until it is allowed to run, with a mark written onto the file a save gives it.

- **A Make can no longer write over a program while another build starts it** (#7549). While Start with VB6 or a make
  and start built a project in place, File > Make of another project, aimed at the same program, could write over it.
  HexIDE then started that program and recorded it as the build's own, which spared it the replace question. Every
  build now holds one guard, so a second build is refused with a status bar message until the first has started its
  program. A project saved under a new name while it builds keeps its record under the file that was built.

- **An add-in whose entry assembly takes a name HexIDE grants its internals to is refused** (#7526). Such a name,
  `HexIDE.Desktop` for one, let an add-in compile against the IDE's internal members with no reflection needed. The
  add-in now fails to load, with a message naming the assembly, before its consent is asked. HexIDE's own add-ins,
  signed with its first-party key, are exempt.

- **A save keeps a downloaded file's mark until its code is allowed to run** (#7511). Saving, or saving under a new
  name, used to write a new file with no mark, so one edit let a downloaded module run without asking in the next
  session. The mark now goes onto the new file before it replaces the old one, and a mark that can't be written refuses
  the save and says why. A Yes to running the code removes the mark from the files it named, as Windows' Unblock does,
  and the question says so; a No, a Yes to a language server, and `HexIDE.Standalone --allow-downloaded` leave it.

- **A language server you attached waits for a project's code-trust answer** (#7484, #6907). While any file of a
  project's code came from outside this computer and hasn't been allowed, or its project file names a member HexIDE
  refused to open, a language server that isn't HexIDE's own is neither started for it nor told about its documents,
  folders or watched files, even in a place the server asked to watch itself (#7632). HexIDE asks once as a document
  of the project opens. HexIDE's own VB6 server serves the project throughout, and is recognised by the server HexIDE
  located, not by its name.

- **`HexIDE.Standalone` no longer runs a project's sources that came from outside this computer unasked** (#7015). The
  IDE asks before running such code, and the runner can't ask. So given a project whose code files are marked as
  downloaded, a project packed as a `.dll` included, in a window or with `--headless`, it names them and runs nothing
  unless it's also given `--allow-downloaded`. A headless run exits with 6. A made program is unaffected.

- **An add-in can no longer set the lock keys a running program reads** (#7001). `IRunningProgram.SetLockKey` is
  gone from the add-in API; reading them with `ReadLockKey` stays. Only Debug builds' automation server sets them, through
  `IProgramAutomation`, which no add-in can obtain.

- **An unsigned add-in in developer mode no longer loads a file from outside its own folder**
  ([#6416](https://github.com/hexide-io/HexIDE/issues/6416)). Its entry, or an assembly it lists, could name a path above the
  folder, on another drive or on another computer, or go through a link. Such a package is now refused before its entry is
  opened, and its row in Options names the file. Signed add-ins were already refused for such a path; one that goes
  through a link inside the package is now refused too.

- **On Windows, a path that a language server, debug adapter, launch file or downloaded project supplies no longer
  makes HexIDE contact another computer** (#6131). A generated workspace file whose path runs through a link to a share
  is refused before the link is opened. A server's request to watch a folder on a share is refused, unless an open
  project is on that share. Stack frame and breakpoint paths, and a synchronized source folder, no longer have short
  names (such as `PROGRA~1`) expanded through such a link.

- **A group's project restored on its own by Recover Unsaved Work still asks before it's saved outside the group's folder**
  ([#6030](https://github.com/hexide-io/HexIDE/issues/6030)). HexIDE asks before saving a project that a group file lists
  outside its own folder, but forgot which group that was when the IDE ended, so after a crash the save went ahead unasked.
  The backup now keeps the group.

- **Every action in the release workflow is pinned by commit, and only the job that creates the release can write to
  the repository** (#5853). Before, the jobs that build the downloads, the signing tool and the first-party add-ins used
  their actions by tag, and two that only read the repository had a token that could write to it.

- **An add-in's control can't become a container, a form or a menu after it registers**
  ([#5748](https://github.com/hexide-io/HexIDE/issues/5748)). Only an add-in HexIDE allows may register one of those, and that
  was checked once, but the designer and automation asked the control again each time. They now keep its first answer.
- **An add-in's control can't register under a name that isn't a type name, or save under one it didn't register**
  ([#5609](https://github.com/hexide-io/HexIDE/issues/5609)). A name with a line break would have written lines of its own into a
  form's file, and one with a leading space passed the check that keeps `VB` for HexIDE's own controls.

- **A made program can't take a Windows device's name, such as `NUL.exe`**
  ([#5629](https://github.com/hexide-io/HexIDE/issues/5629)). On Windows 10 such a file name is the device itself in any
  folder, so nothing would be written there. `ExeName32` naming one is now refused, as one with a path in it is. A form or
  module named `CON` or `AUX`, which VB6 allows, still makes, on Windows 10 too: its file is `_CON.bas`.

- **HexIDE now trusts the v1 signing root, made offline, in place of the alpha chain** (#4109). TRUST.md gives the new
  root and first-party fingerprints. Add-ins signed under the alpha chain no longer load: a third-party publisher
  re-packs under a record issued through HexIDE.Publishers, and RDCore's release for this version is re-packed. Builds
  from before this one can't verify the revocation lists hexide.io publishes from now on, so they stop receiving new
  revocations. Updating HexIDE is the advice.

- **Turning an add-in off, or revoking its consent, now ends the debug session it started**
  ([#3198](https://github.com/hexide-io/HexIDE/issues/3198)). The session, with its debug adapter, went on until its program
  ended. It now ends as Run > End ends it, even while it's still starting, and Immediate says why. A session started from a
  launch file, or by another add-in, goes on.

- **HexIDE asks before a debug launch file starts a program you haven't agreed to** (#1209). **Run > Start External Debug
  Session** shows the program, every argument, the folder and the environment, and says when one leads to another
  computer. A Yes is kept for that launch file, and HexIDE asks again when the command changes.

- **A revocation list dated more than a day in the future is refused** (#315). HexIDE keeps the newest list it has seen, so a
  single false one dated years ahead, signed with a stolen root key, would have kept every later list out for good. The packer
  won't sign one either.

- **A mistake in a revocation list can't undo an earlier revocation, or pass for a working check** (#315). HexIDE now takes
  a signed list wholly or not at all. One it can't read in full is refused, the list it already had stays in force, and
  Options says the check failed. In 0.11.0, such a list could replace a good one, revoke less than it said, and
  be reported as checked. No list published so far has such a mistake, so no revocation was missed.
- **An add-in whose publisher or signer record has no valid id is refused** (#315), since a revocation by id could never
  reach it. No such record has been issued.
- **HexIDE won't fetch a revocation list over 4 MiB** (#315). The list is fetched before any add-in loads, and its size was
  unlimited.
- **The packer won't sign a revocation list HexIDE would refuse,** including one with a misspelt field, an id that couldn't
  match, or a set given twice (#315).

- **Add-in verification compares a package's file names exactly** (#314). On Linux, a file added after signing could pass
  as a listed one when only its case differed, or when its name held a backslash. A package listing two names that differ
  only by case is refused, and `hexide-pack` won't make one.
- **Every key in an add-in's signing chain must be a P-256 key with nothing after it** (#314), and a key's fingerprint no
  longer depends on how the key was encoded.

- **A link at a very long path is seen as one on Windows.** HexIDE refuses a link inside an add-in's package,
  a theme, keymap or translation file that is one, and a printed-documents folder that is one. A link whose path has 260 characters or
  more was missed.

## [0.11.0] — 2026-12-21

### Added

- **A toolchain says what it builds from** (#7448): the project in place, or a copy the IDE packages, as
  `IProjectToolchain.BuildInput`. A toolchain that doesn't say builds in place, where the IDE checks the program's name and
  folder first. File > Make hands the copy it packages only to a toolchain that builds from one, and Make and Run with VB6
  build only with a toolchain that builds in place.

- **Run engines can be asked to compile everything first** (#7311). `IRunEngine` gains
  `Prepare(ProjectDefinition, RunPreparation)`. An engine that doesn't implement it starts the program as F5 would.

- **A program run in the IDE saves what it prints as PDF** (#7107). Each `EndDoc`, and the end of the program, saves the document in `Printouts` in the Documents folder, named for the application's title and the time. A bar above the status bar lists the run's documents with Open, Show in folder and Dismiss, without taking focus from the running program, and the status bar names the latest. A `Printouts` that is a link is refused. Options > Environment > General can choose another folder, which must be on this computer's own drives. A made program's own notice and graphics on the page are still to come.

- **Running VB6 programs can use `Printer` and `Printers`** (#7107). The single PDF device exposes its font and settings and supports ten measured paper sizes and portrait or landscape orientation, including changes between pages. The interpreter lays out text and assembles pages in memory, including blank pages. Selecting `Printers(0)` finishes the open document, and `KillDoc` discards it. Programs can set the Printer's scale, pen and fill settings. Programs can draw lines, boxes and points on the Printer. Circles and saving from a made program or the headless runner remain deferred.

- **Tools → Stop Automation reaches Stop from the keyboard** (#6942). It shows in a launch that opted in to automation,
  is enabled while the pipe listens, and runs the same Stop as the status bar's automation section, whose context menu
  a keyboard can't open.

- **The status bar shows when automation can drive the IDE, and Stop ends it** (#6844). In a launch started with
  `--automation`, or with the setting on, `Automation · <session>` appears while the pipe listens. Hovering says
  whether the automation add-in is serving, and whether `--automation` or the setting turned automation on.
  Right-click it for **Stop Automation**, which closes the pipe and every connection until the IDE next starts.
  When another process already serves the session, it shows `Automation off` and says so.

- **`--automation` opts a launch in to automation through `HexIDE.McpBridge`, in a release build too** (#6844).
  The IDE claims its session's automation pipe, a named pipe on Windows and a Unix socket elsewhere that only
  the same user can open, and the bridge an agent's client starts connects to it. `--session` names the session in
  every build now. A connection reaches the IDE only through the automation add-in, once it holds the automation
  grant, which only HexIDE's own signed add-in can; until it arrives, the bridge is told nothing is serving.
- **The setting "Start automation, so agents can drive the IDE" does the same for every launch** (#6844), under
  Options → Environment → General. It's off by default and read once, at startup, and the page says that any
  program running as you can turn it on for the next launch.

- **A running UserControl can use its own Extender** (#6701) to read the placed control's position, size, visibility,
  tab settings, Tag and host, and to reach its public property accessors. Setting position, size or Tag updates the
  placement, and a size change runs Resize before the assignment returns.

- **MDI child forms run inside their parent window** (part of #5313). Load or show a child to open its parent when needed. Child windows cascade in the workspace and can be activated, moved, minimized, restored and closed.

- **Running MDI forms can show a menu bar and aligned PictureBoxes** (part of #5313). The bar uses the program's menu colour. One PictureBox can fill each of the top, bottom and left edges, and the workspace scrolls when child windows extend past it. Widening the parent raises its Resize once, before the PictureBox Resize events, and the deferred scroll bar update raises no Resize. Timer, CommonDialog and ImageList can load on the MDI form. Other controls and alignments, unmeasured Resize orders and MDI child menus still report their gaps.

- **MDI forms can stack aligned controls on the top and bottom edges** (part of #5313). The top edge can
  hold PictureBoxes and Toolbars, and the bottom can hold PictureBoxes and one StatusBar. They stack by
  their saved positions. Hidden controls keep their place in the stack without taking space, and
  PictureBox Resize events follow the stack from the outside in. Re-showing a hidden control on a shared
  edge still reports a named refusal.

- **File → Print writes code to a PDF** (#45).

### Changed

- **Attached automation clients are asked to refresh their tool list after a relaunch** (#7324).
  Claude Code 2.1.346 can discover tools added in a rebuild on its next call. The notice stops once the
  IDE's own session lists the tools. This applies to Debug builds' HTTP automation server, which is
  compiled out of release builds.

- **Start With Full Compile (Ctrl+F5) compiles the whole project before anything runs** (#7311). A procedure that
  doesn't parse, anywhere in the project, stops the start at once, naming its module, as VB6's Ctrl+F5 does. That
  includes a form nothing shows and a class nothing creates. F5 still runs the code that compiles and stops at such a
  procedure only when it's first called. A call to a Sub that doesn't exist is still found only when it runs.

- **At desktop F5, a procedure with a syntax error in its body can wait until its first call** (#7204).
  Other procedures can run in the meantime. When the error dialog appears, Debug pauses on the broken
  procedure's declaration. Made programs still report the error before anything runs.

- **Referenced classes are only needed when the program tries to create them** (#7120). `As New` waits
  until first use. If the class is unavailable, that read, qualified `New` and `CreateObject` name the
  class and point to the open issue for library object creation.

- **32-bit Windows test hosts are large-address-aware** (#7071). They can use up to 4 GiB of address
  space on 64-bit Windows, mitigating the out-of-memory failures tracked in #7023.

### Fixed

- **Run refusals for forms holding a WebBrowser now say it is not implemented yet** (#7443).
  The message names the control and points to the planned Windows COM support (#6995).

- **Graphics methods draw on MDI child forms** (#7435). A child can draw during `Form_Load`, and its
  `AutoRedraw` drawing survives minimizing and restoring the child.

- **`set_breakpoints` names documents edited during an external debug session** (#7403). Its note
  warns that breakpoint line numbers may refer to the code that was running before the edits.

- **Debugger replies stop listing a document once its starting code is restored** (#7395). Undoing
  the edit or cancelling the reset prompt clears the document from the run's changed-documents list.

- **In Debug builds' automation server, `press_key` sends a key to the addressed window when nothing has focus** (#7389).
  A running form with a menu can receive its own key events. The reply says where the key went and how to send it to
  a control. No release contains this server.

- **Escape returns keyboard focus after closing a running form's menu** (#7387). Typing resumes in
  the previously focused control, and the form's `ActiveControl` no longer reports a menu item.

- **Modal forms and MDI child forms receive their own key events when no control has focus** (#7386).
  When no control can take focus, Tab raises KeyDown and KeyPress on the form without moving focus.

- **Single-row Toolbars can run on ordinary forms at Align 0, 3 and 4** (#7378). Unaligned bars keep
  their saved bounds, and left and right bars keep their saved width and follow the client's height.
  Buttons stay in one row and held controls keep their saved positions as the form resizes.

- **Files in `packages` and `Packages` folders can be staged normally** (#7364).
  The tree hygiene check fails when an ignore rule matches a tracked file and warns about
  ignored source files outside build output.

- **In Debug builds' automation server, actions report when a picker refuses an armed answer** (#7358).
  `interact`, `invoke_menu_item` and `press_key` say why the picker answered as cancelled in the action's reply.
  No release contains this server.

- **Wrapping Toolbar geometry reads account for separators and placeholders** (#7356). On the measured
  top Toolbar, narrowing the form can put a separator or placeholder on its own row. Button positions
  and heights reflect the shorter row, while the Toolbar's Height counts it as a full row.

- **Forms raise their own key events when no control has keyboard focus** (#7352). A form with hidden or disabled
  controls, a Label and Line, or only a Timer can now respond to `Form_KeyDown`, `Form_KeyPress` and `Form_KeyUp`.

- **In Debug builds' automation server, `press_key` reaches a window with nothing showing that can take focus** (#7349).
  The reply says when the key went to the window itself. A container whose key targets are all hidden still refuses
  the key and gives a hidden control's path as an example. No release contains this server.

- **Aligned Toolbars follow the width of a running ordinary form** (#7344). Top and bottom bars grow
  and shrink with the client area. Button positions and dimensions and the populated bar's
  `ButtonWidth` and `ButtonHeight` read back VB6's HIMETRIC-rounded twip values (#7345).

- **Toolbars that can host their saved controls open without an unsupported-control warning** (#7342).
  The form designer labels Toolbars that hold controls as view-only when they are outside a control array.

- **A recursive Function goes deeper before Error 28 where the native stack runs out first** (#7315). An
  assignment no longer holds its frame on the stack while a Function call on its right-hand side runs. On a
  4 MB thread, `Down = Down(n - 1) + 1` reached 172 levels where it reached 121 (Linux, Release), and 106
  where it reached 67 (Windows, Debug).

- **Fix a deferred compile error without resetting the run** (#7312). Edit the halted procedure's
  body and continue to run the repaired code with the arguments already evaluated. Changes outside
  the editable lines still offer to reset the project.

- **Saved MSComctlLib Toolbar arrays load on ordinary and MDI forms** (#7310). Top- and bottom-aligned
  elements that hold no controls stack along their edge. Hiding an element closes the gap.

- **A top-aligned Toolbar can hold controls on a running form** (#7309). ComboBoxes and other supported
  windowed controls keep their positions inside the bar on ordinary and MDI forms, including when the
  form widens or a placeholder changes width. Saving the form preserves the Toolbar block.

- **Stopping automation closes every connection the pipe host handed over** (#7287). The host started serving a
  connection before it listed it, and Stop closed only the connections already listed. So a connection served in that gap
  was missed by Stop's own close. The grant still closed it, so the gap was in the host's own promise. The host now lists
  each connection before its work can run, under a lock that Stop also takes.

- **In Debug builds' automation server, `answer_next_file_dialog` refuses a path in HexIDE's profile folder reached
  through a chain of links** (#7265). No release contains this server. The refusal followed a link to its target but not
  the links in that target's own path. So a link whose target passed through another link reached the folder unrefused,
  as did any macOS target spelled through `/var`, which is a link to `/private/var`. On Linux and macOS each link in a
  target is now followed too, and a `..` after one is taken from where that link leads. A profile folder whose own path
  can't be resolved is compared as it is spelled, where it used to be skipped.

- **A running MDI form can have a saved WindowList menu** (#7254). It lists up to nine shown children
  by caption, checks the active child, and keeps the list current as children are shown, renamed or unloaded.
  Choosing a child's entry activates it. More Windows... appears when there are more than nine children.

- **TextBox, CommandButton, OptionButton, CheckBox, ComboBox, PictureBox and Frame report
  `Visible = False` inside a hidden Frame or PictureBox** (#7243).
  Showing the container restores the child's own visibility when all its containing Frames and
  PictureBoxes are visible. [VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/pull/7244).

- **Running MDI forms can load intrinsic controls inside aligned PictureBoxes** (#7242).
  The controls stay in their saved containers, and focus can move between the MDI form and its active child
  without reactivating either form. `Screen.ActiveForm` follows focus.

- **MDI forms saved with `ScrollBars = False` now run** (#7238). Overflowing child windows leave the
  full workspace available with both scroll bars disabled.

- **Empty MSCOMCTL Toolbars load and resize to their measured heights** (#7233). Changing Style updates the
  bar and the MDI workspace without raising Resize. Empty bars with either measured saved ButtonHeight
  also report the corresponding Single value.

- **Ending the automation grant closes the connections it was serving even when the add-in stops first** (#7229). The
  grant closed each connection from a callback that an add-in finishing quickly could unregister before it ran. The pipe
  host also closes a connection as soon as the grant returns it, so the gap was in the grant's own promise. The grant now
  closes the connection itself before it returns.

- **VB6 bracketed bang lookups read keys containing an apostrophe, double quote, question mark,
  backtick, vertical bar or tilde** ([#7225](https://github.com/hexide-io/HexIDE/issues/7225)).
  The bundled language server accepts those keys and reports a syntax diagnostic for an opening bracket
  inside a key.

- **Implicit calls with type characters run user procedures and supported intrinsics** (#7209).
  Binary file statements can read the file number from a class or control property, a class field,
  or a With-relative or nested Type field. A matching `Next t.n` steps the Type field used by For,
  and bracketed bang keys preserve punctuation such as `+`, `/` and `:`.

- **A placed UserControl's Enum can name another module's `Public Const` or `Public Enum` member** (#7208), bare or
  qualified by the module, the project or the Enum, as a class's Enum can. Such a member stopped the project with
  "Constant expression required" when it was the first in the Enum to name something outside the control. VB6 SP6
  measurements in oracle PRs [#7206](https://github.com/hexide-io/HexIDE/pull/7206) and
  [#7218](https://github.com/hexide-io/HexIDE/pull/7218).

- **Five VB6 statement forms now run** (#7207). Both parsers accept `DoEvents%` and
  `Chr$ (13) + Chr$(10)` as call statements, hyphens and dots in bracketed bang keys,
  and a Type field as a file number or a For counter.

- **A running Toolbar paints the button face across its full width** (#7205). The MDI workspace or form colour
  stays below the bar, including when the bar is flat or has no buttons.

- **Disabled captions use a distinct text colour in both high-contrast themes**, with at least 7:1 contrast against the window, control and menu backgrounds (#7195).

- **Running MDI forms can load aligned MSCOMCTL Toolbars and StatusBars** (part of #7191). A Toolbar can span the top or bottom edge and a StatusBar can span the bottom edge, with one aligned control per edge. Hiding or showing either bar updates the workspace while child windows keep their positions.

- **Aligned PictureBoxes follow VB6's Resize order and positioning rules** (#7168). On supported
  ordinary forms, resizing the form or changing an aligned box's visibility in `Form_Load` raises the boxes' Resize
  events before Show. Direct writes to a box's size or position along its edge raise error 387, and Move sets only
  the thickness. MDI form Show and client resizes raise the boxes' Resize events in top, bottom, left order.

- **Ordinary forms lay out PictureBoxes on the right edge and boxes hidden at load** (part of #7168).
  A PictureBox on the form reads its saved Align. A PictureBox inside a Frame reads Align as 0
  and keeps its saved position and size.
  [VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/blob/main/docs/vb6-fidelity-oracle/aligned-pictureboxes-on-an-ordinary-form.md#more-aligned-shapes-on-an-ordinary-form-2026-12-15-7168).

- **Aligned PictureBoxes can share an edge on a running ordinary form** (part of #7168). They stack by
  saved position, resize with the form and close the gap when one is hidden. Showing a hidden box again
  on a shared edge, or moving it across that edge reports a not-implemented error while the resulting order is unresolved.
  [VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/blob/main/docs/vb6-fidelity-oracle/aligned-pictureboxes-on-an-ordinary-form.md#more-aligned-shapes-on-an-ordinary-form-2026-12-15-7168).

- **Print explains when the PDF uses a fallback font for missing characters, and unavailable choices use the theme's disabled text colour** (#7162).

- **Smaller PDFs when printing code or program output** (#7161). Embedded TrueType fonts keep the glyphs used in the document, including characters drawn with a fallback font.

- **Assigning Width on a running ordinary form raises Resize once at 150% display scaling** (#7155).
  Resize runs inside the assignment, even when the window system has rounded the form's height.

- **Running forms paint their in-window menu bars white** (#7154). The bar keeps that colour over any
  `BackColor`, matching the ordinary form measured in VB6 on Windows 10 (oracle PR #7283). MDI forms
  use the same brush.

- **VB6 code can read bracketed bang keys with spaces or a `#` and use array elements as file numbers in file statements** ([#7133](https://github.com/hexide-io/HexIDE/issues/7133)). `rs![Two Words]`, `rs![Item #]`, and `![Two Words]` inside `With rs` read Collection items. `Open`, `Close`, `Get`, `Put`, `Input #`, `Line Input #`, `Print #`, `Write #`, `Seek`, `Lock`, `Unlock`, and `Width #` use the number stored in an element such as `#arr(0)`.

- **An Enum in a placed UserControl can use its own earlier `Private Const`s** (#7130), including flag combinations
  and the implicit values that follow them. A bracketed Enum member such as `[First]` can also be read as `First`.

- **Projects can run past more VB6 designer headers.** Forms and UserControls now parse saved properties
  such as `_Band(0).Cols`, `Name:1` and `Tab(0)ContCtrlCap(1)`. [#7129](https://github.com/hexide-io/HexIDE/issues/7129)

- **Aligned PictureBoxes follow a running form as it resizes** (#7126). On ordinary forms with the
  measured layout, the top and bottom boxes span the client, the left box fills the space between
  them, and Resize events run in the order measured in oracle PR #7166.

- **A project opens when an MDI form's `.frx` is missing or lacks a record the form cites** (#7122). It used
  to stop at open with an unhandled error. HexIDE now reports each affected property and keeps the form read-only.

- **`dump_visual_tree` keeps the same path for compiled text bindings as their values change on
  Avalonia 12.2.1** (#7087).

- **`set_window_state` refuses activation when the desktop lifetime is gone, instead of throwing** (#7086). It now
  checks the application lifetime's type before reading its windows, which Avalonia 12.2's analyzer AVA2003 requires.

- **Opening a form in the designer preserves its controls' saved positions and sizes** (#7085).
  Rendering leaves omitted geometry unset and keeps the form clean until you edit it.

- **An array too big to hold raises "Out of memory" before the array is allocated** (#7047). A `ReDim`,
  a `ReDim Preserve`, or a `Get` from a file whose few bytes claim a huge array, could exhaust the IDE's
  memory and take unsaved work with it. A Random `Get` whose record runs out now keeps the array's new
  bounds, as VB6 does. A fixed-length String's width and a Type's fields count towards the estimate, so a
  large array of either is refused too.

- **ByRef writes reach indexed fields of a Type** (#7037). Passing an element of a Type's array field or
  a field of an element in an array of Types lets the procedure update the original value, including
  through a leading dot in a `With` block.

- **A run refusal that names only controls HexIDE leaves out by design no longer says "yet"** (#7025). A form
  holding a WebBrowser now stops under "HexIDE does not run this:", in every shipped language, rather than
  "HexIDE does not implement this yet:". A refusal that also names a control HexIDE will model keeps the old
  heading. The made program says the same.

- **A long menu caption from a form's `.frx` keeps up to 235 bytes** (#7021). HexIDE loads and saves the
  longest prefix that fits in the form's code page, preserving whole characters as VB6 does.

- **`Get` into a locked dynamic array of user-defined records raises error 10 and leaves the array intact** (#7008).
  A Random `Get` advances to the next record. In the measured Binary cases, `Get` with an explicit position
  advances to LOF + 1, and `Get` without one leaves the position where it was.

- **`For Each` over a single control raises a trappable run-time error** (#7006). VB's `On Error` can
  handle error 438, "Object doesn't support this property or method", and keep the program running.

- **Run refusals for forms holding a WebBrowser explain why** (#6991). The message names the control
  and points to the decision to exclude Internet Explorer's web browser control (#1081).

- **Make refuses program names ending in `.dll`** (#6973). File → Make and Make Project Group explain the
  name conflict before writing anything, so the program cannot overwrite its own project archive or an
  existing DLL at that path.

- **On Windows, FontName takes every font Screen.Fonts lists** (#6968). Vertical `@` fonts, names such as
  `Arial CE` and `Segoe UI Light`, symbol fonts and many East Asian fonts gave "Invalid property value", so a font
  picker filled from `Screen.Fonts` stopped at its first choice. VB6 takes all of them.

- **Index a form's control array through a bang selector** (#6965). `frm!Text1(0).Top` and `!Text1(0).Top`
  inside `With frm` now parse and reach the indexed control. Assigning to `!Text1(0)` writes the element's
  default property.

- **Forms with designer properties named `Scale`, `Circle`, `PSet` or `Currency` can run** (#6962).
  These names also parse in nested `BeginProperty` blocks, including on carried controls.

- **Code that reads a list's items parses quickly** (#6961). A line such as
  `cnt = Val(Mid$(Lst.List(i), InStr(Lst.List(i), ":") + 1))`, or an `If` testing `obj.Items(i).Visible` beside other
  calls, made the fast parse give up on the whole module, so 40 such `If` blocks took 3 to 7 seconds to parse in the
  language server and before F5 started. They take milliseconds now.

- **Code with many calls parses quickly again** (#6960). Since 0.9.0, every argument list cost a full-context
  prediction on each parse, so 40 `MsgBox` lines took 1 to 2.6 seconds to parse, in the language server and before
  F5 started. They take a few milliseconds now, and calls nested a dozen deep still parse in under a second.

- **A VB6 project's name can qualify assignments to public module variables and calls to functions without parentheses** (#6952).
  For example, `Project1.Value = 11` updates the module's variable, and `x = Project1.Fn0` calls the function.
  [VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/pull/6982).

- **`Len` returns the declared size of nested and With-relative Type fields** (#6947). A public
  field or Property Get of any numeric type, read through a typed class reference, now raises VB6's
  “Variable required” error when the call runs, and a String or Variant one keeps its text's length.
  A LongLong member is refused as unmeasured (#7031).

- **`Len` returns the byte size of a typed scalar variable when it is qualified or in parentheses** (#6940).
  It also uses the declared type of a direct Type field or an element of a local or module array. A public
  Long field read through a typed class reference raises VB6's "Variable required - can't assign to this
  expression" when the call runs.

- **A Toolbar button sizes a tab in its caption using the caption font** (#6936).
  Each tab contributes its glyph's width, so the button width follows the font.

- **`Print` accepts a With-relative output item with no intervening space** (#6926).
  Both parsers read `.In1.X` as the first item in `Debug.Print.In1.X`, `Form1.Picture1.Print.In1.X;`
  and bare `Print.In1.X;`. `Debug.Print` prints the field's value from the current `With` target.

- **`interact expand` opens a context menu where a right-click on its control would** (#6924). A menu left at the
  pointer placement used to open at the window's top-left corner, since `expand` has no pointer. It now opens at the
  control's centre, and the reply says so. The menu's own placement settings are restored when it closes.

- **With-relative VB6 For loops support numeric and Variant array elements and member names on `Next`**
  (#6920, #6964). The interpreter steps the original counter, evaluates its index at each `Next`,
  and reports the measured VB6 compile errors for invalid counter selectors or mismatched names.

- **Assigning a number, Boolean, Date or Empty to a form's or control's `Font.Name` now uses its text value.**
  Null and Error raise Type mismatch and leave the font unchanged, as in VB6. ([Part of #6873](https://github.com/hexide-io/HexIDE/issues/6873))

- **VB6 code can qualify calls and assignments with its own project name** (#6866).
  `Project1.Module2.Bar` calls the procedure, including inside a `With` block, and
  `Project1.Module2.Value = 11` updates the module variable. Calls such as `Project1.Bar`
  and `Project1.Fn(4)` work without the module name, and `New Project1.Class1` creates the class.

- **Report a missing OLE Automation reference when declaring a variable as `OLE_COLOR`, `OLE_HANDLE`,
  `StdFont`, `StdPicture`, `Picture`, `Font`, `IPictureDisp` or `IFontDisp`.** When the project's reference
  list is known and omits OLE Automation, the declaration raises “User-defined type not defined” as it
  executes. [#6864](https://github.com/hexide-io/HexIDE/issues/6864)

- **Add File and reload preserve ANSI companion text in forms, UserControls and PropertyPages** (#6832).
  Text in `.frx`, `.ctx` and `.pgx` records uses the same code page as the designer file, just as when
  opening its project.

- **Class instances enforce Private and Friend visibility on calls and property reads** (#6826). Calls
  and reads through `Object`, `Variant` or `CallByName` raise error 438 for those members. An early-bound
  Private call or read from outside the class or through `Me` reports "Method or data member not found"
  when the statement executes. Friend members remain available through the class's own type within the project.

- **With-relative VB6 For counters support array elements and nested fields** (#6804). Each Next
  resolves an indexed counter again, and counters inside nested With blocks use the same rules as
  plain counters. Invalid counter fields and object members report the measured VB6 compile errors.

- **A TextBox drawn in the designer can be made multi-line** (#6775). Its Properties window lists MultiLine,
  and a save writes `MultiLine = -1 'True` as VB6 does. A file's MultiLine line written another way than VB6 writes it
  is kept as it was.

- **Unreadable `.frx` properties show a read-only `(binary)` value in both Properties window tabs** (#6731).

- **A two-column ListBox fits its height to whole rows on load** (Part of #6665). A single-select 3D
  ListBox directly on a form, with IntegralHeight enabled and regular MS Sans Serif 8.25, loads
  and saves a Height of 1000 twips as 840.

- **Make with VB6 uses the project type's output extension when `ExeName32` is absent** (#6654). It finds
  `.dll` and `.ocx` outputs for replacement prompts. File > Make and Make Project Group refuse library
  and control projects and suggest Make with VB6 when it is available. Make Project Group continues after
  each skipped project. Run with VB6 directs library and control projects to Make with VB6.

- **Forms with a menu named `Circle` pass syntax checking** ([#6543](https://github.com/hexide-io/HexIDE/issues/6543)).
  The interpreter and bundled language server accept `Circle`, `Scale` and `PSet` as control names in the form header.

- **A running PictureBox or Image keeps the Picture object assigned by Set** for a single-frame GIF
  without transparent pixels from LoadPicture (part of #6531). Assigning that GIF to DragIcon raises
  error 380 and keeps the previous picture. Measured in VB6 SP6
  ([oracle PR #7009](https://github.com/hexide-io/HexIDE/pull/7009)).

- **A twinBASIC project's synced source folder can be adopted across Windows, Linux and macOS** (#5335).
  HexIDE writes the same manifest line endings on each platform.

- **VB6 projects can start on an MDI child form** (part of #5313). MDI forms honor the saved and run-time
  `AutoShowChildren` value. Showing a child also brings its hidden parent back into view.

- **Variant fields in a Type retain arrays through Binary and Random Get and Put** (#4925). Indexed
  field assignments follow the measured scalar errors and default properties. The measured stdole
  aliases work in Type array fields and report the object-reference compile error on Put.

- **A placed UserControl's Enum member now reads the project's constant when its name also matches a library
  constant** (#4914). The measured bare and qualified names resolve to the project's Const or Enum member.

- **Giving a built-in object an index now reaches its default member** (#4906). This replaces the
  spurious “Sub or Function not defined” error for the measured StdFont, form, control, App, Screen,
  Err and Clipboard cases.

- **Financial calculations handle long schedules and more rate edge cases** (#4883). Measured
  long schedules match VB6’s results and error numbers. DDB handles zero and negative bases
  in periods 1 and 2, MIRR raises error 5 for a negative radicand, and IPmt and PPmt handle the measured
  cases at a rate of -1.

- **Toolbar image-list assignments report the measured VB6 errors** (part of #4407). Non-object
  Variants raise 424 through a named Toolbar and 13 through an Object or Variant receiver. Populated
  alternate lists bind at any size that matches the normal list, and empty alternates report the error
  for whether a normal list is bound.

### Security

- **On Linux and macOS, saving a file into a project's folder no longer contacts a host named by a link in that folder** ([#7215](https://github.com/hexide-io/HexIDE/issues/7215)). After a save HexIDE tidies the older recovery copies it keeps beside the file, and the folder listing it tidied with asked each link in the folder where it leads. So a link to a path under an automounted network folder, such as `/net/<host>` where a hosts map is enabled, had the computer contact that host on each such save: the marker each source-folder sync writes into the `.hexide` folder, a project's user sidecar, a `.twinproj` archive, a related document, and the automation server's writes in development builds. The listing now reads each entry's own type and asks a link nothing. A link named like a recovery copy is no longer counted among the copies kept or removed, on Windows too, since it isn't a copy HexIDE made.

- **On Linux and macOS, three more checks that refuse a link no longer contact the host it names** ([#7189](https://github.com/hexide-io/HexIDE/issues/7189)). Reading a link's attributes there also reads its target, so a link to a path under an automounted network folder, such as `/net/<host>` where a hosts map is enabled, had the computer contact that host before the link was refused. That held for a profile's file references (its theme, keymap, settings defaults and language overrides), for the staging folder HexIDE prepares for the twinBASIC compiler, and for the automation server's write check in development builds. Each now reads a link as a link and asks nothing of its target. The staging folder's cleanup also refuses a link to a file, or a dangling link, in the folder's place, on Windows too, where before it left them.

- **On Linux and macOS, opening a project no longer contacts a host named by a link in the project's folder** ([#7188](https://github.com/hexide-io/HexIDE/issues/7188)). .NET's folder listing asks each link it lists where it leads, so a link beside a project file to a path under an automounted network folder, such as `/net/<host>` where a hosts map is enabled, had the computer contact that host each time the project opened and each time Synchronize source folder ran. The same held for a link inside the projected folder, the sync's control folder or a legacy folder. HexIDE now lists these folders by reading each entry's own type, and asks a link nothing. Windows, whose listing never followed a link, is unchanged.

- **On Linux and macOS, Synchronize source folder no longer follows a link it is about to refuse** ([#7175](https://github.com/hexide-io/HexIDE/issues/7175)). When a folder or file the sync manages had been replaced by a link, the sync refused it, but first read through it once. A link to a path under an automounted network folder, such as `/net/<host>` where a hosts map is enabled, therefore had the computer contact that host before the refusal. The sync now reads such a path as a link first, which doesn't follow it, and checks each file before asking whether it exists. A link inside the projected folder itself is still read once, by .NET's folder listing ([#7188](https://github.com/hexide-io/HexIDE/issues/7188)). Windows, which never followed these links, is unchanged.

- **Six more places no longer ask whether a member's file exists through a folder that became a link to another computer** ([#7147](https://github.com/hexide-io/HexIDE/issues/7147)). A member's folder swapped for a link to a share after its project loaded had Windows connect to that computer when a related document was opened or searched by Find, when the file watcher saw a change in the moved folder, when Reload or Keep was chosen in the changed-on-disk dialog, and when a project opened with crash-recovery work naming a member the load had just refused. Each now asks only about a path that stays on this computer, or on the share the project was opened from, and treats any other as absent. A related document refused this way opens with the reason shown in place of its text.

- **Synchronize source folder no longer reads through a linked folder before refusing it** ([#7146](https://github.com/hexide-io/HexIDE/issues/7146)). Its check for links read each managed path's deepest part first, so a folder such as `.sync` or `.manifests` replaced by a link to another computer was contacted before the link was refused. The check now reads from the root down and stops at the first link. A link at one of the older layout's folder names, `.twinproj` or `.twinproj-sync`, was looked through without being refused, and the sync then reported success; such a link is now refused before anything is read through it.

- **A shared protocol capture no longer carries a debug session's launch configuration** (#7118). The
  `launch` object from a launch file can hold an environment variable, an argument or a token, and in an
  armed session it went out as written in an exported conversation and in the inspector's copy, apart from
  `path` fields. Each value is now replaced by a made-up name, the same one wherever it appears. The field
  names and `true`/`false` values are kept, so you can still see what was set. A `launch` that was cut short
  is left out of the export.

- **An unarmed capture keeps `initialized` only from the side that sends it** (#7115): the client for a
  language server, the adapter for a debug session. A language server sending one would otherwise have had
  its content kept without arming.

- **A shared protocol capture no longer carries a server's configured settings** (#7114). A language
  server's `initializationOptions` and `settings` in `lsp-servers.json` can hold a token, and they went out
  as written in an exported conversation and in the inspector's copy. Each value is now replaced by a
  made-up name, the same one wherever it appears. The setting names and `true`/`false` values are kept, so
  you can still see what was set. A message carrying them that was cut short is left out of the export.

- **The protocol capture keeps no document's text unless you arm it** (#7066). It used to keep a
  connection's first eight messages whole, armed or not, and a language server starts when the first
  document of its language opens, so they held that document's text and address. Unarmed, a connection now
  keeps only its handshake: `initialize`, the reply and `initialized`. A debug session likewise keeps
  only its handshake, and not `launch` or `attach`, which carry the program's path, arguments and
  environment. The handshake still names the workspace's folders. Everything else keeps its envelope.

- **The add-in consent dialog wraps its verdict and title lines** (#7022). They ran off the dialog's right
  edge, so an unrecognised root's fingerprint, the value the dialog asks you to compare, was cut off, and so was
  part of the unsigned verdict in some languages.

- **The add-in consent dialog says what an allowed add-in can do** (#7020). Its warning named only your files and
  the network. It now says an add-in at full access can also change your settings and download and run other
  programs, in every shipped language.

- **The automation tools no longer answer a security prompt or turn on a security grant** (#6996). The answer to
  these is the person's:
  - Run's question about code from outside this computer;
  - an add-in's consent;
  - a language server's launch or file write;
  - a save outside the project, or a program folder on another computer;
  - AI Chat's approval of an edit, a run or a server tool, and its privacy notice.

  `interact`, `press_key` and `type_text` refuse them, and the tools that only look still show them. The tools also
  refuse to tick Start Automation or load unsigned add-ins, to enable an add-in, or to change a server's AI Chat tools
  choice. Narrowing any of these is still allowed. `answer_next_file_dialog` refuses a path in HexIDE's profile folder.
  This stops a client misled by what it read from approving a consent in one call. It isn't a sandbox: a client that
  writes code and runs it runs as you, which turning automation on accepts.

- **Starting an external debug session asks about the loaded projects' downloaded code** (#6987). It used to ask only
  when the launch file itself was marked as downloaded, so a project whose files came from outside this computer could
  run through a local launch file unasked, where F5 and an add-in's launch both ask. The launch file and the loaded
  projects' files are now asked about together, in one question, and a Yes holds for the session as F5's does.

- **The foreign language-server test harness pins `css-what` to 8.1.0** (#6984), fixing three moderate advisories.

- **Add File no longer follows a carried member's path to another computer** (#6908). Checking whether the picked file
  was already carried made every member's path full in a way that read through a folder that had become a link to another
  computer since the project loaded, which could make Windows offer it the signed-in account's credentials. Paths are now
  compared by their text, with short names expanded only where a path stays on this computer or the project's share.

- **A workspace file HexIDE writes for a language server leaves out a member whose folder has become a link to another
  computer since its project loaded** (#6908). Working out the member's path for the file followed the link to that
  computer as the server started, before HexIDE asked whether it may write the file, which could make Windows offer the
  host the signed-in account's credentials. Every provider is now handed only the members that stay on this computer or
  the project's share.

- **An external debug session no longer follows a project member's path to another computer** (#6908). Starting a
  session with a breakpoint saved in such a member, the gutter asking for the session's breakpoints, and Run To Cursor
  each made the member's path full in a way that read through a folder that had become a link to another computer since
  the project loaded, which could make Windows offer it the signed-in account's credentials. Each now works the path out
  by its text, and expands a short name only where the path stays on this computer.

- **Recovering unsaved work judges a document's path before following it, when its folder has become a link to
  another computer since the work was backed up** (#6908). Listing the work in Recover Unsaved Work, and restoring a
  document the project no longer holds, each asked about such a path in a way that followed the link to the host, which
  could make Windows offer it the signed-in account's credentials. Such a document is now treated as a missing file:
  its backed-up work is restored as a document of its own.

- **Restoring a never-saved project from crash recovery no longer follows a member's path to another computer** (#6908).
  Rebuilding the project asked whether each member's file still existed, which read through a folder that had become a
  link to another computer while the IDE was down, and could make Windows offer it the signed-in account's credentials.
  The path is now judged first, and one that leads off this computer is taken as a file that isn't there.

- **Matching a language server's or debug adapter's location to a project's documents no longer follows a member's
  path to another computer** (#6908). When a location names no loaded document exactly, such as a definition in a header
  the project doesn't hold, HexIDE compares it with each document through their links. A member whose folder had become a
  link to another computer since its project loaded was followed to that computer, which could make Windows offer it the
  signed-in account's credentials. Paths are now compared through links only while both stay on this computer or the
  project's share.

- **More places judge a member's path before following it, when its folder has become a link to another computer
  since the project loaded** (#6908). Reopening a project's saved tabs, a language server's start, and the question a
  project group asks before saving a shared file each asked about such a path in a way that followed the link to the
  host, which could make Windows offer it the signed-in account's credentials. Each now judges the path by its links
  first, or works it out by its text.

- **Make with VB6 now asks before building a project with code from outside this computer** (#6812). VB6's compiler
  may run a project's code while it makes it, such as a UserControl's, so the same question Run with VB6 and F5 ask
  comes first, and a No builds nothing.

## [0.10.0] — 2026-12-14

### Added

- **Load UserControl array elements that contain project UserControls** (#6685). The inner controls
  start from their saved properties and show before the outer element. When the form unloads,
  the inner controls run `Hide` and `Terminate` after the outer element terminates.

- **`LoadPicture` loads monochrome cursor images as icon pictures** (#6478). It selects the first
  32×32 image, or the first image when there is no 32×32 entry, and keeps the selected image's size.

- **VB6 programs can set and read a form's MouseIcon** (#6401). `Set` and `Let` accept icon pictures
  and empty pictures, including `LoadPicture()` in `Form_Load`. Assigning the picture leaves
  `MousePointer` alone. [VB6 SP6 measurements](https://github.com/hexide-io/HexIDE/pull/6477).

- **Run VB6 `Sub Main` projects unattended with `HexIDE.Standalone --headless`** (#6390). Pass `--command`
  to supply `Command$`. The runner works without a display and reports failures with a distinct exit code
  and one line on stderr.

- **Run standalone VB6 MDI forms** as a startup form or from your program, with their own window,
  lifecycle events, and MouseIcon property. MDI children and saved menus or controls report a
  specific refusal. [Part of #5313](https://github.com/hexide-io/HexIDE/issues/5313).

- **Saved VB6 OLE containers open as editable controls** (part of #858). The designer draws the
  empty container with its sunken edge, and empty containers run with the measured VB6 defaults
  and errors. HexIDE preserves embedded records when saving and stops at run-time operations
  that require the embedded or linked object.

- **Run VB6 forms that use DriveListBox, DirListBox and FileListBox** (#164). The controls
  list drives on Windows and browse folders and files at run time, including the
  Change and PathChange events that connect the lists.

### Changed

- **An Animation opens a clip whose chunks run past the frame, or are too short,** as VB6 does, instead of raising 35752
  (#6471). Such a chunk ends its own frame's decode, keeping what it drew; what VB6 draws for one is unmeasured.

- **The provider spells a position in the Properties window, not the IDE** (#6414). `IDesignPositions.Shown` now answers an optional `Text` beside the value and unit: the spelling the Properties window shows in place of the number. The Basic provider answers VB6's exponent form for a whole-twip position from 100000 to 999999, such as `2.45745e5`, so the IDE no longer applies that VB6 rule itself, and Core no longer holds it. The IDE shows a text only where it reads as exactly the answer's value. Otherwise it logs the text and shows the number. Positions show as before.

- **Procedure Attributes sets a property page on a public variable in a PropertyPage module** (#6356). It writes
  `VB_VarProcData` as in every other module kind, as VB6 6.00.9782 (SP6) does there (measured in oracle PR #6375).
  It used to refuse it, as unmeasured.

- **The Object Browser's VBA library comes from the Basic provider** (#6215). The provider asks `vb/builtinSymbols` of
  its own server and lists the answer through `IHexIdeHost.RegisterObjectBrowserLibrary`, and the IDE no longer sends
  the request itself. A server that fails shows the failure under VBA, as text, and one that doesn't answer within
  15 seconds says so, instead of leaving the library loading.

- **Procedure Attributes descriptions follow the document's code page** (#6196). On code page 932 and
  single-byte code pages, the dialog drops unrecognized backslashes on load and preserves additional
  control characters when writing descriptions. The 254-byte limit on code page 932 writes `・` where
  the cut splits a two-byte character.

- **Pure.DI 2.5.11** lets independent singletons initialise concurrently while preserving the IDE's dependency graph (#5809).

- **Updated the IDE's Dock packages to 12.1.5** (#5455).

### Fixed

- **Menus keep their place when saving a form or UserControl that contains a project UserControl** (#6925).
  Windowless controls still sort after windowed controls, but a Label written before the menus now stays before
  them, as VB6's own save keeps it (oracle PR #6927).

- **Inside `With`, `Print` can start with a With-relative chain** (#6921). `Debug.Print .In1.X`, and
  `.Arr(2).X` or `.In1.X + 0` in its place, print the field instead of stopping with "Method or data member
  not found". The same applies to a control's `Print`, such as `Picture1.Print .In1.X`.

- **Saving an opened VB6 project with neither `Startup=` nor `IconForm=` writes both settings when startup resolves to a form.**
  `IconForm=` names that form and appears immediately above `Startup=`, as measured in VB6 SP6. ([#6863](https://github.com/hexide-io/HexIDE/issues/6863))

- **A StatusBar saves its pointer, font and drop mode after its panels.** When present, HexIDE
  writes `MousePointer`, the `Font` block and `OLEDropMode` in the order measured in VB6 SP6.
  ([Part of #6861](https://github.com/hexide-io/HexIDE/issues/6861))

- **Saving a VB6 form writes a RichTextBox's `FileName` immediately before `TextRTF`** (#6860).

- **Form saves put `MaxButton` before `MDIChild` and `OleObjectBlob` before `OLETypeAllowed`**, matching
  VB6 SP6 ([#6859](https://github.com/hexide-io/HexIDE/issues/6859)). The form writer sorts these property
  runs by name without regard to case.

- **VB6 forms, UserControls, PropertyPages and projects opened with LF line endings save with CRLF throughout** (#6858).
  Designer files convert code line endings when opened and stay unedited until you make a change.

- **A carried DTPicker names the control and property when it cannot load a saved value** (#6824).
  Unsupported properties such as `Tag` and `CustomFormat` report the pending file support, and malformed
  geometry or tab-order values report that a number is required.

- **`Screen.FontCount` and `Screen.Fonts` use Windows' screen font list** (#6818). VB6 programs
  can fill a list with the same font families in the same order in the IDE and in both standalone
  runner modes. The list includes raster fonts such as System.

- **The VB6 interpreter accepts `OLE_COLOR` and `OLE_HANDLE` as scalar fields in a `Type`.** They read and write as signed `Long` values, including a field declared `As stdole.OLE_COLOR`. [#6817](https://github.com/hexide-io/HexIDE/issues/6817)

- **Form code can assign members on an unqualified `Font`** (#6816). Assigning `Font.Name` on a form or control
  uses the font Windows realizes, including its size, weight and charset. On other platforms, the assignment
  accepts an installed family name without changing the other font members.

- **VB6 control arrays support `.Item(i)`** ([#6815](https://github.com/hexide-io/HexIDE/issues/6815)).
  It selects the same control as `ArrayName(i)` for property reads, assignments and method calls.

- **`Load` of a UserControl array element uses the live template** (#6800). The template's
  `WriteProperties` supplies the new element's `ReadProperties` with Integer, Long, String,
  Boolean, Single, Double, Currency, Date and Null values, Byte as Integer, and Empty as an
  empty String. It copies Fonts and Pictures at write time. `Resize` runs next, with the
  template's current position and size, while the new element is still hidden.

- **A carried FlatScrollBar with `Tag` or `ToolTipText` saved as a `.frx` reference now reports the
  unreadable property when code reads it or a hover would show it** (#6782). Assigning a new value
  in code clears the refusal.

- **VB6 form companion text keeps the form's ANSI encoding** (#6771). Text records count bytes for
  their lengths and the 131-byte save threshold. Menu captions now load from companion records
  and save there at that threshold or when an ASCII caption contains a line break.

- **The form designer trims long captions with an ellipsis** (#6764). The frame follows the client
  width, and the caption fits in the space before the caption buttons.

- **A single-line TextBox companion record that would put a NUL in the form file now leaves Text
  unset and holds the form unsaveable** (#6750).

- **Saving a VB6 form preserves outer dimensions when client dimensions are absent** ([#6736](https://github.com/hexide-io/HexIDE/issues/6736)). If you resize an axis held this way, the save names the form and asks you to undo the resize before writing any files.
- **VB6 forms with outer dimensions open and run at their derived client size in more window frames** ([#6736](https://github.com/hexide-io/HexIDE/issues/6736)). If HexIDE still cannot determine the client size, it stops when the form loads and names the form and the unmeasured case.

- **Running MDI forms report VB6's errors for early-bound drawing, `Scale` and member `Set Font`** (#6734).
  `Line`, `Circle`, `PSet`, `Scale` and member `Set Font` report "Method or data member not found".
  Assigning `ScaleHeight` reports the restricted-function compile error early-bound and raises 383 late-bound.

- **Unreadable `.frx` text stays unset in the form designer** (#6731). The runtime names the control,
  property and cause when it refuses unreadable text. Long or multi-line Label captions with text outside
  ASCII stop the run at load. `Tag` and `ToolTipText` stop it only when read or shown. Dropdown Lists
  still ignore saved `Text` at run time.

- **Forms with a TextBox companion record over 65,535 characters now refuse Save and Save As** (#6724).
  This preserves the original files and avoids writing quoted line breaks that VB6 cannot load.

- **IDE event subscriptions can be added and removed safely while events are being published** (#6723).
  Each publication calls subscribers at most once and skips any handler removed before its turn.

- **Project and group saves leave unchanged forms and modules alone** (#6711). Their source and companion files keep their original bytes and modification times, even when HexIDE would normalise them on a member's own Save or Save As.

- **The IDE and standalone runner check that Skia's default font family is stable at startup** (#6706).
  They use the family after two consecutive valid reads agree, reducing the chance that a garbled name
  prevents text from drawing. If no reads agree, Avalonia selects the default as usual and the startup
  log records the shape of each read.

- **A loaded FileListBox fits whole rows** (#6700). A 3D FileListBox directly on a form in regular
  MS Sans Serif 8.25 loads at the height VB6 saves, so a saved `Height` of 1000 twips loads and
  saves again as 870 twips.

- **Long VB6 Label captions and captions with line breaks now show in HexIDE** (#6687). Supported captions
  of 131 characters or more or with a line break save to the `.frx` companion.
- **Long VB6 form and control captions, tooltips, tags and editable ComboBox text now load from the
  companion file** (#6687). Supported values with a line break or at least 131 characters save to the
  companion again.
- **VB6 form saves refuse line breaks or NUL characters that would be written inside quotes** (#6687).
  The warning names each affected property and leaves the project files untouched.

- **Single-line TextBox text containing a line break saves to the form's `.frx` companion** (#6683).
  The `.frm` cites the record with `$`, and the record preserves CR and LF exactly as set.

- **Run `With`-relative `For` loops on more VB6 record fields** (#6679). Integer, Byte, Single, Double,
  Currency, Date and Variant fields can now be counters. These fields and Long fields resume after a
  header error as plain counters do. Boolean and variable-length String fields and project class members
  report VB6's compile errors.

- **Narrow VB6 ListBoxes load and save at their measured minimum width** (#6649). The minimum depends on
  the font and appearance. A saved width that already rounds to the minimum keeps its original twips.

- **Make with VB6 and Run with VB6 use the project file's name when `ExeName32` is missing** (#6647).
  A Standard EXE project saved as `P.vbp` builds and runs `P.exe` even when its `Name` is `Pnm`.
  Make Project Group uses the same stem for its executable and archive.

- **Running MDI forms reject `Scale` and `Set … .Font = …`** (#6637). Late-bound statements raise
  error 438. Unmeasured early-bound statements report a refusal before changing the window.

- **A class `Property Let` with one Optional index works alongside a getter** (#6633).
  Each `Property Let` and `Property Get` uses its own index declaration, including its own default.

- **Late-bound `Print` reaches the form's Print method** (#6632). On a plain or MDI form held in
  `Object`, it reports the existing Print implementation gap (#989) and stops the run.

- **A queued panel-layout save can no longer overwrite newer changes** (#6621). Restarting the IDE
  restores the layout saved on close or after a layout switch. Reset Window Layout discards queued saves
  of the old arrangement.

- **Property assignments with one Optional index bind the assigned value to the last parameter** (#6616).
  For class `Property Let` and `Property Set` and standard-module `Property Let` without a matching
  getter, an omitted index takes its declared default or is missing for a Variant without a default.

- **A placed UserControl's code can read `Extender.Name` and `UserControl.Extender.Name`** (#6608).
  Both spellings also expose an array element's `Index` and the control's `Width` during its creation
  `Resize`. Unimplemented extender members report #6701.

- **Early-bound access to unimplemented intrinsic control members reports the class and member** (#6607).
  This covers `Frame.hWnd` and `TextBox.hWnd`, including through a typed TextBox parameter. A member
  the control lacks reports “Method or data member not found”.

- **File numbers can use a variable with a type-declaration character** (#6606). The interpreter and VB6 language server recognise forms such as `Open … As #f%`, `Print #f%, …`, `Get #f%, …` and `Close #f%`.

- **A comment can follow the last `End Sub` or `End Function` in a VB6 file** (#6605). The
  interpreter and the language server accept it before end of file or trailing blank lines.

- **Run more `With`-relative VB6 statements** (#6604). A Long field of a record can be a `For` counter,
  a `With`-relative member call can take leading-dot arguments, and `!Text1.Text` inside `With Me` and
  `Me!Text1.Text` reach the form's control for assignment. The bundled language server accepts the same syntax.

- **Continued VB6 declarations can start the next line with `As` or `Alias` in column 0** (#6603).
  The interpreter and bundled language server accept the continuation as separating whitespace.

- **VB6 keyword names work in procedure calls, labels and event raises** (#6602). The interpreter and the
  bundled VB6 language server accept calls to a project's `Access` or `Text` Sub or its `Beep` with
  arguments. They also accept `GoTo Begin` with a `Begin:` label and `RaiseEvent Error$(7)`.

- **A parameterless VB6 `Declare Function` can be called in an expression without parentheses** (#6601).
  Both forms now report the same missing-library error or native-call refusal.

- **Optional parameter defaults in property headers pass the interpreter's dialect check** (#6600).
  Getters use the default when the caller omits the argument. Indexed `Property Let` and `Property Set`
  on forms still report the interpreter's existing limitation.

- **VB6 names can contain all Windows-1252 letters** (#6599). The interpreter and bundled language server
  accept names such as `Mañana`, and `Remñx` stays an identifier.

- **Running MDI forms use VB6's MDIForm member list** (#6590). Form-only members such as `Cls`
  and `KeyPreview` now raise error 438 through an `Object` and report a compile error when
  accessed early-bound. Assigning `ScaleWidth` through an `Object` raises error 383 and keeps
  the previous value.

- **Nested project UserControls run their lifecycle events and deliver events to the outer control** (#6584).
  Projects opened from disk and `.ctl` files reread in the IDE resolve the placed controls regardless of
  `.vbp` order. Inner controls read their saved properties before the outer control's `ReadProperties`, show
  before its `Show`, and terminate after its `Terminate`.
  HexIDE preserves placements beyond its limits of 24 UserControl levels and 10,000 controls made by expanding
  project UserControls. When opening or running a project, HexIDE names the limit the placement exceeds.

- **Saving a VB6 form omits `Enabled` on a pasted RichTextBox whose source had `Enabled = -1 'True`** (#6582).
  This applies to both copy and cut. A box loaded from the form keeps its original line.

- **Saving a VB6 form writes a RichTextBox's `MouseIcon` after `TextRTF` and before `Font`** (#6571).
  The companion writes the unchanged icon record after the RTF record.

- **Form saves use VB6 SP6's exponent spelling for large Single values** (#6570). A RichTextBox's
  `RightMargin` now saves as a Single, so `1e7` and `2.00000e5` keep their spelling. A ProgressBar's
  `Max` uses the same rule, writing `100000` as `1.00000e5`.

- **Saving a form keeps an InvisibleAtRuntime UserControl's Index, Tag and own properties** (#6564).
  Its own property lines stay after the extents, and pictures keep their records in the .frx companion.

- **A placed project UserControl exposes its own members through `.Object`**, including names it shares
  with the extender (#6561). A late-bound statement call through `.Object` raises error 438 for a
  missing, Private or Friend method. `MousePointer`, `KeyPreview` and `RightToLeft` read from the
  control when it declares them and report a missing member otherwise (#6562).

- **A placed project UserControl's events reach its form's handlers** (#6556). Delivery starts at
  Form_Load, or after Load returns for a new array element. Array events pass the element's Index first.

- **Forms can use a placed project UserControl's Public properties, methods and variables** (#6555).
  Each instance keeps its own state, including in control arrays. Extender properties such as Tag
  still take precedence, and `TypeName` returns the control's module name.
  A setter can call `PropertyChanged` at run time without firing `WriteProperties`.

- **Re-saving a VB6 form preserves its StatusBar font** (#6554). Inherited fonts stay implicit, and
  explicit fonts keep their GUID and fields after `Panels`, including MS Sans Serif 8.25.

- **A control deleted or cut from inside a Frame or PictureBox that stays is no longer saved** (#6553). The save
  wrote it back from its container, so it returned when the form was reopened.

- **The bundled VB6 language server accepts modified function-key shortcuts in form menus** (#6542).
  A line such as `Shortcut = ^{F9}` now parses as part of the form header.

- **ListBoxes in Small Fonts 6.75, 5.25 or 3.75 and Times New Roman 18 load and save at whole rows** (#6540).
  Checkbox rows have a 13-pixel minimum, measured in VB6 SP6 ([#6518](https://github.com/hexide-io/HexIDE/pull/6518)).

- **Timer, ImageList and CommonDialog keep their place among windowed controls** (#6536).
  In containers without carried controls, the designer stacks their icons in that order and
  writes their blocks ahead of windowless controls such as Labels when an edited form is saved.

- **A pasted project UserControl takes the next `TabIndex` after the highest on the form** (#6535).

- **A running PictureBox or Image keeps the Picture object assigned by Set** for a BMP, ICO, 1-bit
  cursor, JPEG or empty Picture from LoadPicture (part of #6531). Its DragIcon starts as an empty
  Picture and keeps an assigned icon, 1-bit cursor or empty Picture by reference. A bitmap or JPEG
  assigned to DragIcon raises error 380 and preserves the previous picture. Measured in VB6 SP6
  ([oracle PR #6578](https://github.com/hexide-io/HexIDE/pull/6578)).

- **VB6 `LoadPicture` reads placeable WMF and measured EMF pictures** (#6526). Programs can read their
  Type and HiMetric dimensions and save an EMF byte for byte. Assigning a metafile as an icon raises
  error 380 and preserves the old icon. Metafile drawing and saving a WMF still report that the operation
  is unimplemented.

- **`LoadPicture` loads colour cursor files as monochrome pictures** (#6525). It supports uncompressed
  1-, 4-, 8-, 24- and 32-bit images and raises error 50003 for a cut-short 1-bit image.
  Cursors with inverting pixels can be loaded, assigned to a form's `MouseIcon` and saved.
  Assignments that would draw them refuse until HexIDE can invert the background (#6662).
  `SavePicture` writes supported 32×32 cursor pictures as 4-bit icons and puts 32×32 4-bit
  icons in the measured Windows palette order.

- **Deleting or cutting controls closes the gaps in the form's tab order** (#6520), including the
  TabIndexes of controls inside a removed container. Undo restores the original TabIndexes and stacking order.

- **Pasted ActiveX controls go behind the other windowed controls in the form designer** (#6515).
  This applies to OCX controls and project UserControls, including after a cut and paste.

- **An Enum in a class or a form can take a member's value from a project Const or another module's Enum member**
  (#6510), as a standard module's Enum does. These stopped the program with "Constant expression required", or as
  not implemented where the name was also a library constant's. Other modules now read the value before any instance
  exists, in a procedure, a module-level Const or an array bound, and a form's Public Enum members are visible to them.

- **Checkbox ListBoxes loaded from a form fit their height to whole rows**, and a saved height of eight or nine
  pixels now fits whole rows for plain lists too (#6493).
  A running checkbox list draws its rows two pixels taller than a plain list's, as VB6 does, in all fourteen table fonts.

- **Running VB6 forms can read a saved MouseIcon** (#6489). Icons and supported 1-bit cursors use the
  same decoding as `LoadPicture`. Assigning a PictureBox or Image copies its Picture, and invalid
  assignments report the measured VB6 errors while keeping the previous picture.

- **Tools → Options → Workspace files scrolls to grants below the fold** (#6488). You can reach each grant's
  Reset button even when the list is taller than the page.

- **An Animation seeks to its start frame in the background** (#6476). The IDE stays responsive during the seek,
  and `Play` keeps the previous picture visible until the start frame is ready.

- **`interact select` no longer calls a choice that took "not selected" when its list rebuilt itself** (#6470). A list
  that rebuilds its items while the choice is made, and keeps the chosen row for another item, is now read through its
  own selected item.

- **The code window's boxes show the event procedure just written** (#6468). A stub written above an existing
  handler, from the Procedure box or a designer double-click, left the boxes on that handler, or on `(General)`,
  until the language server had seen the stub. The Procedure box could also throw while choosing.

- **A ListView's ItemClick, ItemCheck and ColumnClick stubs pass their argument `ByVal`,** as VB6's do (#6457).
  VB6 refuses a handler holding a statement that takes the argument by reference, at F5 and Make alike, and F5 in
  HexIDE now refuses it too. An empty one still runs.

- **An SSTab's tab list drops a name that matches no control on the form, as VB6's save does** (#6456).
  The names left keep the order they were read in, where VB6 writes them reversed. A form carrying a control
  HexIDE doesn't model, and a tab with per-control Enabled lines, keep their lists as read.

- **The designer's warning for position text that doesn't spell its value says what the designer does**
  (#6438). It drops the text and shows the value as a number in its unit. The warning used to say the
  designer ignored the provider's whole answer.

- **Typing a form's Width or Height uses the screen bound in every ScaleMode** (#6434). The save
  records the client size in whole pixels and grows a User scale with the client so each unit keeps its size.

- **VB6 programs remember the current folder on each Windows drive** (#6424). `ChDir` and `ChDrive`
  update the running program's folders and drive selection, and `CurDir`, relative file paths and
  filesystem lists use those folders. The IDE's working directory stays where it was.

- **An open code window's Object box follows the designer** (#6406). Entries update as controls are added,
  deleted or renamed. The refresh keeps the current choice if it is still available and leaves the code
  and caret alone.

- **`For Each` over a VB6 form passed as `Object` enumerates its controls** (#6404), so a function can loop
  over the form it receives just as it can loop over the form's `Controls` collection.

- **`Load` accepts elements of form arrays declared `As New`** (#6403). For example,
  `Load Others(1)` loads that form and runs its `Form_Load` handler.

- **SSTab pages can hold individual control-array elements** (#6402). Saved forms run and open in
  the designer, page changes move the listed elements, and automation reports each element's tab.
  Unresolved control and array-element references are skipped when loading page membership.

- **Arrays declared with an enum type hold Long elements** (#6400, #6378). Fixed and dynamic arrays
  round fractional stores, raise overflow for out-of-range values, and share their elements with
  ByRef parameters declared as Long or an enum type. `ReDim … As` can declare a new enum array or
  resize one declared with the same enum. A change between enum types or between an enum and Long
  raises "Can't change data types of array elements".

- **A made program started with arguments runs, and `Command$` returns them** (#6391). Any argument stopped it
  starting, and `Command$` returned the project's `Command32`. On Windows it is now the command line exactly as
  started, after the program's name, as VB6's made EXE gives it; on Linux and macOS, the arguments joined.

- **A made program whose name has a dot starts** (#6450). The runner looked for `My.App.exe`'s project as
  `My.dll`, where Make had written `My.App.dll`, so the program never ran.

- **Saving a VB6 form keeps the original comments on unchanged enum and Boolean values** (#6385).
  Changed values use HexIDE's English comments.

- **Saving a VB6 form keeps a loaded RichTextBox's missing `Enabled` line missing** (#6384).
  A box placed from the toolbox writes `Enabled = -1 'True`.

- **The VB6 language server accepts letter-led `.frx` offsets in form headers** (#6382). Picture references
  such as `"Form1.frx":A000` parse, and colons in code still separate statements.

- **Vertical scrolling preserves the code window's Object and Procedure choices while their lists are closed** (#6298).
  Turning the mouse wheel over either closed box leaves the code as it was.

- **The ListView code window offers all 24 VB6 events** (#6261). Choosing the ListView in the Object box or
  double-clicking it in the designer writes `BeforeLabelEdit` when no handler exists.
- **A PropertyPage's Object box opens or writes event procedures** (#6261). Choosing the page or a VB-library
  control opens its first existing handler by event name or writes its default event stub. Lines and Shapes
  are omitted from the list.

- **The MDIForm code window offers all 25 VB6 events and writes their procedure stubs** (#6261).
  Choosing `MDIForm` in the Object box opens the first existing handler by event name or writes `MDIForm_Load`.

- **The Object box in a UserControl's code window opens event handlers and creates stubs** (#6261).
  It sorts the UserControl among its controls and omits Line and Shape. Choosing a control array with
  an existing handler opens that handler.

- **Long run-time error messages are readable in full** (#6260). The dialog grows to fit the message
  and scrolls when it reaches its height limit, keeping the buttons in view.

- **VB6 controls can fill in omitted sizes on twips forms with outer window geometry** (#6229).
  Controls directly on a form with all four readable outer lines use the measured defaults when
  the client rectangle is complete or its size lines are absent. DriveListBox, DirListBox and
  FileListBox also fill in a single missing size line on the measured twips forms.

- **VB6 forms with measured outer window geometry open at the derived client size** (#6229).
  Saving the form writes the client rectangle and scale dimensions. Saving the project or group
  leaves the form and its companion file on disk when the form is unchanged.

- **VB6 controls directly on pixel forms load and save their measured default sizes** (#6229).
  When the form has all four client rectangle lines readable and no outer geometry, controls
  fill in omitted dimensions in twips just as they do on twips forms.

- **More VB6 controls load and save their measured default sizes** (#6229). A Dropdown List in the
  default font fills in an omitted height. Drive, directory and file list boxes in that font fill in
  both dimensions when both are omitted. Plain integral-height list boxes in three Small Fonts sizes
  and Times New Roman 18 also fill in their measured heights.

- **A plain ListBox loaded from a form fits its height to whole rows** for the measured settings (#6227).
  The next save writes the resulting height and preserves the original twips when the height already fits.

- **Typing a form's Width or Height in the Properties window clamps its outer size to the screen** (#6140).
  The saved client size excludes the frame, and the form keeps its startup position.

- **Typing a form's own Left or Top clamps its outer position to VB6's bounds** (part of #6140).
  The Properties window shows large values in exponent form, and the saved form uses the same
  format for ClientLeft and ClientTop. Typing either position sets StartUpPosition to Manual.

- **Qualified VB6 calls inside `With` keep indexed expressions intact as arguments** (#5866).
  The interpreter and bundled language server handle a further index or method call, addition and
  equality comparisons, and dotted receivers such as `y.Child` in `y.Child.M .Objs(0).Value`.

- **On macOS, New Project waits until you first open the Existing tab to list Documents** (#5709).
  The startup dialog can open without asking for Documents access.

- **Closing HexIDE ends a program running in the IDE before asking to save** (#5665). File → Exit and
  the main window's close box use the End command's stop, so the program's forms do not keep the IDE
  process alive. Cancel at the save prompt keeps the IDE open in design mode.

- **A standard module with a malformed `VB_Name` opens under the valid name in its `.vbp` entry.**
  The module opens with its code intact, and saving writes that name to its `.bas` header.
  ([#5623](https://github.com/hexide-io/HexIDE/issues/5623))

- **`LoadPicture` raises -2147024882, "Out of memory", before decoding a picture VB6 can't hold** (#5461): one that
  needs more than about 1.75 GB at its own depth, as a JPEG over about 25000 by 25000 pixels does. HexIDE also refuses a
  picture over 2^30 pixels with the same error, a 1-bit or 8-bit GIF included, which VB6 loads.

- **Enum members that name an in-box constant the project also declares now get VB6's value or compile error**
  (#4914). Most of these stopped the program as not implemented. A bare project Sub that requires a parameter now
  reports "Argument not optional" in a standard-module Enum, where it reported "Expected Function or variable".

- **PictureBox AutoSize fits more pictures and borders** (part of #922). In a running program it fits
  bitmaps, GIFs and JPEGs with a 3-D, flat or absent border, including when code turns AutoSize on
  with a picture already present. An undocked AutoSize PictureBox directly on a form also fits a
  supported saved picture when the form opens.

- **VB6 sources use the user's ANSI code page on Windows set to UTF-8** (#845). A Japanese user can
  open and save code page 932 projects with the text intact, including saved List items in `.frx` files.

### Security

- **A member's folder that becomes a link to another computer after its project loads is no longer reached through
  that link** (#6906). Saving, opening a code window, Make, Run, reloading a file changed outside the IDE and Save As
  each asked about such a member's path in a way that followed the link to the host, which could make Windows offer it the
  signed-in account's credentials. Each now judges the path by its links first, or works it out by its text, and so does the
  bundled language server's search for a project file. Run now asks the code-trust question about such a member
  without reading it, and Save Project still refuses to write it.

- **Run with VB6 starts only a program its build has just written** (#6666). It used to start whatever file sat at
  the path HexIDE expected once VB6 reported a successful build. An ActiveX DLL's build writes `Q.dll`, never `Q.exe`, so a
  `Q.exe` shipped beside a downloaded `Q.vbp` was started as if built. Run with VB6 now reads the program's path just
  before VB6 starts and starts it only if the build changed it: new, or different bytes. A file the build left as it
  was, even one with a later write time, is refused with a message, and never counts as the last program Run built,
  so the next Run still asks before replacing it. For an ActiveX DLL or control project, Run with VB6 now refuses
  before building, since its build makes no program to start (#6654).

- **An Animation decodes a clip's frames as they're shown, not all of them at `Open`** (#6471). Each frame chunk, even an
  empty one of 8 bytes, used to cost a whole decoded frame, so a 25 KB clip of 1000 empty 1000 by 1000 frames took 4 GB
  at `Open`. Now a clip holds the frame shown, and a copy of a repeating range's first frame, whatever its frame count.
  VB6's Animation doesn't grow with a clip either (measured in oracle PR #6473). HexIDE refuses a frame over 2^28 pixels
  with 35752, "Unable to open AVI file", where VB6 plays one of 46000 by 46000. A program made with File > Make before
  this keeps the old reader, so make it again.

- **A made program no longer runs a project its command line names in place of its own** (#6391). It took its first
  argument as the project to run, so a program registered for a document type ran a crafted document as code. Every
  argument is now the program's own; only `HexIDE.Standalone` under its own name reads `--check`, `--headless` or a
  project path.

- **An add-in can no longer set the culture a running program formats and reads text in through HexIDE's API**
  (#6214). `UserRegion.Culture` in HexIDE.Core no longer has a public setter; the host sets it. The Basic provider now
  only reads it, and the standalone runner sets its own through the provider. This is a breaking change for an add-in
  that set `UserRegion.Culture`; none is known.

- **A project's own file, or a group's, that became a link to another computer is no longer read or written on save**
  (#6024). Before anything was written, the save checked whether the file had changed outside HexIDE, and the project
  file tab compared it with what it had read, and both read it through the link. Windows then connected to that
  computer and offered it the signed-in account's credentials. Only a group's projects were judged before. Now a lone
  project's file and a group's file are judged too, from their own folder: nothing on the other computer is asked, the
  file isn't written, and the status bar names it. A project opened from a share still saves there.

- **A carried file's editor with no write gate writes nothing** (#6015). The editor asks a gate before each write,
  whether its file may be written there. It used to skip that check when it had no gate and write anyway. Now it
  writes nothing, keeps the edit and says why. The IDE's own editors always have the gate, so this closes a route
  that only new code could open.

- **A link in a project's folder to a mapped network drive is refused, as a link to that computer is** (#6001). Windows
  reports a drive such as Z:, mapped to `\\host\share`, as a network drive, and the check that a path stays on this
  computer took any drive letter as local. A downloaded project could then have HexIDE read, and after a Yes to the
  save question write, files on that drive's server, through a link, as it opened, saved or listed the project. Nothing
  on such a drive is asked now, at open or save, in the Project Explorer, or for a type library. A project opened from a
  mapped drive still opens and saves its members there, as one opened from a share does.

- **A Yes to writing outside a project's folder, or to a program folder on another computer, can be forgotten** (#5984,
  #6486). Tools > Options > Outside project folders lists each one HexIDE has kept: a save writing a file outside its
  project's or group's folder, and Make and Run with VB6 using a `Path32` folder on another computer. Each row has a
  Forget button. After OK, the next save, Make or Run there asks again, in the same session. Before, the only way to
  withdraw one was to delete the consent file by hand, which forgot every other project's answers too.

- **Make and Run with VB6 ask before using a program folder on another computer** (#5930). A project's `Path32` can
  name a share, and a downloaded project could then have Make write its program there, offering that computer the
  signed-in account's credentials, and Run with VB6 start whatever program the share then held. Make with VB6, Make
  Project Group and Run with VB6 now ask first, naming the folder, and a No touches nothing there. A Yes is kept in
  your profile for that project and folder. Run asks on its own even after Make there was agreed. A folder on this
  computer, or on the share the project was opened from, asks nothing.

- **A picture is decoded only once its header's size is within a limit** (#5461). A form's `.frx` could hold a small
  picture whose header claims a huge one, and opening the form's designer decoded it in full. A 4.7 MB JPEG took
  450 MB, and 637 bytes claiming 23000 by 23000 pixels took 2 GB. The size is now read first, from the
  header, by the decoder that would decode the picture, so nothing is allocated for a picture over the limit.
  - **The designer, the Properties window and every IDE preview** decode up to 2^26 pixels. Past that, a PictureBox or
    Image shows a small crossed placeholder, and the `.frx` keeps the picture untouched, so a save round-trips it.
  - **A running program** decodes up to 2^30 pixels.
  - **A program made with File > Make before this keeps the decoder it was made with.** Make it again.

## [0.9.0] — 2026-12-07

### Added

- **Procedure Attributes edits Data Binding and Don't show in Property Browser** for public properties
  and variables (#6310, part of #62). Hide keeps an existing Don't show tick, and clearing Property is
  data bound clears its four options. The dialog names the member that already binds to DataField if
  another member is assigned to it. Measured in VB6 SP6
  ([#6274](https://github.com/hexide-io/HexIDE/pull/6274),
  [#6305](https://github.com/hexide-io/HexIDE/issues/6305),
  [#6309](https://github.com/hexide-io/HexIDE/issues/6309)).

- **An add-in's run launch can read the project's `[HexIDE]` settings** (#6223). `AddinProjectInfo.HexIdeSection` gives
  the section's keys and values as the project file had them, so a launch can offer to run only the projects that ask for
  it, such as those with `Targets=RDCore`.

- **Ctrl+Enter (Cmd+Enter on macOS) types a line break in the Procedure Attributes dialog's Description box** (#6197).

- **Debug builds can start without the Basic provider with `--no-provider`** (#6063). The IDE opens its
  shell and tools without the provider, keeps Run and Make disabled when no project can use them, and
  explains when VB6's project type is needed to open a file. New Project offers VB6 templates only
  while that type is registered (#5733).

- **Plain arrow keys select nearby controls in the form designer** (#6057). An arrow starts from the
  last control selected and selects the nearest eligible control in that direction within the same
  container, as in VB6. The controls stay where they are.

- **Profiles can choose the default F5 runner** (#5918). A white-label profile can name an installed add-in
  launch with `defaultRunner`. A stored project choice still wins, and F5 uses its usual default if the
  named launch is unavailable for the project.

- **A placed UserControl can read its saved Font through `PropBag.ReadProperty`** (#5533). The measured
  Arial 12 Bold Italic block returns a Font object with the saved attributes for both `Font` and `FONT`.

- **`hover` takes optional `modifiers`** (#5494). The pointer move carries the requested keys, such as
  `Ctrl` or `Cmd` for a document link's hover look. The reply names the modifiers carried on the move.

- **Follow server-provided document links in either editor** (#5446). Hold Ctrl (⌘ on Mac) over a link to underline it and see its tooltip, then click to open a loaded document at the target line. External web and mail links use the existing confirmation prompt; unloaded file targets are refused.

- **Document highlights and navigation in carried files** (#266, stage 3a). Resting the caret
  highlights occurrences from the language server. Go to Definition and Go to Declaration jump
  within the file or to another loaded document, including from read-only text. Each feature
  follows the claiming server's advertised capabilities.

- **The VB6 designer offers a FileListBox** (Part of #164). The Properties window edits its seven own
  properties, and saving writes the VB6 form block. Double-clicking the control opens its Click handler,
  and the code window and Object Browser list all 22 VB6 events. The designer draws an empty list while
  file enumeration is pending. Starting a form with a FileListBox in HexIDE's interpreter reports #164.
- **The VB6 designer offers a DriveListBox and a DirListBox** (Part of #164). The Properties window edits
  their modelled properties, and saving writes their VB6 form blocks. Double-clicking either control opens
  its Change handler. The code window and Object Browser list all 16 DriveListBox and 20 DirListBox events.
  Both controls draw empty boxes while the drive display and folder tree are pending. Starting a form with
  either control in HexIDE's interpreter reports #164.

- **Tools → Procedure Attributes** offers VB6's full Procedure ID list, accepts typed IDs, and edits a
  member's property page and category. The page list includes the current project's property pages.
  Assigning an ID already held by another member shows which member holds it (#62). See the
  [dialog measurements in #6274](https://github.com/hexide-io/HexIDE/pull/6274) and
  [#6285](https://github.com/hexide-io/HexIDE/pull/6285).

- **Tools → Procedure Attributes** edits public members’ descriptions, Help Context IDs, default-member IDs, Hide and User Interface Default attributes. Apply and member changes update the open code buffer in one undo step while preserving unsupported attribute data (#62).

- **Move and resize controls with the keyboard in the form designer** (#6). Use Ctrl+arrow (Cmd on macOS)
  to move the selection and Shift+arrow to resize it. Each press steps by one pixel or one grid unit,
  depending on Align Controls to Grid, and each change is individually undoable.

### Changed

- **Procedure Attributes asks before moving a DataField binding** ([#6345](https://github.com/hexide-io/HexIDE/issues/6345)).
  Ticking DataField names the member that already holds it. OK keeps the tick and the next write moves
  the binding in one undo step. Cancel clears the DataField tick and leaves Property is data bound
  checked. The dialog follows the VB6 measurements in [#6274](https://github.com/hexide-io/HexIDE/pull/6274)
  and [#6346](https://github.com/hexide-io/HexIDE/pull/6346).

- **Procedure Attributes can set property pages on public variables** (#6282, part of #62).
  The dialog saves the page and category in `VB_VarProcData` for classes, forms, standard modules,
  and UserControls. Measured in VB6 SP6 (oracle PRs #6344 and #6346).

- **Procedure Attributes asks before moving a Procedure ID another member already holds** (#6281).
  Confirming moves the ID in one undo step. Cancelling keeps the dialog open with the pending edit.
  Measured in VB6 SP6 (oracle PRs #6274 and #6344).

- **The code window hides the view-as selector in modules of contributed `.rdproj` projects** (#6263).
  RDCore's language server provides their `#If` greying.

- **The bundled VB6 language server is registered by the Basic provider, not the configuration's defaults** (#6215).
  An `lsp-servers.json` entry for `hexide.vb6` still adjusts or replaces it as before, and its command is announced
  as before. While no provider has registered the server, Language & Debug Servers says the entry is waiting for
  `hexide.basic`.

- **The engine that runs projects registers through `IHexIdeHost.RegisterRunEngine`, now public add-in API** (#6206).
  Only owners HexIDE grants it may call it, today the Basic provider alone. The engine, program-host and debugger
  contracts it reaches are part of the baselined add-in API.

- **A project type's maker now comes on `AddinProjectType.Maker`, public add-in API** (#6188). Only an owner granted a
  maker for that type may give one, today the Basic provider alone. A type whose maker is refused is refused whole, and
  withdrawing the type withdraws its maker.

- **A language's editing helpers register through `IHexIdeHost.RegisterLanguageEditing`, now public add-in API** (#6179).
  Only owners HexIDE grants it may call it, today the Basic provider alone. Each answer is copied and checked before the
  code window, the Object Browser or the Watch dialog uses it.

- **Procedure Attributes** names the field and explains why its value was refused in the IDE’s language (#6085).

- **Form designer keyboard moves and resizes start at the nearest whole pixel** (#6080). Ctrl+arrow
  (Cmd on macOS) rounds the starting position in the control's container and Shift+arrow rounds the
  starting size on the affected axis before applying the usual pixel or grid step.

- **Procedure Attributes accepts short non-ASCII descriptions, tabs, pasted line breaks and the full unsigned Help
  Context ID range** (#6077). A fresh property whose Let or Set comes first can also receive attributes without
  a description (#6076).

- **The first F5 asks which runner to use when an add-in can run the project too** (#5917). A project the IDE runs, which
  an add-in's launch also says it runs, now asks once whether F5 runs it in the IDE or with the launch, and keeps the
  answer. Cancel starts nothing and asks again next time. Run > F5 Runs still changes the choice.

- **`genkeys-release` takes `--firstparty-namespaces`, and refuses an option it doesn't take** (#5891). The first-party
  record it makes can now issue namespaces, as `sign-publisher --namespaces` does for a publisher's, and an unknown or
  repeated option stops it before it writes anything. Before, it dropped `--namespaces` without a word.

- **The bundled VB6 language server raises its live analysis cap to 1,000,000 characters** (#5842).
  When the text to parse exceeds the cap, the diagnostic gives its character count and the cap.

- **RDCore's language server greys inactive `#If` branches in modules opened in a contributed `.rdproj` project** (#5813).
  Nothing is greyed before the server first answers for a module, so nothing at all when the server can't start.
  The Diagnostics window no longer lists or counts Hints tagged Unnecessary. Automation still returns them with their tags.

### Removed

- **The 32-bit Arm Linux download** (`hexide-linux-arm-*`). HexIDE supports 64-bit operating systems only (#5899).

### Fixed

- **A form's Procedure box lists all 31 events in VB6 order** (#6341). Choosing an event writes its VB6
  procedure declaration, including the arguments for `QueryUnload` and `Unload`. The Object and Procedure
  boxes recognise `Form_Unload` when the caret is in its body.

- **Go to Definition and Go to Declaration stay in the file when the language server names it by its real path**
  (#6334). clangd resolves links, so in a carried file opened through a linked folder, as macOS's temporary folders
  are, its answer named another spelling of the same file, which was then treated as a different document.

- **A form's code window lists its Object box entries alphabetically after `(General)`** (#6321),
  with `Form` sorted among its controls, as measured in VB6 SP6.

- **New event procedures go where VB6 puts them** ([#6320](https://github.com/hexide-io/HexIDE/issues/6320)).
  The Object box, Procedure box and designer double-click insert a stub above the first event handler
  whose name sorts after the new one, keeping its leading apostrophe comments with it. When the file
  ends with an apostrophe comment, the stub starts on the next line.

- **Forms start when a whitespace-only control event handler has the wrong number of parameters**
  ([#6318](https://github.com/hexide-io/HexIDE/issues/6318)). Raising the event skips that handler.
  A comment, a `Rem` line or a statement still makes the declaration mismatch a compile error.

- **Down opens the code window's Object or Procedure list, as in VB6** (#6298). Up does nothing
  while the list is closed. Moving through the open list leaves the code alone until you choose with
  Enter or a click.

- **The code window finds event handlers by their full procedure name** (#6297). The Object box,
  Procedure box and designer double-click create the requested handler when the only matches are
  longer procedure names or comments.

- **VB6 menus offer `Click` in the code window** (#6284). Choosing a menu creates its `mnuX_Click` stub when
  needed, with `Index As Integer` for a menu array element. F5 checks the handler declaration before the form runs.

- **A form's code window leaves Line and Shape controls out of its Object box**, as VB6 does (#6283).

- **The Object box in a form's code window can now create event stubs** (#6261). Choosing the form or a
  VB-library control with a default event adds that event's stub when there is no handler. For the form and
  controls outside an array, an existing handler opens by event name in alphabetical order.

- **The Procedure Attributes dialog's Description box is as wide as the Name box at the dialog's minimum width**,
  even when empty (#6259).

- **The Catalan notice after F5 starts an add-in's runner names the menu path once** (#6241). It read "Executa Executa > F5 executa".

- **HexIDE starts on Linux accounts without `~/.local/share`** (#6233). It creates its logs folder
  under `~/.local/share/HexIDE/logs` when the default location is used.

- **The debugger ends sessions cleanly with adapters that never answer `disconnect`** (#6222).
  It also skips and captures plain text an adapter writes outside a DAP frame.

- **Breakpoints work with debug adapters that read the older `lines` field** (#6219). The debugger
  sends the line numbers in both fields so those adapters stop at the requested breakpoints.

- **A call nested in another call's arguments no longer takes minutes to parse** (#6207). Each level of nesting
  multiplied the parse time by about 15, so a line like `Pair(Pair(Pair(Pair(Pair(x, 1), 2), 3), 4), 5)` held F5 for
  about three minutes and left its module without new diagnostics. The decisions that look ahead across an argument
  list are now predicted in LL, and a call nested twelve deep parses in under a second.

- **Find and Replace follow a new selection in Selected Text scope** (#6199). The next search uses
  the text you selected, whether you kept the dialog open or reopened it.

- **The bundled VB6 language server runs at most one live parse per document** (#6192). If a parse
  outlasts its budget, the next revision waits for it within that revision's own budget.

- **Find Next and Replace All show “Search text is not found” when there are no matches** (#6190).
  The box uses the IDE's name as its title and shows OK and a warning icon.

- **On Linux and macOS, paths can go through folders with backslashes in their names** (#6170).
  HexIDE follows symbolic links beyond those folders and keeps the backslashes in paths to files that do not yet exist.

- **Replace All uses the same count message in every scope** (#6167). In Selected Text, Current
  Project, All Open Documents and All Projects, it reports "The specified region has been searched."
  with the replacement count. The result box uses the IDE's name as its title.

- **Language packs and translation overrides can no longer replace brushes or other application resources** (#6163).
  The IDE copies only `Str.*` keys from translations into the application's resources.

- **A Timer's `Interval` property is registered on the Timer, not the Label**
  ([#6158](https://github.com/hexide-io/HexIDE/issues/6158)). Avalonia's property registry listed it under `VBLabel`.
  Nothing a running program does changes.

- **Running VB6 code can read and set a Label's `UseMnemonic`** (#6153). Changing it updates how
  the caption is drawn and keeps the Label's size. The next AutoSize operation measures the caption
  with the new setting.

- **Forms with missing size lines load and save VB6's measured defaults** (#6152, #6147). Intrinsic
  controls with measured defaults fill in each missing dimension, and a sizable form with a title bar
  and no menu that is missing either client dimension loads the default client rectangle. Two unreadable `ClientHeight` lines on a form or
  `Height` lines on a CommandButton log both errors and require Save As to protect the original.

- **Large VB6 control positions and sizes use exponent notation** (#6141). The designer saves and
  shows six-digit whole twip values such as `2.45745e5` in VB6's format. The Properties window's
  Overflow dialog uses a warning icon.

- **Carried controls pasted into another project bring their missing component references** (#6130). HexIDE
  adds them to the destination `.vbp` so VB6 can load the form and shows the components and project in the
  status bar. One Undo removes the pasted controls and the added form and project declarations, keeping a
  project's reference while another of its forms uses the library.

- **Disabled check boxes in IDE dialogs use the theme's disabled text colour for their captions** (#6127).

- **Save As protects a designer file that loaded with errors when the chosen path links to the original** (#6109). For forms, UserControls and PropertyPages, choosing the original through a file link, directory link or junction warns and reopens the picker.

- **Make restores UserControl and PropertyPage designer paths** (#6102). Their designers point back
  to the original files after Make deletes its temporary copies.

- **A UserControl or PropertyPage that loaded with errors now requires a new file on Save** (#6100).
  This protects the original for any recovered load error, including a dropped control. Make still
  packages a temporary copy, and crash recovery keeps the original protected.

- **Procedure Attributes disables User Interface Default for Subs and Functions** (#6086). The option is
  available for variables, properties and events with editable flags in any module kind.

- **Procedure Attributes uses VB6's access keys in English** (#6084). Alt+C focuses Help Context ID,
  Alt+V opens Advanced, and the dialog's access keys are distinct in every shipped language and region.

- **Procedure Attributes escapes backslashes in descriptions** (#6077). A backslash was written unescaped,
  so VB6 read it as the start of an escape.

- **Withdrawing the form designer's scale rules returns without waiting for the UI thread** (#6065).
  The designer stops using the withdrawn rules immediately, and another owner can register before the queued clear runs.

- **Cut and Delete in the form designer select the remaining control with the lowest TabIndex** (#6059).
  If no remaining control has a TabIndex, the designer selects the last control in save order, or the
  form when it is empty.
- **Pasting a single control selects the pasted control** (#6075). A pasted container stays selected
  so the next paste goes inside it.

- **A pipe or a device in a project's folder no longer hangs the twinBASIC folder sync or a save** (#6054). On Linux
  and macOS, the folder sync now refuses one before reading it, and so does every save that keeps a recovery copy of
  the file it replaces, the project-state marker's among them. Each reports the problem as it reports any file it
  can't read.

- **Withdrawing the form designer's picture drawer returns without waiting for the UI thread** (#6051).
  The designer stops asking the withdrawn drawer immediately, and a replacement can register before the queued clear runs.

- **An add-in's own settings leave its open Options page when it's taken out** (#6049). Turning the add-in off,
  withdrawing its consent, or a revocation while Options is open now removes its controls at once, beside the note
  saying it's gone, instead of leaving them usable until the dialog closes.

- **On Linux, add-in folders whose names differ only in case are two packages** (#6048). An add-in refused as a duplicate
  no longer shows the loaded one's status in Options, and turning its row off no longer turns the loaded one off. Windows
  and macOS still ignore case in these folders, as they always did.

- **The form designer draws the frame width for each BorderStyle** (#6042). Fixed forms have a
  3-pixel frame and sizable forms have an 8-pixel frame, with the same title-bar height for both.
  Fixed Dialog shows the form icon, caption and a single Close button (#6071).

- **Foreign test fixture downloads retry when a GitHub release URL expires** (#6025). HTTP 618
  (`jwt:expired`) gets the same retry budget as HTTP 5xx responses.

- **UserControls, PropertyPages and MDIForms now load with VB6's 24-level control nesting limit** (#6016).
  HexIDE logs and drops each level-25 control with its subtree before checking the remaining TabStrips.
  An MDIForm's saved designer header still includes controls dropped during load.

- **On Linux and macOS, a project line naming a missing member called something like `a:b.bas` moves with the project
  on Save As** (#6005). A letter and a colon not followed by a separator is an ordinary file name there, so the line is
  rewritten like any other relative path. On Windows it is still kept as written, as a drive-relative path.
- **A Save As between a network share and a drive, or two shares, keeps a line like `\Shared\Util.bas` naming the
  same file** (#6005). The line gains the old root, the drive or the share, as it already did between two drives.
  Before, it was written unchanged and named a file under the new root, which opened silently if one existed there.
  A share written this way is refused at the next open, as every network path in a project file is.

- **Standalone VB6 PropertyBag reads follow a cursor** (#5978). Repeated reads cycle through
  duplicate names in write order, wrapping around. Missing names leave the position unchanged;
  assigning Contents resets it to the first entry.

- **Three VB6 runtime error cases now match VB6 SP6** (#5977). `Set zz.O = New Collection` through an undeclared
  receiver raises 424. An indexed assignment through an As Object record field holding an empty Collection raises 5.
  `Err.Raise &H800A0000` continues with the existing Description and Source.

- **Project-file reads refuse Unix devices and pipes before opening them** (#5974). On Linux and macOS, file watching, add-in projects, companion reloads and additions, save conflict checks, project-file tabs, related documents, recovery, user sidecars and archive/Office opens keep their existing unreadable-file handling instead of hanging on a pipe or reading a device indefinitely. An add-in project's member refused this way is reported once, by its path, in the IDE's language.

- **`For Each` raises the measured VB6 error when it cannot walk a class or a held Collection enumerator.**
  A class without a `NewEnum` marked `-4` raises 438, a marked member returning `Nothing` or the Collection
  itself raises 451, and looping over an enumerator held as `IUnknown` raises 13. Under `On Error Resume Next`,
  the body runs once before `Next` raises 92. Part of [#5973](https://github.com/hexide-io/HexIDE/issues/5973).

- **A VB6 error handler can resume inside a block** (#5972). `Resume` retries the statement that raised and
  `Resume Next` continues after it, preserving the selected branch, loop position and `With` object.

- **Date arithmetic through a Variant can return a Double past the Date range** (#5969). Adding a Date held
  in a Variant or subtracting a number from it returns the serial as a Double when it falls outside the
  range. Assigning that Variant Double to a Date raises Type mismatch (13).

- **A VB6 project member or companion that is a device or pipe no longer stalls opening on Linux and macOS**
  (#5964). The loader checks the file type before opening it, following links: refused members are reported
  and kept in the project file, and refused companions are treated as absent. Regular files and links to them
  still load as before; Windows is unchanged.

- **A project an add-in opens no longer reads a member on another computer, or on Windows a device or a file stream**
  (#5959). The add-in
  builds its members' paths from its project file, and a member at `\\host\share\Remote.bas` used to be read as the
  project opened, which had Windows offer that host the signed-in account's credentials. Each member is now judged as a
  `.vbp`'s member lines are before anything touches it, when the project opens and when the add-in reports one added or
  moved. One that is refused is left out and named, and a form's companion that links to another computer is read as
  absent. A project opened from a network share still opens its members on that share.

- **Reading the calendar date of an out-of-range VB6 Date raises trappable error 5** (#5951). Programs
  can still read the raw Date from a `PropertyBag`. The debugger shows its serial between `#` signs.

- **The form designer respects VB6's 24-level control nesting limit** (part of #5948). Drawing,
  placing or pasting controls beyond the limit leaves the form unchanged and explains why in the
  status bar.
- **The form designer no longer slows down on deeply nested forms** (part of #5948). Finding where a
  container sits read each ancestor's position twice per level, so every level of nesting doubled the
  work: in a headless test, drawing into a box 24 levels deep took nearly three minutes. It now reads
  each ancestor once.

- **Forms now load with VB6's 24-level control nesting limit** (#6004, completing #5948). A control at
  level 25 and everything inside it are left out, with VB6's load diagnostic at the end of its properties.
  Save asks for a new file, preserving the original; pictures cited only by dropped controls do not block it.

- **A form's companion binary that links to another computer is no longer read** (#5946). A `.frx`, `.ctx` or `.pgx`
  beside its form can be a link, and reading one that led to a network share had Windows connect to the host, offering
  the signed-in account's credentials. The project load, a form's reload, adding a file, comparing a shared file and
  the file watcher now leave such a companion unread, and the load says so. A project opened from a share still reads
  its own companions there, and a member or companion on that share that links to another host is now refused too.

- **`Debug.Print` reaches the Immediate window again** (#5945). Since v0.8.0 a program's output never appeared there. The
  window subscribed to the running program as the IDE started, and the Basic run engine, registering just after, replaced
  that program with its own. Output now reaches the window from whichever run engine is installed, however late it
  registers.

- **F5 Runs hides In the IDE for projects the IDE can't start** (#5944). A saved In the IDE choice still
  appears checked alongside any offered launches so you can switch to one that runs the project.

- **Deeply nested UserControls, PropertyPages and MDI forms are refused instead of crashing the process
  that opens them** (#5937). HexIDE loads their component trees at most 100 levels deep, counting the
  root as level 1. A load error names the control that exceeds this safety bound, its depth and the limit.

- **A library path written as `\??\UNC\host\share\x.tlb` no longer reaches that host** (#5932). The check that keeps
  `Reference=` library paths local refused the network prefixes it knew. .NET takes `\??\` as a fully qualified root, so
  that prefix got past the check, and the Object Browser and the RDCore workspace connected to the host. The check now
  accepts only a drive root on Windows, and a single `/` elsewhere. Project groups and the Project Explorer's kept
  members use the same check.

- **A project group no longer opens a project on another computer** (#5920). A `.vbg` line such as
  `Project=\\host\share\x.vbp` made Windows connect to that host as the group opened, offering the user's credentials
  to it. A group now refuses network and device-namespace paths, and on Windows device names and file streams, before
  touching them, says which projects it didn't open, and keeps their lines in the group's file.
- **The Project Explorer no longer looks for a kept member on another computer** (#5920). A member line HexIDE couldn't
  load stays in the tree with a missing-file marker, and drawing it asked whether its file existed: for a line naming
  a network share, that connected to the host. A line naming another computer, or on Windows a device or a file stream,
  now shows as missing without being looked for.

- **A project no longer opens a member on another computer, a device or a file stream** (#5920). A member line such as
  `Module=Remote; \\host\share\Remote.bas` is refused on its text before anything touches it, and on Windows so is one
  naming a device (`NUL.bas`) or a file stream (`Hidden.bas:secret`, which used to load). On Linux and macOS those are
  ordinary names, and such members load (#5959). The load says which members weren't
  opened, and keeps their lines, as it does a missing member's. A project opened from a network share still loads its
  members on that share.

- **VB6 bitwise operators accept Date and numeric text operands** (#5914). And, Or, Xor, Not, Eqv
  and Imp round them half to even to Long. And, Or, Xor and Imp apply that conversion before their
  Null rules. Numeric text that rounds outside the Long range raises Overflow.

- **Rooted project members load and keep their written paths on save** (#5896). Forms, modules and explicit related
  documents resolve from a local drive on Windows or the project folder's root for a single leading separator.
  Save As across drives qualifies a root-relative path with its original drive; moving a member still writes its new
  relative path. VB6's own same-drive save spelling is unmeasured, so the input text is preserved.
- **Standalone `--check` applies the project member reach gate** (#5896). Network, device and stream paths, and members
  on a different mapped network drive, are refused before a lookup and counted separately from missing members.
  Drive paths off Windows and drive-relative paths are reported missing without a lookup.

- **The code window lists PropertyPage and MDIForm roots by kind** (#5895). The Object box shows
  `PropertyPage` and `MDIForm` as in VB6, and choosing a page's `SelectionChanged` event writes
  `PropertyPage_SelectionChanged`.

- **A profile can no longer change the workspace file consent's text** (#5890), where a language server asks to write a
  file on your disk. Before, a profile could relabel its Allow, Deny and Allow Always buttons, or swap Allow and Deny.
  Your own translations still apply, as they do for the add-in consent dialog.

- **An invalid date in a conditional directive leaves an ordinary line, as VB6 does** (Closes #5884).
  Inactive branches skip it; active code reports "Expected: expression" at module level or "Syntax error"
  inside a procedure. It opens no conditional block, so a later orphaned directive is reported first.
  Stray `#Else` and `#ElseIf` also report VB6's own messages in the interpreter and language server.

- **Day-first date literals work in conditional compilation and running code** (Closes #5877).
  `#31-12-1999#` reads as 31 December 1999. Years below 100 use the regional two-digit-year
  window, so `#1/1/0099#` reads as 1 January 1999 under the measured settings. An invalid date
  reports "Expected: expression" in a `#Const` and "Syntax error" in running code.
  [#5877 measurements](https://github.com/hexide-io/HexIDE/issues/5877)

- **VB6 logical operators handle Null at run time and in `#Const`** (Closes #5876). `And`, `Or`, `Xor`
  and `Imp` now return the measured values and types. A `#Const` can hold Null, and a `#If` that reads
  that Null raises “Invalid use of Null” at the condition.

- **Chained bang access reads nested VB6 Collection items** (Closes #5875). Both parsers accept expressions such as
  `c!x!y!z`, `c("x")!y!z`, and `c!x!y("z")`. The interpreter looks up each key in order and preserves object
  results for `Set`.

- **Empty `Do ... Loop Until` and `Do ... Loop While` loops run in the interpreter** (Closes #5874).
  The closing `Loop` line can carry a line number.

- **VB6 user-defined types can use `Scale`, `Circle` and `PSet` as scalar member names** (#5873).
  The interpreter and bundled language server now accept the declarations, dotted reads and leading-dot
  assignments inside `With`, including explicit `Let`. The interpreter also supports passing `s.Circle` ByRef.

- **The VB6 interpreter runs more single-line If forms** (Closes #5872). It accepts empty Then and Else
  branches and jumps to a bare line number after Then or Else. Statements after `Else:` run only when
  the Else branch is selected, including after `Then:` or a Then line-number target. A statement after
  `ElseIf … Then` starts that branch. The VB6 language server also accepts `If x Then: Else` with an
  empty Else branch or statements after it.

- **Member access can continue after a dot or bang** (#5871). The interpreter and bundled language
  server accept continued member reads and calls, including a dot or dictionary bang on its own
  continued line.

- **Module-qualified VB6 calls inside `With` can pass longer indexed member chains and use them as sole arguments** (#5866).
  The interpreter and bundled language server read `.Objs(0).Child.X` as an argument in calls such as
  `Module2.Bar .Objs(0).Child.X`, including before a trailing comment or colon.

- **The project smoke lane saves a project whose member sits in a sibling folder** (#5845), as
  `Module=Util; ..\Shared\Util.bas` does. Its guard refused every member outside the project's own folder, though
  the lane's scratch copy holds the whole corpus root. It now refuses only a member outside that copy, so the
  original corpus is still never written.

- **Saving a project keeps a UserControl's own properties in file order** (#5844). The form writes
  them after the extender properties and extents, as measured in [VB6 SP6](https://github.com/hexide-io/HexIDE/issues/5844).

- **Forms with TextBox text stored in their `.frx` can be saved** (#5843). HexIDE loads ASCII text
  from the companion and saves non-empty multi-line text and single-line text of 131 characters
  or more there, up to 65,535 bytes.

- **The interpreter's whole-file grammar lane applies conditional compilation before it parses** (#5837), as the
  interpreter does. It refused an `#If` block inside a `Type` and a `#Const` among a module's declarations, text
  the interpreter never parses as written.

- **VB6 Enum members can use bracketed names such as `[_]`, `[Ver1.5]`, `[a!b]` and `[a b]`** (#5833).
  The interpreter resolves these names in bare and Enum-qualified reads, and the bundled language server accepts
  the declarations and reads. Both also accept an Enum member declaration named `[]`.

- **Packaged add-ins show their own settings in Options → Add-Ins** (#5819). Each registered page
  appears only on its package's row, including when a duplicate's folder name differs only in case.

- **Typed control positions and sizes stay within the designer's bounds** (#5762). The Properties
  window and `set_control_property` clamp Left and Top to −16384 through 16383 pixels and Width
  and Height to 0 through 16383 pixels. Values outside the accepted numeric range leave the form
  unchanged, with an Overflow or Invalid property value message.

- **HexIDE no longer holds its add-in lock while it takes out an add-in's parts** (#5606). That happens when an add-in
  is turned off, its consent is withdrawn or it's revoked. A part that waited on another thread as it went could have
  frozen HexIDE.

- **A control just placed on a form can be clicked in the designer before its preview has drawn** (#5603).

- **A VB6 form run in the desktop IDE raises `Form_Resize` once at startup on a scaled display** (#5512).
  The window's initial device-pixel rounding no longer raises a second event after `Form_Activate`.

- **VB6 controls use Windows 10's 3D Dark Shadow, 3D Light, Inactive Title Bar and Inactive Title Bar Text colours**
  in the Classic designer and in programs run under Classic or built with HexIDE (#5410). The 3D edges use 3D Light
  for the inner light band and white Button Highlight for the outer one. Button Shadow, Highlight, Gray Text and
  Active Title Bar Text keep their previous colours pending #806. [Oracle PR #5501](https://github.com/hexide-io/HexIDE/pull/5501)

- **Replace All asks before wrapping in Current Module and Current Procedure** (#5307). It replaces
  from the caret in the chosen direction, then asks whether to continue from the other end. It
  reports the total, and one Undo reverses both passes.

- **Find Next stops at the end of a Selected Text or multi-document search** (part of #5307).
  Selected Text starts at the selection's start when searching Down and at its end when searching Up.
  Current Project, All Open Documents and All Projects visit the other documents in search order,
  then finish at the original search position. These scopes report completion without a wrap prompt.

- **The form designer draws borderless forms as the client alone** (#5304). Fixed and sizable tool
  windows show just a 16 × 16 Close button beside the caption.

- **The interpreter refuses new breakpoints on standalone `Dim` declarations inside procedures** (#5296).
  F9, Debug ▸ Toggle Breakpoint and the gutter show “Breakpoint not allowed on this line”.

- **Saved `ItemData` loads with leading vertical tabs and form feeds** (part of #5127). HexIDE skips
  them before the sign or digits, as VB6 does.

- **Fractional control positions load as whole twips** (part of #4988). Twips containers round through
  Single and pixel or user-scale containers truncate. Saving preserves the original position lines
  until edited, and runtime assignments in twips use Single before rounding.

- **Standalone VB6 PropertyBags handle indexed Contents and persist StdPicture values** (part of #4741).
  Early-bound indexing returns a Byte, and empty pictures and uncompressed 24-bit BMPs round-trip.
  The bag also handles measured non-String names and default comparisons, and reports the VB6
  compile error for a Private user-defined type passed to WriteProperty.

- **Forms with a refused duplicate before a readable line remain editable and require Save As** (part of #4317). Duplicate `True`, `False`, `NaN` and `Infinity` values recover the same way on properties other than String and Boolean when a readable line supplies the value. A property with only refused lines still holds the form read-only.

- **Pasted controls land at the top-left of the form or container picked by the selection** (#1480).
  Groups keep their spacing, Lines move by their endpoints, and a control pasted into an SSTab joins its
  current page.

- **Pasting a container into another form keeps its carried controls** (#1458). Cut and copy both
  bring along the source form's missing library declarations. One Undo removes the pasted
  controls and the declarations added with them.

- **SavePicture over an existing file rewrites it in place, or raises 75** (part of #992). A plain existing destination
  is truncated and rewritten with the same bytes as a new file, keeping its creation time, as SP6 was measured doing. A
  read-only one, and on Windows a hidden one, raises 75 "Path/File access error" naming the path as passed, and is left
  as it was. It used to be refused as unmeasured.

- **AutoSize Labels fit their captions in the form designer** (part of #922). Editing Caption with
  AutoSize enabled or setting AutoSize to True resizes the Label. One Undo restores the property and
  bounds together. Opening a form keeps the saved size.

- **Runtime Label AutoSize refits after BorderStyle or WordWrap changes** (part of #922). Assigning
  AutoSize True again also refits the caption. With WordWrap off, captions made only of line breaks
  size to one pixel of text width and count CRLF and LFCR as one break each.

- **A syntax error at the start of a run shows the VB6 message with the code window on the error line** (#830).
  `If Then` reports `Syntax error`. The dialog gives the module and line if the IDE cannot reach the code.
  The parser's explanation and position are available in `get_last_runtime_error` as `parserDetail`.
- **Watches show the compile error raised while evaluating an expression** (#830).

- **A VB6 system colour is the program's own, not the IDE theme's** (#806). `&H80000005&` and the other 24 now resolve
  from keys the Basic provider owns, at Windows 10's values, in a running program, a made one, the controls and form body
  on the design canvas, and the Properties window's swatches. A theme pack, Dark included, restyles the IDE and no longer
  the user's program, and changing the theme leaves an open designer as it was. Four values change to Windows 10's:
  Active Title Bar Text `000000`, Highlight `0078D7`, Button Shadow `A0A0A0` and Disabled Text `6D6D6D`.

- **VB6 Let assignments use the default properties of Timer, Line and empty Image controls** (Part of #790).
  A Timer reads or writes Enabled, a Line reads Visible and writes it through As Object, and an empty Image
  reads as Long 0.

- **An unselected Line takes a click only near its stroke in the form designer** (#163). A click
  near the stroke can reach it beyond the preview box, and a click in an empty part of the box
  reaches whatever is underneath.

### Security

- **`genkeys-release` checks the chain it wrote before it finishes** (#6225). It reads every file back. Each private
  key must sign something its public key verifies, both records' signatures must verify, and each record must hold
  the ids, names and namespaces asked for. If one doesn't, it removes what it wrote and names the file. A signature,
  key file or record that came out wrong used to be found only when something later verified the chain.

- **The bundled VB6 language server's id, `hexide.vb6`, and its priority are kept for the Basic provider** (#6215).
  Another add-in registering a server under that id, in any case, or giving one that priority, is refused. Routing tells
  the bundled server apart by that exact id alone, and a user's own VB6 server still displaces it.
- **A language server or debug adapter whose add-in has no loaded package no longer starts** (#6215). Only the
  provider HexIDE composes itself starts one without a package, and a package named after the provider is checked as
  any package is.

- **On Linux and macOS, a save beside a project's folder asks first, even when the file's name starts with the folder's
  and a backslash** (#6182). Such a file, `P\Util.bas` beside the folder `P`, counted as inside it, so the outside-save
  question was never asked.

- **More of a project's paths are worked out by their text before anything touches them** (#6120). On Windows, turning a
  path into a full path expands a short name in it, such as `a~1`, by asking the file system, which goes through links on
  the way and can connect to a network host, offering your credentials. A `~` anywhere in the path is enough, including
  in the project's own folder name. These no longer do that:
  - the language server, as it reads a project file's lines and its reference to another project, and any project file
    beside a document that is itself a link, which it now leaves unread;
  - Save Project As to another folder, as it rewrites lines HexIDE keeps without opening their files;
  - a save asking whether it may write outside the project's folder;
  - paths an add-in's project hands over, as they are compared with the project's own.

- **The checks that keep HexIDE from contacting another computer no longer contact one themselves** (#6115). On Windows,
  turning a path into a full path expands any short name in it, such as `a~1`, by asking the file system, and that went
  through links the checks hadn't judged yet. A `~` anywhere in the path was enough, including in the project's own
  folder name. So a link in a project's folder to a network path could have Windows connect to that host as the project
  opened, offering your credentials. The checks, and the Project Explorer as it places members they refused, now make
  paths full by their text alone. Other readers of a project's paths, the language server among them, are #6120.

- **A carried file outside its project's folder asks before it's saved** (#6002). A carried file is a project's
  `RelatedDoc=` file, such as a README or notes, edited in its own editor. Its Save wrote the file wherever the project
  named it, with none of the checks a module or form gets. A project from a download naming `..\..\anything` had that file
  rewritten silently. Now it goes through the same question as a module outside the folder, and the answer is kept in your
  profile the same way. A carried file that leads outside this computer's own drives isn't written at all.

- **Saving a project group asks before it rewrites a project file outside the group's folder** (#5983). A group file
  from a download can list a project anywhere, as `Project=..\..\elsewhere\P.vbp`, and Save Project Group rewrote that
  project's `.vbp` with no question. Now it asks first, as it does for a module outside its project's folder, and the
  answer is kept in your profile for that group. Saving the project on its own, or from its project file tab, asks the
  same way. A project file that leads outside this computer's own drives isn't written at all.

- **The release workflow checks its tag before any step reads it, and takes it only through the environment** (#5924).
  A tag that isn't `v` and a version, such as `v0.9.0` or `v1.0.0-beta.1`, is refused before anything is built.
  Two scripts used to paste the tag into their own source, where a quote in it would have run as shell. A test now
  fails on any workflow script that pastes a dispatch's inputs, an event's text or a branch name.

- **A project's sidecar can no longer choose what F5 runs, or let Run with VB6 replace a program unasked** (#5922).
  What F5 runs and the program Run with VB6 last made are kept in your profile, by the project file's full path,
  instead of in the `.user.hexproj` beside the project, which a download can carry. What an earlier version kept in the
  sidecar isn't carried over: F5 runs the project's default until you choose again under Run > F5 Runs, and Run with
  VB6 asks once more before replacing the program it last made.

- **A save asks before it writes a member outside its project's folder** (#5920). VB6 writes members wherever the project
  file says, so a project from a download naming `..\..\anything` had a save rewrite that file silently. The first save
  that would write such a member now asks, naming the files. A Yes is kept in your profile for that project and those
  files, never beside the project; a No saves the rest, leaves those members unsaved, and says so in the status bar. A link
  inside the project's folder that leads elsewhere counts as outside it. A member that leads outside this computer's own
  drives, such as through a link to another computer's share, is never written, and nothing is asked or contacted to find
  that out (#5998).

## [0.8.0] — 2026-11-30

### Added

- **The form designer takes VB6's scale rules from the provider that registered them** (#5758). `IHexIdeHost.RegisterDesignPositions` registers what gives a control's Left, Top, Width and Height in the units the Properties window shows them in, a typed position's pixels, and the units a Line's endpoints are held in. Only the Basic provider may register it, one at a time, because its answers decide the positions written into a form. The Properties window, the toolbar's readout, the form designer and automation ask it, so none of them names the provider's types any more, and positions show and convert as before. A throw, or an answer the IDE can't use, is logged. A position is then shown as the model holds it, a value typed in is refused with nothing changed, and a Line isn't moved.

- **A control's class can tell the form designer which library the control is in** (#5749). `IDesignerLibraryControl` gives the library a control is in, and records the library whose toolbox entry it was placed from. The Basic provider's in-box controls answer through it, so the form designer no longer names their class, and each form still declares the library VB6's designer writes for it. The designer declares only a library the IDE has registered as offering the control's class, since the line goes into the user's form. A class that throws is logged, and its control is placed as before.

- **A container's class can give the form designer its pages** (#5742). `IDesignerPages` loads and records which page each child is on, shows the page under a click or the one asked for, and says how many there are and whether they can be switched. The Basic provider's SSTab answers through it, so the form designer and automation no longer name SSTab's class, and its pages work as before. Only a container's class is asked. A class that throws is logged, and that call answers as a container without pages would. Automation refuses a page switch the class can't check, and doesn't save one it fails.

- **A project's format gives the class of a new form, designer root or menu item, and a template is told the format its project is made for** (#5723). `IProjectFileFormat.NewRootClass` and `NewMenuClass` answer for Add Form, Add User Control, Add Property Page and the Menu Editor, and `IAddinProjectTemplate.Create(name, format)` for a new project's own forms. VB6's format answers as before, so nothing a VB6 user sees changes, and the form designer no longer names the Basic provider's form and menu classes. A format that gives no class, or a class in another role, refuses the add with a message and changes nothing. Both format members default to null, and the template member to `Create(name)`, so an existing add-in still builds.

- **A component class can say where its control goes when its tool is double-clicked** (#5681). `IDesignerAddedPlacement` gives the bounds a double-clicked control takes, and whether Align to Grid moves it. The Basic provider's StatusBar, FlatScrollBar and ImageList answer through it, so the form designer no longer names those classes, and each still lands where VB6 puts it. A class that throws, or gives bounds the designer can't place and save, is logged, and its control is centred as any other.

- **A component class can give the form designer its title-bar icon and a drawn control's starting values** (#5633). `IDesignerCaption` answers for a class whose instances are a designer's root window, and `IDesignerDrawnDefaults` sets what a control starts with when it's drawn. The Basic provider's Form and RichTextBox answer through them, so the designer no longer reaches into the provider for either. A class that throws, or gives no caption, is logged, and the designer carries on as though it hadn't asked.

- **`hexide-pack` asks for whatever a packer command leaves out** (#5555). Run `hexide-pack pack`, or just
  `hexide-pack` to pick a command, and it asks for each missing option, checking each answer as you give it. It then
  shows the whole command and asks before it runs. It asks only on a terminal outside CI, and `--no-input` turns
  that off; anywhere else a missing option fails at once and the message says why. It won't write private keys
  inside a git clone. It runs the packer's own commands, so nothing signs differently.

- **Completion lists load documentation for the selected item** (#5445). When its language server
  supports completion resolution, the tooltip can show the detail and documentation returned on
  selection. Accepting a completion remains immediate.

- **`IHexIdeHost.RegisterResources` lets an add-in HexIDE grants it to add a resource dictionary** (#5396). It's from the add-in's own
  assembly and deny by default: only keys in the families the owner's grant names, and never a `Str.*` key, a key the IDE or another
  add-in holds, or a type the add-in doesn't declare. Every key is checked before anything merges, and one refused key refuses the
  dictionary. The Basic provider's control themes now arrive this way, through the entry point phase 3 of the HexIDE.Basic move will
  load as a bundled add-in.

- **`IHexIdeHost.RegisterLanguagePacks` lets an add-in HexIDE grants it to add language packs for text it owns** (#5394).
  - **Where:** they come from the add-in's own assembly, in the IDE's pack format, and the IDE reads them in every layer it reads its own.
  - **Who:** it's deny by default, admitting only `Str.*` keys in the families the owner's grant names.
  - **Refused:** a key the IDE or another add-in holds, and a translation whose placeholders differ. Every key is checked before anything
    merges, and one refused key refuses the whole folder.
  - **Coverage:** the Translation Editor, Pseudo and the user's own translations cover the packs too. They're the home the Basic
    provider's strings move into (#5395).

- **Guard the product/provider boundary before the engine moves** (Closes #5388; Part of #3411).
  Tests pin product metadata references, project references and cross-boundary friend-assembly grants to
  a committed list that can only shrink, and require every project to be classified.

- **The maintainer issues a publisher record from the approved request, with one command** (#5322). The packer's
  `issue-publisher` signs only a request whose SHA-256 is the one approved. Before signing, it runs every
  `verify-request` check again against the list of issued records, HexIDE's root and the revocation list, and the
  publisher id must be typed back. It writes the publisher's trust folder and a receipt, and adds the record to the
  public list. An id or key is never issued twice, and a replaced key stays recorded. A key replacement from a different
  GitHub account or address, or checked against an old revocation list, is left to a person.

- **A publisher asks for a record with one command, and anyone can check the request** (#5321). The packer's
  `request-publisher` makes the publisher's key and a request signed with it, which proves the sender holds that key.
  `verify-request` checks a request's form, fields and signatures. Given the list of issued records, it also refuses an
  id, key or namespace another publisher already holds. A new key under an id you hold is a rotation, signed with the old
  key too. Both commands are in `hexide-pack`.

- **`pack --key <file>` names the publisher key wherever it is kept** (#5318). The trust folder then needs only the four
  public chain files, so a third-party publisher no longer stores their key as `firstparty.key`. `pack` checks a key
  given this way against the publisher record, as it does the trust folder's, and refuses a key named among the files
  to bundle. `hexide-pack pack` asks for it after the trust folder, and Enter keeps using `firstparty.key` there.

- **`hexide-pack`, the add-in packer, is a download on every release** (#5317), for Windows, Linux and macOS on x64
  and Arm64: a single program with .NET inside it, so a publisher no longer needs the .NET SDK and a clone to sign
  their add-ins.

- **LSP line-separator regression coverage** (#5287): pin CR, LF and CRLF line counting through U+2028, U+2029 and U+0085, including unchanged document text on the wire and a server rename range reaching the editor prompt.

- **Rename and delete twinBASIC modules, and add source folders** in a `.twinproj` project's tree (#5144).
  Each command saves immediately through the verified, recoverable container writer; Delete asks first.
  Unsaved source edits and external disk changes refuse the operation. Open tabs follow a rename or close
  after deletion. Names must be unique ASCII identifiers, excluding reserved device names. Forms, folder
  rename/delete, module addition and Settings edits remain refused until measured against the twinBASIC IDE.

- **Edit and save `.twin` sources inside a `.twinproj`** (#5143). Save verifies the container in memory,
  refuses external disk changes and keeps the previous bytes in a recovery sibling before atomic replacement.
  Modified tabs and project close ask about unsaved changes. Designer entries and Office modules stay read-only.

- **UserControls read their saved properties at run time** (part of #4741). Placed controls and loaded
  array elements receive a read-only PropertyBag from their saved `.frm` lines, preserving the measured
  numeric types, quoted strings, first duplicate and defaults. Extender properties stay out of the bag.
  Writes raise 425 and Contents raises 70; unmeasured conversions and persistence shapes explicitly
  refuse, including a saved Font the existing realization table cannot read (#5533). Both hosts follow VB6's
  F5 behaviour; the made-EXE build-time pass is #5508.

- **Regression coverage for UpDown buddy Change order** (#2458). When code assigns `Value` with
  `SyncBuddy` on, the TextBox or Label buddy’s `Change` comes before the UpDown’s, including in
  `Form_Load`, as [measured on VB6 SP6](https://github.com/hexide-io/HexIDE/issues/2458).

- **Renaming a control can create a control array** (#1397). The Properties window asks before giving the
  original Index 0 and the renamed control Index 1; No leaves both unchanged, and one Undo restores both.
  An unindexed control joins an existing array of its type without a question, taking one more than its highest Index.
  `set_control_property` explains how to create the array by setting the original’s Index to 0 first.

- **Test a language-server connection from its definition row** (#1209). Unseen commands require
  confirmation; isolated trials show startup details, identity, capabilities and stop results, with
  their own protocol messages. Trials cannot act on the editor or write declared workspace files.

- **Error Trapping in Tools > Options > Environment > General** (#1070): choose Break on All Errors, Break in Class Module or Break on Unhandled Errors. The default remains Break on Unhandled Errors; the measured handled-error cases halt at the faulting statement and Continue retries it.

### Changed

- **Automation says when a container's class refuses a page switch** (#5758). `set_control_property` used to give the class's own reason as its reply. It now says the class refused and that nothing was changed, and quotes the class's words.

- **A Line's bounds are shared through Core** (#5680, part of #3411). The running control and the form
  designer use the same arithmetic without the designer naming the provider's running Line. This changes
  nothing a user sees.

- **The form designer and the automation tools tell a form or a menu by its component role** (#5679), not by naming the Basic provider's Form and Menu classes. Nothing a user sees changes: on main only those two classes take those roles. Part of the move to HexIDE.Basic (#3411).

- **Code-window text policy lives in Core and the project format** (#5637, part of #3411). The IDE asks the format for VB headers, names and designer-file recognition, keeping text and line numbering unchanged. Without a registered VB6 member format, contributed modules retain their whole text.

- **The form designer previews a form, and labels the controls it only carries, by asking the run engine** (#5633). Preview Form is shown by the registered engine, the Basic provider's interpreter, and a carried control's box says it's view-only when that engine runs it. With no engine, Preview Form shows nothing and every carried control's box says it's unsupported. An engine's previews close when the engine is withdrawn, and the boxes say again what the engine runs once one comes or goes.

- **VB6's project files are read and written by the Basic provider** (#5625, part of #3411). The provider registers VB6's project type through the same host call any add-in uses, and HexIDE's grant gives that type VB6's identity, so `.vbp` and `.vbg` projects open, save, run and make as before, and `--no-vb6` still leaves them out. No other add-in can claim `.vbp`, `.vbg` or that identity, whatever order things load in.

- **File > Make, Make Project Group, Make with VB6 and Start with VB6 come from the Basic provider** (#5621).
  The provider registers what makes VB6's programs, and the four commands are unavailable for a project whose
  type has nothing registered to make it. A Make with VB6 whose compiler run fails to start is now reported as a
  failed build, where it used to end the command with only a log line. Where VB6 is found is unchanged: `VB6_EXE`, then its
  install folders.

- **The interpreter, its debugger and a program's MsgBox and InputBox now come from the Basic provider** (#5616, part of #3411). The provider registers its run engine through the host the IDE gives it, and the IDE reaches the engine only through that registration. Run, the debugger and the Immediate window behave as before.

- **The big-stack UI thread the IDE starts on now lives in Core** (#5615, part of #3411). HexIDE.Desktop's start-up no longer reaches the Basic provider for it; nothing a user sees changes.

- **A component class can describe its members to the Object Browser through Core's `IComponentMemberTable`** (#5610). It's optional, and it names the members a control has in a given library, as Common Controls 5.0 and 6.0 differ. A class without one is still described by its properties and events. What the Object Browser lists for HexIDE's own controls doesn't change.
- **The Object Browser lists a control library from the libraries registered with the IDE** (#5610). `IControlLibrary` gains `Version`, and a library can list the classes it declares beyond its controls through the optional `IControlLibraryContents`. A library without it is listed by the controls it registered.

- **Control libraries register through `IHexIdeHost.RegisterControlLibrary`** (#5599). The Basic provider registers its eight, and a library is asked what controls it offers only when something first needs to know. HexIDE's grant table now names the type-name namespaces each owner keeps: `VB` and the provider's libraries' names. A class in one of those namespaces is refused to any other owner, whether or not the provider has registered yet, and a library registers only under a namespace its owner's grant keeps.

- **Add-ins put a control in the toolbox with `IHexIdeHost.RegisterToolboxItem`** (#5594). `RegisterComponent` registers the class, and no longer adds it to the toolbox by itself. Both are owned: only the host an add-in is given takes them, and a class whose type name another registration holds is refused, naming both owners. A form, menu or line class, a container, or a type name in VB6's own `VB.` namespace needs a grant from HexIDE, which today only the Basic provider holds. The provider registers its own Form, controls and toolbox items this way, and the toolbox looks as it did.

- **The Basic provider draws the form designer's controls** (#5591), through a new add-in host registration, `IHexIdeHost.RegisterDesignerPictures`. Only an owner HexIDE grants it may register, which today is the provider alone. One drawer is held at a time, and the place the designer lends it takes only the control being drawn. Nothing the designer shows changes.

- **VB6 project-file keys and path helpers now live in Core** (#5521, part of #3411). The IDE no longer names the provider’s `SerializedProject` type; nothing a user sees changes.

- **A `tcp` listener must be on this machine** (#5465): `localhost`, `127.0.0.1` or `[::1]`, as a WebSocket
  listener already had to be. Whatever dials a listener first is taken as the language server, so a bind such as
  `tcp://0.0.0.0:6005` let any host on that network take the role. Such an entry is now refused with a
  configuration problem; a server on another machine is reached with `connect`.

- **Semantic tokens use deltas when the language server offers them** (#5447). Subsequent requests
  reuse the document's result ID and apply token edits, with a full request after an invalid delta or
  error. Closing the document or reconnecting clears the saved result.

- **VB-family read-only region text handling now lives in Core** (#5440, part of #3411).
  `ReadOnlyRegions`, its record types and the `SourceLines` helper sit beside the region contracts, so
  the IDE and provider share them without the IDE depending on the provider for this text handling.
  This changes nothing a user sees.

- **VB keyword casing and block auto-close helpers now belong to the IDE** (#5405, part of #3411).
  Their tests move with them, and Core's `Vb6TextEncoding.GetEncoding()` is public for provider callers.
  This move changes nothing a user sees.

- **The Basic provider owns a project's conditional compilation target** (#5404). The IDE asks the provider's
  conditional-code reader for the code window's default and passes it the selected preview.

- **A language's editing helpers register per language, through the host an add-in is given** (#5403). The code window's `#If` greying and bracket colouring, and the declarations the Object Browser and the Watch dialog list without a language server, come from the helpers the Basic provider registers for `vb6` and `twinbasic`. Nothing you see changes. A language with none registered gets none of the three, as a plain-text file has. A helper that throws is logged and answers nothing for that call, so it can't take the code window down.

- **The Basic provider owns its language packs** (#5395). Its 112 existing keys move out of the IDE's packs
  without changing translations; Standalone embeds the provider's English text. Parity, coverage and ownership
  guards cover both areas.

- **The default profile is now `neutral`** (#5393), offering every registered template and host References defaults. With VB6 installed it offers what `vb6` did; `--profile vb6` still selects `vb6`.

- **Automation asks the running-program contract about controls, pointers, lock keys and font names** (#5390), gathering interpreter references behind its adapter for the provider split. Internal refactor; no user-visible change.

- **A configured VB6 language server takes its claimed extensions from the bundled server** (#5384)
  when it ranks above that entry. Other extensions stay bundled; equal or lower priorities keep both
  servers, and add-in project ownership and carried `.cls` content checks still apply.

- **The macOS app menu now groups About, Settings… and Quit** (#5383). Command+Comma opens Settings,
  Command+Q follows the IDE's save-on-close flow, and Option+Command+H hides other apps. On a Mac,
  File, Tools and Help no longer repeat Exit, Options and About.
- **Complete Word uses Control+Space on macOS**, in place of Command+Space, which is Spotlight's
  (#5383). macOS also keeps Control+Space for "Select the previous input source", and that shortcut
  is on by default. To use the key, turn it off in System Settings > Keyboard > Keyboard Shortcuts >
  Input Sources; Edit > Complete Word works either way.

- **VB6 and 32-bit VBA7 trigonometry evaluates faster with the same x87 model bits**
  (#5337). `Sin`, `Cos`, `Tan` and `Atn` use guarded double-double
  evaluation, retaining the full model near rounding boundaries.

- **A publisher record is now requested with a form in hexide-io/HexIDE.Publishers** (#5323), not through HexIDE's own
  issue tracker. A check runs the packer's `verify-request` on each request and comments with what it found, and every
  record issued is listed there, in `publishers/`. TRUST.md says how to make and submit a request.

- **An add-in signed under a root this HexIDE doesn't carry now says so** (#5316). It used to look exactly like an
  unsigned or broken one. Packages now carry the public key of their root, and when the whole chain verifies under that
  key, Options → Add-Ins names its fingerprint and asks you to compare it with a newer release's TRUST.md. The add-in is
  still refused: HexIDE never trusts a root key a package brings. `pack` writes the key from the trust folder's
  `hexide-root.pub` and refuses one that didn't sign the intermediate. HexIDE builds from before this change refuse
  packages that carry the key.

- **Error Trapping defaults to Break in Class Module in the IDE** (#5303). A class's error that its direct standard-module or form caller handles now stops in the class by default, as in VB6. Break on Unhandled Errors in Tools > Options > Environment > General restores the old behaviour; a made program is unchanged.

- **Source-folder synchronization is shared by compound project formats** (#5148), with twinBASIC as
  its first format. Trees now sit directly inside the discovered project-local state folder, alongside
  tracked `.manifests` and ignored `.sync` state. Existing verified projections move across on their next
  synchronization; conflicting trees or manifests are retained and reported.

- **Foreign debug-adapter tests explain why Python was unavailable** (#4893). The harness now lists each rejected interpreter candidate and its timeout, exit code, unexpected output or start exception, and distinguishes an empty search from rejected candidates.

- **Shared code windows follow VB6's open and close prompts** (#2756). Opening another project's copy
  warns and activates the existing code window. Closing a shared copy with unsaved changes asks whether
  to save it, then offers the usual shared-file update after a save. IDE-driven closes keep their own
  unsaved-changes flow.

- **Make Project Group builds the selected projects** (#1515). The dialog lists the group’s projects in order,
  all selected, with Use Default Build Options ticked. Default options use each project’s output path;
  unticked asks where each program goes, starting in its project folder. Cancel or failure stops the build,
  and unsaved source edits are included without saving the developer’s files.

- **A compile error met while running now halts the IDE's interpreter** (#833). Debug breaks at the
  statement that raised it, Continue meets the error again, and End ends the run. Compile errors bypass
  On Error handlers; standalone runs and syntax errors found before starting keep their existing reporting.

- **Indent now defaults to Tab in the code window** (#709), matching VB6. Ctrl+Tab switches documents.

### Fixed

- **ProgressBar `Min` and `Max` save with VB6's number formatting** ([#5838](https://github.com/hexide-io/HexIDE/issues/5838)).
  Positive bounds round to six significant digits and use lowercase exponent notation below `0.001` and from `1e6` up.
  The decimal point is independent of the host culture.

- **Saving a VB6 form leaves inherited fonts out of intrinsic control blocks** (#5836). An unchanged
  inherited font stays visible in the designer and at run time, and saving the form no longer adds a
  `BeginProperty Font` block to each control that inherited it.

- **A line number can stand alone before a VB6 block's closing line.** The interpreter and bundled language
  server accept it even when it is the only line in the body. A number before the first `Case` remains a syntax
  error. Closes #5835.

- **A class can call its own `Append` procedure without parentheses** (#5834). The interpreter and bundled VB6
  language server now accept `Append s`. `Open ... For Append` still selects the file mode.

- **Module-qualified calls inside `With` can pass an indexed member chain** (#5832). Both VB6 parsers
  accept `Module2.Foo .Objs(0).Value, 1`, and the interpreter reads `.Objs(0).Value` from the `With` target.

- **VB6 Enum sentinels such as `[_First]` and `[_Last]` now parse and run** (#5831). Both grammars accept
  their declarations and bare or Enum-qualified reads. The interpreter reads the declared constant values,
  including in `For` loop bounds.

- **LSP hints tagged Unnecessary now fade without a squiggle** (#5808). Other diagnostics keep their severity squiggles.

- **The Standard toolbar keeps showing the selected control's position and size when Undo or Redo
  changes another control** (#5806).

- **The Edit menu names form designer undo and redo steps in the IDE's language** (#5799). A step such as
  moving, aligning or pasting controls was named in English inside the translated "Undo" pattern. Control
  names and VB property names stay as they are.

- **Undoing a Line's drag in the form designer puts its endpoints back exactly** (#5797). After a drag by a fraction
  of a pixel, as with Align to Grid off, Undo left X1, Y1, X2 and Y2 a few twips from where they were, and a save
  kept them. A move too small to shift the Line's box can now be undone too, and the step is named "Move" rather
  than "Move/Resize".

- **Dragging a Line with `interact` leaves an undo step** (#5789). When a press removes its target
  in a window that stays open, the release reaches the pointer capturer or the control under the
  release point, and the reply names the removed target and the release recipient.

- **`move_control` refuses a Line and reports its current endpoints** (#5784). The reply points to
  `set_control_property` for endpoint edits. `get_form_controls` explains why a Line's summary bounds
  read zero and how to inspect its endpoints.

- **Dragging a Line in the form designer no longer writes a wrong position when HexIDE can't run its container's scale**
  (#5759). The drag added a distance worked out in twips to X1, Y1, X2 and Y2, which are held in the container's own
  scale, such as a PictureBox whose ScaleMode is User, and a save kept the wrong values. The Line now stays where it
  is, as it already did when the scale rules failed. A Line in a scale HexIDE runs moves as before.

- **A running program’s box with no title no longer shows the IDE’s name when no project stands behind it** (#5646). MsgBox and InputBox use an empty fallback caption; project-backed runs keep their existing App.Title substitution.

- **Source-folder synchronization bounds its recovery copies** (#5580). After a changing sync succeeds, verified transactions older than seven days are pruned only outside the newest ten; active recovery journals, links and external edits remain protected.

- **Project Explorer labels a `.twinproj` as a twinBASIC project** (#5579). The caption is translated
  in every shipped language.

- **The IDE's downloads no longer carry the add-in packer's files** (#5571). v0.7.0's held three of them, among them a
  `HexIDE.AddinPacker.exe` with nothing beside it for it to run. The packer still builds alongside the IDE, which packs
  the first-party add-ins with it.

- **An empty VB6 PictureBox supplies Long zero when read as a value** (#5549). Operators, Let and output
  use that default. A PictureBox holding a picture still reports its native handle as unimplemented.

- **An async Find invoke reports the message box it opens** (#5532). IDE button and menu invokes wait
  up to two seconds for an exposed command task or a new modal dialog, and say when work is still
  running at the limit.

- **Line endpoints follow the current scale and origin of their form or PictureBox** (#5530).
  VB6 code reads and writes `X1`, `Y1`, `X2` and `Y2` in the container's current units after changing its scale.

- **A control used as an operand reads its default member** (#5504). Arithmetic, comparisons, bitwise operators, `Like`, `Not` and unary negation now use the modeled intrinsic default, preserving late-bound comparison behaviour. Unmodeled defaults, including a PictureBox’s picture handle, remain refused under #790.

- **On-type formatting tests allow time for their own answer continuations** (#5497). The fixture
  gives each client a longer budget so scheduling delays do not trigger the product's timeout fallback
  before a scripted answer arrives; the IDE's budget remains 250 ms. The typing-before-timeout test
  uses a 2-second budget as a mitigation: its typing continuation still races the timeout under load.

- **Linked-editing headless tests wait for their expected state** (#5496), avoiding a fixed delay that could expire before the debounced request completed on a loaded runner. Negative request checks retain a wait beyond the debounce; product behaviour is unchanged.

- **The Properties window's colour picker translates its Palette and System tabs** (#5487).

- **A running ListBox draws its selection in the program's Highlight colours** (#5473),
  including when focus moves away. The focused list marks its ListIndex row with an inverse dotted
  rectangle; checkbox lists keep their checkbox column outside the highlight and focus mark.

- **Completion descriptions wrap within 400 DIPs** in the code window and carried-file editor (#5471), preserving line breaks and keeping short descriptions at their natural width.

- **Menu Editor deletes apply when OK is pressed** (#5457). Deleting a selected menu no longer loses the edit, and Up and Down keep the moved item selected for repeated presses.

- **Menus save in the Menu Editor's order** (#5431). Adding or moving a menu beside loaded menus now
  preserves the designer's menu bar order when the form is saved and reopened. Deleted menus also leave
  the designer's component list.

- **`get_form_controls` follows the open designer's Menu Editor state** (#5430). Added menus appear immediately, deleted menus disappear, and menus follow their tree order without `zOrder`. Looking up a newly added menu by name returns its properties instead of throwing; a component the designer does not draw is listed after drawn siblings with an explanatory note.

- **Menu Editor refuses split menu arrays** (#5428). OK keeps the editor open and selects the faulty row when array elements cross submenus or have another sibling between them. An element’s own submenu is accepted between consecutive elements.

- **A translation of a key the IDE doesn't hold at the time is no longer lost when the language's translations are saved** (#5394).
  - **Before:** the user's translations dropped such a key when they loaded, and the next save of that language wrote the file without it.
  - **Now:** it's kept and saved with the rest, and applies once something that holds the key is registered. Clearing a language's last
    translation, or resetting it, leaves a file that still holds kept ones.

- **System colour names follow the IDE's language** in the Properties window's colour picker (#5392).

- **Output and concatenation read intrinsic controls' default values** (#5385). `Debug.Print`,
  `Print #` and `&` use the value of the default member. `Write #` quotes numeric control defaults
  and writes Boolean defaults as Booleans.

- **On macOS, reading a running form's menus through accessibility or searching Help no longer raises their Click events** (#5379). A real open raises Click from a posted dispatcher job, and changes it makes appear during that open.

- **Menu shortcuts raise KeyDown before their Clicks** (#5371), with the form first when KeyPreview is on. A disabled Ctrl+letter item reached through enabled, visible menus then raises KeyPress without typing into the focused TextBox.

- **Bookmarks follow their statements through edits in an open code window** (#5334). A bookmark disappears
  when its line is deleted and follows its statement onto the joined line when the join preserves that statement.

- **Projects containing an MDI form retain it on load** (part of #5313). Existing `VB.MDIForm` files appear
  beside other forms, open for code editing and save with their original designer headers. Opening their
  designer or running one explicitly refuses with #5313; the MDI designer and runtime remain unimplemented.

- **Find and Replace's Use Pattern Matching uses VB6 wildcards** (#5312). Searches ignore case,
  stay within a line and report malformed brackets or ranges. Replacement text remains literal,
  and Match Case is disabled while pattern matching is selected, preserving its value.

- **Find Next with Direction Up skips overlapping matches** (#5308). Plain-text searches resume at the selected match's start, so searching `aa` in `aaaa` selects offset 2 and then 0, as measured in VB6.

- **Find Next asks before wrapping in Current Module and Current Procedure** (part of #5307). Down and Up searches continue only when confirmed, then stop where the search began. Reopening Find or Replace, changing search options or switching documents starts a new search.

- **A running TextBox honours MaxLength and Locked** (#5300). Both properties load from the form and can be read and
  changed from code. MaxLength limits typing, paste, and assignments to Text and SelText. Saved text stays intact when
  it exceeds the limit, as does existing text when the limit is lowered. Locked blocks user edits, and Cut copies the
  selection without removing it.

- **Step Into a called standard-module Sub stops at its declaration first**, before its first statement, as measured in VB6 (#5295).

- **The Object Browser lists Form’s methods in the VB library** (#5293), alongside all its measured properties and events. UserControl and PropertyPage retain their existing member lists.

- **Saving a `VERSION 4.00` form preserves its palette mode** (#5274). A `VB.Form` without
  `PaletteMode` now gains `PaletteMode = 1 'UseZOrder` when saved as `VERSION 5.00`, matching
  [VB6's measured upgrade](docs/vb6-fidelity-oracle/serialization--file-format-fidelity.md).
  Existing palette lines and the verbatim designer text shown before saving are preserved.

- **A Line's `DrawMode` saves with VB6's trailing comment** (#5263), preserving the measured spelling
  and spacing in `.frm` files. The default value is omitted.

- **Math intrinsics follow the project's VB6 or VBA7 target** (#5259). In VB6 and 32-bit VBA7 projects,
  `Sin`, `Cos`, `Tan`, `Atn` and `Sqr` use the x87 rounding model. In 64-bit VBA7 projects,
  `Tan` divides the Double results of `Sin` and `Cos`.

- **Text comparison folds the measured full-width digits and letters and kana forms** (#5253).
  StrComp, Option Compare Text and Collection keys now share the measured kana order,
  including small and voiced kana and the prolonged and iteration marks. Text searching is unchanged.

- **Deep procedure walks release nested continuations after event-pump suspensions** (Closes #5166). DoEvents, window built-ins such as MsgBox and InputBox, and awaited proxy calls now count toward the existing normal-return unwind yield.

- **PictureBox ScaleWidth and ScaleHeight round the inside to whole pixels** (#5162). Sizes round to
  whole twips first, half to even, then whole pixels before subtracting the border. Saved and assigned
  Width and Height keep their existing storage and readback; user scales share the corrected inside.

- **Forms recover saved list items from a cut-short `.frx` record** (#5147). HexIDE logs the load
  error at the control's declaration. ListBoxes and dropdown-list ComboBoxes can run with the
  complete items and their data, and Save As writes the recovered records.

- **Late-bound ListBox and ComboBox members report the measured VB6 errors** (#5135), including
  Collection items, Object/Control function results and CallByName. Missing indexes raise 385,
  read-only writes raise 383, and List(-2)/List(-3) writes raise 7 while preserving the measured
  selection movement and item state.

- **ListBox check boxes and columns draw in the designer** (#5133). Saved Style 1 lists show
  unchecked boxes, and Columns lists flow down then across at the measured 120-pixel pitch.
  Running lists use VB6’s measured whole-pixel column pitch instead of dividing the inner width evenly.

- **A form whose TabIndex is written in hex, such as `TabIndex = &H3`, keeps its tab order** (part of #4988). The
  reader refused the value, so the control's siblings were renumbered and a save wrote a different TabIndex into one of
  them. It now reads the value as VB6 does, and a save writes it in decimal.
- **An unquoted Tag in a .frm, such as `Tag = abc`, is refused, as VB6 refuses it** (part of #4988). It was read as
  text and saved back quoted. Now it's logged as an invalid value, the Tag keeps its default, and a save writes the
  line back as it was, as an unquoted Caption already is.

- **SSTab dimensions accept assignments in every ScaleMode** (#4970). TabHeight and TabMaxWidth
  convert with the horizontal scale and keep whole HIMETRIC, with exact halves rounded down and
  positive values that round to zero retained. Millimetre, centimetre and user-scale reads still
  refuse explicitly, now naming #5439. Closes #4970.

- **The remaining measured coordinate cases run** (#4693). A UserControl saved in User mode without extents
  uses twips. Its scale members through an Object holding Me or the extender raise 438, and Set of the UserControl base-class
  name reports the measured compile error. Invalid ScaleX/ScaleY argument counts report compile errors
  early-bound and error 450 late-bound. A centimetre-loaded PictureBox Line reads and writes its whole-twip
  endpoints in the container’s current scale, its origin included.

- **Toolbar image bindings and missing alternate images follow the measured VB6 cases** (part of #4407).
  Rebinding the same list preserves button images, list references bind through Let, invalid objects raise
  35610 without clearing the previous list, and mismatched populated alternate sizes raise 380. False and
  Date image selectors are accepted. Saved list names ignore case; unresolved references load and read as
  error 430. Disabled images without an alternate are embossed, and hot flat buttons use their normal image.

- **The design-time Font dialog offers scripts and sizes for the selected font** (#4338). Script choices write their measured Charsets, open on the saved script and keep it across font changes when supported. MS Sans Serif offers Western alone and its measured bitmap sizes.

- **Stepping passes over `Dim`, `Static` and `Const` declarations** (#4326), matching VB6’s measured F8 stops. `ReDim` remains a step position, and existing declaration breakpoints and Run To Cursor targets still pause.

- **A running report ListView uses its Font for labels, sub-items, headers and label editing** (#2895). Saved bold, italic, underline and strikethrough styles are honoured; runtime font changes redraw the control and update an open editor. Rows and headers grow with the font while retaining the default geometry.

- **Picture properties show their picture kind in the Properties window** (#2715, #2872). Click
  the value cell and press Delete to clear the picture as one undoable edit.

- **Saving a shared module, class or form preserves each project's edit** (#2756, round 1). Group saves write one changed copy per file and let you choose when several copies changed. After saving, the IDE offers to update the other projects' copies, asking separately before discarding unsaved changes. A per-copy disk check asks before a stale copy overwrites a newer file; unattended saves refuse when consent is needed. Closing or reloading a project stops if a selected shared copy remains unsaved. Dialogs are translated into every shipped language.

- **The form designer’s caption draws the form’s Icon** (#2716), updating when an icon is loaded or
  undone, and when BorderStyle changes through the Properties window, undo or redo. Forms without an
  Icon line use the shared neutral form icon; `(None)` keeps the form glyph as a generic window stand-in. Tool-window styles and ControlBox False show no caption icon.

- **SSTab designer saves now match VB6’s measured page records** (#2696). Every tab writes its
  ControlEnabled flag, and each tab shown in the designer retains an empty TabPicture record in the
  form’s companion file.

- **Project forms in the Object Browser include their controls and Form properties** beside code declarations in one alphabetical list (#1968). Control arrays appear once, menus include every level, and intrinsic events are omitted. UserControls and PropertyPages use their own designer root properties; root methods remain pending #5293.

- **Saving a PropertyPage in an ActiveX Control project writes `VB_Exposed = True`** (#1661),
  even without an edit and on its first save. The module and open code window take the same change; the other
  header lines stay as read, and UserControls keep their existing exposure.

- **Simple Combo Height snaps to whole list rows** (#1655) on load in the designer and at run time,
  and on measured assignments from code, for the seven measured plain fonts. The edit box uses its
  measured font height, the list fits whole measured rows, and the next designer save writes the snapped
  Height. Other fonts and the unmeasured assignment interval retain their previous behaviour.

- **The Standard toolbar shows selection positions and sizes in the Properties window's units** (#1641), rather than pixels: controls use their container's ScaleMode, forms include their frame in twips, and size reads `W x H`. Fractional values keep the Properties window's precision.

- **A form's Properties window now always offers BorderStyle** (#1596). Choosing a different style
  resets MinButton, MaxButton and ShowInTaskbar as VB6's designer does, with the style and its
  consequences undone together.

- **References shows each library's measured language** (#1468, part (b)): Standard for LCID 0,
  English/Standard for 9 and English/United States for 0x409, with localized labels. Other LCIDs retain
  the previous English/Standard text pending measurement.

- **Copying a container keeps a carried control when its name is already taken** (#1458). A block
  declaring one control takes its class's next free default name, with its properties and companion
  records intact. Repeated pastes take successive free names, and undo removes the copy.

- **Missing intrinsic-control members raise trappable error 438 when reached late-bound** (#1433).
  Reads, writes and calls through Object, Control or Variant reaching the shared missing-member fallback
  consult VB6's measured member inventory;
  members VB6 has but HexIDE does not implement still stop the run with a named refusal.

- **Multi-select ListBoxes follow VB6's measured keys, selection and focus rules** (#1424). Home, End, page and letter keys move the focus, with Extended lists selecting from the anchor with Shift. Shift drags use the anchor, Ctrl+Shift clicks keep outside selections, and code selection and item edits maintain the measured focus and anchor.

- **twinBASIC archive sources reach only twinBASIC language servers** (#1122). Source previews require
  a server claiming their extension and declaring `twinbasic`, so imported VB6 source names cannot
  produce misleading VB6 diagnostics. Other archive entries and Office modules retain their routing.

- **FlatScrollBar accepts VB6's measured property conversions** (#1097). Its Integer properties and
  Enabled convert before validation, MousePointer updates the cursor, hidden `[_Value]` reads and
  writes Value, and Refresh redraws without an error.

- **Slider stores take VB6's measured conversions** (#1091): numeric, Boolean and Text properties coerce before validation, Null preserves the previous value with error 94 (13 through Object), and MousePointer accepts 0–15 and 99 and updates the visible cursor.

- **Continue retries a faulting `Case` expression alone** after Debug, preserving the selector and earlier
  Case tests instead of running the whole `Select Case` again (#1079). Comma-separated Case lists retain
  their existing retry behavior pending measurement.

- **Breakpoints follow their statements in an open code window** (#1053). Inserts, pastes, deletes,
  undo and redo move their conditions with them; deleting a marked line or joining it onto the line
  above removes its breakpoint. Header refreshes move breakpoints once, including on the first body
  line. Bookmarks retain their existing behaviour pending #5334.

- **A procedure's locals no longer unlock a renamed variable's Attribute lines** (#1013). The IDE and
  bundled server count module-level declarations consistently, so adding or deleting a local keeps
  the run protected, whole-file replacements accepted and its qualifier updated at save.

- **SavePicture writes the measured picture formats instead of stopping the run** (part of #992).
  It preserves BMP pixels and indexed palettes, saves the measured GIF subset as an indexed BMP,
  JPEG as a 24-bit BMP, and a single 32×32 icon as an icon, regardless of the destination extension.
  Empty pictures and missing folders raise the measured VB6 errors; existing destinations and unmeasured layouts still refuse.

- **Forms and PictureBoxes raise Paint and support Refresh** (#991). Paint follows showing, growth,
  restoring and visibility changes, after Activate on first Show. Refresh raises Paint before returning
  and restores drawing kept by AutoRedraw; drawing made with AutoRedraw False is discarded by Refresh.
  AutoRedraw True suppresses Paint, and PictureBoxes raise Resize when their size changes while shown.

- **Typed intrinsic results retain their VB6 type** (#985). The remaining measured conversions, numeric,
  predicate, colour and formatting functions now use typed Case conversion and arithmetic overflow;
  `Join` also returns a typed String with a Variant array argument. Unmeasured argument forms keep
  their existing behaviour. Closes #985.

- **String and Boolean For counters raise VB6’s compile error "Type mismatch" when reached** (#984), before evaluating the header, including under On Error Resume Next. Closes #984.

- **The code window's Object and Procedure boxes follow the caret** (#936), including blank lines and
  comments before a procedure. Moving away from a handler lets selecting it again navigate back, without
  caret-driven updates moving focus or generating event stubs.

- **Fixed-size Labels wrap their captions even with WordWrap off** (#921), at runtime and in the designer. Centred captions align each wrapped line independently; AutoSize Labels retain their existing WordWrap behaviour.

- **VB6 control captions show their access-key underlines without Alt** (#919). The form designer and
  running forms now underline the marked letter in CommandButton, Label, CheckBox, OptionButton and
  Frame captions.

- **VB6 control edges draw their 3D and Flat bands** (#918). CheckBox and OptionButton wells use the sunken system-colour pair, or two WindowFrame pixels at Flat. TextBox models and saves Appearance, drawing a sunken pair or one WindowFrame pixel; BorderStyle 0 keeps its previous drawing. CommandButton's raised edge uses whole pixels, retaining its pressed sunken style and caption placement.

- **Rounded Rectangle and Rounded Square now have visibly rounded, circular corners** (#916),
  using VB6’s measured quarter-side corner ellipse instead of a radius of 1% of each side.
  The designer and running forms share the correction; Rounded Square remains centred.

- **CommandButton Style controls whether BackColor is painted** (#913). Standard buttons paint the
  button face in the designer and at run time; Graphical buttons paint their stored BackColor. Style
  appears in Properties, saves in VB6’s position, reads as an Integer and refuses runtime assignments
  with error 382.

- **An in-box run shuts out the form designer while running or paused** (#870), so designer changes cannot
  move breakpoints away from the running program's line numbers. Designer tabs keep their undo history,
  selection and position for End; Toolbox, Properties and Form Layout return only if previously showing.
  Designer commands and automation refuse changes until the run ends; other View commands and their keys
  keep working when the focused designer leaves the dock. External debug sessions are unchanged.

- **Break When Value Is True watches break once when their value becomes true** (#869), including Strings that
  CBool reads as True or cannot convert, as measured in VB6. Conditional breakpoints keep their existing rule.
  The String `"0"` keeps not breaking while VB6's repeated breaks remain unexplained.

- **Image is available in the toolbox and through designer automation** (#860). An empty Image shows
  VB6’s grey dashed outline in the designer, so it remains visible when deselected; a running form still
  draws nothing there.

- **The Menu Editor checks names when OK is pressed** (#853). Invalid names, captioned items without names,
  control-name collisions and missing or out-of-order menu-array indexes show the measured refusal and keep the
  editor open with the faulty row selected. Next still allows unfinished names.

- **A program's message box holds every loaded form until it is answered** (#834). Other forms take no
  clicks while it waits, and hiding and showing its own form no longer lets clicks through. Overlapping
  boxes keep the forms held until the last answer; each form keeps the program's own Enabled setting
  and its controls keep their appearance.
  Timer scheduling is unchanged.

- **A program’s MsgBox honours its default-button bits and Enter/Escape** (#827). The default takes
  focus, Enter answers the focused button, and Escape answers as closing does. Both keys require
  a complete press and release, in the IDE and the Standalone runner. Closes #827.

- **`Load` copies a control-array template’s current properties** (#807), including Label colours,
  caption, position, size, Tag, Enabled, FontBold and Alignment, and TextBox Text. Changes made before
  loading an element now carry over instead of reverting to the `.frm` values; new elements still start hidden.

- **Intrinsic controls read and write their default properties in Let assignments** (part of #790): TextBox, ListBox and ComboBox use Text; Label and Frame use Caption; buttons and scroll bars use Value; Shape uses Shape, with writes through As Object. Remaining control defaults retain their explicit refusal.

- **Palette colours retain their OLE value** when assigned at run time or loaded from a `.frm`, and paint as the RGB of their low three bytes, matching the measured VB6 behaviour. Saving a form preserves the palette colour's high byte. Closes #786.

- **Find Next finds adjacent matches when searching down** (#704). Plain-text and pattern searches resume at the end of the selection, including when the caret is at its start, without finding overlapping matches.

- **The run-time error dialog refuses a close without an answer** (#607). Its close box and Alt+F4 leave it open, as Escape already does. End and Debug still answer it, and closing it from code or closing its owner still works.

- **Signed exponents on whole numbers parse in the bundled VB6 server** (#482). Valid literals such as
  `1E+30` no longer receive a syntax diagnostic, including in constants and conditional directives.

- **View > Last Position now returns to the lines VB6 remembers** (#69): edited lines, Definition and
  Find origins, and the caret at run start. Its eight entries cycle, cross code windows and reopen closed
  ones.
- **Ctrl+Shift+F2 now goes to Last Position, as in VB6** (#69), and Cmd+Shift+F2 on macOS. Clear All
  Bookmarks no longer has a key. If you used it, remap it in Tools > Options > Environment > Keymap. It's
  still on the Edit > Bookmarks menu and the toolbar.

### Security

- **Disabling an add-in, revoking its consent, or a revocation list naming it, takes out everything it registered at
  once** (#5661). Its
  menus, commands, tool windows, Options pages and project templates now go immediately, as its language servers
  already did, including ones it registered after it started. Before, a revoked add-in's later tool windows and
  Options pages stayed until HexIDE restarted. Its code still unloads at the next restart, and Options says so.

- **A project's names can no longer put Make's files outside their folder** (#5622). A form's or module's name, the
  project's `Name` and `ExeName32` were each joined onto a folder unchecked, so a project from elsewhere could make File >
  Make write a member's file above its staging folder, or Make Project Group, Make with VB6 and Start with VB6 write and
  start a program beside the project's folder. Each is now refused before anything is written, naming the field. A
  path in `ExeName32` is refused, though VB6 accepts one when building in place; `Path32` still names the folder.

- **Disabling an add-in, or revoking its consent, now takes out the controls it registered** (#5601). The toolbox drops their items and the designer stops offering their classes, as the add-in's other contributions already went. The Basic provider's controls stay.

- **A package can no longer take HexIDE's own add-in ids** (#5597). A package whose manifest id is `hexide.` or under it, in any case, loads only if HexIDE's first-party key signed it; otherwise it's listed with an error naming the reserved id. What an add-in contributed is now kept by owner, so disabling or revoking a package that names the Basic provider's id no longer takes out the provider's themes, text or designer drawer.

- **HexIDE checks the add-in revocation list every hour, not only at startup** (#5577). A session left open for days
  used to keep running an add-in revoked after it started. The check runs in the background while any add-in is
  installed, asks for the list only if it has changed, and stops when `revocationListUrl` is empty. When a newer list
  revokes a loaded add-in, HexIDE marks it Revoked and takes out its menus, commands, tool windows and language
  servers. It also stops sending it events. Its code stays loaded until HexIDE closes, so a notice names the add-in
  and offers to close HexIDE, with the usual prompts to save; the next start refuses it. Options → Add-Ins now says
  when the list was last checked, that the last check failed, or that checking is off.

- **A revoked first-party add-in build is now refused on a default install** (#5572). HexIDE fetched the published
  revocation list at startup only when a third-party add-in was installed, so with only the bundled add-ins it never
  saw a revocation of one of them until HexIDE itself was updated. It now fetches whenever any add-in is installed,
  with the same three-second limit, and starts normally if hexide.io can't be reached.

- **A language server entry that only connects is announced, as a new command is** (#5465). Before, an entry in
  `lsp-servers.json` with no `command` and a `tcp` or `websocket` `connect` endpoint was never announced. Anything
  able to write that file could make HexIDE dial any host, another machine included, and send it the project's
  folder (a path under the user's profile) in `initialize`, then the open documents, unannounced. The address an
  entry dials is now part of what the seen store records, so a new or changed address is announced at startup and
  confirmed before a test launch. Entries that only connect, and `tcp` entries with both a command and a `connect`
  endpoint, are announced once after upgrading.

- **Running the release workflow again for a published release is refused before anything is built** (#5424). It used
  to replace that release's downloads, the signed add-ins and the installer among them, with a build of whatever commit
  the new run was on, under the old tag. A draft release can still be re-run until it is published. The release job
  checks again just before uploading, in case the draft was published while the run built.

- **The add-in revocation list can name a signing key** (#5315). A stolen publisher key can now be revoked on its own,
  leaving the record issued for the publisher's new key standing. A revoked first-party key stops the add-ins signed
  with it. A revoked marketplace intermediate key stops the add-ins under it, except first-party ones. Earlier
  versions ignore key revocations and still apply the rest of the list. The add-in packer won't issue a revoked key,
  leaves a key replacement away from one to the maintainer, and won't sign a revocation list HexIDE would ignore.

- **A release signs its first-party add-ins in a job that builds nothing** (#4740). The signing key used to sit on every
  release build runner while each package's build-time code ran. Now only a separate signing job receives it, scoped to
  a GitHub environment. That job runs the add-in packer, built elsewhere without the key, and the build runners copy in
  the signed packages. The release downloads are unchanged.

## [0.7.0] — 2026-11-23

### Added

- **Brands can name their project-local state folder and sidecar** (#5149). Stock and branded
  distributions discover and reuse existing state without creating a second copy. When several
  locations exist, a session-only choice is required before loading or writing; links and recovery
  copies are excluded from discovery. Folder-sync refusals identify unavailable state paths and
  explain that nothing is read or written there. A sidecar that is a link, or is no longer where it
  was found, is reported once per project per session, naming the path, because the project's
  bookmarks and breakpoints are then neither loaded nor saved (#5163).

- **Lossless stream writing for version 1 twinBASIC containers** (#5141). Published `.twinproj` and
  `.twinpack` fixtures round-trip byte for byte, and invalid snapshots are refused before any bytes
  are written.

- **Ten `.twinproj` fixtures saved by the twinBASIC IDE itself, and the harness that made them** (#5139). The harness,
  `tools/twinbasic-oracle/`, opens a project in the stock IDE in a VM, makes one known change through its front end,
  and keeps every save. The fixtures cover a new project, reopening, a one-character edit, a module added and
  renamed, a folder, a form and a setting. They are the oracle the `.twinproj` reader and writer are checked against.

- **ListBox and ComboBox now expose `NewIndex` and per-item `ItemData`** (#5106). Values follow sorted and explicit insertions, removals, text replacements and appends, including checkbox lists, with VB6's measured direct-call types, conversions and errors.
- **Saved ListBox and ComboBox items load from their `.frx` records** (#5114), together with their decimal Long data and no initial selection. Saved order and the original companion bytes are retained; undecodable records refuse before showing a partial list.

- **Add-ins can report a failure after loading** (#5072). `IHexIdeHost.ReportFailure` logs a warning
  naming the add-in and shows its latest message and time below its status in Options → Add-ins,
  without changing the status. Reports last until the next start, including across enablement changes.

- **Automation reaches native menu bars** (#5066). `dump_visual_tree`, `inspect_element` and `interact`
  accept `window: "menubar"` for the application's native menu and the active window's native menus,
  including headless runs. `invoke_menu_item` also accepts the app menu's title as its first segment.

- **Inline values while an external debug adapter is paused** (#5049). The code window uses the selected
  Call Stack frame's location and variables, and evaluates expressions through watch evaluation, under
  the same Show inline values while debugging setting as the interpreter.

- **Add-ins can open a document and select an LSP range** (#5035). A running claimed-command handler can
  call its connection's `GoToLocationAsync`; unavailable documents and invalid ranges return false.

- **Default profiles can set every user-facing editor starting value** (#5016), including font and size,
  inlay hints, code lenses, bracket colours, indent guides and sticky scroll. Saved user choices still win.
  A guard requires each new setting to be allowed or explicitly excluded with a reason; security,
  disk-reload, user colour edits, AI tool consent and window state remain outside profile defaults.

- **Linked editing** (#5015): opt in under Options → Editor → General to rename a variable’s other uses as you type when the language server supplies linked ranges. Linked edits undo together; Escape ends the link. Off by default and configurable in white-label profiles.

- **Inline values while debugging** (#5014). Offering language servers can show values beside visible
  code while paused, resolved through Locals and the watch evaluator. The display refreshes on stops,
  server refreshes and scrolling, and clears on continuation. Options → Editor → General includes
  “Show inline values while debugging”, on by default and configurable by a profile.

- **RDCore targets give Labels and PictureBoxes `Opacity`** (#4982), following RDC's measured defaults, range errors, form-file values and opaque background blending. Hiding a PictureBox preserves its opacity and showing it restores that alpha. VB6 and VBA projects keep refusing the member.

- **A project that targets RDCore takes RDCore's PNG pictures and an Image's `Opacity`** (#4967). With
  `[HexIDE] Targets=RDCore`, or opened as an `.rdproj`, `LoadPicture` reads a PNG as RDC does, and an Image or
  PictureBox shows it. An Image has RDC's `Opacity` too: 0 to 1, 380 outside that, read from the form file, and
  drawn see-through. VB6 and VBA projects are unchanged: a PNG is still 481, and an Image has no `Opacity`.

- **Clipboard's RTF text, and `GetFormat` for every format** (#4955), as vb6.exe was measured. `GetText` and `SetText` with `vbCFRTF` read and write RTF beside the plain text, and `SetText` with `vbCFLink` raises 294. `GetFormat` reports 1, 7, 13 and 16 while text is on the clipboard, `vbCFRTF` while RTF is, and False for the rest. Data another application put there in other formats is still refused (#5075).

- **A menu bar changed and changed back before the next message no longer stops the program** (#4946). As in VB6, it changes nothing and raises no Resize.

- **A fresh standalone StdFont takes the measured values of every member** (#4926), including conversions, font substitutions and Weight 350 and 500 readbacks. Unmeasured values and states still refuse explicitly.

- **Type arrays and array fields now support their measured record layout** (#4925). Get/Put pack
  elements in order, retain fixed String widths and restore dynamic bounds from descriptors. Collection
  array fields `As New` instantiate lazily; object array fields retain their declared type. Inverted
  field bounds and arguments on scalar, Variant and Object fields report the measured errors, and
  successive index groups reach nested Variant arrays.

- **A Let through a class's default member that returns an object** (#4906) assigns that object's default property, as vb6.exe does, where it refused. A default property with no Get, given arguments, is 450 late-bound and a compile error early-bound.

- **RDCore sees references between a group's projects** (#4899). When a project of a group references another
  project of the group, as VB6 writes it (`Reference=*\A..\Lib\Lib.vbp`), the `.rdproj` HexIDE writes for RDCore now
  names that project. Its classes are then bound in the referencing project instead of being reported as undefined. This
  needs an RDCore that reads `.rdproj` format 1.3 (RDCore.SDK 0.1.9-alpha). A reference to a project outside the group is
  left out, as VB6 can't resolve it either. The `.vbp` and HexIDE's own interpreter are unchanged.

- **`InputB` and `InputB$` read raw file bytes into a String** (#4895; part of #1510),
  including odd byte counts, without code-page or line-break conversion. Binary and Input files follow
  the measured VB6 positions and errors. Binary reads past the end, Append reads and detected changes
  by another process remain explicitly refused.

- **List members as you type** in Options → Editor (#4870). On by default, it can be turned off to keep
  letters from opening completion lists in code windows and carried files. Trigger characters and
  Complete Word still open lists, and typing still refreshes them. Profiles and distributions can set
  `listMembersAsYouType` through `settingsDefaults`; the built-in profiles keep their current behaviour.

- **ListImage.Draw paints into a Form or PictureBox** (#4849). Their read-only hDC values identify drawing
  surfaces within the run, with stable window handles and renewed AutoRedraw handles after Cls or resize.
  Draw uses twips and the ImageList’s size, mask and BackColor, including transparent and highlight styles.
  Zero and retired handles draw nothing; unknown or native device contexts explicitly refuse.

- **Measured PSet footprints at widths 9, 11 and 12** (#4841): forms and PictureBoxes draw each recorded
  pixel, including the shifted width-9 footprint at a fractional point. PSet now supports widths 2–12;
  widths above 12 and thick Line/B/BF remain explicitly unimplemented.

- **An opt-in unobserved-task probe for the IDE test suite** (#4833). Set `HEXIDE_UNOBSERVED_PROBE`
  to a file to record faulted tasks at test boundaries, with the test name and exception.

- **A project can select RDCore's predefined `#If` constants with `[HexIDE] Targets=RDCore`** (#4821).
  Interpreter runs and code-window greying use its host table, including Linux and Linux64; the key
  chooses constants only, not the run engine. Projects opened through the `.rdproj` type default to
  the same editor target. The key is plural and its value a `;`-separated list, as MSBuild's `TargetFrameworks`, so that naming several
  targets later needs no second key; one is taken for now. A list, an unknown value, or the singular `Target`
  survives saving unchanged.

- **Measured thick points and circles** (#4813): PSet draws the recorded footprints at widths 2–8 and 10;
  full circles draw the two recorded width-2/3 shapes at radius 10 pixels, aspect 1 and whole-pixel centres
  with transparent fill. Unmeasured shapes refuse with #988. Thick Line and boxes remain refused because
  the tried line rasterisers do not reproduce every measured grid.

- **Standalone StdFont accepts its measured assignments** (#4807), including False flags, name and charset substitutions, size rounding and Weight rows. Failed assignments preserve every member; unmeasured values retain explicit refusals.

- **Window inspection reports ownership** (#4795). `inspect_element` includes the Avalonia owner's
  name and title in `frame.owner`, and on Windows reads `frame.nativeOwner` from the HWND too, so a
  running program's modal form can be checked against the owner Windows actually uses.

- **Add-in project types can name HexIDE's VB6 form format** (#4788). `FormFormat = "vb6"` reads and
  writes forms, UserControls and PropertyPages through the same format as a `.vbp`. A contributed
  project's component libraries also populate its designer toolbox. Unknown format ids leave the
  affected forms out with a localized explanation, without preventing the project from opening.

- **Deep-recursion diagnostics** (#4775): a repeatable Release probe records time, allocation and GC counts on the IDE-sized thread, with a structural regression guard for allocation growth during Error 28 unwind. Measurements under WSL and on Windows identify garbage collection as the dominant cost; interpreter behaviour and process GC settings are unchanged. Cutting what a call allocates is #4919.

- **Standalone PropertyBag persists the measured StdFont rows** (part of #4741), preserving VB6’s bytes before and after a font property is read. Reading a stored font returns a new Font with the measured realized properties and default Name. Unmeasured font streams and other objects remain explicitly refused.

- **Standalone PropertyBag supports the remaining measured scalar and call cases** (part of #4741): Error values persist as SCODEs, names use VB string conversion, defaults compare after conversion, and lone UTF-16 surrogates round-trip verbatim. Invalid Contents types raise 13 without changing the bag, matching p-code; early-bound member errors surface as compile errors when executed and late-bound calls raise VB6’s measured runtime errors. The UserControl bag remains refused.

- **GoSub, Return and computed On GoTo/GoSub run for procedure-level labels** (#4726), including nested calls, recursion and the measured error-handler flows. Runaway GoSub raises trappable error 28 at HexIDE's 2,000-level cap; unmeasured selector overflow and Resume across GoSub passes refuse explicitly.

- **Circle draws full circles and ellipses on running forms and PictureBoxes** (#4720, part of #988).
  At DrawWidth 1, outlines and solid fills match the measured VB6 pixels, including fractional centres
  and radii, zero radius, and zero or negative aspects. CurrentX/Y finish at the centre. Negative radii
  and angles beyond 2π raise error 5 before drawing. Arcs, sectors and unequal scale-unit sizes
  explicitly refuse until their pixels or radius conversion can be reproduced faithfully (#4771 for arcs
  and sectors).

- **Standalone `PropertyBag` persistence** (#4680): `New PropertyBag`, `WriteProperty`, `ReadProperty` and `Contents` preserve measured scalar types, Byte arrays and Nothing using VB6's binary layout. Persistable object streams remain explicitly unimplemented; UserControl persistence is unchanged.

- **Strings can retain an odd number of bytes** (#4576): `ChrB` and odd `MidB`, `LeftB` and `RightB`
  results support measured byte lengths, concatenation, `InStrB`, binary `=` and `<`, and storage in
  String or Variant variables. Other uses refuse explicitly with #1510.

- **The add-in SDK's public API is checked at build time** (#4567). A baseline catches changed or removed
  members, including record constructors and deconstruction, and requires additions to be recorded for review.

- **Guards on the add-in revocation list** (#4537). The IDE now logs an error when its own bundled revocation list fails
  root verification, rather than ignoring it in silence. `HexIDE.AddinPacker verify-revocations` checks a list against a
  root public key with no private key, and each release checks hexide.io's list with it.

- **CallByName reaches TextBox, list, PictureBox and form members** (#4520), sharing property reads, writes and methods with direct access. Measured indexed list operations, call-type and argument errors, and object results are supported; existing unimplemented members remain explicitly refused.

- **Transport timeout reports include runner-load history** (#4465, test-only). Named-pipe process notices (#4201), stdio diagnostics (#4430), in-memory wire diagnoses (#4446) and the WebSocket listen exchange (#4462) report dispatch delays, pool and queue sizes, CPU share, GC pauses and lock contention over their wait window, without changing timeouts or adding retries.

- **Office code tabs attach language servers read-only** (#4453). VBA modules use their export extensions
  (`.bas`, `.cls`, `.frm`) in opaque archive-entry URIs and open as project members, including document
  modules without a VB6 class header. Diagnostics appear as markers; sessions close with their tab or
  container and restart on reload. Browser and automation entry paths stay unchanged.

- **Add Watch offers `(All Modules)`, as VB6 does** (#4452). It heads the Module list and is the default when no code
  window is open. Such a watch shows a blank Context and, while paused, reads the project's Public module-level names
  only: a module's Private variable or a procedure's local reads `<Expression not defined in context>`, as in VB6.

- **32-bit VBA7 projects now run** (#4399). LongPtr and DefLngPtr use Long, CLngPtr rounds and checks the 32-bit range as CLng does, and conditional compilation uses the measured VBA7/Win32 constants. LongLong remains unavailable, ^ remains exponentiation, and PtrSafe is optional.

- **Shipped JSON rejects duplicate keys in tests** (#4342). Language and keymap packs, built-in
  profiles and other IDE JSON are checked at every object depth, reporting the file, object path,
  key and both line numbers together.

- **Browse an Office document's VBA project read-only** (#4331). Open supported Excel, Word and PowerPoint documents alongside the current workspace, inspect host objects, modules and references, and read decoded source with a notice that Office may run different compiled p-code. Locked projects keep code hidden; UserForms open their code while the designer is pending. These containers cannot run or write back, and do not attach the VB6 language server.
- **Office browser corpus checks** (#4331) locate the repository even when an unrelated `corpus` directory exists beside the test binaries.

- **Add-ins can read and change their contributed language servers' settings** (#4307). Objects live in
  the user's settings, override profile defaults per server, and answer `workspace/configuration` through
  the existing settings path. Each add-in's Options page shows its servers' settings with a Reset that
  restores the default and notifies the running server.

- **64-bit VBA7 LongLong and LongPtr** (part of #1548, #4302): declarations, conversions, measured arithmetic and Variant overflow, `^` literals, formatting and DefLngLng/DefLngPtr use 64-bit integers. VB6 preserves its measured errors and user-defined names. Adjacent `^` selects a type character in 64-bit projects and exponentiation in VB6. Decimal division, rounded integer and bitwise operands, exact integer/Decimal comparisons, minimum-value overflow errors and Abs/Int/Fix/Sgn follow the further Excel x64 measurements. Unmeasured array bounds, For counters, UDT layouts and remaining intrinsic/operator uses refuse explicitly.
- The LongLong record-layout refusal tests close their file handles before removing temporary files, including when execution throws, so they also run on Windows.

- Request workspace diagnostics from language servers that offer them, so findings for closed modules appear in the Diagnostics window alongside open-document findings.

- **Add-ins can start a rename or show reference locations from a claimed command** (#4259). The host
  calls use the existing code-window actions and refuse outside the connection's running handler.

- **Contributed servers can handle their own client-side commands** (#4258). Add-ins register checked
  command claims; code actions and lenses run them only on their producing connection, while declared
  commands still go to the server. Running handlers can apply checked workspace edits with snapshot
  protection, one undo step per document and localized server/command attribution. Handler failures
  show their message only; removal and client stop cancel handlers and close edit permission.

- **Language servers can give AI Chat tools and context** (#4257). A server HexIDE runs for you (its own, one
  in `lsp-servers.json`, or one a consented add-in contributed) declares `experimental.hexide.chatTools` and
  names its own list, call and context methods. Its tools appear beside AI Chat's own under the server's name,
  and each request goes only to that server. A new `chatTools` field in `lsp-servers.json` sets `hints`
  (the default), `ask` or `off`.

- **Refactor and Source Actions menus** in the code window and Edit menu request server actions for the selection or caret without requiring a diagnostic (#4256). Each asks with `only` for its kind, and also lists the kindless actions the server returns for it. Actions are grouped by server, as Quick Fixes are, with disabled reasons; lazy actions use the existing resolve and checked workspace-edit path. The client advertises the LSP 3.17 base action kinds. Quick Fixes retains its diagnostic range.

- **VBA7 bitness belongs to the project** (#4245). A trailing `[HexIDE]` section can set
  `VbaBitness=64` to select measured 64-bit VBA7 compiler constants and require `PtrSafe` on active
  declarations. VB6 projects reject active `Declare PtrSafe`; 32-bit VBA7 refuses to run pending
  measurement. Code windows default their conditional preview to the project's target.

- **ListBox checkboxes and columns at run time** (part of #4209). Saved Style 1 shows check state, Space toggles it, and Selected(i) = True checks and selects with the measured ItemCheck/Click order. SelCount counts checks; unchecking preserves the current ListIndex, and repeating a check is silent. Item insertion and removal keep ListIndex as a position and carry checks with their items, including the measured sorted insertions; adding to an empty checkbox list selects position 0. Saved Columns lays items down then across, with column scrolling and the measured navigation keys. Checkbox mouse toggling, MultiSelect combinations and designer drawing await measurement.

- **Repacked Windows setup programs carry the brand's identity** (#4171): its logo as the setup icon,
  its name as publisher, and its copyright and home/support links when supplied. Stock's installer
  keeps its existing settings.

- **Design-time Font dialog** (#4153): the managed Font dialog offers Strikeout and Underline with access keys, previews both effects and writes them to a form or control's saved Font block. Existing effects remain selected when the dialog reopens. The font name and style can be typed to select matching entries; choosing an entry fills its box. Font, style and size captions provide localized access keys and name their lists for accessibility. Strikeout and Underline automation names omit the access-key markers. The dialog opens with the font name selected and OK is the default. A size box selects matching list entries and accepts whole sizes from 1 to 2236, snapping to whole pixels at 96 dpi (13 points saves as 12.75); empty and zero keep the original size. Invalid text opens a localized refusal and returns focus to the size box. The range message, “Size must be between 1 and 2236.”, is HexIDE’s own: VB6 accepts out-of-range values and corrupts the font. A Script dropdown below the sample offers the measured Western choice (Charset 0), which survives saving and reloading. Other scripts await measurement.

- **Locale comparisons for StrComp and InStr** (#4151). StrComp uses Windows locale sorting on Windows and explicitly refuses locale comparisons elsewhere. InStr supports the measured locale IDs on every platform, including their differing ß and Æ matches; unmeasured IDs remain refused.

- **Arrays declared `As New` make each element on first use** (#4150), for project classes and Collections.
  Setting an element to Nothing or erasing a fixed array lets its next use make another; For Each leaves
  untouched elements as Nothing. Non-Static local arrays release their objects when the procedure returns.

- **UserControl Ambient reads its form’s colours and font** (#4149), its instance name and the measured runtime flags, including UserMode. Unmeasured locales, right-to-left forms and non-form containers refuse explicitly.

- **Toolbar image selectors and alternate lists** (#4147): numeric selectors use CInt rounding, String keys are case-sensitive, and measured invalid values return the VB6 errors. HotImageList and DisabledImageList accept shorter populated lists and can be cleared; refused PictureBox assignments preserve the previous list.

- **`Shell` accepts all measured window styles 0–9 and defaults to style 2** (#4146). Values outside
  that range raise error 5, as do recognisable text documents, including associated files.
  Windows passes the style to the launched program; Unix keeps direct launches without window effects. Unmeasured executable
  failures and non-string path conversions still refuse explicitly.

- **Measured intrinsic named arguments** (#4145): filesystem, byte-string, formatting, financial and pointer functions accept VB6's parameter names, with the measured compile errors for invalid names and required omissions. Existing ChrB, IRR and MIRR execution refusals remain. FileAttr now returns 1 for Input files and converts ReturnType as CInt.

- **External launch breakpoints accept conditions, hit conditions and log messages** (#4143). Each field
  reaches adapters advertising its capability; otherwise the breakpoint remains with a once-per-session
  notice naming the ignored field. Launch-file conditions take precedence over gutter conditions.

- **Type Hierarchy** (#4056): a provider-gated command beside Call Hierarchy shows the server's types
  with lazy Subtypes and Supertypes groups and navigation to each type's selection. The bundled VB6
  server does not provide type hierarchy; external servers can supply it.

- **The Object Browser lists every known class of an in-box component library without OCX metadata** (#4029). TreeView, TabStrip, Toolbar and object classes such as Node and ListItem appear alongside the toolbox controls. Existing member tables supply their members using code property names rather than designer pseudo-rows; classes without a member list explain that their type library is required.

- **Edit a VB6 project file in place** (#3915): open its `.vbp` node in Project Explorer, edit
  with undo and an unsaved `*`, and save to apply the text to the project. Save and close operations
  ask before replacing unsaved text or project settings; accepted text keeps its encoding and exact
  bytes, and the tab and the project's place in its group survive reload. Edits made during a save stay
  unsaved with their undo history. Recovery capture of the
  tab's text, `.vbg` editing and add-in project-file editing are not covered yet (#4078).

- **An opt-in in-memory language-client wire stress test** (#3520), run by setting `HEXIDE_WIRE_STRESS_SECONDS`. Concurrent client/stand-in pairs exchange large document updates, cancelled requests and server requests under thread-pool pressure. Every frame in both directions is checked for valid framing and JSON, with retained bytes and cross-pair header comparisons on corruption. This adds diagnostics, not a product fix.

- **SSTab runtime tab pictures** (#3426): `TabPicture` and the current tab's `Picture` now accept and retain pictures, including pictures supplied by PictureBox and Image controls, and draw them beside their captions. Clearing, index errors and dropping pictures when tabs shrink follow the measured VB6 behaviour.

- **IRR and MIRR cash-flow calculations run** (#2525), using the closest tested evaluation
  models authorized for shipment. Measured error rows match; remaining numerical differences
  are recorded in the language inventory and precision note. Unmeasured argument and arithmetic
  domains still refuse explicitly.

- **DDB depreciation now runs** (#2524), including the default factor, fractional periods and measured error-5 cases. The approved closest evaluation model differs by six ULPs for the measured period-10 case, while printing the same value as VB6; unmeasured power domains still refuse.

- **`LSet` copies between user-defined types** (#2518), using VB6's measured field alignment and
  in-memory encodings, including fixed-length Strings, fixed arrays and nested types. Short sources
  preserve the target's remaining bytes, and copied padding survives subsequent copies.
  Types containing pointers raise error 13; noncanonical Boolean bits remain explicitly not implemented.

- **Keyboard handlers run on buttons, lists and empty forms** (#2325): CommandButton, CheckBox,
  OptionButton, ListBox and ComboBox Styles 0 and 2 offer KeyDown, KeyPress and KeyUp, with form-first
  KeyPreview and writable KeyAscii. Key events surround typing, selection and dropdown changes in the
  measured order; button Space clicks follow KeyUp. Empty forms receive their own keys, including Tab
  without KeyUp. Opening and navigating a ComboBox list raises no spurious GotFocus. Enter/Esc on forms holding controls remain tracked by #4371.

- **A fuzz harness for a form's `.frx`** (#1222), in `tools/FrxFuzz`, for long runs with AFL++ on a machine of your own. It isn't part of the product or of any test run.

- **A file opened from a twinBASIC project archive now reaches language servers** (#1118). A server that claims
  the file's extension is sent its text when the read-only tab opens, and its diagnostics are underlined there. The
  file is named by an `archive-entry:` URI holding the archive's path and the file's path inside it. Reloading the
  archive refreshes the file, and closing the tab tells the server. `get_project_info` lists each entry's URI, and
  exported protocol captures hide the names.

- **ListBox and ComboBox gain code-only `FindString` and `FindStringExact`** (Refs #1116). Search ignores case, wraps after an optional starting index, and returns a Long index or -1. Their member tables distinguish VB6 members from HexIDE extensions, which the Object Browser labels with the shared extension description.

- **MSFlexGrid runs as a managed in-box control** (#1099). Programs can read and write the measured
  dimensions, cursor, selections, text, cell formatting and sizes, and add, remove and sort text rows.
  Sort reproduces the recorded unstable ties and ByRef Compare traces. Unmeasured members and edges
  refuse explicitly.
- **MSFlexGrid draws and accepts the measured mouse and keyboard input** (#1099), with fixed headings,
  gridlines, clipped or wrapped text, cell formatting, selection highlighting and focus rectangles.
  Scrolling retains the fixed headings; row and column selection modes preserve the measured anchors
  and event counts. Underlines remain inside short cells, including with Windows font metrics.
- **MSFlexGrid saved forms round-trip byte for byte** (#1099), including through a form caption edit.
  New toolbox grids write the measured bare block. At F5, modelled saved dimensions, fixed cells,
  selection and drawing settings load with measured defaults; Font, FormatString and other unsupported
  saved properties refuse by name. Carried own settings remain read-only in the designer.

- **MSComctlLib.Slider runs with its measured properties, input and drawing** (#1091).
  Keyboard, mouse and wheel input dispatch the measured Scroll and Change events. Saved Slider
  blocks load and round-trip byte for byte, including when the form's code is edited; their own
  designer properties remain view-only.

- **Forms and PictureBoxes draw through their own coordinate systems** (#988). Line, PSet, Cls and Point now use a retained bitmap behind the controls, with measured pen-width-one pixels, boxes, colours and current-position rounding. The bitmap aligns with controls at any display scaling, including after resizing, without smoothing between pixels. Drawing state loads saved values and is readable at run time. Both grammars recognise graphics syntax, including Circle; execution of circles, thick pens, other drawing modes and late-bound graphics remains explicitly unimplemented.

- **Hover and formatting in carried files** (#266, stage 2). Hover shares the code window's delay,
  cancellation and Markdown tooltip. Format Document and Format Selection use advertised providers
  and the editor's Tab Width, apply each reply as one undo step, and refuse read-only edits. Carried
  files do not format on save; the code window keeps its existing hover and guarded formatting.

- **Fixed-length Strings** (#179): module variables, locals, Static locals, array elements and Type fields
  start with N NULs, then space-pad or truncate stores to their declared width. Scalar Mid, LSet and RSet
  writes preserve that width.
  Invalid widths and scalar fixed-length parameter/return declarations report the measured compile errors.
  ByRef String/Variant parameters copy in and out; record copies keep independent fields and Len counts
  fixed fields by width. Get/Put write and read fixed Strings and Type fields without a length prefix.

- **Fixed-length String arrays and parameters** (#179): whole-array assignments copy matching widths,
  matching array parameters share elements and dynamic resizing, and ReDim As retains or declares the
  width. Numeric constants round half to even for widths. Invalid array assignments and measured
  parameter mismatches report VB6's errors; ByRef Variant parameters retain String storage until copy-out.

- **Fixed-length String array file records** (#179): Binary and Random Get/Put read and write each
  element at its width without a length prefix, using ANSI best-fit conversion. Random dynamic arrays
  keep their descriptors and read into the target's declared width; Binary reads zero-fill past EOF.
  A Random record too short raises error 59 without writing.

### Changed

- **Running form menus in the macOS menu bar are reachable by their code names** (#5102). Menubar nodes
  carry each menu's automationId, and `MenuBar/#mnuNew` finds it even inside a submenu. A failed Window
  path naming a menu now points to `window: "menubar"` and its caption and id paths, or names the other
  window whose menus the bar currently shows.

- **On macOS, a running form's menus appear in the macOS menu bar** while its window is active (#5065).
  The window omits its own menu strip. Captions, ticks, visibility, enabled state and menu arrays stay
  in sync with the program; choosing an item, or opening a menu, raises its existing Click handler. Shortcuts still
  use the form's key handler and are not shown in the native menu (#5011).

- **An add-in's language servers exclusively serve its own project type's matching documents** (#5055).
  Other servers no longer start for or receive those modules. HexIDE projects, carried files and extensions
  the owning add-in does not claim keep their existing routing.

- **RDCore’s Win64 opt-in is now IDE-wide** (#5036). Environment → General sets it for the next run and for open code windows; white-label profiles may provide its default. It is off by default. The old `[HexIDE] Win64OnlySetOnWindows` project line is ignored and kept on save.

- **Recursive procedure calls allocate less** (#4919). A call no longer rebuilds what its procedure's parse tree
  alone determines, such as its label map and argument slots, and the commonest expression paths no
  longer allocate a task when they finish synchronously. Each call still keeps its own local declarations, constants and loop
  state. Deep recursion therefore collects garbage less often.

- **RDCore conditional compilation follows SDK 0.1.11-alpha** (#4890). `Targets=RDCore` defines
  `Is64BitEnv` and retires `Linux64`. On macOS `Win64` is 1 by default; the project’s
  `[HexIDE] Win64OnlySetOnWindows=1` option makes it 0 in both interpreter runs and editor previews.
  The option survives saving, including unknown values and surrounding comments.

- **Update the Debug automation server's MCP SDK to 2.4.0** (#4874), including 2.3.1's security
  hardening for authenticated stateful sessions. HexIDE continues to use stateless HTTP; tool schemas
  and descriptions are unchanged.

- **The add-in API guard covers the Core types SDK signatures reach** (#4609), including the project and
  component models, file and region interfaces, language-server configuration and reachable LSP records.
  A reflection test rejects a newly reached type without an API entry and a guarded source file, so a
  contract outside `Addins/` can no longer change silently.

- **Update Avalonia to 12.1.6** (#4547), lifting the #3869 pin and restoring context-menu sizing and
  tree-node automation regression tests. The file-conflict gate test now checks dialog delivery across
  activation without depending on Avalonia's former event order.

- **StreamJsonRpc 2.26.150** (#4472), with the Nerdbank.MessagePack 1.3.88 it requires.

- **LSP test timeout diagnostics** (#4446, #4430): silent stand-ins retain wire reads and disconnect
  evidence, and bundled-server protected-region tests retain the conversation, client logs and process
  state. Failures use the searchable #3520 diagnostic family without retries or longer deadlines.

- **Interpreter parse errors lead with VB6’s message** (#4415). Measured block and declaration errors
  name the missing or stray construct; other parse failures say “Syntax error”. The next line keeps
  the parser’s explanation and position, prefixed “Parser:”. Code-window squiggles are unchanged.

- **Add Watch lists procedures in unopened modules and before editor symbols arrive** (#4401). A shared VB-family declaration collector also supplies the Object Browser when the server returns no members. Each Property accessor is listed apart, as `X(Get)` and `X(Let)`, in a sorted list, and a watch scoped to one evaluates only while that accessor runs, as in VB6.

- **External `evaluate` returns printed adapter output and reports refusals as failures** (#4323).
  Output queued for UI delivery before the response is included, alongside any response result;
  a line typed in the Immediate window still shows the adapter's error there. Delivery barriers preserve backpressure
  during output floods and stop waiting when the session ends.

- A backup of a project that no installed project type can open is kept until one can (#4276).

- **RDCore's rename and references commands now belong to its add-in** (#4259). Core handles only
  the generic `editor.action.rename` and `editor.action.showReferences` commands. Without an add-in
  claim or server declaration, RDCore code actions report an unsupported command and its lenses do nothing.

- **Save As and Add File use the project type’s file names and format’s member extensions**, with localized picker labels and titles (#4243).

- **Pure.DI 2.5.8** speeds up dependency graph generation while preserving the IDE's composition (#4213).

- **Designer Tab visits every control with a TabIndex** (#4211). Tab and Shift+Tab wrap in global
  TabIndex order, including Labels, containers and their children, regardless of TabStop, Visible or
  Enabled. A multiple selection advances from its primary control to a single selection.

- **Programs use an original neutral window icon by default** (#4187). Stock and branded F5 forms
  with no Icon line and made EXEs share it instead of HexIDE's mark. A form's own icon and
  Icon = (None) keep their existing behaviour; the IDE keeps its own or the brand's icon.

- **`interact`'s `click` says when the window is mirrored** (#4102). On a window with `WS_EX_LAYOUTRTL`, the reply notes
  that the press went past Windows' mirroring, so it shows where the layout puts the target, not what a real mouse reaches.

- **The New Project dialog's Existing tab lists every project file a loaded project type reads** (#4053), an add-in's
  `.rdproj` among them, as File > Open Project already did. VB6's project templates and the Open lists now come from the
  project types HexIDE registers, with nothing else changed.

- **VB6's projects open through a project type of their own** (#4053), registered by HexIDE at start-up the way an
  add-in registers one, which reads every `.vbp` and `.vbg`. A project file named on the command line can now be any file:
  the project type that reads it opens it, and one no loaded type reads is refused with a message saying so, where before
  anything but a `.vbp`, `.vbg` or `.twinproj` was skipped in silence.

- **Each project is read, written and guarded through its own format** (#4053), which whatever opened or made it sets,
  in place of one format bound for the whole IDE. Project Properties and the check for a project file changed outside
  HexIDE now ask what the project's type offers. Nothing a user sees changes.

- **In-memory LSP test failures share connection diagnostics** (#3908, #3520, #3677). The capture and
  request-failure logging tests now report disconnect reasons, elapsed time, token and thread-pool state,
  client logs and the last bytes the stand-in read, using the same helper as the server-edit tests.

- **HexIDE's logo is sharp at high display scaling** (#3364). About and New Project show it from a
  256-pixel rendering of its SVG, where a 64-pixel image was stretched at 150% and above.

- **All six test projects use Microsoft.Testing.Platform 2.5.3** (#2008), keeping xunit v3 at 3.2.2 and
  the Avalonia discovery ceiling. The local test scripts retain their project and filter syntax while
  selecting the native MTP runner and keeping reports in each project's TestResults directory.

- **The fuzz harness in `tools/FrxFuzz` fuzzes the `.frm` too** (#1222), with `--frm`, and checks that every form
  HexIDE would save reads back and saves again to the same bytes.

- **Editor integration tests check the templated text surface** (#690). The audit of tests written before
  the headless harness loaded the editor and Dock themes distinguishes model and resolver checks from
  behaviour through an editor; the latter now assert the realised tree they exercise.

### Removed

- **Two unused workflow files under `IDE/.github/`**, carried over from the upstream project, which GitHub never ran and which still described an AOT publish (#4016).

### Fixed

- **A deep debugger walk returns without leaving the thread's stack deep** (#5152). Normal procedure
  returns periodically give the thread back after a debugger suspension, preserving stack headroom for
  later calls. Calls that never suspended add no dispatcher posts. A suspension by `DoEvents`, a MsgBox or a modal `Show` isn't counted yet (#5166).

- **A failed ComboBox List write below -1 silently advances its selection** (#5134). When a next item exists, ListIndex and Text move before the existing out-of-memory error, without Click or Change. ListBoxes, empty selections and selections at the last item stay put.

- **Saved ListBox and ComboBox records load the measured VB6 values** (part of #5127). Missing ItemData values default to zero, extra entries and trailing bytes are ignored, and an ItemData entry reads as VB6 reads it: whitespace and one sign before its digits, 32-bit wrapping past a Long, and 0 for anything else. Truncated List records report VB6's property error; unmeasured cases still refuse, naming #5127. Style 2 ComboBoxes deliberately keep every saved item without ItemData instead of reproducing VB6's first-item loss.

- **Saved list items appear in the form designer** (#5121). ListBoxes and Simple ComboBoxes draw
  their items at the runtime font, row height and text insets, in saved order. Empty ListBoxes show their name
  only in the designer, and overflowing ListBoxes show a vertical scroll bar.

- **Late-bound ListBox and ComboBox access now raises the measured VB6 errors** (#5117).
  Through Object, Control or Variant variables, assigning to List(-2) raises 7, assigning Null
  to ItemData(0) raises 13, writing NewIndex raises 383, and reading ItemData without an index
  raises 385.

- **Stopped source files reached through linked folders get their stopped-line marker, inline values and navigation** (#5111). An adapter reporting the resolved path now finds the open code window, including macOS `/var` and `/tmp` paths and linked project folders. Exact document matches retain priority.

- **A borderless desktop form with menus keeps its frame and caption bar on macOS** (#5103).
  Its Width and Height include Fixed Single's frame, while the system menu bar contributes no height.
  Native-bar tests pin all six BorderStyles' dimensions at Load, after size assignment and after menu visibility changes.

- **A Let of Nothing raises 91, as in VB6, not 438** (#5083). A failed Let from a default member's result leaves a Variant target Empty.

- **On Windows, `Clipboard.SetText` after a copy in another program no longer leaves the old text in the clipboard's ANSI and OEM formats** (#5078). Only the Unicode format took the new text, so a program that pastes ANSI text pasted the old.

- **Trace output reaches the IDE log** (#5071). In-process diagnostics, including an add-in’s own
  failure reports, are forwarded at Warning for critical, error and warning events and Debug for
  other output. Warning events identify the writing assembly where the stack allows it.

- **Tests that switch the process-wide ANSI code page run on their own** (#5070, #5057), preventing
  fixed-length array file probes from changing the code page used by parallel interpreter tests.

- **A bare `Exit` inside a procedure raises VB6's compile error `Syntax error`** before anything runs,
  including when the procedure is never called (#5064).

- **ListBoxes and ComboBoxes saved `Sorted = True` sort items added without an index** (#5059).
  Plain and checkbox lists share VB6's measured insertion rule, including ties and a leading `[`.
  Windows uses its own comparison in the program's locale; Linux and macOS follow the host's comparison,
  which can differ for punctuation and some symbols. An explicit `AddItem` index still wins.

- **A `Public Type` or a bare `Type` in a private class, form or UserControl raises
  VB6's compile error** (#5042), "Cannot define a Public user-defined type within a private object module",
  as the program loads. A module whose `VB_Exposed` is True, such as an ActiveX DLL's public class,
  still accepts it.

- **Find and Replace refocus the open Find window** (#5022). Ctrl+F or Ctrl+H brings the existing window forward and puts keyboard focus in Find What, including when focus had moved to another control in the dialog.

- **Enter and Escape repeats can no longer answer an IDE prompt by themselves** (#5021). IDE message boxes and Save
  Changes wait for Enter or Escape to be released in the prompt after a press there, preventing a
  native Wayland key repeat from confirming an unintended save.

- **An Image with Stretch False takes its picture's size at run time** (#5010), including the inset for BorderStyle 1. Stretch can be read and written at run time; turning it False restores the picture's size. Clearing the picture keeps the size, and loading a form preserves its saved dimensions.

- **A message box from the Find window or an IDE dialog opens above it, and holds the IDE** (#5003). On Linux's
  default display backend it opened behind that window, so the Recover Unsaved Work dialog seemed frozen. The active
  IDE dialog now owns what it raises, and the Find window belongs to the IDE, so it stays above it on Windows too
  instead of slipping behind once a box opened. A box over the Find window disables the IDE until it is answered, as
  one over the IDE did. A running program's window still leaves IDE dialogs owned by the IDE (#1297).

- **At 150% display scaling, a running form no longer loses a pixel of Height and ScaleHeight when its Width changes** (#4995). HexIDE keeps the size it gave the window when Windows rounds it, and still takes the size a user drags to.

- **SSTab's explicit `[_Tab]` default member now loads and runs** (#4990). It reads zero and ignores
  assignments, including through an Object variable or in a With block.

- **An unquoted Caption in a `.frm` is refused** (part of #4988). The reader logs the invalid value,
  leaves the caption unset and preserves the original line on save. A refused duplicate keeps the earlier
  readable caption and retains the save hold.

- **VB6 form properties use stricter numeric parsing** (part of #4988). The reader preserves refused
  values as raw lines, reads short hex and octal values on enums, and writes accepted short hex and
  decimal colours in VB6's eight-digit form.

- **Numeric `.frm` properties reject thousands separators and fractional Integer or enum values** (part of #4988). Loading logs the existing invalid-value diagnostic, leaves the property unset and preserves the original line on save, matching the measured VB6 refusals.

- **A running form's menu bar wraps onto more rows when its menus don't fit, as in VB6** (#4978). Height and ScaleHeight count every row, and a Width change re-wraps it.

- **VB6 controls draw font underline and strikethrough** (#4971). Label, CommandButton, CheckBox,
  OptionButton and Frame captions, TextBox and ComboBox edit text, and ListBox items draw the lines
  from the saved font and refresh them when the font changes at run time.

- **A transparent Label takes the pointer across its whole rectangle, as vb6.exe does** (#4966). Only its border
  did, so over most of its area the control beneath took the pointer instead. A game whose grid cells were
  transparent Labels over a background picture lost its hover highlight whenever the pointer moved inside a cell.

- **SSTab dimensions retain saved HIMETRIC values** (#4953). TabHeight and TabMaxWidth now load arbitrary saved values and read in twips, pixels, points, characters and inches with the measured rounding. Twip and pixel assignments round in HIMETRIC; remaining scale and rounding cases explicitly refuse with #4970.

- **Make and Run with VB6 keep a recovery copy before building in place** (#4952). Failed or stopped builds restore an auto-incrementing Standard EXE; other project types keep the previous output beside the result and report its path, avoiding an unmeasured change to COM registration.

- **Hiding, showing, renaming, loading or unloading a menu on a wrapped menu bar no longer stops the program** (#4946). As in VB6, the bar takes its new rows at the next message.

- **Files changed while open read through the measured VB6 buffer** (#4944). Input, InputB, Line Input and Input # share a 512-byte Input-mode buffer; Seek clears it, EOF fills it and LOF follows the current length. An end that a fill found sticks until a Seek, even if the file grows. Binary text reads see current bytes, including writes from a handle still open.

- **`VBA.Len`, `VBA.Strings.Len` and `VBA.LenB` reject user-defined Types** with VB6's compile error when the statement executes (#4933). Field arguments and unqualified calls retain their existing behaviour.

- **InputB on Append checks the count before the mode** (#4927): it raises error 54, or 5 for a negative count, as VB6 does. InputB also reads a Binary file as it is now when another handle changes it while it is open.

- **`Len` of a user-defined Type counts its fields without padding** (#4924), including nested Types,
  fixed arrays, variable Strings, Variants, object references and dynamic arrays. The result is an
  Integer through 32,767 and a Long from 32,768, matching VB6; declared scalar results stay Long.

- **A Public Type variable declared above its Type, in a standard module, resolves constant array-field bounds**
  (#4907), as a Private one has since #4734. A Const below the Type still raises "Constant expression required".

- **A control carried as text takes its TabIndex at form load by the same rule as every other control** (#4884). A repeated or out-of-range number is renumbered with the rest of the form, nested carried controls included, where the form used to keep all its saved numbers. Only the number in each carried `TabIndex` line changes; the rest of the block is kept.

- **Financial intrinsics handle measured argument and domain errors** (#4883). Date, numeric String,
  Boolean, Empty, Currency and Decimal arguments convert as numbers; omitted arguments, invalid arrays,
  overflow and division by zero report the measured VB6 p-code errors. Negative integral power bases
  and long payment schedules run. The accepted DDB/IRR/MIRR precision differences remain,
  including the additional closest-model cash-flow rows. Very large IPmt/PPmt principals stay
  explicitly refused where the model misses the measured bits, alongside non-finite inputs and
  the remaining unmeasured domains.

- **StatusBar panels handle more VB6 programs** (#4882). Panels use case-sensitive keys, return
  trappable errors for measured argument and conversion failures, and preserve the readable
  values of removed panels. Panel Tag retains measured object references, Picture accepts
  references through Set and Let, and fixed lengths follow the measured HIMETRIC rounding
  and size limits.

- **An On GoTo or On GoSub selector beyond Integer's range raises 6, and a Resume in a GoSub routine the error handler called resumes the handler's error, as in VB6** (#4880). Both used to stop the program. A Resume after an error that On Error Resume Next went past is now 20, Resume without error, as in VB6, where it used to resume.

- **For Each leaves an object variable Nothing after a later type mismatch** (#4878). Under
  `On Error Resume Next`, an element store that raises 13 after the first element ends the loop and
  releases the previous reference, matching measured VB6 behaviour. First-element failures and plain
  `Set` retain their existing behaviour.

- **Language-server crashes no longer leave an unobserved JSON-RPC task exception** (#4875).
  Each connection observes its completion, including when a WebSocket reconnect replaces it,
  while retaining the existing disconnection report and bounded shutdown wait.

- **A `Declare` call with a named argument raises error 53 off Windows, as a positional one does** (#4869). It
  was refused as not implemented. When the library is missing, the argument is matched to the Declare's
  parameter by name and evaluated once first, as VB6 does.

- Scalar variables declared `As Control` or `As VB.Control` now raise error 13 when assigned a form,
  project-class instance, Collection, StdFont or a form's Controls collection, keeping their previous
  reference. Controls and Nothing still store, and Control keeps its late binding on reads (#4864).

- **A Sub Main project gets its full three-second corpus smoke window** (#4863). Parsing, the pre-pass
  and module declarations no longer spend that window; the report says whether Main started.

- **Named argument values include the whole expression** (#4851). Calls such as `F(n:=i + 1)`, Collection `Before:=i + 1` and `Mid$(Start:=i + 1)` now pass the expression’s result.

- **Saved TabIndexes normalize when a form loads** (#4843). The designer, running program and next save use the measured VB6 order across containers, including raw TabIndex properties. A control carried as text is renumbered too (#4884); omitted lines retain their class default.

- **The protocol inspector could briefly show a newly arrived message without its body** (#4839).
  Captured requests and notifications now retain their bodies before their entries become visible.

- **Wire-test teardown finishes its own work** (#4833): clients close before their streams, and fake
  server loops are observed before their cancellation sources are released. Failed adapter
  test sessions also observe their event tasks.
- **WebSocket listener cancellation observes the pending accept** (#4833), so closing a listening
  endpoint leaves no abandoned `HttpListener` fault for the finalizer.

- **Windowed controls read `Visible = False` while their form is hidden** (#4829), both after Load and after Hide, on desktop and hosted forms. Labels, Images, Shapes, Lines and menus keep their own value, and a UserControl, windowless or not, follows its form, as VB6 does.

- **Adding or pasting a control beside a ListView now respects its `TabIndex`** (#4825).
  The form designer counts valid indexes stored as raw properties when assigning the next index.

- **64-bit VBA7 projects and previews on macOS use Excel for Mac's measured `#If` constants** (#4821):
  Win32 is 0, Win64 and Mac are 1. VB6 stays unchanged; unmeasured 32-bit VBA7 on macOS and VBA7 on Linux
  retain the Windows tables. A program's own definitions still override the predefined values.

- **Missing Windows libraries raise a trappable error off Windows** (#4820). Supported Declare calls evaluate their arguments before raising error 53, "File not found: " plus the Lib string. Windows and `.dylib`/`.so` calls retain their existing refusal; no native library is loaded. A call through an Alias raises the same 53, as vb6.exe does.

- **Running Toolbars follow the console sizing measurements** (#4802): Windows captions use the host message font, top/bottom-aligned bars include the extra 2 px, standard dropdowns add 15 px, and changing text alignment before the first button preserves ButtonHeight.

- **A shown form's `Move` while minimized or maximized raises run-time error 384** with VB6's description,
  leaving its position, size and WindowState unchanged (#4793). A loaded, never-shown form still moves
  after setting WindowState, as measured in the issue and recorded by oracle PR #4798.

- **Saving a contributed project preserves members that could not be opened** (#4790). If any member
  was left out at open, saves write the members that loaded and leave the project file unchanged.
  Membership, References and Project Properties changes are unavailable until the project opens fully.

- **`Set ActiveControl = Text1` in a form raises catchable run-time error 383** (#4787), with VB6's description, "'ActiveControl' property is read-only". `On Error` can handle it and let the form continue loading.

- **Another form’s same-named Timer ticks during `Show vbModal`** (#4785). Timer events are kept apart by form instance and array index, while a Timer still cannot run inside its own waiting handler.

- **The Procedure box tells a property's Get, Let and Set apart** (#4783). They're listed as VB6 lists them, `Value [PropertyGet]`, `Value [PropertyLet]` and `Value [PropertySet]`, sorted by name as VB6 sorts the list, and choosing one goes to that accessor. With RDCore's server, all three were listed as `Value`, and each went to the Get. The Outline shows a symbol's detail beside its name.

- **New StdFont now creates a free-standing shared Font** (#4781), including `stdole.StdFont` and auto-instancing, with VB6’s measured initial values and assignments. Assigning it to a control shares later changes; unmeasured assignments still refuse explicitly.

- **Hiding a form behind a modal form now raises 402 and leaves it shown** (#4766), as VB6 does. The same refusal applies to `Visible = False` on a modal form beneath another; its modal loop keeps waiting.

- **`Show vbModal` of an already displayed form raises 400** ("Form already displayed; can't show modally"), including a modal form showing itself and a form beneath a modal form (#4765). The refused call leaves the forms and modal holds unchanged; a form shown and then hidden can still turn modal.

- **Enum values honour measured project names hiding library constants** (#4762). A Sub or Declare Sub
  produces VB6's compile error, and another standard module's Public Enum member supplies its Long value.
  Project qualifiers report the measured name conflict or missing member; unmeasured collisions remain
  explicitly refused.

- **Make and Run with VB6 protect an existing Standard EXE during compilation** (#4757). Projects without automatic version increments build in a temporary folder beside the destination, then flush and rename the successful exe into place. Failed builds, timeouts and refused replacements keep the previous output; compiler-written project changes retain the original `Path32`. Auto-incrementing projects and other project types continue building in place (#2503).

- **LoadPicture selects the first icon image when none is 32×32** (#4748), preserving its dimensions. A selected image without its AND mask raises trappable error 481 at every colour depth; unusable later images do not affect it.

- **Class default members given arguments follow the measured early- and late-bound results** (#4747).
  Missing defaults raise 438; Sub and variable defaults execute or report the measured errors, and
  Get-only/Function assignments run the member before reporting 424 or 451, except that a Variant holding a class
  with a default Sub or Function raises 450 without running it. Early-bound writes through
  a Variant-array default check the index without changing the stored array. Object-returning assignments
  remain explicitly not implemented pending measurement.

- **Enum members and module-level Consts report VB6 compile errors for invalid in-box names** (#4745). String constants in Enum values raise "Type mismatch"; missing container members and invalid library qualifiers report the measured "Method or data member not found" or "Invalid qualifier" error.

- **A modal form keeps the owner of the event that showed it, however deep the call** (#4744).
  Calls through standard modules or another form’s methods use the displayed event form; nested events
  use their own form. With no form event running, as in `Sub Main`, the displayed active form owns it.

- **A private Type variable declared above its Type resolves constant array-field bounds** (#4734), in a module or class. Consts above the Type are evaluated in source order, including those below the variable, once each. A Const below the Type still raises "Constant expression required".

- **Date and Time assignments reject the measured scalar types with error 13** (#4733), including their `$` forms, and read a class's default Date member before raising Permission denied. The host clock remains untouched; unmeasured object conversions still refuse explicitly.

- **Err.Raise and Err.Number map HRESULTs to VB6 error numbers** (#4730), including facility 0x0A and the measured COM errors. Retained negative numbers use Automation error and its help topic, with Windows system-message text on Windows.

- **Default Property Let through an object in a Type field** now receives its arguments (`t.d("k") = v`), preserving String and Boolean values. Reading or assigning through a project-class field holding Nothing raises error 91 (#4725).

- **For Each walks control arrays** (#4716) in index order, using the indices present when the loop starts and looking up each control when reached. An unloaded element raises error 340; On Error Resume Next records it and continues.

- **Ctrl+Break stops a handler waiting in `Show vbModal` even when no other code runs** (#4708).
  The waiting Show line is current, with its caller’s locals and call stack. F5 resumes the modal wait
  without dismissing the form or running the statement after Show.

- **A Let into an object holding a source-class default member preserves the object** (#4694). Variables, class fields, With members and object-array elements call the default Property Let or update its Variant default field. Parameter conversion and errors for Get-only and Function defaults follow the measured VB6 behaviour.

- **Runtime coordinate systems** (#4693): placed UserControls own their saved scale; late-bound Scale works on forms and PictureBoxes; saved User scales without extents use client twips. Measured ScaleX/ScaleY argument errors and centimetre PictureBox Line endpoints now run, with the approved one-Single-step precision tolerance for X1/Y1.

- **CallByName on a Collection runs Count, Add with one to three arguments, Remove and Item, including object results** (#4688). Set preserves object identity, Add/Remove used as values return Empty, and the measured member and argument errors match VB6.

- **Date and Time assignments report measured VB6 errors** (#4681), including `Date$` and `Time$`: conversion errors precede Permission denied. HexIDE never changes the host clock, even when elevated; unmeasured operand types still explicitly refuse.

- **For Each walks collection classes** (#4679). A Function or Property Get marked `VB_UserMemId = -4` can return a Collection's `[_NewEnum]`, including through Object and Variant holders. The hidden member now returns the measured opaque IUnknown value; invalid class enumerators raise error 92.

- **`New ErrObject` preserves the trailing CR LF in `Err.Description`** (#4676), matching the 22-character description measured in the VB6 IDE, native code and p-code.

- **Let into an object target respects its declared default member** (#4675). An early-bound Collection or project class requiring a default-member argument now refuses with "Argument not optional" when the assignment executes. Late-bound required arguments raise 449, and a variable declared as an interface follows the interface's default member; a module property without Let reads its Get and gives the value to what it returns, as measured. Lines never executed remain unchecked.

- **Subs named after statement keywords are refused when loading a module** (#4674). Standard and class modules now report VB6's "Expected: identifier" for the 16 measured names, including `Write`; the ten measured accepted names remain available.

- **UDT parameters declared ByVal are refused** with VB6’s "User-defined type may not be passed ByVal" compile error when the procedure is called, in standard and class modules. VB6 refuses the build, so a procedure that is never called still runs here. Native Declare signatures remain allowed (#4673).

- **F5 after Ctrl+Break brings the other program forms back above the IDE** (#4667). Shown,
  non-minimised forms are raised without activation before the paused form resumes, preserving form events.
  Checked live on Windows. macOS raises them with `orderFront:`, unchecked; X11 requests it, subject to the window
  manager. Wayland cannot request it.

- **Automation can address each of several windows sharing a form name or title** (#4659).
  Use `Form1#1` or `Form1#2` in opening order; ambiguity replies list the addresses and titles.
  Exact names containing `#` keep their meaning, and hidden windows do not count.

- **A Label's BorderStyle can be read and set while a program runs** (#4647), including on Labels created with `Controls.Add` and through an Object variable. Invalid values raise the property error and keep the previous border.

- Windows can sign out, shut down or restart with HexIDE open: the IDE no longer refuses every session end. With nothing unsaved it allows it at once and stops its language servers as the session ends; with unsaved work it names the project on Windows' sign-out screen and shows the save prompt (#4646).

- **`Dim g As New Form2` creates a form at its first use** (#4640). Local and module variables use separate instances, keep them across Unload, and create another after Set to Nothing. An unloaded local terminates when its procedure returns.

- **Popup coordinates wait for placement under `--platform wayland`** (#4627). `hover` waits up to 500 ms
  for a newly opened tooltip's position; if it is still unknown, the reply omits `tipBounds` and says to hover again.
  `inspect_element` and `take_snapshot` leave unplaced popup geometry out with a reason and a retry instruction.

- **LSet and RSet recognise member targets inside With** (#4626). A project class instance's member now raises VB6's "Variable required - can't assign to this expression" error when the statement runs, including a named target outside With.

- **A Function can head a member chain without parentheses** (#4624). Reads such as `GetC.Count` and `GetB.Me2.Q`, and Let writes such as `GetK.X = 5`, call the Function and use its returned object.

- **LoadPicture selects the first 32×32 image in a multi-image icon file** (#4623), including files with a larger PNG image. A selected PNG image or a 32-bit image missing its AND mask raises trappable error 481. Multi-image icons without a 32×32 image and missing masks at other depths explicitly refuse as unmeasured; saved pictures and resource icons retain their existing decoding.

- **An unset Function returning a form or built-in object type returns Nothing** (#4622), matching VB6, rather than a value reported as Variant. An unset `As OLE_COLOR` or `As stdole.OLE_COLOR` returns Long 0.

- **Stepping through an event handler stops on `End Sub`** (#4619), before a step continues to the next event's declaration, as VB6 does. Startup stepping and `Sub Main` keep their existing stops pending measurement.

- **Modal forms have an OS owner** (#4618): `Show vbModal` uses the shown owner argument or the form whose code calls it, so Windows can bring that owner behind the modal form on Continue. Modal forms have no taskbar button; hiding or closing clears ownership and preserves the existing activation events.

- **Standard-module Enum values can name project constants** (#4614). Constants above the Enum and Public constants in other modules supply the measured Long values, including subsequent members and reads during another module's declarations.

- **Arguments on a source-class instance reach its default member** (#4606): reads call its Function or Property Get and assignments call its Property Let, including class fields, indexed results and parameterless procedures returning a class. Indexed access to a typed class variable holding Nothing raises error 91; unmeasured default-member kinds remain explicitly refused.

- **A class's `Class_Initialize` can name the object being made** (#4605). For a predeclared class's default instance,
  and for an `As New` variable, array element or Type field, the object is already in its slot while its Initialize
  runs, as in VB6. So `If Me Is Class1 Then` in a default instance's own Initialize no longer recurses into "Out of
  stack space". An Initialize that raises now raises again at every use, where the second use used to succeed with
  an object whose Initialize never finished.

- **A Label's Alignment can be read and set by a running program** (#4604), including labels made with
  Controls.Add. Assignments move the caption and use VB6's measured Integer rounding and range check;
  invalid values raise 380 and leave the previous alignment intact.

- **A running form accepts Icon assignments with or without Set** (#4603). Icon pictures retain their identity and update the window; bitmaps raise trappable error 380 without changing it. Nothing restores the window's (None) state, while LoadPicture() clears the picture property and leaves the displayed icon unchanged.

- **Interface-typed ByVal parameters and Function or Property Get results retain their declared member view** (#4601), so calls and property assignments reach the class's interface implementation.

- **`Set` finds object member receivers through With, array elements and bare Property Get or Function names**
  (#4600, #4602, #4607). Leading-dot assignments now parse as Set and use the innermost With target;
  indexed receivers and bare procedure reads reach the existing Property Set and object-field paths.
  Indexed user-defined Type receivers remain explicitly refused pending measurements (#3924).

- **`With New` creates an object for the block** (#4599), using the same creation path as a `New` expression. The object is released at `End With`, unless another reference keeps it alive.

- **`New Form2` creates a separate form instance** (#4598), from a form, standard module or class, including a Sub Main project. Initialize runs at construction; controls and built-in members load the instance, while its own members and implemented interfaces do not. Loaded forms stay alive until Unload, and unloaded instances terminate when their last reference goes. `As New Form2` remains unimplemented.

- **LoadPicture loads JPEG and GIF pictures and raises trappable file errors** (#4597). PNG, empty and unknown content raise 481; missing files, missing folders and directory paths raise 53, 76 and 75, allowing VB6 error handlers to run their fallback. Exported JPEG and GIF pictures use their matching extensions. Unmeasured metafiles, cursors, decoding failures and other I/O errors retain explicit refusals.

- **Object array fields inside a VB6 Type allocate and accept Set** (#4596). Project-class, Object and Collection elements start as Nothing; record copies share their objects through independent array slots, and Erase and scope exit release the held references.

- **Array fields inside a Type accept constant bounds** (#4595). Preceding Consts, Enum members and
  expressions of them now size fields in standard modules and classes, including bounds from another
  module's Public constants or Enum members. A later Const or a variable reports "Constant expression required".

- **Enum values can name in-box numeric constants** (#4594), bare or qualified by library or container,
  including `VBA.vbBinaryCompare`, `vbObjectError Or 127` and `vbRed`. Project declarations take precedence:
  unsupported project constant resolution is explicitly refused pending #4614 instead of silently using
  the library's value.

- **Mitigate debugpy exiting 1 during disconnect** (#4580). Process adapters now get a bounded 250 ms
  quiet window before stdin closes, allowing debugpy's trailing event to arrive before its channel ends.
  Output is still drained after stdin closes (#3894).

- **PictureBox and scroll bars raise their keyboard events** (#4575). KeyDown, KeyPress and
  KeyUp are also offered in the code window. A scroll bar's arrows, page keys, Home and End
  move it between KeyDown and KeyUp, including reversed ranges; setting KeyCode to zero in
  its handler or the preview form prevents the move.

- Cancelling a quit at the save prompt keeps add-ins loaded; they are disposed only when the shutdown request goes through (#4569).

- **Choosing a form control in the Outline opens its designer with the control selected** (#4560),
  reusing an open designer and leaving the code caret in place. Names match without regard to case;
  control arrays select the lowest Index. Other symbols with an empty range no longer jump to the top
  of the code window.

- **`interact` clicks scroll clipped targets into view before pressing** (#4558). If the press point
  remains clipped, the call refuses without pressing anything and names the clipping container. Successful
  replies name the scroll viewers that moved; in-view controls covered by another control keep their usual
  pointer behaviour.

- **The code window's Object box lists a control array once** (#4557), preserving component order and
  comparing names without case. Choosing the array still offers its events and writes indexed event stubs.

- **IDE exit waits for language servers to stop** (#4554). After save-on-exit confirmation, the
  desktop keeps its dispatcher alive for graceful shutdown and exit, with a seven-second limit so a
  wedged server cannot hold the IDE open. Logging is flushed before the final shutdown request.

- **CommandButton captions keep their full line height, centred and clipped inside the edge** (#4551). A disabled button’s face is now opaque, where it was half-transparent, and its caption is embossed in the edge’s shadow and highlight colours (#4586). The substitute font’s taller line remains tracked by #5017.

- **Interpreter watches sort by Context, then Expression** (#4543), matching VB6's measured row order.
  The Watches window and `get_watches` share the order, with blank Context first; editing and deleting
  still target the selected watch. External debugger watches retain their existing order.

- **The Properties window’s object box sorts by name** (#4541), including the form and control-array indices as text, as measured in VB6. Name and Index edits reorder the rows while keeping the selected control.

- **Make and Run with VB6 find the output in the project’s make folder** (#4538). When both `ExeName32` and `Path32` are set, the replace question and Run use that folder, so an old exe beside the project is left alone. A `Path32` without `ExeName32` still uses the project folder; missing output folders are not created.

- **Add-in revocation works** (#4534). The revocation list HexIDE ships, and the one hexide.io serves, were signed by a
  key HexIDE doesn't trust, so every copy ignored them and nothing could be revoked. Both are now signed with the HexIDE
  root. The list itself is unchanged: it revokes nothing.

- **On macOS and Linux, releases load their bundled first-party add-ins, AI Chat among them** (#4529). The signed
  first-party records were checked out with LF there, which the release's own root refused; they now keep the bytes
  that were signed on every OS.

- **A form's controls no longer appear as procedures under `(General)`** when a language server reports them as property symbols (#4526). Control arrays are excluded too; property procedures remain listed, and controls keep their entries in the Object box.

- **AI Chat translates its own write-tool refusal reasons** in every shipped language pack, while preserving the English JSON sent to the AI service, including instructions for correcting an empty edit (#4524). Host-authored edit reasons remain English (#4566).

- **CommonDialog control arrays now load**, on a form or inside a Frame, with the shared Load/Unload lifecycle and independent properties (#4516). Container reads and Set report the measured missing-member error when early-bound, or error 438 through Object; unmeasured Variant access is explicitly refused (#4148).

- **CommonDialog Action assignments convert as a VB6 Integer** (#4515), preserving overflow, Null and type-mismatch errors before rejecting values outside 1–6 with error 380. Integer/Long values 1–6 still open their dialogs; other types landing on those actions remain refused pending measurements.

- **CommonDialog HelpContext reads, assignments and saved form values now run** (#4514). It defaults to zero and stores a VB6 Long, preserving the previous value when conversion fails.

- **CommonDialog Color follows its binding** (#4513). Early-bound reads return a Long; Object and Variant reads retain the unsigned Automation Long. Measured conversions, unsupported-type errors and assignment errors now match VB6. CallByName remains tracked by #4520.

- **The macOS app menu opens the IDE’s About dialog** instead of Avalonia’s, with a localized item using the product’s name in white-label builds (#4511).

- **Save As and Make ask before replacing an existing file** (#4505), including scripted picker answers, with No the default. No returns to the picker with the chosen name kept. Save Project As writes the agreed destination without a second outside-change question. An orphan companion is confirmed before replacement and preserved when the save writes no companion.

- **Make with VB6 asks before replacing an existing exe**, with No the default (#4504). Run with VB6
  asks too, unless the output's filename and SHA-256 match its last successful Run build, recorded in
  the project's user sidecar. No builds and writes nothing; a Run asks at most once about replacement.

- **macOS bundles are sealed ad hoc** (#4495), with bundled add-ins in `Contents/Resources/addins`.
  Release and CI builds require strict deep signature verification, and white-label repacks re-seal
  their bundles after rewriting. Downloaded builds are still not notarised.

- **macOS icons display correctly at 16 and 32 pixels** (#4493). Stock and repacked icons use Apple’s ARGB encoding for these sizes.

- **The macOS app menu and Dock use the product name** (#4492), including a white-label brand's name,
  instead of "Avalonia Application".

- **Stopping a language server cannot return its read buffers to another connection** (#4484).
  Each byte-stream LSP connection now owns a guarded buffer pool, working around a StreamJsonRpc
  teardown race that could corrupt another server's traffic. Stdio and TCP half-close after sending
  `exit`, with a bounded wait for the server's final output; attached servers stay running.
  The registry now stops its servers at once, so their waits overlap instead of adding up.

- **A watch scoped to another module no longer evaluates in the procedure the program is paused in** (#4481). A watch on
  `m` scoped to `Class1`, read while paused in Form1, could show Form1's `m`. Now, as in VB6, a procedure's or class's
  watch reads its frame lower on the call stack, or `<Out of context>` with none there, and a standard module's watch
  reads that module's variables wherever the program is paused.

- **Double-clicking a Shape or Line opens the code window at `(General)` `(Declarations)`** (#4480). Refreshing the Procedure box preserves its selection without moving the caret.

- **Refused existing forms no longer leave a companion file baseline** (#4476). The companion is recorded only when the form is accepted into the project.

- **rumdl's diagnostic refresh is no longer an undecodable frame** (#4472). The conversation window shows `workspace/diagnostic/refresh` as an answered request: StreamJsonRpc now accepts its `"params": null` directly, so the null-params repair isn't needed for it.

- Use Windows long time patterns with their AM/PM designators when formatting dates.

- **Debugger steps through program startup and carries Step Out across idle as measured in VB6** (#4449).
  Startup Main and Form_Initialize stop at their declarations and End lines; stepping into a form load stops at
  its handler declaration, including startup Load without Initialize. Step Over off startup Load’s End runs
  Resize without stopping and breaks at Activate’s declaration. Into and Out past Main carry to the next event;
  Over past Main runs freely.

- **Form colour and font changes notify UserControls synchronously** (#4448), including during Form_Load and through shared Font objects. UserControls inside PictureBoxes and Frames read the form's ambients. Unchanged colours remain silent; font assignments always notify, without Paint. Unmeasured Frame ambients remain explicitly refused.

- **Resuming a debug break immediately no longer grows the interpreter's stack** (#4433). An immediate
  resume could raise Error 28 (Out of stack space) at a shallower recursion depth, depending on timing.

- **Too-large control Height on a form recovers to zero and requires Save As** (#4422), with the existing property-load diagnostic. The form stays editable and the original file is preserved; other refused measurements retain their read-only hold.

- Raise Enter and Esc key events on VB6 buttons, lists and combos when no Default or Cancel button takes them, including open combo lists (#4418).

- **Reading a ListView's SelectedItem after ListItems.Remove or Clear no longer stops the program** (#4414). Removing the current item moves the pointer to the item now at its index, or the new last item, without changing other items' selection. Clear and removing the only item leave Nothing, matching measured VB6 behaviour.

- **Designer double-clicks use the control’s measured default event** (#4411). TextBox opens Change and Frame opens DragDrop with its arguments; the default no longer depends on event-list order. Shape and Line open code without creating a handler.

- **Shell converts measured PathName values and reports measured launch errors** (#4406).
  Numeric values use CStr; Empty, arrays, Error, Nothing and Collection report their measured
  errors. Denied executables, invalid images and binary documents raise error 5, and Windows
  batch files launch. Unmeasured object conversions and native launch errors still refuse explicitly.

- **The `add_watch` tool, paused inside a Property accessor, scopes the watch to that accessor** (#4401). It stored the
  frame as `Class1.X`, which no longer matched once each accessor became its own watch context, so the watch read
  `<Out of context>` in its own frame. It now stores `Class1.X(Get)`, as the Add Watch dialog does.

- **Object Browser member descriptions follow the selected language** (#4395). The “Member of library.class” line is translated in every shipped language pack.

- **The Options dialog's splitter can no longer drag a pane away** (#4392). The page keeps at least 320 and the category tree at least 120, so an add-in's description stays at least 160 wide.

- **A running CommandButton draws its default border** (#4391). The WindowFrame border follows
  focus between buttons and returns to the eligible Default button when another control has focus.
  Changing Default in code refreshes the border without moving the caption or resizing the button.

- **Save As explains why a form loaded with errors needs a new file** (#4387). Choosing its original file now shows a localized warning before reopening the picker.

- **Object Browser status text follows a live language switch** (#4382). Cached VBA status and globals names, unavailable-member entries and HexIDE extension descriptions refresh immediately while preserving selection; the previous search status clears without rerunning the search.

- **Format$ AMPM uses Windows locale designators** (#4378), from live NLS on Windows and the
  generated Windows defaults elsewhere. Under en-GB, it now prints `PM` rather than ICU's `pm`.

- **A form's Default and Cancel CommandButtons now take Enter and Esc** (#4371), before control or KeyPreview events. The properties load, save and work in running programs; assigning either role clears it on the other buttons, while hidden or disabled holders leave the keys to the focused control. A TextBox with no receiver raises the measured 13/27 key events. Its headless regression class matches its filename so the automatic Windows check selects all 20 cases.

- **VBA7 64-bit syntax no longer gets false syntax errors in the bundled language server** (#4365).
  It accepts `DefLngLng`, `DefLngPtr` and the `^` type character, alongside `LongLong`, `LongPtr` and
  `Declare PtrSafe`, while preserving exponentiation. Acceptance is syntactic and independent of project bitness.

- Add Watch and Edit Watch now offer Module and Procedure pickers and retain the chosen context in the Watches window (#4354).

- **UserControl array elements created by `Load` run their own code** (#4337). Initialize, Resize and
  ReadProperties run inside Load in the measured order; Show follows visibility, and form unload
  includes loaded elements in index order. PropertyBag operations remain unimplemented.

- **Write tools explain how to save a project with no folder** (#4335). Their first refusal gives the Save Project menu route and the order of file-dialog answers, rather than suggesting a document destination that cannot pass the write guard.

- **Selecting a closed dropdown through `interact` opens it first** (#4334). Selection closes the list as a click does; a miss lists the available items and leaves a previously closed list closed.

- **AI Chat shows HexIDE's language-server tool refusals in the IDE's language** (#4332), while the AI
  service still receives the English result. Server-authored errors and exception messages keep their original text.

- **Damaged forms with a refused duplicate after a readable property remain editable** (part of #4317). The loader keeps the readable value and its diagnostic, then requires Save As without changing the original. Values VB6 accepts but HexIDE cannot read, and other unreadable shapes, retain the read-only hold.

- **External debugger inspection is available to automation** (#4305). Call stack, locals,
  Immediate evaluation and watches use the same adapter data as the IDE windows. Breakpoint tools
  edit and read the editor's external breakpoint set, including conditions, and report adapter verification
  and relocation. Inspection while running explains how to stop the session.

- **Save Project is disabled when no project is open** (#4275), as Save Project As already was. That covers
  File → Save Project, its toolbar button and its shortcut, for example after cancelling the New Project
  dialog at start.

- **The protocol inspector records disconnection when client shutdown wins the teardown race** (#4273). A server going away during shutdown leaves one non-fault disconnection entry even when its hangup callback arrives after teardown.

- **A refusal in a UserControl's Initialize, ReadProperties or Resize is reported** (#4266). The program used to end
  with nothing said. `Ambient.LocaleID` reads 1033 whatever the user locale, as measured, where the Windows system
  locale and interface languages are US English; elsewhere it refuses, and now says so.

- **Continue after Ctrl+Break brings the running form back** (#4262). F5 restores the form that was active
  at the break, including a modal form. Step Into and Step Over keep the IDE in front and preserve that form
  for a later Continue.

- Break now enters break mode immediately while a program waits for an event, with no current statement. Continue runs freely; Step Into and Step Over stop at the next handler's declaration and carry across the end of an outermost event handler (#4261, #4269).

- **Ctrl+Break reaches the Break command on Windows** (#4260). Keymaps accept the keyboard’s
  Ctrl+Cancel alongside Ctrl+Pause while retaining one Break binding in Options; rebinding or clearing
  the command removes the alias.

- **Language servers can receive their own settings** (#4255). A server entry's `settings` JSON object answers `workspace/configuration` sections by dotted path. Saving an entry in Language & Debug Servers applies changed settings at once and notifies only that server; `editor.tabSize` continues to use Tab Width.

- **Cross-module inlay hints and semantic tokens refresh when the server asks** (#4254). The client declares and answers both workspace refresh requests, refetches analysis for open documents attached to that server, and coalesces refresh bursts per document.

- **Inlay hints appear at their reported positions** (#4253), so argument names sit beside each argument,
  with server-requested padding. Only the highest-priority server returning hints supplies them, preventing
  repeated block-end labels. Hints remain outside the document, selection, copy and save.

- **A program's MsgBox and InputBox buttons follow the platform, independently of the IDE's language**
  (#4250). Windows supplies its own captions and access keys; other platforms use English. IDE prompts
  retain their localized captions and styling. A program with no project uses the host's distribution
  name when it omits the title.

- **Adapter output floods slow the producer instead of ending the debug session** (#4249). Both bounded DAP queues wait for room, and the IDE applies updates in batches with consecutive output joined in order. Pending inspection and Run To Cursor restoration keep draining events while their replies wait.

- **Abyss carries its navy palette through IDE chrome** (#4234). Project Explorer, Properties, the Toolbox and dialogs use navy backgrounds; translucent blue grid rows keep selection distinct and reference text stays legible when selected. Dark uses its own pane and dialog backgrounds while retaining SimpleTheme’s tab, accent and foreground styling.

- **Selected From text in the Translation Editor follows the row's selection colour** (#4233). English
  fallbacks stay red while unselected and are italic in both states, with a tooltip explaining the cue.

- **ListBox keeps a TopIndex assigned after code selection** (#4229). Setting ListIndex or Selected and
  then TopIndex in the same run no longer scrolls back to the selection on the next dispatcher turn.
  A selection made in Form_Load still comes into view when the form opens, and `Selected(i) = True` on a
  MultiSelect list brings the item into view, as VB6 does.

- **A click that closes its own window reports success** (#4224). `interact` names the first or second
  press after which the window closed or the target left the tree, and sends no remaining pointer events.
  A release over nothing in an open window still reports failure.

- **Window activation is explicit in automation** (#4223). `set_window_state` accepts `activate: true`
  without a state, switches only while HexIDE already holds activation, refuses a blocking modal dialog,
  and reports both the target and previously active window. A click that leaves its window inactive
  says which window remains active and how to request activation.

- **Opening an unsupported project file explains what HexIDE can read** (#4219). The message names
  the built-in project formats and says no loaded add-in reads the file, without claiming an unloaded
  add-in can open it.

- **Control-array event procedures carry their Index parameter** (#4205). Both the designer's double-click and the code window's procedure list write `Index As Integer` before the event's own arguments. When a form starts, mismatched handler counts or an element's first parameter stop execution with VB6's compile error, located at the handler declaration; renamed parameters, Integer suffixes and DefInt remain accepted.

- **Object Browser library order** includes the project's own library in the case-insensitive alphabetical list after `<All Libraries>`, matching measured VB6 behaviour and preserving the selection (#4202).

- **Accepting a completion from a server that sends insert ranges no longer duplicates what was typed**
  (#4189). With RDCore, `x` then Space gave `x x` and `tot` then Tab gave `totaltot`: the server's insert
  range stopped at the word start, where the code window asks, and the item went in front of the typed
  word. A range that stops between the request position and the caret now reaches the caret.

- **Properties window refusals keep the row’s units** (#4180). A refused Width restores its twips value instead of showing raw pixels; the invalid-value message follows the IDE language.

- **Forms with negative control sizes open and run with those sizes at zero** (#4179), with VB6's load diagnostic naming the control, property and Begin line. Saving asks for a new file, preserving the original; after Save As, normal saves resume.

- **Screen readers read the text a Language, Region or Theme choice shows** instead of record details or a
  theme pack's id (#4176). "System default" and the high-contrast themes are read in the IDE's language.
  Menu Editor rows expose their captions, and Color Palette swatches expose their colour values.

- **Command-line help names the running executable** (#4175). Stock and branded builds use the actual executable name, preserving dotted names and removing only the Windows `.exe` suffix. The command-line examples now name the release executable.

- **`brand.json` logo paths must be written with `/`** (#4172). Backslash paths that previously started
  on Windows are now refused before the logo is read, so the descriptor uses the same path spelling on
  every platform.

- **A branded product's dialogs show its icon, not HexIDE's** (#4170). The IDE's dialogs and message boxes, a
  language server's prompts and floating tool windows now take the brand's logo as their window icon, as the main
  window already did. Before, they showed the icon Avalonia embeds from the stock executable, which a repack can't
  change. A running program's windows keep their own icon rule, and stock HexIDE is unchanged.

- **A start refused because its profile can't be loaded says so when started from a shortcut** (#4169). On Windows,
  with no console to write to, it now shows the same "Cannot start" box as a broken `brand.json`, naming the profile
  and its file. A branded product whose `defaultProfile` was missing or broken used to exit with code 2 and show
  nothing at all.

- **The code window asks a language server for a module's symbols once per edit** (#4162). Each diagnostics
  publish refreshed the symbols, so with RDCore and the bundled server both publishing, RDCore was asked
  the same question two or three times, each taking a second or more in a large module. A request for the
  same text that is still waiting now answers the later publish, and one for older text is cancelled.

- **A debug adapter's launch refusal ends startup immediately** (#4160), including while a
  configuration request is unanswered. The adapter's error is preserved and no further configuration
  requests are sent; early successful and deferred launch replies keep their existing ordering.

- **Expanding a docked tool pane's title opens its pane menu** (#4155). Automation verifies the popup on
  `PART_Border` instead of trusting the title-bar provider's expanded state; collapse closes that menu.

- **Floating tool panes offer Dock and return on a title double-click** (#4154). Dock returns the tools
  to their saved location, with their default place as a fallback. Floating titles, and their
  caption buttons' glyphs, use the theme's active and inactive title colours, including dark themes.

- **Launched language servers finish Unix teardown within a shared two-second deadline** (#4152).
  The guard ends cleanup as soon as the server's process group is empty, escalating to SIGKILL within
  500 ms for remaining descendants. Transport waits share the deadline, preserve clean exit codes and
  report the actual grace period when a server must be ended after shutdown. Windows timing is unchanged.

- **CommonDialog refusals cite the open work** (#4148, #4838). Remaining unimplemented or unmeasured cases now point to #4148 instead of the closed #1084 and #2299; runtime behavior is unchanged.

- **IDE option groups take one Tab stop** (#4142). Add Procedure, Add Watch, Find/Replace,
  Project Properties and Call Hierarchy enter at the selected option; arrow keys move and select
  within the group, and Tab leaves it. Running forms keep their existing navigation.

- **Menu Editor keeps a selected blank item ready for typing** (#4141). Caption and Name edits on a new form no longer need Insert first. Typing a caption appends a trailing blank row; Next moves onto it at the previous item's indent and wraps from it to the first item. The trailing blank is never saved to the form.

- **Menu Editor leaves unchanged items alone** (#4200). Confirming without edits no longer writes default properties or announces a layout change. New items write only non-default properties; an edited item writes only its changed properties.

- **Menu Editor properties survive save and reload** (#4141). Index creates menu control arrays; the full measured shortcut list, HelpContextID and NegotiatePosition are editable. Saves follow VB6's measured spellings, defaults and menu property order ([oracle PR #4306](https://github.com/hexide-io/HexIDE/pull/4306)).

- **Menu Editor supports keyboard and assistive technology access** (#4141, #4142). Fields follow the measured Tab order and access keys, opening and inserting focus Caption, and fields, arrows and menu rows have localized automation names. Esc discards edits as Cancel does, deliberately correcting VB6's inert Esc under the Fidelity Principle.

- **Loaded forms show their menus in the designer and Menu Editor** (#4140). The designer uses the loaded menu tree, so the Menu Editor opens with the existing items and their indentation.

- **Opening an unread project file explains which readers are loaded** (#4135). The refusal lists registered project and group patterns and available archives, names an absent first-party reader for its known files, or says no project type is loaded. It no longer guesses that an add-in opens an unknown file.

- **WSL test runs build without shared compiler servers or MSBuild nodes** (#4133), including
  probe projects built by the tests, so a server started in a read-only sandbox cannot prevent
  another run from writing its output.

- **Hover Markdown headings and thematic breaks render as blocks** (#4129). ATX headings show bold text without hash markers, and standalone breaks show thin separators instead of joining neighbouring text.

- **Requiring an unavailable Wayland display exits cleanly** (#4124). Desktop and Standalone report
  Avalonia's reason on stderr, identify whether the flag or environment variable required Wayland,
  suggest the matching alternative, and exit 2 instead of aborting with a core dump. Desktop also
  writes the line to the IDE log; made programs leave the IDE log directory alone.

- **F5 runs an add-in project with its own add-in’s launch by default** (#4111). Run > F5 Runs shows the effective choice, and a status notice names it once per project per session. Explicit choices, including In the IDE, are remembered in the user sidecar and take precedence.

- **Command-line project files open through the add-in project-type lookup** (#4110). Any existing file can be supplied, including an add-in's project format. Unclaimed files wait for first-load add-in consent after the main window appears, then open or receive a message naming the file instead of the New Project dialog.

- **The add-in packer refuses a signing key that its publisher record doesn't name** (#4109). `pack` signed with whatever
  `firstparty.key` its trust folder held, so a key from another signing chain made packages HexIDE refuses, and nothing
  failed. It now stops before writing anything, gives both keys' fingerprints, and says to remove a leftover key or get
  the current one.

- **`take_snapshot` with `includeFrame` shows a right-to-left window as the screen does** (#4103). Windows draws a window
  with `WS_EX_LAYOUTRTL` reversed when asked for its pixels, so the image is flipped back and the reply says so, and the
  offsets that map a control onto the image start from the client area's left edge.

- **The Object Browser keeps a library selected when projects reopen** (#4101). A returning project or reference library is selected again; a removed library falls back to All Libraries, with the class list, members and navigation history kept consistent.

- **The Object Browser localizes its unavailable type metadata placeholder** in every shipped language pack, including Pseudo (LTR) (#4100).

- **A program's MsgBox and InputBox have dialog captions** (#4099). Windows shows no minimize or maximize box and no title-bar icon; other platforms use Avalonia's caption-button properties.

- **Damaged form properties no longer change between saves** (#4096). Readable duplicate properties use
  the last value, regardless of case, and save as one line. Unreadable duplicates and measurements VB6
  cannot set leave the form read-only, so Save preserves the damaged original.

- **A designer file damaged in ways VB6 never writes opens read-only, or saves as it was read, rather than failing at
  save or changing from one save to the next** (#4096). A companion citation counts wherever the writer will find one, so
  one followed by more text, or on a line ended by a lone CR, holds the form read-only when nothing honours it. A NUL in a
  form's designer text holds it read-only from the moment it opens, where the save used to refuse it after the user had
  edited. A RichTextBox property whose saved value is a number followed by more text is written back as it was read: it
  used to become the default, and then disappear at the next save.

- **The Properties window keeps its tabs and property rows when its pane is short** (#4090). The
  description shrinks first when a third tool window shares the column; at ordinary heights it keeps
  its existing space.

- **`Round` keeps a Decimal's, a Currency's and a Single's type, and rounds a Decimal or a Currency on its exact value,
  as vb6.exe does** (#4085). `Round(CDec(2.345), 2)` was the Double 2.35, rounded from the nearest Double; it is now 2.34,
  a Decimal, and `Round(CCur(2.345), 2)` is 2.34, a Currency.

- **`shutdown_ide` reports unsaved work before closing** (#4079). Forced shutdown lists the documents whose changes it discards, including an empty list when none were modified. With `force: false`, unsaved work instead produces a save-prompt note naming the documents and explaining how to answer Yes, No or Cancel through `dump_visual_tree` and `interact`.

- **Crash recovery keeps unsaved VB6 project-file tab edits** (#4078). Restoring opens the `.vbp` text as a pending edit, without writing the file or applying project settings. Copies already held on disk are not offered.

- Running ListBox rows now use VB6's heights for fourteen fonts, correcting visible row counts and TopIndex clamping.

- **A running program's negative or tiny control sizes match VB6** (#4071). Negative CommandButton, Label and form Width and Height
  assignments raise 380 without changing the size; Move retains its 5 and leaves the position unchanged.
  CommandButton, TextBox and Label minimum checks compare rounded pixels, preserve accepted twips and
  enforce both dimensions, including the measured 24 pt CommandButton minimum. Loaded zero sizes stay
  zero until reassigned.

- **Program settings are shared by branded IDEs and made EXEs on Linux and macOS** (#4070). `SaveSetting`
  and `GetSetting` now use stock HexIDE’s configuration directory across brands; `--user-data-dir` still
  isolates a demo or test run. Windows continues to use VB6’s registry key.

- **Every startup refusal a person reads follows the operating system’s language** (#4065), before settings
  load: the brand descriptor’s reasons, command-line flag errors, refusal sentence and dialog caption. Field
  names, paths and limits stay unchanged, including when a broken installation prints its refusal before
  `--help`; descriptor exception messages remain English for programs and logs.

- **Corrupt brand logos refuse startup** (#4063). Descriptor capture validates PNG chunks, CRCs, header
  formats and bounded image inflation before the UI starts, rather than accepting a broken logo that later
  displays HexIDE's mark under the brand's name.

- **White-label host messages follow the installation** (#4061): the unsupported-project caption and
  per-user path diagnostics name the product, and automation failures point to its log folder. Statements
  about HexIDE's engine keep its name in every distribution. The white-label guide and feature inventory
  now describe the accepted schema, separate state and platform repack tool.

- **RDCore setup documentation now records its .NET 11 requirement** (#4058), including how to set
  `DOTNET_ROOT` in the language-server entry for a non-default installation, rather than in HexIDE's own environment.

- **Enter keeps its block indent when on-type formatting times out or fails** (#4057). The editor
  applies local Enter indentation without adding a closer, in the same undo step as the line break.
  Successful empty replies keep the server's decision; intervening edits discard the fallback.

- **Mixed project groups refuse saving before any file is written** (#4051). The warning names projects whose files are not `.vbp`: VB6 would open them as code modules. Save Project As checks the new path too. Standalone contributed projects keep their existing save behavior.

- **Document saves reached through automation wait for their result** (#4047). Menu, key and control
  actions wait for Format on Save and the save itself before reporting whether an armed file-dialog
  answer was taken. A save exceeding the wait budget reports that it is still running and any answer
  still armed, rather than claiming it opened no picker.

- **An automation name a view gives an element keeps it discoverable** (#4046). `dump_visual_tree`
  keeps an element whose own `AutomationProperties.Name` is set and not empty, as it already keeps
  one with an AutomationId, so `match` finds it and its path can be inspected. A name from a theme's
  style, such as the one Dock binds to every dock's title, and a name derived only from content,
  leave a wrapper folded away, so paths under the dock are unchanged.

- **Run To Cursor works in stopped external debug sessions** (#4045). The Debug command and
  `run_to_cursor` use a temporary adapter breakpoint, preserve user breakpoints and conditions,
  and clean up on the next stop, session end or failure. Unverified or moved targets refuse
  without continuing; the tool reports where execution actually stopped.

- **Reloading the startup project from disk no longer restarts its language servers** (#4044). They stopped and
  started twice before, though the project hadn't moved. If the project can't be reopened, the first project left in
  the group becomes the startup project, and the servers restart once.

- **Server edits can update an open carried text file** (#4043). An authorized `workspace/applyEdit`
  now applies to its unsaved buffer as one undo step, with Redo and the tab's modified marker, just as
  for code windows. All targets are checked before any change; files are not saved automatically.

- **Restart in Language & Debug Servers leaves the main menu's access keys available** (#4040).
  English uses Alt+S; affected translations use a free letter in their own pack. A guard checks the
  Object Browser, Protocol Inspector, Diagnostics, Language & Debug Servers and translation editor
  against each shipped pack's main menu.

- **The Object Browser lists third-party component libraries** named only on project `Object=` lines or form headers (#4037). Registered type libraries supply their names, classes and members on Windows; unreadable libraries remain visible under the OCX file name with the metadata-unavailable entry.

- **Add-in revocations refresh by default when third-party packages are installed** (#4022). Startup
  checks `https://hexide.io/revocations.json` before loading packages, with the existing three-second
  timeout and fail-open policy. Installs containing only key-pinned first-party components make no fetch;
  a custom URL still overrides the default, saved null settings adopt it, and an empty URL disables retrieval. The signed cache now
  replaces the list and signature together atomically, preserving the previous cache on interruption.

- **Templated dropdown items use their displayed text in automation** (#4003). `interact` selects
  records by the text their template shows, lists that text on a miss, and `dump_visual_tree` names
  items with it in searchable, addressable paths. Selecting by the full record string still works.

- **The add-in trust inspector follows the IDE language** (#4002). Its dialog title, chain headings,
  root explanation and fingerprint comparison hint are translated in every shipped language. The
  Options expander updates on a language switch, and branded distributions keep HexIDE’s root name
  and trust-document references.

- **ListBox Page Up follows VB6** (#3986). On a single-select list it moves the selection a page up, the rows shown less one, from wherever the selection is, as Page Down already moved it down, raising Click and then Scroll when the view moves. Before, Avalonia scrolled the view and left the selection. Selected and Text assignments now bring the item into view before Click, without Scroll.

- **ListBox TopIndex works with MultiSelect and before the form is shown** (#3986). Hidden lists clamp to their last page, raise Scroll for each move, and show at the assigned top row. Headless coverage fits whole rows using the host font so last-page assertions hold on Windows and Linux.

- **The Object Browser lists in-box component libraries** (#3982), including libraries named only by an
  `Object=` line or an added form's header. It follows component additions and removals, avoids a duplicate
  for a library also named by a `Reference=` line, and shows HexIDE's control members when type-library
  metadata is unavailable. HexIDE-only members retain their origin description.

- **A program’s MsgBox requests a mirrored Windows title bar with `vbMsgBoxRtlReading`** (#3973), using the measured `WS_EX_LAYOUTRTL` style. Client mouse coordinates are corrected before Avalonia reads them so clicks target the displayed button. Linux and macOS keep their window manager’s title bar.

- **Form visibility and unloading hand activation on consistently** (#3936). Setting `Visible` shares
  activation with `Hide` and `Show`, and unloading the active form activates the previous shown form and
  restores its control's focus without LostFocus or Deactivate for the unloaded form. Showing the last visible form
  again restores its control's focus without extra activation, focus or resize events.

- **`Hide` of a form behind a modal one hides it, then raises 402** (#4032), as VB6 does. It used to raise 402
  and leave the form shown. `Visible = False` there hides a modeless form with no error (#3936). A modal form
  beneath the innermost is hidden and given 402 by either, and its `Show vbModal` goes on waiting until it unloads.

- **Program dates on Linux and macOS use Windows' default date data** (#3928). Gregorian-default locales use a checked-in table from Windows 10.0.26100.33650, including date order, month and day names, and era text. Locales absent from the table retain ICU; Windows continues to use live regional settings.

- **Type fields accept the measured built-in object types and indexed Set targets** (part of #3924).
  StdFont, TextBox, Control, Form and StdPicture fields start as Nothing, enforce their object types and share
  references on record copy; TextBox and font Lets write their default members. Set works through indexed
  records and Variant array fields. Integer, variable-length String, nested-Type and Integer-array-element
  targets report "Object required". ADODB fields and other unmeasured targets remain explicitly refused.

- **Disconnecting from an external debug adapter keeps reading its output until it closes it** (#3894). debugpy
  answers `disconnect` and then sends one more event. HexIDE closed the adapter's output on the reply, and when that
  won the race, debugpy's write failed with a broken pipe and it exited with code 1.

- **Switching keymap could fail on a menu being discarded** (#3867). Menu items kept alive only for finalization are removed from gesture refreshes if Avalonia's template binding throws.

- **Editing a file on macOS reports Changed to language servers** (#3650). macOS reports every write as Changed and then
  Created, so an edit reached a server as a new file. A file created after the watch began is still reported Created, and
  the IDE's own reports and other platforms are unchanged.

- **The bundled VB server returns no completions after a dot** (#3613), so its keyword and declared-name
  list cannot replace a typed member name such as `Debug.Pr` with `Debug.Preserve`. Member completion
  belongs to a binding server such as RDCore.

- **Space and Enter preserve words typed in the VB6 code window** (#3613). Suggestions opened by
  typing a letter have no selection. Type `tot` and press Space to keep `tot `, or press Tab to
  accept the matching suggestion `total`. The first Down or Up selects it.

- **Space after a typed word no longer swaps it for a longer completion** (part of #3613). With a
  declared `x` and the keyword `Xor` both in the list, typing `x` selected `Xor`, because the list's
  ordinal order puts it first, and Space then wrote `Xor`. An item the whole typed word matches,
  ignoring case, is now selected ahead of an earlier item the word only starts.

- **Tooltips under `--platform wayland` avoid the pointer-placement inset bug** (#3604). Default tips open below their control, including running forms, and editor hovers anchor below the hovered word. Controls' explicit placements remain unchanged; X11 and XWayland keep their existing behaviour. Context-menu placement remains open work.

- **Popup geometry under `--platform wayland`** (#3603). `take_snapshot` includes open popups,
  `inspect_element` reports `boundingRect` inside them, and `hover` reports tooltip `tipBounds`,
  using the popup positions supplied by Avalonia 12.1.5 and later.

- **Form designer keyboard selection follows TabIndex** (#3399). Tab and Shift+Tab wrap through the controls in TabIndex order, Escape selects the form, and the design-time caption buttons no longer take focus. Tab follows the order only where every control is a top-level, visible, enabled tab stop, the case measured in VB6; other forms keep their existing Tab.

- **A Public variable beside another standard module's Property is ambiguous when read bare** (#3359).
  Get and Let-only properties now raise "Ambiguous name detected" at the bare use, as measured in VB6;
  qualified reads and each module's own names keep their precedence.

- **RDCore can read a VB6 project's language on first open** (part of #3317). Entries declaring both
  `workspaceArtifact` and `projectImport` seed a missing descriptor before launch, with consent, then
  import as usual. Existing files are never overwritten by the seed, and later changes only import.

- **Toolbox buttons are named by their control's class** (#2751). A screen reader and the automation tree now name the
  CommandButton button `CommandButton`, not `Command`, and an in-box control by the class its library declares, so
  `dump_visual_tree` finds a control by the name code uses. Tooltips show the same class name, matching
  VB6’s measured toolbox tips (oracle PR #4729); new controls keep their default-name prefixes.

- **New Project captions use working access keys instead of printing underscores** (part of #2738).
  Look in, File name and Files of type focus their boxes, with unique dialog keys in every shipped pack.
  The Translation editor's four captions drop their access keys because its document pane shares the
  main menu.

- **Find and Replace captions render access keys and focus their fields** (#2738). Matching controls
  use VB6’s measured keys, with distinct keys throughout each dialog in every shipped language pack.
  Direction focuses the radio group; Search uses its own key for the scope combo box.

- **Create a control array by setting Index** (#2701). The Properties window and `set_control_property`
  accept 0 through 32767, move an element to a free index, and clear a lone element back to a plain
  control. Invalid values, duplicate indexes and clearing an element with siblings are refused before
  saving. Replies name the resulting array element; saved forms retain the array on reload
  and align edited Index lines with other properties.
  Localized refusals give plain instructions and distinguish duplicate indexes from same-name plain controls.

- **Bare in-box class names bind with their control library referenced** (Refs #2265). DTPicker,
  MonthView, UpDown, Animation, FlatScrollBar, SSTab, MaskEdBox, RichTextBox, CommonDialog and
  ImageCombo/ComboItems/ComboItem retain their type in bare and qualified slots, answer `TypeOf`,
  and reject a wrong-class Set with error 13 without replacing the earlier object. Slider remains
  unimplemented; ImageCombo keeps its existing F5 refusal.

- **Hang dumps use pipe heartbeats to track test activity** (#3874). HangDump 2.5.3 replaces the 1.x
  mutex handoff that made macOS count the whole run as idle; existing CI timeouts remain in place.

- **Set checks an intrinsic control against the variable's declared class** (#1563). A mismatched
  control raises error 13 before replacing the previous reference, including through Object or Variant
  and in For Each over Controls. HScrollBar and VScrollBar remain distinct; Form slots accept project forms.

- **The Properties window's object box shows control array indexes** (#1520), so its elements can be distinguished.

- **Windowless controls stay underneath buttons in hand-ordered forms** (#1517). The designer separates
  each container's drawing planes regardless of file order. Opening leaves the form clean; saving after
  an edit writes windowed blocks first, preserving each plane's order and every property.

- **ReDim can declare a procedure-local array** (#1495), including under `Option Explicit`.
  Its element type follows the `As` clause, type character or module's `DefType`, defaulting to Variant.
  `ReDim Preserve` on an undeclared name now reports "Variable not defined".

- **Objects held by module variables and Static locals terminate when a Sub Main program returns** (#1490), in reverse creation order before default form instances. `End` continues to raise no termination events.

- **Named arguments to measured control and form methods bind in parameter order** (#1474): ListBox
  and ComboBox AddItem/RemoveItem, TextBox and form Move, ZOrder, form TextWidth and PictureBox ScaleX.
  Optional gaps in TextBox/form Move and PictureBox ScaleX raise 448 without calling the method, as do
  all named control/form calls through Object or Variant. `As Control` calls also raise 448 (#4737),
  while positional calls and names through the control's or form's own type keep working. Collection named
  calls retain their behavior.
  Other method names still refuse pending measurement; TextWidth and form ZOrder execution remain unimplemented.

- **References names the saved project file in its title** (#1468, part (a)). Until the project is saved,
  the dialog uses its current Name; afterwards it uses the file name with its extension, even if the
  project is renamed.

- **FontName takes fourteen more stock Windows text faces where they aren't installed**, as vb6.exe does on a stock Windows 10: Arial Black, Lucida Console, Times New Roman, Verdana, Georgia, Comic Sans MS, Impact, Trebuchet MS, Palatino Linotype, Lucida Sans Unicode, Consolas, Calibri, Cambria and Segoe Print. They were 380 on Linux (#1370).

- **Dialogs and shortcuts respect the running form's focus** (#1297). Run-time errors stay over the form
  while holding the IDE too; Debug and Ctrl+Break bring the IDE forward in break mode. IDE dialogs use
  the main window when it is visible and not minimized, with the active window as fallback.

- **A misspelt saved value on a ProgressBar no longer turns into the default** (#1222). When a ProgressBar's own
  property, such as `Appearance = O` for 0, couldn't be read, a save wrote the line as it was and also wrote the
  default, so the property appeared twice, and the next save kept only the default. The line is now kept once, in its
  place, until the property is set.
- **A form file holding another form is refused when it opens** (#1222). A `Begin VB.Form` block inside a form loaded
  as a second form, and saving it then failed. HexIDE now says it isn't a valid form file, as it does for any file
  that isn't a form.
- **A measurement saved as `-0` is saved as `0`** (#1222), so a stray minus no longer makes each save differ from the
  last.

- **A form whose RichTextBox RTF is damaged opens** (#1222). A number too large for the RTF to hold, a parameter that is only a sign, or a backslash ending the text made the whole form fail to load with a .NET error. The form now opens, and the RichTextBox's RTF is named as RTF HexIDE doesn't model yet, so the form isn't saved over, as with any other such RTF.

- **Showing or hiding a running form's menu bar** now takes effect at the next event delivery or
  `DoEvents`, preserving `Height` and changing `ScaleHeight` by the measured 300 twips. One `Resize`
  observes the new client area; unloading the last visible top-level menu uses the same path (#1140).
  MDI-child and wrapped menu bars, and reversing a pending bar change before delivery, remain unimplemented.

- **Running forms and PictureBoxes can set their coordinate system** (part of #990). ScaleMode and the four Scale properties, the bare or qualified `Scale` statement, and ScaleX/ScaleY now follow measured VB6 behaviour. Child positions use the container’s scale, with positive size magnitudes in flipped user scales, and forms and PictureBoxes report mouse coordinates in their own scale; a form resize preserves a user unit’s size. Centimetres and millimetres use the approved measured factor, with the documented last-place inches-to-centimetres conversion difference. Drawing and CurrentX/CurrentY remain #988’s.

- **Runtime Label AutoSize fits its caption** (part of #922). Changing Caption or Font, or enabling AutoSize,
  recomputes its size and keeps the edge named by Alignment. WordWrap keeps its width unless a word is wider.
  Windows measures through GDI in the loaded VB font, including its family, size and weight;
  other platforms approximate in the drawn font. Centered, word-wrapped labels retain their width when text
  fits, avoiding VB6's repeated odd-width growth. Saved dimensions and explicit Width/Height assignments hold
  until a trigger; designer AutoSize remains pending.

- **Form control types load regardless of case** (#824). A `vb.label`, `VB.LABEL` or
  `mscomctllib.progressbar` block creates its known control, and a `vb.form` root loads as a form.
  Saving writes the canonical type spelling, including the in-box control's library name.

- **Startup form names in `.vbp` files ignore case** (#823). A project naming `form1` or `FORM1` now starts `Form1`, and saving writes the form's own spelling, as measured in VB6.

- **Negative control sizes are refused before designer edits** (#589). The Properties window and
  `add_control`, `move_control` and `set_control_property` share a check that prevents negative Width
  or Height reaching a saved form, before any part of the edit changes the designer. Automation refusals explain why VB6 cannot load one and report
  the unchanged state. Zero and small sizes keep their existing behaviour.

- **Decimal conversion overflow reaches VB6 error handlers** (#434). A value outside Decimal's range raises trappable error 6 (Overflow), preserving the assignment target, instead of ending the run with a .NET exception.

- **String comparisons with Decimal and Variant String comparisons with Currency, Boolean or Date now run** (#211), following the 43 measured VB6 rows. Decimal compares as a number held in a Variant; a Variant String against typed Currency, Boolean or Date converts when possible and sorts above the number otherwise.

- **String/number comparisons follow the measured typed and Variant rules** (#211). Numeric text converts in the measured domain, Variant numbers compare as text against typed Strings, and two Variants order numbers below Strings. Unmeasured Decimal and Variant String/Currency, Boolean or Date combinations refuse explicitly.

- **Indexed class properties accept value and object assignments** (#177). `o.Item(i) = value` and
  `Set o.Item(i) = other` pass the indexes before the assigned value to Property Let or Set, including
  through a late-bound Object or a With target.

- **A class's default member compared with a String runs, as vb6.exe compares it** (#174, #211). `w > "5"` stopped
  the program. Now a typed variable compares the member's value as its declared type, numerically for a number, and
  through a Variant or an `As Object` variable, or from a member returning a Variant, it compares as a Variant does:
  `42 > "5"` is False, as text.

### Security

- **An add-in's language-server prefixes are bound to its publisher's signed namespaces** (#4258 part D). When the
  verified `publisher.json` lists `namespaces` (for example `rdcore.`), a contributed server's message prefix must be
  `<namespace>/` and its command prefix `<namespace>.`, or registration is refused naming both. Records without the
  field keep the earlier rule, with one notice per add-in. `hexide/` and `hexide.` stay reserved, and the packer's
  `sign-publisher --namespaces` refuses them.

- **A language server's tool asks before it runs unless it says it only reads** (#4257). HexIDE lists the
  server's tools again on every call and decides from that answer, so the caller can't skip the question, and
  a tool that says it runs code always asks, whatever method the server named for it. Names, descriptions,
  schemas, results and context are limited in size, and format characters are removed. AI Chat's privacy
  notice now says what those tools return, and the context, is sent to the AI service too, and its new
  version is shown once more.

- **AI Chat waits for Send before its first message leaves this machine** (#4230). The first message to an
  endpoint that is not on this machine now shows the privacy notice with Send and Cancel, and nothing is read or
  sent until Send. Cancel leaves the message in the box. A local model server is not asked.

- **AI Chat discloses project-wide tool reads** (#4131). The privacy notice now names other files,
  project file lists and diagnostics sent to the configured service without approval, in every shipped
  language. Developers who saw the previous wording see the revised notice once.

- **A profile can no longer change what tells you whether to trust an add-in** (#4121). That covers the consent
  dialog's verdicts, warnings and its Allow and Block buttons, the trust inspector's revocation and signing lines,
  the unsigned add-ins notice, and Options → Add-Ins' publisher, trust, consent and status lines. A profile's
  override of them, a brand's `defaultProfile` included, is ignored and logged by the profile's name. Your own
  translation of them still applies, and the translation editor's tooltip says so.

- **A profile or translation override can no longer relabel the lines that name HexIDE's signing keys** (#4060).
  That covers About's provenance and fingerprint labels, and the add-in trust inspector's root, trust-anchor and
  first-party rows. As with HexIDE's credits, an override from a profile, a brand's `defaultProfile` included, or
  from the user's translations is ignored. The shipped text shows, and the log names the key and where the override
  came from. The translation editor shows these rows read-only and says why.

- **Code from outside this computer runs only once you say so** (#1121). Before the first run in a session, HexIDE
  asks when any of a project's code came from a file Windows marks as downloaded (its Mark of the Web), a file macOS
  quarantines, or an Office document. The question names each file and says the code runs with your rights; No is the
  default. F5, F8, Run To Cursor, Restart, an add-in's launch, Run with VB6 and a downloaded debug launch file all ask.
  A Yes holds for the session. Opening a project still runs none of its code.

## [0.6.2] — 2026-11-17

A patch release: v0.6.1 with one fix, so a form or user control in an RDCore project can't be damaged by a save.

### Fixed

- **Designer files listed as code modules open read-only** (#4459). Forms and UserControls listed under
  Modules by a contributed project, or under `Module=` in a `.vbp`, retain their original text and refuse
  saves and edits instead of moving their attributes above the designer block. OCX references before
  `Begin` are recognized too; the banner names the file and who listed it as a module. In v0.6.1, an
  unedited save of such a form made it one VB6 can't load.

## [0.6.1] — 2026-11-17

A patch release: v0.6.0 with only the move to .NET 11, so add-ins built for .NET 11 load in a released HexIDE.

### Changed

- **HexIDE runs on .NET 11** (#4012), with SDK 11.0.100 for builds and the .NET 11 runtime
  for framework-dependent downloads. Package versions remain unchanged. Decimal conversions and numeric
  date strings retain VB6's measured behaviour across the runtime upgrade.
- **The smaller downloads now need the .NET 11 Runtime** (#4012). The Windows installer and the
  `-selfcontained` archives include it, as before; `hexide-<platform>.*` needs the
  [.NET 11 Runtime](https://dotnet.microsoft.com/download/dotnet/11.0) installed in place of .NET 10.

## [0.6.0] — 2026-11-16

### Added

- **Help → Open HexIDE Log Folder** opens the build's log folder with the platform's folder opener,
  or shows its full path if opening fails. The bug-report form asks for an optional log and explains
  what attaching it to a public issue can disclose (#3921).

- **Add-in pane, menu and command labels can follow the IDE language** (#3888). Add-ins can supply text
  per language; first-party AI Chat can name keys in its own IDE pack area. Registration copies and checks
  the data, and language changes run no add-in code. Existing string calls keep their literal labels,
  and consent and Options → Add-Ins keep the signed manifest name. AI Chat also owns its key area when
  loaded unsigned in Debug developer mode. Duplicate package ids load only one package, preferring a
  verified package and reporting the other folders in Options → Add-Ins. Each package is re-verified
  immediately before loading; a changed package is refused with a localized error and keeps its id reserved.

- **Code-window pointer replies identify the line they reached** (#3827). `interact` reports the document,
  line, text column and any breakpoint or bookmark for clicks, double-clicks and drag endpoints.
  `line:N` and `line:N,col:M` aim at the rendered position, scrolling it into view first.

- **Breakpoint conditions in automation** (#3810). `set_breakpoints` accepts an optional line-to-expression
  `conditions` map, and `get_breakpoints` reports stored conditions. Omitted conditions preserve kept
  lines' expressions; explicit blanks clear them. Replies name edits;
  a condition for a line outside `lines` refuses the whole request.

- **Floating tool windows survive a restart** (#3775). The layout remembers their tabs, active tool,
  bounds and state, while keeping their home dock slots and exact tab order when returned together.
  Restored windows appear on startup and layout switches without leaving duplicate hosts behind;
  cancelling exit keeps the floating tools intact. Restored tab groups return together at their saved
  dock size, including layouts without a topology tree. Home proportions survive saving an entirely
  floating region, and zero or missing saved sizes fall back to the slot defaults on return.
  Windows saved on a disconnected monitor return to the owner's screen, and placement accounts for the
  window frame at the screen edge.

- **Restart an individual language server** from Tools → Language & Debug Servers, even after it stops
  or fails (#3761). Its open documents are restored without restarting HexIDE; configuration edits
  still wait until the IDE next starts.

- **An add-in project can edit its name and description** (#3698) when its project-file writer carries
  properties. Project Type and startup object stay disabled and unchanged; the next save writes the
  properties through that writer.

- **References for add-in project types whose writer carries them** (#3698). Changes are saved through
  the type's project-file writer. Save Project As is available only when a loaded project can move its
  file; in a mixed save, add-in projects are saved where opened, and one message names only those
  whose project files were written.

- **An add-in's project type can write its own project file** (#3698), so members can be added to and removed from a
  project it opened. The type renders the file, and HexIDE writes it, only where the project was opened from. A save that
  finds the file changed outside HexIDE asks whether to reload it, overwrite it or cancel. No add-in uses this yet.

- **Turning off an add-in, or withdrawing its consent, asks first about unsaved forms it writes** (#3666). Save writes them
  while the add-in still can, Don't Save lets them go, and Cancel keeps the add-in. Once it's gone, its forms are read-only.

- **An add-in's project type can render the forms it reads, so HexIDE saves them** (#3666). A type whose reader can also render
  has its forms, UserControls and PropertyPages written through it, companion first, and one that only reads keeps them read-only.
  No add-in lists a form yet, so nothing a user sees changes.

- **High-contrast focus and selection borders** (#3641): HighContrastLight and HighContrastDark use
  contrasting 2px borders for focused controls and selected list, tree, menu and tab items, including
  Dock tab headers. The shared border styles load only while the active pack requests them; other packs
  retain their existing styles and borders. Inputs and buttons keep their visible outlines and use an
  outside focus adorner that remains visible beyond the control’s clip. Selection border space is
  reserved so moving focus or selection does not shift layout. Switching back removes the border styles
  from existing template parts and popup content and reapplies normal styles, restoring Classic’s
  geometry when focus or selection returns.

- **Include adopter files in a repacked build** (#3625). `HexIDE.Repack --include <folder>` copies relative paths into the installable program directory and reports the file count, refusing replacements, trust or revocation files, and links without leaving output.

- **An add-in's project type can carry UserControls and PropertyPages** (#3623), read and held read-only as its forms are. No add-in lists
  one yet, so nothing a user sees changes.

- **An add-in's project type can carry forms** (#3623). It lists them and supplies what reads them, and they open in the designer and the code window
  read-only, because HexIDE can't yet write what an add-in read. No add-in lists one yet, so nothing a user sees changes.

- **Toolbar declarations describe the four existing bands** (#3621), with stable placement ids,
  shared menu command registrations and guards against the current AXAML. This prepares the data model;
  toolbar rendering and profile customization remain unchanged.

- **A guarded main-menu data model** (#3510) records the existing menu, host commands, dynamic
  providers, settings toggles and disabled entries. Recursive parity tests keep it aligned with AXAML
  while the IDE continues to display the existing menu. A separate renderer builds the replacement,
  including localized captions, shortcuts, providers, settings toggles and visibility bindings, including the brand Help links’ dynamic captions
  and visibility.

- **Completion insert/replace edits and indentation modes** (#3483). Insert/replace edits use the insert
  range, keeping the suffix after the caret. Items can prefix later lines with the caret line’s indentation,
  preserving their relative nesting and exact tabs and spaces. List defaults can select the mode,
  and snippet stops follow the adjusted text. The client declares
  these capabilities and keeps `asIs` as its default.

- **Completion snippets support nested placeholders and variables** (#3483). The client now declares
  snippet support. Nested stops follow indentation adjustment, and the nine LSP snippet variables
  expand from the original selection, caret and document path without re-indenting their values.
  Dotfile bases retain their leading dot, and dollar signs that begin no expression remain literal.
  Nested editing preserves surviving linked stops and independent boundaries for touching fields,
  including empty copies. Unknown names become editable
  placeholders. Numbered field values are cached, and expansions over 1 MiB are refused to
  bound repeated nested defaults. Variable transforms still refuse the entire completion.

- **Brand home and support links in Help** (#3418). Installations supplying `links.home` or
  `links.support` in `brand.json` offer those links under their product's name, with a distinct
  “Home Page” label. The existing repository web entry keeps HexIDE's name when no brand repository is supplied.
  Both brand links are included in the main-menu declaration with their conditional visibility.

- **Brands can translate their tagline and individual credits** (#3417). `brand.json` accepts optional
  translations with per-entry fallback through the selected region, neutral language and English. About
  keeps HexIDE’s own credits first and falls back to each entry’s original text when no translation exists.

- **`brand.json` can name a default profile** (#3414), so a branded installation starts with its own theme, keymap
  and defaults. `--profile`, including `--profile none`, still wins, and a profile never changes the product's identity.

- **The repack tool now handles Linux builds** (#3413). `HexIDE.Repack` renames the executable from a brand's `id` and
  writes a `.desktop` file and icons from the same `brand.json`. A branded build sets its X11 window class to match,
  so a desktop groups its windows with its menu entry.

- **The repack tool now handles macOS builds** (#3413). `HexIDE.Repack` turns `HexIDE.app` into a bundle with a brand's
  name, identifier and icon, from the same `brand.json`. Its programs keep their ad-hoc signatures, and the adopter
  signs and notarizes the result.

- **A tool that makes a published Windows build another product** (#3413). `HexIDE.Repack` takes a stock build and the
  same `brand.json`, and writes a new directory with the executable's name, icon and version details rewritten, and
  the inputs for an installer that goes alongside HexIDE. The output is unsigned, and the adopter signs it. A branded
  build also gives Windows its own taskbar identity.

- **The `.rdproj` the `rdcore` provider writes names its VB6 project's `.vbp` as `SourceProject`** (#3317),
  relative to the workspace root and separated by `/`, as RDCore's own import does. RDCore has said it will take VB6
  from that file when the client names no language. Until then, a VB6 workspace adds
  `"initializationOptions": { "language": "vb6" }` to its RDCore entry, which `docs/language-servers.md` now shows.

- **High-contrast light and dark colour packs** are selectable in Options in every profile (#3300,
  first slice). Both declare the full Classic colour palette and meet 7:1 for the tested palette text
  and background pairs; their names are translated in every shipped language. Default syntax colours
  also meet 7:1 in VB6 editors, Formatting previews and adopted language definitions, while explicit
  editor colour overrides retain priority. 2px focus chrome is #3641, above.

- **OS high contrast follows Windows and macOS preferences in every profile** (#3300), including
  startup. Clearing contrast restores the prior theme. Explicit theme choices in Options persist and
  take precedence; automatic switches never overwrite settings. Linux awaits Avalonia portal support.

- **`inspect_element` says whether a list row is selected** (#2863), in a new `isSelected` field on anything with the
  `selectionItem` provider. `selectionItems` describes a list's selection, so a row's own reply was empty whichever it was.

- **Language servers can format as you type** (#2672). A server declaring Enter's newline trigger owns
  indentation and block completion, without HexIDE adding another closer or correcting keyword case.
  Typing stays immediate, slow requests cancel after 250 ms, stale replies are discarded, and the
  server's edits undo with the keystroke. The caret stays in the body when a reply also inserts a closer,
  and insertions at the same position retain the server's array order. Other declared typing triggers
  use the same request path.

- **Project resource functions** (#2626): `LoadResString` reads UTF-16 string tables, `LoadResData`
  returns resource bytes, and `LoadResPicture` loads the measured bitmap format into a Picture object.
  Icon and cursor groups load as 32×32 Pictures; measured icon groups select their 32-pixel image
  or stretch their sole 16-pixel image. Picture Type, Width and Height expose the measured
  Integer/Long subtypes, also for LoadPicture. The functions accept their VB6 named arguments and
  select resources by the program locale, falling back to a sole other language. Missing resources
  raise error 326; ambiguous unmatched languages and native picture handles remain refused.

- **NPV discounts cash flows with the measured VB6 precision** (#2525). All five measured
  Double-array calls preserve exact Double results and error numbers. Unmeasured conversions
  and domains refuse explicitly. IRR and MIRR now report that they are not implemented;
  their precision models still miss the measured bits.

- **A `brand.json` beside the executable makes an installation another product** (#2042). It sets the name, logo,
  tagline, links and added credits shown in the title bar, dialogs, menus, About and `--help`, and an id that gives
  the product its own settings, logs and recovery files. HexIDE's own credits and notice stay, and a broken file
  stops the IDE from starting rather than letting it run as HexIDE. See `docs/white-label.md`.

- **Remap shortcuts individually or in bulk in Options → Keymap** (#2015). Search commands, press a
  gesture to set it, clear it, or reset to the pack. Conflicts name the other commands before confirmation.
  Import/export personal overrides or reset them all; OK saves atomically and applies, while Cancel
  discards edits. Overrides survive pack and profile changes and are bypassed in recovery mode.
  Command menu paths distinguish ambiguous labels; rows and search have accessible names. Captured keys
  use readable labels, missing bindings have a localized diagnostic, and exported plus signs stay literal.

- **Diagnostics shows severity counts and each report’s source** (#1871). Counts follow the current document filter and include severities hidden from the list. The source supplied by the server appears separately from its configured server name.

- **Add, edit and customize language-server entries in Language & Debug Servers** (#1209). The field
  form validates as you type and previews the command, arguments and pipe placeholders. Saving remembers
  the command and preserves other entries, unknown fields and comments; a concurrent hand edit asks you
  to reopen the form. Bundled entries stay read-only, with Customize writing only changed fields.

  The editor focuses its first field on opening and scrolls only its fields, keeping validation, command
  preview and Save visible in a short tool pane.

  JSON errors name their field, and help distinguishes inherited defaults from clearing a populated
  field to null. New entries use the surrounding indentation and documented field order. The form also
  exposes the TCP connection role.

  Transport, connection roles and trace have dropdowns, retaining and flagging unrecognized values.
  Only the selected transport's fields are shown, preserving hidden settings. New properties in an
  edited entry use their own lines in documentation order; new entries follow neighboring inline
  arrays. JSON field errors count lines and characters from one.

- **Open the project's own file from Project Explorer** (#1118). A saved project's file is its first
  child, including contributed project types and a group's `.vbg`. It opens as read-only text and
  refreshes after Save Project; `open_file` also opens it by filename. Projects without a chosen home
  have no file node. Editing project-file text remains in #3915.

- **Archive entries are discoverable and openable through automation** (#1118, first slice).
  `get_project_info` lists each open archive's container and entry paths, and each project's own file.
  `open_file` opens a listed entry read-only, refuses ambiguous paths with the matching containers,
  and accepts `project` to choose one. A missing name lists what is available,
  with up to 20 archive entries and a count of the rest; a requested caret
  position is shown when a new archive tab opens.

- **ProgressBar.Increment** adds a code-only HexIDE extension in both ProgressBar libraries, converting its argument as Value does and clamping the result to Min and Max. Its member-table origin marks it as outside VB6, and the Object Browser labels it accordingly; it is never saved in a `.frm`. Refs #1116.

- **ImageCombo item Tags retain a TextBox assigned with Set** (#1092). This matches the measured VB6 object identity. This extends the internal object model; carried ImageCombo forms still refuse at F5 pending input and drawing.

- **PictureBox AutoSize at runtime** (#922): assigning a bitmap fits the picture plus its measured border, and clearing it with `LoadPicture()` retains the size. Saved dimensions survive loading and an explicit Width holds until the next picture assignment. Flat bordered and non-bitmap sizing refuse as not implemented; Label AutoSize remains pending.

- **Native Wayland is opt-in on Linux** (#868): `--platform auto` tries Wayland with X11 fallback,
  while `--platform wayland` requires it. `HEXIDE_PLATFORM` also works in made programs. X11 remains
  the default.

- **Language servers can register watched files** (#456). Configuration and source changes are matched
  against string or relative globs and create/change/delete masks, then sent in batches to the registering
  connection. IDE saves and generated workspace artefacts also report their completed writes directly.
  String globs follow workspace folder changes; registrations that would recursively watch a filesystem
  root are refused. Unregistering or disconnecting discards registrations; unsupported dynamic methods remain visibly refused.

- **TCP language-server connections in both directions** (#386): connect to a running server or
  listen for one to dial in, optionally launching it with the actual host and port. Listeners use
  loopback unless another bind address is named explicitly; connection failures name the endpoint.

- **Completion and signature help in carried files** (#266, stage 1). Both editors attach one shared
  component for completion lists, snippets and parameter info. Carried files use their claiming
  servers’ advertised capabilities and triggers, accept completion on Enter without a line break or
  on Tab, select the first snippet stop with either key, and request at the caret. With nothing
  selected, Enter closes the list and starts a new line, while Tab accepts the first item. The code window
  retains its existing VB6 rules and split-pane behaviour.

- **Diagnostics name their project in a group** (#261). Tools > Diagnostics shows a Project column,
  and `get_diagnostics` attributes shared files to the startup project if it lists them, otherwise
  to the first loaded owner. Switching startup recomputes ownership; single-project presentation stays the same.

- **Restart a language server when projects join or leave a group** (#261). The opt-in
  `restartOnProjectChange` entry setting tracks projects with chosen folders and reopens the connection's
  documents after the workspace debounce.
  The documented RDCore entry enables it for builds that ignore workspace-folder notifications.

- **Source-class default members run where a value is wanted** (#174). The interpreter reads a marked
  Function, Property Get or variable at async value boundaries, including Let, operators, conversions,
  ByVal scalar arguments, conditions, Print and array subscripts. Measured Function/Variant error 450
  cases are preserved; unmeasured members and synchronous helper reads remain explicitly refused.
  Comparisons pairing a String with a non-String after reading a class default are refused pending
  #211, preserving the distinction between typed and Variant-held objects.

- **Unmodelled control properties are visible in the Properties window** (#158). Both tabs show them
  after the modelled rows, greyed and read-only, with the file's text or a localized `(binary)` marker.
  Filtering includes these rows; inspecting them leaves the saved form and companion unchanged.

- **Window → Split** shows two resizable code editor panes over the same document, with independent scrolling, carets and selections and a shared undo history. Caret-only navigation clears only the destination pane's selection; dragging the splitter returns focus to the previous pane. Editor commands use the focused pane, and switching to the designer and back retains the split and its sizes. Choose Split again to return to one pane; reopening it after resizing restores evenly sized panes (#70).

- **AI Chat uses Anthropic's native Messages API** for `api.anthropic.com`, with streamed replies and
  tool calls, signed thinking replay within each tool round, and optional thinking, effort and workspace
  settings (#56). System context stays fixed during a tool round; compaction runs between developer
  messages. Refusals, truncated replies and API error messages are visible. The default native output
  cap is 64000 tokens. Other endpoints,
  including OpenAI, Ollama and LM Studio, keep the OpenAI-compatible client.

- **Editor formatting options** (#47). Editor → Formatting offers per-token foreground and background overrides, reset for one token or the current theme, an editor font and size, and a syntax preview. Choices stay with each theme without changing its pack. OK applies them to open code windows and saves them; Cancel discards them.

### Changed

- **Read-only edit refusals describe the text, rather than typing** (#3923). The status-bar sentence now
  reads “This text is read-only: only the IDE changes it.” for typing, Cut, Delete Line, Indent and
  Outdent, with translations in every shipped language pack.

- **Avalonia is temporarily pinned back to 12.1.4** while macOS Integration hangs and template-binding exceptions are investigated (#3869). The first opening of a context menu may again cut off its shortcut column and submenu arrows until #3869 is resolved.

- **`set_file_content` names the read-only text it kept** (#3731) when the supplied code leaves it out,
  and advises editing what `get_file_content` returns, which includes it. The note is now also given for
  a UserControl (`.ctl`) or a PropertyPage (`.pag`), whose header the IDE was already keeping without a
  word.

- **Automation replies name VB6 read-only text consistently** (#3716). `open_file`, `press_key` and
  `type_text` name a file's header in the words an add-in's refused edit uses: "the document's header
  (its designer block, class header or leading Attribute lines)". They join several members as "A, B and C";
  a partial selection that reaches the header names only the header.

- **An add-in project settings refusal names only the refused settings** (#3698): properties, references
  or components, rather than claiming all three are read-only.

- **The toolbox, the Components dialog and `add_control` take the in-box control libraries from the control registry** (#3601). Nothing a user
  sees changes.

- **The toolbox takes its controls and their icons from the control registry** (#3601), and no longer lists them itself. Nothing a user sees
  changes.

- **The IDE asks what a project's type offers, not which add-in opened it** (#3598), for saving its project file, Make, F5, adding and
  removing members, Project Properties, References and Components. A `.vbp` still offers all of them and an add-in's type none, so nothing a
  user sees changes.

- **The IDE reads a project's files through `IProjectFileFormat` too** (#3564), and no longer names the readers itself. Nothing
  a user sees changes.

- **Every part of the IDE is now given its project file format** (#3564), through a single binding, and none falls back to
  the built-in one by itself. Nothing a user sees changes.

- **The IDE renders a project's files through one interface** (#3564), `IProjectFileFormat`, and no longer names the
  writers itself. Nothing a user sees changes. It's the first step in letting a project's file formats come from elsewhere.

- **IDE prompts have their own managed dialogs** (#3513). Message and input boxes no longer share
  controls with running programs; their appearance, language resources and automation names are unchanged.

- **The form designer asks for a control's picture through one call and shows the pixels it gets back** (#3505). Nothing
  a user sees changes. It's the second step in letting the designer's controls come from elsewhere.

- **The form designer reaches a control class through one interface** (#3482), `IDesignerComponentClass`, and not
  through the concrete class that also runs it. Nothing a user sees changes. It's the first step in letting the
  designer's controls come from elsewhere.

- **A test run fails if a test leaves a language-server document session open, and names that test** (#3476). The
  tests that left one open now close it. Nothing a user sees changes.

- **The translation editor shows HexIDE's own credits read-only** (#3416), with the reason, instead of accepting an edit
  that would have had no effect.

- **Messages written in code name the installation's product** (#3415), as the IDE's translated strings already do.

- **The `rdcore` provider stamps a `.rdproj` with format `1.0`** (#3269), the format RDCore reads and writes. RDCore opens
  a file of any version from `6c1ed90d` on. For an older build, set `settings.version` to `0.1.0`.

- **The DAP parity runner can choose RDCore's engine and records which it used.** RDCore's default engine is compiled
  from `950a394d` on. `--execution-engine Compiled` or `Interpreter` picks one, and the results header names it.

- **Developer mode starts the main window title with a localized warning** (#2452). The warning names unsigned add-ins when they can load and updates as soon as that setting changes; recovery notices remain at the end of the title.

- **Language-server customisations inherit unwritten fields** (#1209). An incomplete entry with a
  bundled server's id can adjust its trace, priority or arguments without copying its resolved executable
  path. Complete entries still replace the default wholesale, inheriting nothing. Explicit `null` clears
  an inherited field; objects and arrays replace the whole field. The Test connection action remains pending.

- **Avalonia moves to 12.1.4** (#868), including the matching headless test host and Browser packages,
  with DataGrid 12.1.2. This brings upstream fixes for headless session hangs and Windows popup stacking.
  The display backend remains unchanged.

### Removed

- **Four dead Help strings** (#3387). `Str.Menu.Help.Contents`, `.Index`, `.Search` and `.TechnicalSupport`, left
  in every language pack when those menu items were removed.

### Fixed

- **Reload keeps a project in its place in its group** (#4009). When a save found a project's `.vbp` changed outside HexIDE and Reload from Disk was chosen, the project came back at the end of the list, the startup project could move, and a group of two lost its name and file, so the next save asked where to save a new "Group1". The project now goes back where it was, startup stays where it was, and the group keeps its name, file and the lines it kept unread.

- **`set_window_state` lays out at the client size the platform allows** (#4000). An oversized
  request is clamped to the screen's working area, including the frame, before layout sees it, keeping
  bottom-docked panes inside the visible client area. The reply explains the requested and allowed
  sizes and advises staying within the working area. Fractional device-pixel rounding on a fitting
  request produces no warning.

- Add-in Options pages now translate publisher and consent lines, trust warnings, status and activation text, and refresh their load messages when the IDE language changes. Signed manifest metadata stays unchanged (#3963).

- **A compile error found while a project starts carries its location** (#3960). Syntax errors and classic-dialect refusals now give `get_last_runtime_error` the module and whole-file line shown in the code window, including form and class headers. Error text and the dialog’s buttons are unchanged.

- **Carried file tabs report their project and document names** (#3951). `get_document_tabs` now gives the same identity as `open_file`, distinguishing files of one name carried by different projects.

- **Windows named dates use the locale's era text** (#3946). Gregorian date patterns with an era
  now write Windows' text instead of .NET's `CE`. This deliberately improves on VB6, which leaves
  the `gg` token unexpanded.

- **Module-qualified chained writes through objects now reach the object** (#3941), whether the root
  is a module variable or a Property Get result. An unqualified write through another module's visible
  UDT-returning property calls Get once and discards the written copy, as VB6 does.

- **Switching between running forms raises focus and activation events in VB6's order** (#3932):
  the old control's LostFocus, the old form's Deactivate, the new form's Activate, then the new
  control's GotFocus, for Show, SetFocus, Hide of the active form and window activation.

- **`activate_document_tab` finds carried files by name** (#3930), using `open_file`'s precedence and ambiguity refusal. A caption with the trailing unsaved `*` also reaches its tab, with a note explaining that the title leaves the marker out.

- **Archive entry tabs identify their source in automation** (#3929). `get_document_tabs` reports
  their container path, entry path and read-only `archive` type. Tab activation and closing accept
  the same type.

- **Add-in titles and labels are checked before registration** (#3925). Tool-window titles, menu items
  and command labels, including translations, must be trimmed, nonempty and at most 128 characters,
  with valid UTF-16, without control, line/paragraph separator or format characters except the joiners
  U+200C and U+200D.
  An add-in whose label breaks this rule now fails to initialize, as one naming another add-in's key does.
  Refusals give the specific reason in English, including character positions and translation languages.

- **A Type field declared as a project class, Object or Collection can hold an object** (#3924). Fields start as Nothing, accept nested and module-qualified `Set`, and read through to members. Typed fields use the same object check as variables, and copying a Type shares its objects while keeping separate field slots. A Let into a fresh Object field raises 91 and keeps it Nothing; `As New` keeps its existing path.

- **Screen follows the active form when it hides** (#3920). With another form shown, `Screen.ActiveForm`
  returns to the most recently active shown form and `Screen.ActiveControl` returns its remembered control.
  Hiding the last visible form retains both the active form and its control.

- **`answer_next_file_dialog` says which picker an answer goes to** (#3913). An answer armed behind others
  was described as "the next file dialog". The note now names its place, such as "The 2nd file dialog to
  open from now", and says how many answers are spent before it. Armed under an open native picker, the
  reply now names that picker and says an answer can't reach it, as the other tools that meet one already
  do. A picker HexIDE gave no title is described that way, not as "title '(not specified)'".

- **Refused automation writes no longer consume recovery history** (#3902). `set_control_property`,
  `set_file_content` and `add_control` discard recovery copies when nothing was written, including on
  exceptions. Five refusals no longer evict the copy of a real write. An unsaveable-form property reply
  now says the value is set in the IDE while the file on disk is unchanged.

- **A refused Cut inside an attribute line no longer gives Backspace advice** (#3899). Cut, Delete Line,
  Indent and Outdent give the read-only sentence alone; typing and Backspace keep their
  existing advice, and `press_key` still quotes the code window's status message.

- **Cut copies only the text it removes** when a code-window selection reaches into protected text (#3892).
  The editable parts reach the clipboard in order; a wholly protected Cut leaves it unchanged. Copy still
  includes protected text.

- **AI Chat's pane title and Tools menu item are translated**, including Pseudo's coverage brackets (#3888).

- **Temporary status-bar messages stay readable during language-server progress** (#3886). The latest
  persistent update appears when the message expires; progress that has already ended stays cleared.
  Another temporary message replaces it immediately, and run/debug state changes still appear at once.

- **Delete Line on protected text preserves Undo and Redo** (#3880). The code window refuses with
  the read-only message and leaves the caret and selection alone. Indent, Outdent and
  whole-line Cut also refuse protected text before starting an empty edit.

- **`press_key` reports protected text left by paste, cut, Delete Line and indentation** (#3879). A selection that takes in protected text edits its editable parts and reports what stayed. Indentation names protected lines left unindented, even when the selection starts at the declaration’s first column. Delete Line reports a refusal when a protected line stays unchanged. Partial-selection replies give the caret once, with clean spacing and punctuation.

- **Finish a member attribute after a multi-line paste at a described declaration's end** (#3871).
  The last pasted line stays editable until the caret and selection leave it. Breakpoints and bookmarks
  refuse new marks on an attribute line while it is being typed, as they do once it is read-only.

- **AI Chat follows the IDE language** (#3861). Approval prompts and outcomes, tool status and failure lines, apply feedback, error prefixes, buttons and the input hint are translated in every shipped language. The hint now refers to code without naming a language; replies sent to the model remain English. Missing filenames and failure reasons use complete translated sentences, and filename quotation marks follow each language pack.

- **End keeps its localized notice when debug-adapter startup is still pending** (#3858). Startup
  cancellation waits for disconnect cleanup, so Immediate shows the notice once, followed by any
  standard error, rather than a connection-closed diagnostic.

- **AI Chat names the environment variable before the plaintext settings file** when an API key is
  missing, and translates its privacy notice and file-key tip into every shipped language (#3848).

- **Reopening a tool in another document area transfers keyboard focus** (#3846). Language & Debug
  Servers, Diagnostics and Protocol Inspector focus their content when reactivated from a menu or
  automation, leaving the designer unfocused. Object Browser keeps focusing Search; fresh opens keep
  their existing focus behaviour.

- **Code-window clicks name what covers the text** (#3840). A click or drag starting on a sticky
  procedure header names that header and the line it covers, rather than implying that the text
  underneath received the press. Other covering controls are identified the same way.

- **Menu scroll arrows and numeric spinner arrows have localized accessible names** (#3832, #3671). Dialog notes list answer buttons without including the arrows or other template buttons.

- **A failed breakpoint condition explains why execution paused** (#3830). The status bar and run,
  step and debug-state replies name the condition, line and evaluation error. Debugger condition errors
  no longer appear as the program's `Debug.Print` output.

- **Tool-window automation paths survive a language or project-name change** (#3825). Tool panes and
  tabs use stable layout keys, while screen readers retain translated names. Floating tools accept their
  keys as window selectors; failed paths distinguish translated names from a tool that has floated.

- **A module's missing name line appears in the IDE after saving** (#3823). The code window and the IDE's copy follow the saved file without reopening, with breakpoints and bookmarks moved to the same code. Undo still takes back your own edits but not the name line, and an edit undone across that save can't then be redone. `get_file_content` now explains that `hasUnsavedChanges` reports unsaved edits; a save can also normalise a freshly loaded file.

- **The runaway error-unwind test runs apart from other test classes and allows five minutes to reach
  its handler** (#3821), mitigating full-suite timeouts on loaded machines while retaining its handler
  assertions and hang bound.

- **A member Attribute line stays editable while it is being typed** (#3819). Typing no longer locks at
  `Attribute Bar.`: the line can be finished or deleted until the caret and selection leave it, or the
  document is saved or reloaded. Existing file attributes remain read-only.

- **Keyboard automation lets the code window refuse its own keys** (#3818). `type_text` in keyboard
  mode and `press_key` now deliver protected edits and report the unchanged text, caret and status-bar
  reason only when that key set it (otherwise saying it gave no message), so the window's refusal can be
  observed. Document-mode typing keeps its pre-check. Regression coverage uses existing protected
  lines alongside member Attribute lines that stay editable while being typed (#3819).

- **Visual-tree searches no longer call another document area's shown tab hidden** (#3814). The match note lists only tabs not selected in any area, and its zero-match explanation includes `label` among the searched fields (#3817).

- **Tool documents open once in the document area in use** (#3813). Opening the Object Browser,
  protocol inspector, Language & Debug Servers or translation editor again activates its existing tab
  wherever it was moved, keeping its close button attached to the right area. Ambiguous tool-tab close
  requests explain how to address the intended close button through the visual tree.

- **Dock parts have localized screen-reader names in floating tool windows** (#3806). The dock host,
  root dock, pinned dock host, pinned tool tabs, command bars and document selector now use the active
  language in both the main window and floating windows, instead of announcing `IRootDock` or English
  fallbacks.
  Automation paths stay the same in every language: the main window retains `Pane[DockControl]`,
  `Pane[Root dock]` and `Pane[Pinned dock host]`. Only floating-window segments change from
  `Pane[IRootDock]` to `Pane[Dock host]`, `Pane[Root dock]` and `Pane[Pinned dock host]`.

- **Tests use a temporary IDE profile** (#3805). IDE and runtime test processes redirect settings,
  layout, recent projects and language-server configuration before first use, so a suite cannot
  overwrite a contributor's saved profile or depend on what it held. Temporary profiles are removed
  at process exit where possible.

- **Floating tool windows stay part of the IDE for automation** (#3803). Automatic window selection
  skips them, while their titles still reach them. Forced shutdown leaves them floating rather than
  docking them back, and a failed IDE path names the floating windows to dump for fresh paths.

- **Document drag previews show their full status beside the tab title** in every shipped language (#3802), including Finnish's “Ei mitään”. The preview widens to fit the title and the status allowance already used by tool previews.

- **Typing an `Attribute` line no longer locks standard or class module code** (#3798). A line typed below the file header stays editable, so it can be finished or deleted. Forms and member attributes keep their read-only guards, and refused typing explains why in the status bar.

- **Breakpoints and bookmarks follow their statement when a module header moves on load** (#3796).
  Historical sidecar marks now follow the reader's line permutation in `.bas` and `.cls` files whose
  name line was below code. Marks on lines collected into the read-only header are dropped.

- **New documents open in the document area last used** (#3795), including after focus moves to a tool
  pane. Already open documents stay in their area. `open_file` and `view_designer` report the resulting
  zero-based `area`.

- **Dock's drag preview has room for its status** (#3790). The preview reserves width before Dock
  fixes its window size, so Dock, Float and None fit in every shipped language.

- **Document and tool tab strips announce localized names to screen readers** (#3787), including new horizontal and vertical document areas that previously announced `IDocumentDock`.

- **Document tab tools include split areas** (#3784). Listing tabs reports each tab's zero-based `area` in layout order; activating and closing tabs, the active-tab note, and project document reopening include tabs moved into a split.

- **`Call` with empty parentheses runs and is no longer marked as a syntax error by the editor**
  (#3779). This includes `Call Helper()`, `Call Real.F()` and `Call k.M()`.

- **An undeclared name before a dot raises a trappable "Object required"** (#3778). Without
  `Option Explicit`, member calls, property reads, chains and bang reads now let `On Error Resume Next`
  continue, leaving the name Empty, instead of stopping with "Variable not defined".

- **Docking menus follow the IDE language** (#3776). Tool-pane, document-tab, pinned-tool and tool-tab
  menus, and drag-preview labels, use translated strings at startup and after a language switch.
  Access keys are distinct within each menu and submenu in every pack that uses them.

- **Loaded modules and classes use their file's name** (#3774). A `.bas` or `.cls` with an
  `Attribute VB_Name` that differs from its `.vbp` line now loads under that name, so qualified calls
  and class instantiation work. Save Project writes that name into the `.vbp` instead of renaming
  the file's header. Files without a name attribute keep the project line's name. Empty names also fall back to the project line, and
  attributes whose names merely start with `VB_Name` do not rename the module. Existing sidecar
  breakpoints, bookmarks and conditions follow the loaded name, with entries already under that name
  taking precedence.

- **The empty document area follows the IDE language** (#3771). “No documents open” is translated in every shipped language and updates when the language changes.

- **Float on a tool pane shows its window** (#3770). Floating tools appear in an owned window with
  a title that follows the active tool and language, a usable initial size, and a maximize/restore
  button. Floating tools remain visible in the tool-window inventory. Closing the host returns them
  to their original dock, proportions and tab group; the pane’s own close box hides the tool until
  View reopens it docked. Code and designer documents remain docked.

- **Find References explains when no language server offers it** (#3758). The results pane names
  the document instead of saying “No references” when nothing searched. The command remains enabled;
  an available server that finds nothing still shows “No references”.

- **Renaming a module or class updates its saved name even when its name attribute was below code** (#3757).
  Loading collects the name into the header, so comments and leading blank lines follow it on save.
  Names typed into a headerless module also follow a rename after closing its code window. Text above a
  class's VERSION block is preserved below the header rather than discarded as VB6 does.

- **`inspect_element` reports the expansion state it advertises** (#3742). Tree nodes with children and
  controls owning context menus or flyouts now return `expandCollapseState` as `Collapsed` or `Expanded`,
  so callers can tell whether they are open without inferring it from bounds or children.

- **Project Explorer groups start expanded** (#3741). Adding a second project or opening a `.vbg`
  shows its projects immediately, and changing the IDE language preserves the group's expansion.

- **The Project Explorer's group node has an accessible name** (#3735). Screen readers and automation
  receive its localized display label, which follows group renames.

- **Project Properties preserves a project with no startup object** (#3730). Opening the dialog no longer
  selects Sub Main for `Startup="(None)"`, and OK leaves startup unchanged when no row is selected,
  including when only the description was edited.

- **An add-in's refused edit is wholly English in a non-English IDE** (#3729), including a range edit,
  a line break before a member's Attribute lines, and a write to a file that cannot be saved faithfully.
- **Automation's advice about read-only text is clearer** (#3729). `press_key` and `type_text` no longer
  add "(the designer, a save, a rename)", and their deletion advice is reworded. Refusals from
  `set_breakpoints`, `set_bookmarks`, `run_to_cursor` and `set_next_statement` are also reworded.
- **The four messages people see about read-only text are reworded and translated** (#3729).
  Refused renames, refused breakpoints or bookmarks, and Find and Replace's skipped-match messages
  no longer name VB6's parts.

- **Long tool-window titles keep their close and pin buttons reachable** (#3724). Docked pane titles
  trim with an ellipsis, with the full title available in the tooltip and accessible name.

- **Project commands follow the active module’s project** (#3715). With several projects loaded, a standard or class module’s code window now targets its own project for the Project menu, Add commands and window title, rather than the startup project.

- **Project Explorer follows the loaded name** (#3713). Saving a group under a new name updates its
  root node and pane title. The localized pane title names the loaded group or lone project and follows
  renames, group creation or clearing, and language changes.
  Adding an existing VB6 or add-in project alongside another project also creates the group, so the
  explorer shows a group root and the matching pane title.

- **Project renames immediately update the window title and project menu headers** (#3708). Renaming
  the current group also updates the title and Save Project Group header.

- **Project saves protect outside `.vbp` edits** (#3699). An edited project now offers Reload, Keep My Changes or Cancel before replacing a project file changed by another program. With no local project edit, the outside version is left untouched without a question.

- **A made program draws VB6's system colours** (#3695). The Standalone runner, which runs every made program,
  loaded nothing that defined them, so a form at its default colours drew hot pink, with its label's text pink on
  pink. The runtime now defines them itself, with the IDE's Classic values. Inside the IDE a running program still
  takes the IDE theme's values (#806).

- **Focus rings have room in tight dialog layouts** (#3659). Under the high-contrast packs, a focused
  Keymap button, Add Procedure field or option, Find and Replace option or Project Properties field no
  longer covers its neighbour, and the Properties window's object selector and filter no longer lose their
  rings at the pane's edge. The gaps are 4 DIP and apply in every theme.

- **Typing tools wait for on-type formatting before replying** (#3657). `type_text` in keyboard mode and
  `press_key` wait for the code window's language-server requests and applied edits, up to 2 s, then report
  the caret. A reply that reaches that budget names the outstanding work.

- **AI Chat stops before reading context or sending when a remote endpoint has no API key** (#3649).
  A localized message explains where to set the key. Configured localhost, 127.0.0.1 and ::1 endpoints
  still work without one; a remote URL mentioning localhost does not qualify.

- **Editor colour changes repaint the minimap immediately** (#3631). Applying per-theme syntax
  colours in Options → Editor → Formatting now rebuilds the minimap’s cached image without waiting
  for a text, layout or theme-variant change.

- **Compiler preparation deadline tests read the load request before arming their 300 ms timer**
  (#3627), so a slow runner cannot close the peer connection before the test reads it. Both synthetic
  peers still exercise timeout cleanup with a real deadline. The nearby root-handshake deadline
  tests likewise arm their timer after receiving the request and sending the notification.

- **Missing UserControl extents and unsupported SSTab page metadata have separate save-refusal flags** (#3622).
  A form refused for either cause no longer reports the other; a regression guard checks that every cause
  has a distinct bit.

- **Going to a place in a split code window leaves you in the pane that moved** (#3618). Keyboard focus went to the top pane
  whichever pane had moved, so with the lower pane in use the status bar and the next keystrokes were in the wrong one, and
  `open_file` reported the top pane's caret as a failed move. Focus now returns to the pane last used.

- **Undo and redo in a split code window move only the invoking pane to the edit** (#3597).
  The other pane's caret stays in place apart from the text shifting under it.

- **Typing comments and strings preserves their words** (#3577). The VB code editor prevents completion
  in free text even when a language server offers it; the bundled server also returns no completions
  there. A bare `Rem` prefix and a member named `Rem` keep completion available while typing.
  Space continues to accept selected completions in ordinary code.

- **`get_window_state` and `set_window_state` say that native Wayland has no window positions** (#3576). The reply gave 0,0 as if
  measured, and a move waited out its second and blamed the window manager. `x` and `y` are now refused at once with the reason.

- **`interact`, `hover`, `take_snapshot` and `boundingRect` agree on where things are under `--platform wayland`** (#3575). A click
  pressed the title bar's depth above its target and reported that it had landed; a capture had a blank band at the top and lost
  the status bar. An open popup is left out of a capture there, with the reason, because the compositor doesn't say where it went (#3603).

- **Reopened archive source tabs retain their build type** (#3560). Opening a `.twin` tab from the recently closed list keeps the same inactive conditional branches greyed, including after an archive reload.

- **High-contrast packs now reach editor and panel chrome** (#3555). Line numbers, filter placeholders, selected Properties tab text and scrollbar thumbs use contrasting colours, and dark Dock panels and tab strips follow the black palette. Theme packs can override the underlying SimpleTheme and Dock brushes and placeholder opacity. Active document tabs and selected Properties tabs have a heavy border, making selection visible without relying on hue.

- **A language server's time to answer `initialize` starts when the request reaches it** (#3553). On a busy machine the
  timer could end while the request was still being sent, and a server that was never given the chance was treated as
  one that couldn't be reached, so it wasn't restarted.

- **Form inspection shows stacking changes** (#3538). `get_form_controls` lists each container's controls
  bottom first with a zero-based `zOrder`, both with the designer open and closed. Its description
  explains that positions are comparable only within the same `container`.

- **The server shell smoke test lets the `exit` notification end the loop** (#3529). It waits for
  `Run()` to finish before disposing the client, removing a redundant `Exit()` call that could race
  the notification and throw during teardown.

- **The run and debug tools say when no run engine runs the project** (#3514), and what can: a launch an add-in offers,
  named as `invoke_menu_item` reaches it, or a debug adapter. `run_project` used to say such a project was already
  running, and the step tools and `run_to_cursor` told the caller to load a project that was loaded.

- **File > New Project shows its shortcut**, which it lost because the first menu item set its command before the shortcut handler existed (#3510).

- **A Timer loaded from a `.frm` shows on the designer** (#3508). The file holds only its position, so it came in with no
  size, and there was nothing to see or click.

- **Integration-test leak guards report once per check** (#3502). Language-server and window leaks are
  checked by ordinary tests in a final collection, so a leak no longer fails every test through assembly
  fixture disposal. The window check runs on the headless dispatcher.

- **Transient release-download failures retry before failing the test job** (#3489). Foreign language
  servers, debug adapters and their specification models make up to three attempts on HTTP 5xx,
  timeouts or dropped connections. Checksum mismatches and other HTTP errors still refuse immediately.

- **The interpreter refuses constructs outside VB6, VBA and VBScript before running** (#3434). The closed syntax list includes compound assignments, expression Return, Continue loops, shifts, short-circuit operators, generic syntax, declaration initializers and attribute lines. A plain compile error identifies the construct and line without naming another product or presenting it as planned work.

- **Missing C# localisation keys now fail the coverage check** (#3433). Literal `Str.*` arguments to
  `GetString` are checked against the canonical English pack alongside AXAML references; computed and
  interpolated keys remain outside the source guard.

- **Code-window shortcuts follow the active keymap** (#3432). Find References, Go To Definition,
  Go To Declaration and Format Document no longer retain hard-coded keys after a pack clears or moves
  them, and their former keys can invoke another command.

- **Timer TabIndex and ToolTipText reads through Object raise trappable error 438** (#3431).
  Direct reads retain the missing-member compile error.

- **Edit Watch regains its Ctrl+W shortcut** in the Default and VB6 keymaps (#3430).

- **Add-ins can withdraw controls and project templates** (#3425). `RegisterComponent` and
  `RegisterProjectTemplate` now return disposable handles; repeated disposal and initialization rollback
  are safe. Compiled add-ins using these methods must be rebuilt against the updated HexIDE.Core SDK
  because their binary signatures changed. Existing source calls may ignore the returned handles.

- **A click or drag in another window ends a staying hover** (#3424), as a hover there already did. The reply says which
  window the pointer left.

- **The form designer's context menu follows the IDE's theme** (#3400). Under a dark theme pack it was bright white,
  because it opens from inside the scope that keeps the form's canvas Light. The canvas stays Light.

- **Ctrl+T opens Components in the Default keymap** (#3397). Project → Components now shows its
  shortcut; macOS uses the platform command key.

- **Add-In Manager opens an overview instead of a blank page** (#3396). Options → Add-Ins explains add-ins, lists installed ones, and shows how and where to install a signed package. The empty-state tree entry opens the same overview.

- **File > Print, Print Setup and Tools > Procedure Attributes are disabled until implemented** (#3395; printing is #45, Procedure Attributes #62).
  They no longer open a placeholder dialog. The remaining not-implemented notice uses translated text and
  the standard HexIDE title instead of “NYI”.

- **Cancelling File > New Project preserves the open workspace and unsaved changes** (#3394).
  The template dialog now comes before the save prompt and unloading the current projects.

- **Window shortcuts put keyboard focus in the window they show** (#3393). View Code and Immediate focus
  their text area, Properties its property list, Project Explorer its tree and Object Browser its search
  input, including when the window is already open.

- **Project Properties keyboard navigation reaches every enabled General control** (#3391). Tab and Shift+Tab wrap
  through the page again instead of looping between Project Description, OK and Cancel.

- **The Properties window's name column fits every built-in property name** (#3389). It was a fixed 80 units, which
  cut off `StartUpPosition` and ran `ShowInTaskbar` into its value. It is now 110, wide enough for the longest,
  `CausesValidation`.

- **The Color Palette tool window now names itself in its pane header** (#3388), with a localized title that updates when the IDE language changes.

- **Help's web link opens HexIDE's own repository** (#3387). The item read "Avalonia on the Web" and opened the
  UI toolkit's site, a leftover from the project HexIDE grew from. It now reads "HexIDE on the Web" in every
  language and opens the repository from the one constant `OpenGithubRepo` already used.

- **References Priority buttons have localized accessible names** (#3386), so screen readers and automation identify which button moves the selected reference up or down.

- **Longer translations are no longer cut off in eight dialogs** (#3385). Captions and buttons of a fixed width in
  Options (Grid), Project Properties, Components, References, Find and Replace, the Menu Editor, Add Procedure and Save
  Changes now follow their text, and the English layout keeps its widths.

- **Dialog titles and first-run chrome follow the IDE's language** (#3384). Components, Project Properties, References
  and its file picker, Menu Editor, Add Procedure, the "not yet implemented" message, About's tagline, Options' "System
  default" and the Protocol Inspector's "(all)" stayed in English in every language. All are now translated in every
  shipped pack, as are New Project's template names.
- **Project Type reads "Standard EXE"** (#3384), not the raw enum name `EXE`. The value a project file stores is unchanged.

- **References opens at a bounded height** (#3383). Available type libraries scroll inside the dialog
  instead of making it grow to the full length of the machine's registered libraries.

- **Esc cancels every dialog with a Cancel button** (#3382). Add Procedure, Add Watch, Components, Export Preview,
  Font, New Project, Project Properties, References, Save Changes, the Menu Editor and InputBox each left Esc with the
  focused control and stayed open, where VB6's own dialogs take it as Cancel.

- **`open_file` reports the caret even without `line`** (#3279). Opening or activating a code window now
  reads back its line, column and offset without moving it, with the nearest editable place when it is in
  the header or an Attribute line.

- **A ListBox's `TopIndex` assignment raises `Scroll` when its top row changes** (#3275).
  The handler reads the new row, the last item clamps to the last page, and an index outside
  the list raises error 380. Assignments use standard Integer store coercion, accepting Long
  and numeric Variant values and raising error 6 on Integer overflow. Native-message event delivery remains pending (#3986).

- **A running ListBox raises `Scroll` for its scroll bar and its keys** (#3275). Each change of
  the top row raises it once, with the new `TopIndex` already set: a click on an arrow, which now
  moves one row, a click on the track, each step of a thumb drag, and Down, Page Down, Home and End,
  after their `Click`. Page Down moves the keyboard focus with the selection. The wheel and a
  `ListIndex` assignment still raise none, as in VB6.

- **Already-open project warnings follow the IDE language** (#3199), for both VB6 projects and projects opened by an add-in. The message keeps the project file name in all 39 shipped languages.

- **A program's MsgBox honours its layout flags** (#3014). `vbMsgBoxRight` right-aligns the
  prompt, and `vbMsgBoxRtlReading` mirrors the icon and button order. The title bar doesn't mirror
  yet (#3973).

- **Interpreter breakpoint conditions now control whether execution stops** (#3005). Conditions use the
  executing frame's scope; false results continue, while evaluation errors stop and explain why in Immediate.
  Interpreter runs no longer show the notice that conditions are ignored.

- **`inspect_element` on a control in a popup says where its DataContext comes from** (#2892), as it does for a control in
  the window. A completion list used to reply with all 100 members of the view model it inherited.

- **ListView draws its sunken edge** (#2884). Appearance 1 now paints the two-pixel 3D edge outside the BorderStyle line, including when no border line is saved, so a control with the form’s background colour remains visible.

- **`set_control_property` can clear a picture** (#2872). `(None)`, the text a picture row with no picture shows, now
  clears `Picture`, `Icon`, `MouseIcon` or `DragIcon`, as one undoable edit when the designer is open. Before this,
  nothing in automation could remove a picture once it was on a control.

- **An uncovered native file picker is reported to automation callers** (#2870). Menu and control actions refuse while it is open, so another save cannot spend newly armed answers underneath it. File-dialog arming guidance counts every member of a scratch project as well as its project file.

- **Automation recognises controls scrolled out of view** (#2867). `inspect_element` and
  `dump_visual_tree` now include enclosing scroll viewports and the window client area when reporting
  `isOffscreen`, while partially visible controls remain onscreen.

- **SSTab pages are reachable without reading a picture** (#2694). `get_form_controls` reports each
  child's zero-based `tab` and the SSTab's selected `Tab`; `set_control_property` switches that page,
  redrawing an open designer, and refuses indexes outside the tab range. `zOrder` compares children
  across the whole SSTab. Page switches refuse a page naming a control HexIDE doesn't model
  before changing anything, and inspected `Tab`/`Tabs` properties appear alphabetically.

- **A launched pipe server's immediate exit cannot beat its exit handler** (#2685). Late subscribers
  receive unexpected closure already recorded for that connection attempt; the first notice subscriber
  also receives startup notices, after which no notice history is retained. Callbacks run in order
  outside the process lock, so closure can dispose the transport without blocking its readers. The
  process-notice ordering test waits for closure before starting teardown, and its timeout lists
  which signals arrived.

- **A resting real mouse no longer takes a staying hover back** (#2666). Repeated platform moves at its recorded
  screen position are ignored during `hover` with `stay`, including during the tooltip dwell and on popups;
  genuine movement still takes over.

- **RichTextBox Text assignments keep their event order on the first assignment too** (#2547).
  SelChange finishes before Change even when the debugger gives up the UI thread inside the handler.

- **Windows that react to a language server post to the UI dispatcher they were built on** (#2530). The Language
  Servers, Diagnostics and Object Browser windows, the code editors' language-server state, code lenses and a
  server's own requests are all called on a client's background threads. Each used to ask `Dispatcher.UIThread`
  there, at that moment. In a headless test run the UI dispatcher is cleared as each test is set up, so one of
  these arriving late could make its thread the UI thread and hang the Integration run. The IDE itself behaves
  as before.

- **Saving a project to a directory asks before replacing existing files** (#2504). The question names
  the source, binary companion and project files already there. No or cancellation leaves every output
  and the project's paths untouched.

- **MCP member writes preserve the files they replace** (#2504). `set_file_content`, `set_control_property`
  and `add_control` refuse destinations outside the owning project's folder, parent traversal and linked
  paths before editing, including armed first-save destinations and binary companions. Existing bytes are
  preserved in unique recovery files, with their paths and restore instructions in the reply.

- **Add-in packing preserves unrelated output folders and failed builds** (#2504). `pack` refuses a folder
  unless it is empty or its signed inventory and supplied signing chain identify unchanged package output.
  Replacements are built in a unique staging directory before the previous package is moved aside and replaced.
  Linked ancestors are allowed; links at or inside the output are refused with an explanation and recovery advice.

- **Carried-file saves and profile edits preserve previous disk contents** (#2504). Settings,
  layouts, recent projects, translation and keymap overrides, keymap exports, open-document sessions,
  project sidecars, add-in consent/state and chat history keep unique recovery siblings before
  replacement or removal. Close the IDE and copy a recovery file back to its original name to
  restore it; recovery files are never automatically pruned.

- **The bundled server warms its parser in the background** (#2502). A synthetic module exercises
  LL error recovery without delaying the stdio read loop or initialization. Warm-up failures are logged
  without stopping the server; the existing document analysis budget still applies.

- **Failed designer previews cannot be selected for property editing** (#2405, second slice). The Properties object selector and multi-selection exclude failed controls; a selected control that fails returns Properties to the form.

- **TextBox Ctrl+Backspace reports KeyAscii 127** (#2325), so KeyPress handlers on the
  control or its form can suppress or replace it using the measured VB6 code.

- **Inactive watches show type `Empty`** (#2290). The interpreter's Watches window now fills the
  Type column at design time and after End, matching the measured VB6 display. Resolving undefined
  names outside break mode remains incomplete.

- **`Dim n As Node`, `Dim li As ListImage` and the other common-controls classes work without their library's name**
  (#2265). They stopped with "User-defined type not defined" unless written as `MSComctlLib.Node`. A bare name binds
  to the first library in the project's `Reference=`/`Object=` order that declares it, as VB6 binds it. A Set of
  another class raises 13 and keeps the earlier object, and `TypeOf` follows the same binding.

- **Bare ProgressBar types follow project library order** (#2265): `Reference=` and `Object=` lines now
  form one ordered list, so an earlier component beats a later reference. Form-header order does not
  override project order; `TypeOf` and Set use the same binding, with error 13 for the other library.

- **Program dates use Windows' locale data on Windows** (#2041). Long and short date
  formats, month and day names, and `CStr` dates now follow Windows for locales whose
  default calendar is Gregorian. User customisations apply only when the culture carries
  user overrides and matches the Windows user's locale; calendar detection is cached.
  Linux and macOS retain ICU data pending #3928.

- **An initialize handshake that fails early logs a giving-up warning** (#1937), including the
  reason, and tears down the connection. Error replies and closed streams now follow the same
  cleanup and reconnect policy as an unanswered handshake; caller cancellation and client shutdown are logged at Debug.

- **Missing symbol fonts draw Unicode equivalents** (#1133). Charset 2 captions in Wingdings, Wingdings 2,
  Wingdings 3, Webdings and Marlett use the machine's fonts in the designer and at run time. Unmapped or
  unavailable glyphs keep their letters; captions still read back unchanged, and access-key markers follow
  symbols that occupy two UTF-16 units.

- **Unsupported TabStrip layouts show a view-only designer placeholder** with the control name and refusal reason instead of an empty box (#1089). The saved control block remains unchanged.

- **AI Chat reads files without navigating to them** (#887). Reading a background or closed document keeps
  the active tab and caret in place. Add-ins can use `IEditorAccess.TryGetDocument` for the same whole-file
  read, with a reason when refused; older hosts keep compiling and refuse the new member without navigating.

- **A new Standard EXE’s `Form1` shows its header immediately** (#885), holding the header its first save
  writes, as Add Form does. Template members use their project’s file format before any
  editor opens. Breakpoints and bookmarks set before that save reopen on the same statements.

- **A stdio language server that receives initialize and stays silent gets one restart** (#808).
  The protocol inspector records both processes and the status bar names the restarted server.
  A second silent handshake fails with a message saying it was tried twice; other startup failures
  keep their existing behavior.

- **Debug → Set Next Statement refuses documents outside the running project** (#734). A group's other
  project can no longer move the execution point through a same-named module. The menu shows its localized
  refusal without changing the paused statement.

- **Links in the code window stay legible in dark themes** (#717). Web and mail addresses use a theme colour with at least 4.5:1 contrast in Classic, Dark and Abyss, and repaint when the theme changes.

- **Choosing an event skips member attributes naming its handler** (#702). Both the Procedure box and
  designer double-click now find the handler in writable code or create its stub. Double-clicking an
  existing handler with attributes puts the caret in its body, leaving the attribute run folded.

- **Add-in writes to an open unsaveable form are refused** (#701, first slice). SetContent and ApplyEdits,
  including their Try variants, now return the code window's whole-file explanation without changing its
  buffer or undo history. Automation's set_file_content shares this protection when a code window is open.

- **The remaining code writers respect an unsaveable form's read-only state** (#701). Replace,
  formatting (including on save), Insert File, undo and redo refuse with the code window's explanation,
  leaving text and undo history intact. Automation also refuses before editing a form with no code window open.
  Replace All refuses when only that document is in scope; across files, it leaves unsaveable forms out and
  replaces in the rest. Its closing message counts the omitted files and explains why, separately from header
  or Attribute matches skipped. Opened and unopened forms keep their text and undo history, even when the active
  form is read-only.

- **Project groups load and save in VB6’s format** (#579). A project listed only on `StartupProject=` now loads in its place in the group. Older HexIDE groups that list it twice load it once, preserving their project order. Saves write `VBGROUP 5.0` and list the startup project only once, avoiding VB6’s already-open prompt.

- **Code-window edits undo as whole actions** (#513). Adding a procedure or event handler takes one
  Undo. Ctrl+Y deletes lines through the remappable keymap; Redo remains on Ctrl+Shift+Z, and the
  editor no longer retains its own fallback redo gesture.

- **Diagnostic underlines and document highlights follow the code when a designer header changes** (#512).
  Their ranges and diagnostic text colouring move with document edits immediately, without waiting for
  another language-server response.

- **Enter on an existing block opener no longer duplicates its closer** (#471). Auto-close looks
  past body statements and comments, counts nested blocks, and recognises closers such as `Next i`
  and `Loop While x`, without borrowing a closer from another procedure.

- **Projects sharing a folder no longer replace each other's language-server workspace files** (#261).
  Entries declaring `workspaceArtifact` or `projectImport` process only the first loaded project per
  folder. Tools > Language Servers names the conflicting projects until their folders separate.

- **Chained member writes reach the correct owner** (#173). Module-qualified UDT field and array-element
  stores update the module's record, and chained `Set` stores the final object reference. Stores through
  UDT-returning properties and functions affect only the returned copy, without calling Property Let.

- **Release builds now include the licence and third-party notices.** `LICENSE` and `THIRD-PARTY-NOTICES.md` go
  out beside the executable in every flavour, and a release that has lost either one fails its check.

## [0.5.0] — 2026-11-09

### Added

- **Language server initialization options** (#3317): `lsp-servers.json` can supply server-specific
  `initializationOptions`, passed unchanged in the handshake and omitted when unset.

- **DAP client protocol coverage is generated and guarded** (#3302). The table in `docs/dap-client.md`
  lists every request, event and reverse request from a commit-pinned, SHA-256-checked DAP schema, with
  support read from the client code. Offline runs skip visibly; CI requires the schema.

- **Foreign debug adapters exercise the real DAP client** (#3302). Pinned, SHA-256-verified debugpy and
  netcoredbg sessions cover launch, a breakpoint, stack and locals, continue and clean disconnect, with
  wire replies and process exits checked. Offline runs skip visibly; CI requires both adapters.

- **Warnings for source that exceeds VB6's line limits** (#3203). The bundled language server warns
  beyond 24 continuations, counting long lines' 1,023-character pieces, and on physical lines over
  1,023 characters. HexIDE keeps running the whole source; the notices explain the VB6 compatibility risk.

- **Windows on Arm gets an advisory test job** (#3139). The desktop matrix now runs on
  `windows-11-arm`, including the made-program test and required foreign-server checks with deliberate
  x64 server emulation. Its result artifacts have a distinct name, and docs-only changes report the
  same advisory check.

- **Release add-in signing chains can be generated without development defaults** (#3136).
  `genkeys-release` accepts publisher and intermediate identities, separates the three private keys
  from the public records, refuses overwrites, and prints public-key fingerprints. The packer README
  documents a self-contained Windows publish and the files and CI secret to replace on root rotation.
  Release generation and publisher issuance share display-name validation that refuses invisible
  Unicode formatting and separators; an end-to-end test covers issuance and both package identities.

- **`--dpi-unaware` runs a Debug build at scale 1 on a scaled Windows display** (#3083). A layout check
  at 100% no longer needs a registry change, and `take_snapshot` of an 860 × 640 window is 860 × 640.
  `get_window_state` says why the scale is 1, and its `frame` is now in the same pixels as the rest of
  the reply in that mode. Avalonia offers Windows no other scale, so the flag gives 1 and nothing else.

- **Call Hierarchy** (#3080) shows every advertising server’s answers in a reusable pane beside
  Immediate. Calls To and Calls From expand lazily; Enter or double-click opens a node or call site.
  The command appears beside Find References and in the code context menu, with a keymap entry and
  no default shortcut. HexIDE preserves opaque server data and computes no call relationships.

- **Expand and Shrink Selection** (#3076): code-window context-menu and keymap commands climb
  the language server's enclosing selection ranges and step back down. Editing or moving the caret
  resets the chain. Both commands require an advertised provider and have no default shortcut.

- **Format Selection** (#3075) asks a language server that advertises range formatting to format the
  selected code, using the editor's Tab Width. Accepted edits form one undo step and protect IDE-only
  lines. The localized command sits beside Format Document and has an unassigned keymap entry.

- **Go to Implementation and Go to Type Definition** (#3074) in the View and code context menus, enabled
  when the document’s language server offers them. A single result opens directly; multiple results fill
  the Find References pane. Both commands can be assigned in a keymap and have no default shortcut.

- **Breakpoint conditions** (#2914): choose Condition… from a breakpoint's gutter menu to set or remove
  an expression, with a dialog prompt explaining when the breakpoint stops. Conditional breakpoints have
  a distinct glyph and expression tooltip, persist with IDE
  breakpoints, and send conditions to capable external adapters. Incapable adapters and interpreter runs
  stop unconditionally, with a localized notice once per session. Launch-file refusals direct users to
  the gutter menu; adapter verification and messages remain visible in tooltips.

- **Set Next Statement for external debug sessions** (#2914): adapters advertising goto targets receive
  the caret source and line, then the first target on the stopped thread. Refused moves retain inspection
  and report the adapter's message in Immediate, without moving the caret or scrolling the editor.
  Refused continue and step commands also keep the caret and scroll position.

- **External debug sessions refresh on adapter invalidation** (#2914). Call Stack, scopes, Locals and
  Watches reload while stopped, retaining the selected frame when available and discarding stale replies.

- **Language servers can apply checked edits during a command the user started** (#2908).
  Unsolicited or late edits are refused with a reason; accepted edits share rename's all-or-nothing
  checks and one undo step per module, preserving the active tab. External document requests ask every
  time, showing the full URI in a localized question, and launch only after Yes; only web and mail links
  are offered, and anything else is refused.

- **Language servers can open a loaded project member at a selection** (#2908). `window/showDocument`
  honors `takeFocus` and answers whether the URI resolved; external and unknown URIs open nothing.

- **Language-server questions use queued IDE message boxes** (#2908). The server's name and actions
  appear in a box owned by the main window. Questions wait out running programs and other modals,
  allow diagnostics through while waiting, and close when the server cancels them. The box shows
  the message type's icon and can be dismissed with Escape.

- **Find References** (#2907): Shift+F12 and the Edit and code context menus gather references, including the declaration, from offering language servers. The bottom results window groups locations by module, emphasizes each name's range and opens a location on Enter or double-click. Accessible row names read the module, line number and line text. Failed servers appear alongside successful results; callers with locations already in hand can fill the same list without another request.

- **Language-server hovers render Markdown** (#2905): paragraphs, emphasis, inline code, lists, links
  and fenced code blocks. VB/VBA fences share the editor's font and colours. HTML stays literal,
  command links stay inert, and links open only when clicked: a browser link in the browser, a file link only
  when it names a document of the project. The renderer supplies the
  advertised Markdown/plain-text formats; plain-text replies remain literal.

- **Recovery sessions identify themselves in the window title** (#2888). Launching with `--profile none`
  shows a persistent localized notice that settings changes will not be saved, including while a project runs.

- **OpenSpec design for local operational diagnostics and an optional OTLP exporter add-in** (#2823),
  for content-free traces and metrics. This records the proposed behavior and phased tasks; no telemetry
  implementation or exporter is shipped by this change.

- **In-app translation correction design for review** (#2819): proposes local editing, explicit submission
  consent, offline queuing and accepted-correction delivery, with receiving endpoint options left for Jen.

- **A translation problem issue form for people already on GitHub** (#2818). Report the language,
  where the text appears, its current wording and a suggested correction; the `Str.*` key is optional.

- **Regional language packs for Canada, Mexico and Brazil** (#2777). Canadian French, Mexican Spanish and Brazilian Portuguese override their regional terminology and inherit the remaining strings from their neutral language packs. Portuguese (Portugal) continues to use the neutral Portuguese pack.

- **Thai UI language pack** (#2776). A complete Thai translation ships in the language picker,
  with left-to-right text, no access-key markers, and Thailand regional fallback.

- **Serbian in Latin script** (`sr-Latn`) is available in Options → Language, with a complete
  translation, left-to-right layout and Latin access keys (#2775).

- **Galician UI language pack** (#2774). Choose Galician in Options → Environment → Language for a complete
  translation, with Latin-script access keys and a Spain region that inherits the neutral pack. The
  remaining English interface text is translated and Galician is registered in the language picker.

- **Catalan UI language pack** (#2773). Choose Catalan in Options → Environment → Language for a complete translation, including menus, dialogs and property descriptions.

- **Basque UI language pack** (#2772). Euskara (`eu`) is selectable in Options → Environment → Language,
  with every canonical string translated, left-to-right text and Latin-script access keys.

- **Estonian UI language pack** (#2769). All IDE strings are translated, with access keys and format placeholders preserved; Estonia resolves through the same pack. Select Estonian in Options → Environment → Language.

- **Latvian UI language pack** (#2768). All interface strings are translated, with access keys preserved; select Latvian and the Latvia region in Options → Environment → Language.

- **Lithuanian UI language** (#2767). A complete translation is selectable in Options → Environment → Language, including the Lithuania region.

- **Slovenian UI language pack** (#2766). Options → Environment → Language offers Slovenian, with all UI strings translated and a Slovenia region that inherits the neutral pack.

- **Slovak UI language pack** (#2765) — a complete translation, selectable in Options → Environment → Language, with Slovakia as a region.

- **Croatian UI translation** (#2764). Select Croatian in Options → Environment → Language for a complete
  translation, including menus, dialogs, tool windows and property descriptions.

- **Bulgarian UI language pack** (#2763). All interface strings are translated, with Bulgarian available
  in Options → Environment → Language and Bulgaria in the Region list.

- **Hungarian UI translation** (#2762). Select Hungarian in Options → Environment → Language; all
  interface strings are translated, with access keys and formatting placeholders preserved.

- **Romanian UI language pack** (#2761). Options → Language offers Romanian, with Romania and Moldova
  regions sharing a complete translation, including property descriptions and access keys.

- **An add-in can contribute a language server** (#2760, part of #457). `IHexIdeHost.RegisterLanguageServer` takes what
  an `lsp-servers.json` entry holds, checks it as it checks one, and lists the server in the Language Servers window
  under the add-in's name; an entry of the user's file with the same id still wins. A registration can carry a gate
  that runs before every launch and fails the start if it throws or outlasts its limit (a minute unless the add-in
  sets one), and a message prefix of its own: the add-in sends
  requests and notifications under it over HexIDE's connection, captured as any others are, and answers the
  server-to-client methods it claims. A server registered after documents are open is opened on the ones it claims,
  and disposing the registration stops it and removes its row.

- **About thanks HexIDE's human contributors, the Claude Code sessions and the Codex lanes** (#2746). A Credits
  section, open when About opens, names Claude by Anthropic and Codex by OpenAI and the work each does, in every
  shipped language. Brands can append their own credits through the About options; HexIDE's thanks always remain
  first and can't be removed.

- **Completion expands numbered snippet placeholders** (#2670): defaults and repeated placeholders
  edit together, Tab visits stops in numeric order, and `$0` sets the final caret position. Snippet
  support remains undeclared until nested placeholders and variables are implemented.

- **Completion snippets offer choices** (#2670): choice placeholders show their values in the
  completion picker, including escaped commas and pipes, and the selected value updates linked
  occurrences. Unterminated choices refuse the completion.

- **Completion lists use server ranking, preselection and filter text** (#2670). Descriptions show
  documentation alongside detail as plain text, and kind glyphs match the Object Browser. Server items
  remain available when none matches the opening word, including snippet replacements.

- **Language servers can read the editor’s Tab Width** (#2669). The client advertises workspace
  configuration support, answers `editor.tabSize`, returns null for unknown settings, and notifies
  running servers when Tab Width changes.

- **Profile catalog foundations** (#2621): immutable versioned declarations, explicitly indexed embedded
  built-in manifests and installed-directory discovery. This component is not yet connected to the IDE;
  manifest declarations are validated with file-and-field diagnostics. Portable path spelling and
  directory-manifest link checks refuse unsafe references. A standalone byte reader protects actual
  Linux and Windows opens against link replacement after preflight. A standalone assembler captures
  referenced JSON, validates pack record shapes and settings fields, and attributes file errors. Name resolution reserves built-in ids while explicit directories remain
  selectable. Atomic bundle loading and pack/default adapters remain pending; the assembler must not yet be connected to consumers.

- **`interact` turns the mouse wheel: `wheel`** (#2576). It sends real wheel input through the window, notch by notch,
  at a point on the target or the centre of what shows of it. Whatever the control does with a wheel then happens, its
  step per notch and its stop at an end included. The reply says what scrolled, and how far.

- **FormatNumber, FormatCurrency and FormatPercent** now format figures with the measured rounding, optional flags and decimal widths, using the VB6 locale for separators and currency symbols (#2515).

- **Language-server output is readable in the IDE** (#2388). Each server's card in Language & Debug
  Servers shows live log messages with their protocol type, import notes and stderr, with its protocol
  inspector one click away. A bounded session history keeps startup output without arming capture.

- **Restart a language server when its workspace artefact changes, opt-in** (#2072). Set
  `workspaceArtifact.restartOnChange` for a server that reads its file only at startup; debounced
  regeneration restarts that server and reopens its documents only when the file changes. Requests
  wait for those documents to reopen, including when a workspace-root restart overlaps it. The
  spring-tide RDCore profile enables it until RDCore can reread its own project file.

- **Named panel layouts in the Window menu** (#2006). Save the current arrangement under a name, switch,
  rename or delete saved layouts, or use Full Editor to give documents the whole frame. Layouts restore
  add-in windows through the same keys as the current layout; unavailable windows are deferred and reported.
  The submenu opens on first use and exposes localized accessible names. Legacy add-in keys restore their
  saved placement and are removed from subsequent layout saves when the add-in loads.

- **Block-end hints name the block being closed** (#1998). The editor displays inlay-hint labels from
  offering language servers after the line without moving caret columns. The bundled VB6 server names
  closed blocks from its syntax tree, joining continued opening expressions with one space.
  Options → Editor → General can hide the hints. The option is
  translated into all 39 shipped languages.

- **Outline window** (#1992): View → Outline shows the active document's language-server symbol tree,
  follows the caret, navigates on click or Enter, filters by symbol kind and refreshes after edits.
  Symbol refreshes flush only unsent edits, keeping diagnostics from triggering a change/request loop.
  Saving without edits sends only the save notification, without resending unchanged text.
  Flat symbol replies work too, including in carried files served by other language servers.
  Outline labels are translated into all 39 shipped language packs.

- **Diagnostics panel** (#1991). Tools → Diagnostics lists current diagnostics across documents and
  attached servers, with severity and current-document filters. Double-click a row to open its document
  at the reported position; the list follows diagnostic replacements and withdrawals while open.
  Document cells show member or file names with full paths in tooltips; severity captions are singular,
  and columns accommodate full server names and remeasure localized headers after a language switch.

- **32-bit Arm Linux release builds** (#1225). The release pipeline publishes `linux-arm` archives
  in framework-dependent and self-contained flavours, including the matching standalone VB6 runner.

- **Composite workspace design draft** (#1207): records the proposed discovery, descriptor cascade,
  ownership, roots and trust boundaries, with open questions, a provisional JSON Schema and three examples
  for review. No workspace behaviour changes.

- **Era-skin design draft for review** (#1138): records the proposed three layers, skin parameters,
  layered icons, clean-room drawing process and font-policy options, with open decisions left for review.

- **FlatScrollBar runtime control** (#1097, parts A–C): Integer range, value and change sizes, synchronous Change, silent range clamping, Orientation size swaps, Appearance and Arrows. Part B adds arrow/track clicks, hold repeat, thumb Scroll/Change events and flat/3D/hover drawing without taking focus. Part C loads VB6-saved properties without Orientation size swaps and adds the measured toolbox size and placement; saved blocks keep their high words, ordering and omitted lines verbatim and remain read-only in the designer.

- **Animation runtime playback** (#1096 part A) loads preserved Animation blocks and adds
  Open, Play, Stop, Close, AutoPlay and the measured defaults and errors. The managed AVI
  reader decodes uncompressed 4/8/16/24/32-bit and RLE8 video without a codec dependency,
  ignoring audio streams. Playback follows the clip header rate. Editable form-file integration remains pending.

- **Animation pointer events** (#1096 part B, input slice) raise MouseDown, move focus,
  then raise MouseUp and Click. Double-click adds DblClick without a second pair of
  mouse events; coordinates are client twips.

- **Animation frame drawing** (#1096 part B) follows the clip's size with Center off,
  centres and clips it with Center on, draws transparent backgrounds in BackColor and
  opaque backgrounds in the clip's own colours, and keeps earlier controls above their
  neighbours. Hit bounds follow the window; Width and Height retain their values until Close.

- **MonthView’s date and selection state and saved-block runtime loading** (#1095 A): measured
  date bounds, selection limits, date parts, month layout and scalar settings, with Value as the
  default member. CurrentDate serials and StartOfWeek’s low word load; the designer keeps the
  original block view-only and verbatim. Unimplemented members and unmeasured conversions refuse.
  Week reads and writes follow the measured week-year rule; selection and date-bound edges raise the
  measured errors. VisibleDays supports one month and twelve months with rounded indexes.
  Other month spans refuse pending the first-month rule. Calendar grids now draw month titles,
  weekday headings, trailing dates, selection shading and optional week numbers for one or twelve
  months, without pinning pixel metrics. Right-click raises MouseDown, MouseUp and Click without
  changing selection; Tab enters and leaves the calendar with GotFocus/LostFocus events. Single-month,
  single-selection date and trailing-date clicks, double-clicks and month buttons now raise their
  measured event sequences, including GetDayBold when navigating. Right, Down, Page Down,
  Ctrl+Page Up, Home and End now move the selection
  between KeyDown and KeyUp, with GetDayBold on month changes; k and Esc raise only key events,
  and MultiSelect Shift+Right leaves the selection alone. MultiSelect plain date clicks select at the press; a ByRef SelChange Cancel
  restores the previous selection before DateClick. Today, Shift+click and drags, other input layouts, today’s mark and footer, remaining own members and file
  writing remain pending.

- **ImageCombo's internal object model** (#1092, part A): ComboItems supports insertion,
  index and key lookup, removal, clearing, held-item renumbering, default Text and Variant Tag.
  Forms carrying MSComctlLib.ImageCombo refuse at F5 until drawing and input land (#1092);
  the designer preserves their blocks. Measured Count/Index getters return Long and item Indentation returns Integer. Keys compare
  case-sensitively; a new or Empty Tag is an empty String, and Tag can retain Nothing.
  The internal owner model adds Text, SelectedItem, Locked and default Indentation; selection updates
  Text, selected-item edits follow through, and code Change is posted through the event pump until a yield.

- **ListView ImageList images** (#1085): Icons, SmallIcons and ColumnHeaderIcons bind from code and saved
  forms, with item icons in all four views and Report cell and header images. Numeric and key selectors
  retain their types; bound lists reject removal, and clearing Icons resets only the large-icon selectors.
  Unmeasured image sizes and binding edges remain refused.

- **Offline third-party publisher issuance** (#890). The add-in packer's `sign-publisher` command
  validates the supplied root and intermediate chain, signs a publisher's public key without receiving
  their private key, preserves existing output files and verifies the written chain. TRUST.md and
  CONTRIBUTING.md describe requesting a record and packing with it.

- **Profile bundle loader** (#504): validate versioned manifests and snapshot their JSON payloads through
  the installed-profile reader, which refuses links inside a bundle and files over 1 MiB. Resolve embedded
  or installed names and explicit directories, and refuse escaping file references with localized,
  attributed errors naming the refused file.

- **Profile settings defaults** (#504): layer validated profile defaults below explicitly saved user
  values, using existing value validation and preserving settings-file presence when saving edits.

- **Profile theme adapter** (#504): apply snapshot theme payloads above profile defaults and below
  explicit saved theme choices. Reject invalid known colours before applying a bundle, retaining the
  active theme; keep attributed warnings for unknown colour keys.

- **Profile keymap adapter** (#504): apply snapshot bindings above profile defaults and below explicit
  saved or edited keymap choices. Validate known gestures before applying a bundle and attribute
  unknown-command warnings to its source file.

- **Profile language adapter** (#504): layer snapshot translations over shipped locale fallback and
  below user overrides, reusing placeholder validation and preserving the shipped locale inventory.
  Clearing a user override reveals its profile fallback.

- **Real-server close and shutdown coverage** (#491). The foreign-server suite and bundled-server
  tests read diagnostics from recorded wire frames after closing a document and pin the process exit
  code observed after normal HexIDE teardown.

- **Signed add-in capability declarations** (#459): schema 2 manifests carry a validated
  `capabilities` array; the packer accepts repeated `--capability` arguments and emits a stable,
  explicit declaration. Bundled add-ins declare their current host use. Host capability enforcement
  and consent presentation follow in later tasks.

- **Add-in declaration verification coverage** (#459): signed-package regression tests cover
  declaration tampering and reordering, exact-byte hashes, re-signing, invalid signed declarations
  and declaration-free legacy package compatibility. Host denial remains pending security review.

- **Add-in consent isolation coverage** (#459): signed-package tests verify that adding, removing or
  reordering declarations, or repacking a legacy package, requests fresh consent even when the add-in
  id, publisher and version are unchanged. Earlier build decisions remain independent.

- **Verified add-in declaration metadata** (#459): successful verification and registry discovery expose
  an immutable capability declaration tied to the signed build hash, with legacy absence distinguished
  from an explicit empty list. This is declaration data for consent and disclosure, not a capability
  grant or a record of host use.

- **Diagnostic tags and related locations** (#453). Keep unnecessary and deprecated tags and valid
  related locations from push and pull replies, ignoring unknown tags and malformed related entries.
  Fade unnecessary text and strike through deprecated text in the editor and diagnostics list, alongside
  the severity squiggle. Diagnostic tooltips show related messages with clickable locations and stay
  open while the pointer moves onto them. Advertise support for both fields.
- **Server Quick Fixes** (#453). Push and pull diagnostics preserve the server's token,
  including its JSON spelling, after the reply is disposed. The code window’s Quick Fixes context menu requests
  server actions on demand, grouped by server, with disabled reasons and lazy resolution. Picking a fix
  applies its workspace edit atomically with one undo step per module, protecting IDE-only lines, then
  flushes edited documents before running its command. Only commands declared by the originating server
  are sent back; rename and show-references client commands use HexIDE’s shared lens handling, and other
  unlisted commands show a localized refusal. Rename client commands share the menu and keymap’s
  prepareRename checks and server-provided prompt defaults. Each server receives only its own diagnostics and data,
  and list headers show server display names while keeping distinct servers separate. Refusals explain invalid or protected edits and
  changed or unsaved targets in the IDE language. Advertise literal actions, diagnostic data, disabled
  reasons and edit resolution. HexIDE computes no fixes itself.

- **Unix socket pipe configuration documented** (#381). Absolute `pipeName` paths reach Unix domain
  sockets on Linux and macOS; bare names use .NET’s pipe endpoint. A raw-socket round-trip test pins
  the existing behaviour.

- **Stop an AI Chat response** (#58). The panel can cancel streaming and history summarization,
  finish the partial reply and accept another message.

- **Project Explorer’s Add submenu offers Module, Class Module and User Control** (#5). Each adds to
  the selected node’s project, opening code for modules and the designer for UserControls.

- **Filter the Properties window as you type** (#4). A localized filter above the tabs narrows both the Alphabetic and Categorized lists by property name, hides empty categories, and restores the full list when cleared.

- **An add-in can contribute a debug launch for the External Debug Session.** `IHexIdeHost.RegisterDebugLaunch` takes a
  title, which projects it runs and what makes its launch configuration, asked for only when a run starts. **Run > F5
  Runs** chooses, per project and per user, whether F5 runs the project in the IDE or with the add-in's launch; the IDE
  stays the default, and the choice is kept in the `.user.hexproj` sidecar. **Run > Start Once With** runs a launch
  once.
  The session gets the project's saved breakpoints. A chosen launch that is gone leaves F5 to the IDE, with a status
  message. Turning the add-in off or revoking its consent takes its launches out, and a run already starting is refused
  before its adapter is started.

- **An add-in can contribute a project type.** `IHexIdeHost.RegisterProjectType` names the files a type reads, such as
  an RDCore `.rdproj`, and what reads them. Open Project, the recent list and a project group then open one as a
  project: its modules, named by their `VB_Name`, its references and its folders, an empty folder included, with code
  editing. The project file stays the add-in's program's to write: saving writes edited modules only, and HexIDE
  neither adds nor removes members, edits the project's properties or references, makes it nor runs it. The add-in
  reports a member added, removed or moved, or new references, in order, and the project follows as a .vbp project
  would. Turning the add-in off or revoking its consent takes its project types out.

### Changed

- **`activate_document_tab` and `close_document_tab` take a document's name passed as `title`** (#3338). A title
  that matches no tab is tried as a document name among the open tabs. When exactly one tab shows that document, the
  tool acts on it, and its note says so. When several do, such as a document's code and designer, the refusal names
  them and says whether `project` or `type` picks one. A first-time caller had passed "Var1" for the tab
  "Probe2 - Var1 (Code)" and been refused.

- **VB6 parity adapter settings** (#3317, #3188): the parity runner selects RDCore's VB6 language
  and keeps `Erl` after `Err.Clear`, overriding inherited adapter settings.

- **VB code gets a 64 MiB stack on Windows and Linux** (#3228). The IDE and a made EXE start their UI, where VB
  code runs, on a thread of their own instead of the process's first thread. On Windows that thread had 1.5 MiB, so
  a recursive Function stopped with Error 28 about 31 levels deep in a Debug build. It now reaches about 1,490,
  and vb6.exe's 7,227 nested If blocks fit. On Linux the stack no longer follows `ulimit -s`: under
  `ulimit -s unlimited`, runaway recursion took memory instead of raising Error 28. macOS keeps its first thread,
  which its UI needs, and its 8 MiB.
- **A recursion also stops with Error 28 at 5,000 calls deep** (#3250). Under F5 and in a made EXE the debugger
  yields every 15 ms, which hides the stack's depth from the check that raises Error 28, so on the bigger stack a
  runaway recursion would have taken memory without end. vb6.exe goes deeper, to 258,825 calls.

- **CI tests the pinned foreign language servers** (#3211). A runner image's own servers on PATH are skipped,
  so Windows CI drives the pinned, digest-verified clangd 22.1.6 rather than the image's 20.1.8, and each job log
  names the server, source and version it used. `HEXIDE_FOREIGN_LSP_NO_PATH=1` does the same locally.

- **Contributed language servers respect session trust changes** (#3177). Disabling an add-in or revoking its consent unregisters its servers immediately. Launch checks also refuse disabled, unconsented or revoked add-ins, naming the add-in in the connection attempt.

- **Automation double clicks stay double clicks on busy machines** (#3167). `interact` with `click` and
  `double` controls the input timestamps, so slow handlers or frame waits cannot turn the second press
  into another single click. Plain clicks keep real timestamps.

- **TreeView label-edit timing tests use a controlled scheduler** (#3143), checking the host's double-click
  interval without wall-clock waits. An internal scheduling seam retains the normal dispatcher timer.

- **Diagnostics delivery keeps draining when a subscriber throws** (#2985), so queued reports
  and rename clears still arrive. Pull diagnostics for a retired document name are ignored until
  it is reopened.

- **External run-control tests use the per-test composition owner** (#2968), ensuring their language servers are disposed after each case.

- **`hover` says how long a tip took to open** (#2949). When a tip opens, the reply gives how long after the move it
  was seen. When none opens and the control declares a tip, the reply quotes its `ToolTip.ShowDelay` and, when that is
  longer than the watch, says to pass a longer `dwellMs`, so a tip's delay no longer has to be found by trying several.

- **Code lens discovery no longer resolves every lens at once** (#2906, transport and scheduling slices).
  Callers can resolve individual lenses on their issuing connection with cancellation. A document lens
  session resolves only its supplied viewport, cancels work outside it and refetches on server refresh.
  Code windows reserve space above member text using the editor font metrics, drawing resolved lenses
  without changing text or line numbers. Clicking runs declared server commands or fills the existing
  Find References pane from supplied locations.
  Edits refresh on the diagnostics debounce, keeping existing labels until the answer arrives.
  A default-on, localized Options toggle persists visibility and stops lens requests while off.
  The assignable Run code lens command provides keyboard access, with a choice for multiple lenses on
  the caret line. Lens rows retain the editor background under selection and current-line highlighting.

- **In-box languages follow Windows 11 tier 1** (#2857): the combined language-pack stack ships
  39 languages and four regional variants, with English pack names and complete key coverage.
  Hindi, Persian and Urdu move to HexIDE.Localisation; Latin and Esperanto are removed.

- **Profile bundle reads allow symlinked ancestor directories** (#2829). The standalone reader resolves
  the profile directory before its protected walk, while continuing to refuse links inside the profile
  and retaining Windows directory handles for the whole bundle read.

- **Combine the reviewed ImageCombo, MonthView, Animation and FlatScrollBar controls** (#2827),
  preserving their runtime registrations, dispatch, explicit refusals and designer/file support in one stack.
  ImageCombo retains its internal object model, but carried forms refuse at F5 with #1092 until
  drawing and input land; ImageList image binding remains unfinished.

- **Make arrow-hold input tests deterministic** (#2827): drive FlatScrollBar and UpDown repeat
  handlers directly, checking timer intervals and release instead of counting wall-clock ticks.

- **In-box languages follow Windows 11 tier 1** (#2817). Hindi, Persian and Urdu move to separate
  packs in HexIDE.Localisation; Latin and Esperanto are removed. Saved selections of these languages
  fall back to English without an error.

- **Completion now declares its supported client capabilities** (#2670): all 25 completion kinds,
  preselection, plaintext documentation and insertion with whitespace preserved as sent. Snippet and
  insert/replace support remain undeclared until their editor implementations are available.

- **`interact`, `press_key` and `type_text` say what a running program printed** (#2657). On a running program's form,
  their replies now give `printed` and a note, as the run and stop replies have since #2531. So a click's
  `Debug.Print` lines arrive with the click, rather than having to be read from the Immediate window and diffed by
  hand. Actions in design mode reply as before.

- **`list_lsp_messages` explains its rows beside them** (#2564). A new `rowsNote`, present with any rows, says a request's
  reply is on its own row and why the sequence numbers have gaps that are not lost frames. The description used to say it,
  and is now within its budget.

- **CommonDialog uses the shared in-box library mechanism** (#1962). Removed its legacy constant lookup and carried-block warning exception; `TypeOf` takes its library from the registered component class.

- **Tool-window reopening has bounds coverage for Toolbox and Properties** (#895). Headless Dock tests
  check that default and resized panes return to their column at their previous size over repeated
  close/show cycles, including at 150% scaling. The existing reopening fixes are unchanged.

- **Form Layout starts closed** on first run and after Reset Layout (#531). Open it from View → Form Layout when needed; existing saved layouts keep their arrangement.

- **Profiles replace personalities** (#504): select embedded or installed bundles and explicit directories
  with `--profile`. Keep the three built-ins' References placement and New Project offerings, and apply
  profile defaults, themes, keymaps and translations below explicit user choices. The removed personality
  flag now explains its replacement and exits before opening a window. `--profile none` provides a
  recovery launch with Classic, Default and neutral English, bypassing saved settings/layout, user
  keymaps/translations and add-ins. Settings, layout and translation edits stay in memory; explicit
  project paths and new-project flags still work. Language confirmation and automation replies explain
  that recovery language changes last only for the session. Automation replies stay in English
  after switching the chrome language. Profile messages are translated in every shipped language pack.

- **New Project and Add Project agree on profile templates** (#504, #418). The toolbar flyout uses
  the profile's ordered offerings and disables unsupported entries. Empty profiles explain how to
  continue by opening an existing project.

- **Unsupported Help entry points are no longer offered** (#46). Removed the inert Contents, Index, Search and Technical Support menu items and the disabled Help buttons in New Project and References.

### Fixed

- **TreeView label edits stay visible on PageDown and PageUp** (#3352). The single-line editor no longer
  scrolls its text vertically out of sight; Escape still cancels the edit.

- **Public constants, fixed-length strings, UDT variables and Declare statements in classes and forms are refused** (#3350), with VB6’s object-module Public-member message. Constants, fixed-length strings and Declare statements stop at load; UDT members stop when instance storage is allocated. This extends the Public-array check using [#3349’s measurements](docs/vb6-fidelity-oracle/a-public-array-in-an-object-module.md).

- **Default debug shortcuts now match their documented bindings** (#3343). Step Over, Step Out,
  Run to Cursor, Quick Watch and Set Next Statement have their factory gestures. The Default pack
  also correctly documents Edit Watch as unbound.

- **The Properties window gives descriptions more room by default** (#3342). The bottom pane fits the property name and three description lines; its splitter still allows more room for longer text.

- **IDE dialogs no longer offer minimize or add a taskbar button** (#3341), including IDE message/input boxes and language-server prompts. A modal dialog can no longer be minimized while leaving the IDE disabled behind it.

- **Completion asks at the start of the word** (#3340). Servers that filter by the text before the
  request position can return the full list of names in scope; the editor selects the typed prefix
  itself. Complete Word uses the same position and still inserts a unique prefix match immediately.

- **The licence guard accepts Testing Platform source filenames** (#3337). Its filename check now
  requires a licence-file shape and a GPL-family token, while still rejecting GPL and LGPL licence files.

- **A Public array in a class or a form** (#3335): a program declaring one is now refused as it loads, with vb6.exe's
  compile error, "Constants, fixed-length strings, arrays, user-defined types and Declare statements not allowed as
  Public members of object modules". It used to run.

- **New Project templates wrap into rows** (#3294). The startup dialog scrolls vertically instead of
  cutting off templates in a single horizontal row; every template remains reachable by keyboard.

- **A running form without menus no longer lists an empty hidden menu bar in `dump_visual_tree`** (#3276), with either value of `interactiveOnly`. Forms with menus keep their bar.

- **Hovering a running form now reports what its MouseMove handler printed** (#3274). The reply waits
  for the program as other actions do, and reports Debug.Print output once, with a note saying how much
  was printed or that nothing was. Design-mode hovers keep their existing replies.

- **Dragging a text selection in a short Immediate or code window no longer overflows the stack**
  (#3273). A guard stops AvaloniaEdit's caret scrolling from recursively extending the selection while
  the pointer remains held.

- **The long-concatenation parser regression no longer depends on CI timing** (#3259). It checks that
  module startup completes in SLL without falling back to LL, so a runner pause cannot fail it.

- **The Integration suite no longer leaves language servers running, and fails if a test does** (#3256).
  Tests that build the application's real composition now dispose its language-server client, so the
  bundled VB6 server it starts for a test's VB6 document ends with that test. A suite-level guard fails
  the run on any server still running at the end, and names the test that started it. A leaked
  client's background reads were one way for another thread to take the UI dispatcher between tests,
  which ends the headless session (#2530).

- **Deep recursive call stacks fit in automation replies** (#3252). `get_call_stack` collapses consecutive
  identical frames with a count, reports the full depth as `totalFrames`, and returns at most 200 rows by
  default. Optional `maxFrames` changes the limit; a truncation note explains how to ask for more.

- **Adjacent output items work in `Print #`, `Write #` and `Debug.Print`** (#3248). A sign after `Spc` or
  `Tab` starts a new item; measured `&` and `=` forms instead report a syntax error at load and in the
  language server. Calls such as `F (2)` remain calls, and long `Debug.Print` concatenations keep the fast
  SLL startup parse. Member expressions such as `tab.Caption` stay together when the receiver
  shares a positioning keyword.

- **An error raised deep in a recursion reaches its handler in linear time** (#3247, #3250). An error raised N calls
  deep cost N² to surface, for three reasons. Each procedure threw it on with the whole .NET stack trace gathered
  below; each frame asking whether the error halts scanned down to its handler again; and under a debugger, waiting
  frames' continuations nested inside one another as it unwound. That was 18 s at 1,200 calls in a Debug build, and
  over a minute for Error 28 at 5,000 calls in a made EXE. They now take 0.9 s and about 1 s. Stop and End deep in a
  recursion unwind the same way, where a Stop 113,000 calls deep had taken gigabytes. Err, Erl and every On Error
  handler see the error as before.

- **Slow-shutdown tests keep their server alive past the exit wait** (#3244). Slow mode drains the
  connection after answering shutdown, then waits one minute after disconnect, so Windows pipe
  flushes complete and a disconnect cannot bypass the exit delay. Test writes and flushes time out.
  A missing timeout kill now reports the stop duration before checking the exit-handler lock.

- **The Error 28 expression-chain tests give the same answer on every runner** (#3243). Each runs its program
  on a 1 MiB thread of its own, where a 10,000-term chain must overflow. They ran on the test runner's own
  thread, whose stack is whatever the host gives it. On Linux CI that is 16 MiB, where the chain sometimes fit
  and ran to the end without raising Error 28.

- **Process shutdown tests tolerate timer precision differences** (#3231). Their elapsed-time lower
  bound follows the configured exit timeout with a 50 ms tolerance, avoiding a spurious Windows ARM
  failure when the runtime timer fires just before the high-resolution counter reaches the timeout.

- **`run_project` keeps output printed while the startup form loads** (#3229). The output buffer now
  starts afresh when the runner claims a run, before any code can execute, so a fast `Form_Load` no
  longer loses its `Debug.Print` lines when the run becomes active.

- **A language server still exiting after an answered shutdown is reported as stopped** (#3217).
  When the IDE ends a server that answered `shutdown` and was sent `exit` but was still running after
  the exit wait, the connection now says it stopped, not that it crashed with a killed process's exit
  code. A server that exits on its own with an error, or never answers `shutdown`, is still reported
  as a fault.

- **For Each rejects invalid collection expressions** (#3213). Both parsers require a reference and
  reject the bare literal keywords Nothing, True, False, Null and Empty. Executed scalar declarations raise VB6's compile-error text; a raised late-bound
  class collection under Resume Next empties the loop element, as measured on VB6.

- **Deep nesting no longer stops a module loading** (#3210). The interpreter refused a module whose `If`
  blocks nested more than 58 deep, or whose parentheses nested more than 291 deep, as "nesting too deep",
  although vb6.exe builds 7,227 and 7,643. Parsing now runs on its own 64 MiB stack and accepts both, and a
  module nested that deep parses in well under a second. Running code nested several hundred levels deep can
  still raise Error 28, Out of stack space, before VB6 would (#3228). A syntax error's message now quotes only
  the line the error is on, not the module's text before it.

- **A detached code window stays suspended** (#3205). A folding timer whose UI continuation was
  already queued when the view detached no longer resumes code lenses or sends another lens request.

- **Opening a project an add-in reads again with different path casing is refused on Windows too** (#3201).
  It was loaded a second time; it is now refused as already open, as a `.vbp` already is.

- **Opening an already loaded project with different path casing is refused on Windows** (#3201).
  Project opening, archive container identity and user sidecars share the host's path case rule;
  project paths remain case-sensitive on other platforms.

- **EditorRedockTests makes its three edits in one dispatcher turn** (#3197). On a loaded runner, one of its
  50 ms waits took 646 ms, past the client's 400 ms quiet period, so the edits went out as two syncs with a lens
  request each and the test saw 3 requests where it expects 2. The exact assertions are unchanged.

- **Code edits during a run explain when they take effect** (#3191). `set_file_content` and document-mode
  `type_text` keep editing without a prompt, and report that the run keeps its starting code until the
  next run. Debug-state and breakpoint replies name documents edited since the run started and explain
  why their line numbers may differ from the new text.

- **A server cancelling a language request no longer spends its failure warning** (#3190).
  `ServerCancelled` replies are logged at debug, leaving the once-per-method warning available for
  a later genuine failure on the same connection. Diagnostic pull retry rules are unchanged.

- **The C++ shutdown test no longer races clangd's standard-library index** (#3187). clangd builds that index in the
  background after the first file opens and won't exit until it's done, so on a loaded Windows runner it was still
  indexing past HexIDE's 2 s wait and was killed. The test now turns the index off in its own workspace and still
  requires exit code 0. HexIDE's wait itself is #3217.

- **Refused language-server edits explain why in the status bar** (#3175). Edits requested by a code
  lens, a code-action command or another command, and unsolicited edits, show the refusal reason
  instead of leaving the user with no feedback. HexIDE’s own refusal messages use the selected IDE
  language and identify the edit as not applied, rather than crediting the refusal to the server.
  Server messages also use localized prefixes; their text stays as sent. The server’s command-required
  and unavailable-applier replies remain English.

- **Mouse-opened context menus start with nothing selected** (#3164). Enter does nothing until an item
  is selected; Down or Up selects the first or last enabled item. Keyboard opening still selects the
  first enabled item, and routed commands keep their editor target while navigating or scrolling.

- **The conversation trace test passes in every local time zone** (#3156). Its expected timestamp now
  follows the fixture's local-time conversion, including on the Pacific-time Windows on Arm runner.
  The trace continues to display local time.

- **Scrolling context menus open on their first enabled command** (#3155). Menu scroll buttons no longer
  take opening focus or replace the code editor as the routed-command target, so applicable commands stay
  enabled while the menu scrolls. Run code lens and Quick Fixes remain in the code window's menu.

- **Consecutive server edits can update an unsaved open module without saving between them** (#3154).
  Unversioned edits check the request’s buffer snapshot instead of refusing unsaved changes alone;
  edits to a target changed since that snapshot still refuse the whole operation, even after the
  typing reaches the server. Overlapping commands use the oldest unanswered command's snapshot;
  unsolicited edits remain refused.

- **The DAP parity corpus instructions pin the test culture to `en-US`** (#3153). Step 1 gives the direct
  test-executable command with xUnit's `-culture en-US`, so a different machine locale does not hide
  comparisons behind `locale-differs`.

- **Popup bounds use the inspected window's coordinates** (#3149). `inspect_element` places context
  menus and their items in the same coordinate space as other controls, so snapshot scale and offsets
  place them correctly. If that position cannot be read, `boundingRect` is unavailable and `boundingRectNote`
  explains why.

- **`press_key` names the context menu that received Escape from a Watches row** (#3146), using
  the menu's window-rooted path. An addressing walk that cannot reach its receiver no longer reports
  an unrelated ancestor's path, while folded controls retain their nearest addressable ancestor's path.

- **The DAP parity runner compares Erl using line labels** (#3133). It starts the RDCore adapter with
  `Configuration__Environment__ErlLineNumbering=LineLabel` in the child's environment, records the setting
  and its reason in the results header, and accepts `--erl-line-numbering DocumentLine` for a document-line comparison.

- **Project Explorer hides “Show hidden archive entries” for ordinary projects** (#3131). The toggle
  appears only for an archive root or node selection, letting the menu focus its first applicable entry.

- **Right-click menus opened by `interact` appear at the click** (#3130). Click arrival updates
  Avalonia's pointer placement position, so context menus and context flyouts no longer open at the screen origin.
  Press and release also use window input, cancelling the tooltip timer started by arrival.

- **Escape sent to a tree node closes its ancestor's focused menu** (#3129). `press_key` keeps
  focus in an open attached menu or flyout placed on an ancestor of the target for unmodified Escape,
  and names the popup receiver's path in the reply.

- **Fresh clones build in Visual Studio as well as with `dotnet build`** (#3124). The IDE tests now
  use a pinned Roslyn package rather than the .NET SDK's internal compiler folder, and Windows CI
  builds the solution with Visual Studio's MSBuild to guard both layouts.

- **Server workspace edits keep keyboard focus in the originating code window** (#3123). Running a
  code lens command that edits another member preserves the active tab and caret, applying edits
  without activating the target tabs.

- **View and code-window context menus use distinct access keys** (#3121). Latin-script packs keep
  Call Hierarchy's assigned key and the first other entry's key when labels clash. Later entries use
  their first free letter, preferring word starts, or lose their marker when every letter is taken.
  Re-keyed labels include Color Palette, Bookmarks, Toggle Breakpoint and Expand Selection; previously
  unmarked entries receive a key where available. Tool titles and the no-fix message have separate menu labels so tabs
  and messages do not show mnemonic underscores. Already unique keys stay unchanged, and disabled entries count.
  VB6's own mnemonics were not measured: this follows HexIDE's menu-order policy rather than claiming
  VB6 mnemonic fidelity.

  Across both menus, 189 entries have no key because all their letters are taken (regional variants
  count separately): `ca` 7, `cs` 2, `da` 7, `de` 7, `en` 5, `en-GB` 4, `es` 7, `es-MX` 7, `et` 7,
  `eu` 12, `fi` 12, `fr` 11, `fr-CA` 11, `gl` 9, `hr` 5, `id` 9, `it` 10, `lt` 2, `lv` 4, `nb` 7,
  `nl` 6, `pl` 3, `pt` 4, `pt-BR` 4, `ro` 4, `sl` 8, `sr-Latn` 6, `sv` 6, `tr` 3.

- **Quick Fixes sends each server its own diagnostic range** (#3120). When several servers diagnose
  the caret, each receives the range of its own first diagnostic and only its diagnostics. Servers
  without a diagnostic there are not asked, matching the lone-server behaviour.

- **Dialog buttons show what the keyboard will activate** (#3117). IDE message boxes, server prompts
  and all dialogs hosted by the IDE window manager show a dotted keyboard-focus rectangle. Declared
  default buttons have a heavier border, using the active theme's colours. Shared desktop dialog hosts give an
  unfocused dialog keyboard focus on its default button or first input/tab stop. Save Changes Yes is the
  default; Find/Replace opens on Find What and Add Watch on Expression.

- **Call Hierarchy has menu access keys and usable results height** (#3114). Its Edit and code context
  entries have separate localized labels, with access keys distinct from the navigation commands.
  Both results panes target six rows in the current font, taking only spare document height above
  the 120 DIP floor and accepting fewer rows in short windows. Each show posts one adjustment;
  sibling borrowing was dropped after live checks exposed infinite layout loops.

- **Implementation and Type Definition use free menu access keys where available** (#3110). Latin-script
  packs avoid collisions with every sibling entry, including disabled commands, in View and the code
  context menu, while keeping keys that were already unique.

- **Opening a context menu or flyout keeps its owner's automation paths stable** (#3109). Attached
  popup content has its own `ContextMenu` or `Flyout` segment in `dump_visual_tree`, addressable by
  `inspect_element`, `interact` and `press_key`, rather than renumbering the owner's children.

- **Navigation menu labels form one translated family** (#3096). Implementation and Type Definition
  now match the older go-to commands' phrasing, have distinct navigation access keys in Latin-script
  packs, and use bare nouns in the View menu.

- **Find References grows a short results slot to show six rows** (#3094). Opening or bringing results
  forward borrows available height from the document area without crossing its 120 DIP minimum, saves the new
  layout, and leaves an already tall enough slot unchanged. This also covers navigation and code-lens
  results shown in the same pane. Short windows keep the document tabs and code visible even when
  fewer results fit; collapsed saved layouts are repaired and layouts below the minimum are not saved.

- **Window geometry survives a forced stop after restoring, moving or resizing** (#3088). Saves wait
  for a 250 ms pause in changes, and maximized sessions retain their normal restore bounds instead of
  saving the screen-sized geometry as a normal window. Native maximize event ordering preserves the
  earlier normal bounds, and a maximized relaunch applies the saved normal size before maximizing.
  Normal restore bounds, including the first launch's default size, fit the destination screen's working area while
  respecting the window's minimum size, so restoring on a smaller screen keeps the window visible.
  On Windows, fitting uses the drawn frame when DWM is available, excluding invisible resize borders
  so a saved size that visibly fits is preserved and clamped windows reach the working-area edge.

- **Opening a tool pane no longer asks language servers for unchanged code again** (#3082). Code windows
  retain their lenses, semantic tokens, inlay hints and folds across re-docking. Edits still send changes
  and refresh analysis, scrolling still resolves visible lenses, and server code-lens refresh still works.

- **Cross-file go-to navigation lands at the server’s requested column** (#3074), converting the protocol’s
  zero-based column to the editor service’s one-based column.

- **Rename asks supporting language servers before opening the prompt** (#3073). A returned range or
  placeholder supplies the initial name; a refusal prevents the prompt and shows the server's reason.
  Servers without preparation support keep the existing behavior.

- **JSON configuration errors name the right line and column** (#3065). Language Servers reports
  1-based editor positions, converting UTF-8 byte offsets to character columns for non-ASCII text,
  with localized labels and the original JSON path. Logs keep English.

- **Closing an unsaved code window keeps its edited text on language servers** (#3064), so rename and
  Find References can still use the project's current code. Reopening preserves the server document and
  its versions; save, discard or removal releases it. Closing a clean window still closes its server document.

- **Diagnostic tips show the server hover when it arrives** (#3057). An already open code-editor tip updates to show diagnostic messages first, followed by Markdown quick info, including rich diagnostic content with related locations.

- **Completion keys follow VB6's List Members and Complete Word** (#3056). Enter accepts the selected
  item before starting a new line, Tab accepts without a break, and Space accepts before typing a space.
  An unmatched or empty word leaves no item selected; Tab still accepts the first item. Complete Word
  inserts a unique prefix match immediately. Enter in a snippet choice picker accepts without a line break.

- **External debug stops can open Locals and Call Stack without an error in Immediate** (#3048).
  Re-docking the code editor invalidates callbacks from its previous attachment, so they cannot access
  detached state or interfere with the re-attached editor. Inspection failures now log their exception
  and stack at Debug level.

- **Rename keeps the source window active** (#3047). A successful rename returns to the name in the
  window where it started. Refusals open no windows, and stale versions or unsaved changes name the
  member and explain whether to try again or save first, in every shipped language.

- **Markdown hover list markers align with linked text** (#3043). Bullets and numbers share a link caption's measured baseline across font families and sizes.

- **Editor hover tips close while typing or opening completion or signature help** (#3042), so they no longer cover the editing popups. Moving into a tip still keeps its links reachable.

- **Inspecting the Immediate window keeps its newest output** (#3035). Its editor's `value` keeps the
  last 4,000 characters and its owner's `Document` member the last 200. Truncation suffixes say which
  end was dropped, how much, and how to read more; ordinary text fields still keep their start.

- **Language-server configuration problems follow the IDE language** (#3031). Translated explanations
  preserve JSON keys, values, paths and diagnostic details, update when the language changes, and keep
  English messages in logs. Selectable problem lines wrap within the tab, single unknown fields use
  singular headings, and quoted option values follow each language’s quotation style.

- **The Language Servers window scrolls to its last line** (#3030). Configuration problems and the
  restart note beneath the server cards can be brought fully into view at 100% and 150% scaling.

- **Data-bound text keeps a stable automation path** (#3028). `dump_visual_tree` addresses a
  TextBlock or SelectableTextBlock bound to data by position unless it has an AutomationId or x:Name.
  Resource labels keep their text paths, and current text still resolves as an alternative address.
  A stale text address now explains positional addressing and asks the caller to dump again.

- **`inspect_element` bounds long values without burying a control's layout** (#3027). Member values
  are cut at 200 characters, a control's own value at 4,000, with full lengths stated. A note counts
  cut members and points to a control showing the value to read more.

- **Language server stage times follow the IDE language** (#3026). The millisecond unit is translated
  in every shipped language and updates when the language changes while the card is open.

- **A caught VB6 language-server crash exits with code 2** (#3023), so supervisors can distinguish
  it from a clean stop (0) and an `exit` without an answered `shutdown` (1).

- **Language & Debug Servers follows live language switches** (#3012). Status, connect-chain stages,
  age and empty-output text refresh immediately, and the label column shrinks again when switching
  to shorter labels. Age units are translated in every shipped language pack.

- **The bundled VB6 language server exits with code 1 when `exit` arrives without an answered
  `shutdown`** (#3007), as LSP requires. A normal shutdown still exits with code 0.

- **External debug state stays consistent through adapter cleanup** (#2992). `get_debug_state`
  reports Ended with `running: false`, retains the ended session after cleanup, and maps known stop
  reasons to its documented vocabulary with the raw adapter reason alongside. Its description explains
  external source paths; `stop_project` directs callers to Immediate for external output instead of
  claiming Debug.Print wrote nothing.

- **End explains when an unresponsive debug adapter had to be stopped** (#2980). Immediate shows one
  localized sentence with the adapter name and wait, followed only by nonempty standard error. Raw exit
  details remain in the log and Protocol Inspector instead of appearing beside a cancelled-task message.

- **`get_diagnostics` forgets renamed document URIs** (#2975). Saving an untitled module
  and Save As no longer leave the old URI in `analysed`; clean open
  documents still appear there. Late server diagnostics after a rename close cannot restore the old
  entry; reopening the URI allows diagnostics again.
  Ordinary editor closes retain analysis and continue accepting server diagnostics.

- **`list_lsp_messages` no longer tells a filtered poll that nothing was recorded** (#2974). When a filter such as
  `failuresOnly` matches nothing after `afterSequence` but other envelopes did arrive, the note now says how many came
  and that none matched, rather than suggesting the connection went quiet.

- **MCP steps, Continue, Break and Set Next Statement drive external debug sessions** (#2968). They use the Debug menu's adapter routes and report the next stop's source file and line, a running program or its end. Adapter refusals carry the adapter's message and say when stopped inspection was kept. Set Next Statement requires the adapter's goto capability and a saved source file. External Run To Cursor still refuses, explaining that its route lacks one-shot breakpoint support.
- **External debug MCP guidance describes the supported commands consistently** (#2968). Run To Cursor leads with its purpose before explaining the external limitation; Set Next Statement clarifies that external targets still take module names.

- **Unsupported external breakpoint options explain their refusal** (#2967): `hitCondition` and
  `logMessage` name the launch file and breakpoint entry in the selected language before the adapter starts.

- **`set_next_statement` no longer says no project is running during an external debug session** (#2966). It
  refuses as `get_locals`, `get_call_stack` and `evaluate` already did, saying the command isn't available for an
  external session, rather than contradicting `get_debug_state`'s "Paused".

- **External debug stops show break mode in the title bar** (#2965). The status bar shows Ready at a stop,
  matching interpreter breaks, and returns to the running message on resume. Ending the session restores
  the design title and Ready immediately, even while adapter cleanup is pending.

- **The bundled VB6 language server exits quietly after a clean stop** (#2956). Restarting a
  connection or closing the IDE no longer adds an exception stack to the protocol inspector's stderr
  rows. Unexpected input closure still reports the fault.

- **Trailing omitted arguments and plain ReDim element-type changes are refused** (#2938).
  Calls ending in a comma raise "Syntax error"; `ReDim Arr(10) As String` after `Dim Arr()`
  raises "Can't change data types of array elements". Interior omissions, omitted optional tails
  without a comma, and ReDim of a scalar Variant keep working.

- **Corpus smoke checks give the test host its own startup budget** (#2934). The worker's 60-second
  preparation watchdog starts at worker entry, with a separate five-minute limit for the host to get
  there. The three-second project run limit is unchanged.

- **The held-button keep-alive test no longer depends on how promptly a loaded runner wakes** (#2931). Its calls
  now come at exact 100 ms steps of a clock the test moves, where a delay that overran the 300 ms limit on Windows CI
  once abandoned a hold the test was still keeping. The abandonment half still runs on the real clock.

- **Workspace restarts send only `exit` after `shutdown`** (#2924). Debounced folder changes and project
  imports are dropped for the retiring connection; the replacement receives the current workspace and
  import. The protocol inspector marks requests still unanswered when their connection ends as Abandoned.

- **Document requests wait for their open after a language-server reconnect** (#2920). A hover,
  folding or semantic-token request made while tracked documents are being replayed reaches the new
  connection only after its document's `didOpen` has been written.

- **Servers declaring both project import and a workspace artefact receive file-operation notifications**
  (#2915). Import replaces generation, so matching create, rename and delete notifications are no longer
  suppressed for those entries.

- **External launch breakpoint conditions explain their refusal** (#2914), naming the launch file and
  breakpoint entry in the selected language before starting the adapter.

- **Retry semantic tokens after Content Modified** (#2913). A transient server reply now retries with
  backoff so lexical colours can be replaced without an edit. Cancellation, document changes and closes,
  and connection changes stop obsolete retries.

- **A refused external debug continue or step keeps the stopped inspection** (#2912). Call Stack, the
  selected frame's Locals and the current-line mark remain visible when the adapter refuses to resume;
  an accepted resume still clears inspection.

- **A language server is asked about a document only after it has been told the document is open** (#2909).
  A code window asked for folds and semantic tokens while its server was still importing the project, or while a
  second server claiming the same document started, so the request reached the server before the document's
  `didOpen`. Such a request now waits for the open and is still answered. Each server is now opened on the document
  as soon as it has started, so a server no longer waits for a slower one's start before it hears about it.

- **Language-server questions focus their first action when opened** (#2908, #3095). Enter chooses
  that action without first clicking or tabbing to a button; Escape still dismisses the question.
  External-link consent focuses No instead, so Enter declines.

- **The licence guard finds a working Python 3** (#2897). It tries `python3`, `python` and `py -3`,
  skipping failed or silent aliases such as the Windows Store stub, and reports what it looked for
  if none works.

- **A staying hover ends when the next hover lands in another window** (#2886). Two windows could both read as under the
  pointer at once. The reply now says which window the pointer left.

- **`get_form_controls` includes controls the designer carries view-only** (#2882). Each row gives its
  name, type, position and size, with `carried: true` and a note explaining that it cannot be moved, sized
  or set. Naming one with `controlName` returns that row too.

- **File conflicts deferred in the background appear when returning to the IDE** (#2881). Activation now
  waits for the window's active state before showing the consolidated prompt, without needing another disk change.

- **Export Picture asks about replacing one file** (#2880), showing its full path and a dialog title without an ellipsis, with dedicated translations.

- **`interact` `expand` and `collapse` on a Properties row reach the row's context menu** (#2877). The menu sits on an
  unnamed wrapper directly under the row, and aiming at the row was refused with no hint. When a node has no menu of
  its own and exactly one unnamed child has one, the verb now acts on that child, and the reply says so.

- **About and the shared desktop dialogs follow right-to-left languages** (#2874). About, InputBox,
  MessageBox, Font, Color and Print opened by the IDE now take the active language's reading direction,
  so their content mirrors under Arabic and Hebrew. A running program’s MsgBox and InputBox retain their left-to-right
  layout regardless of the IDE language. About’s Latin title, subtitle, copyright and signing-key
  fingerprints keep their left-to-right reading order within the mirrored dialog, with wrapped
  fingerprint characters kept inside their bounds.

- **Language server cards keep labels and values readable** (#2865). Label columns now fit their
  contents and align values with a gap, including longer translations. State ages advance while
  the view is shown, with the timer stopped when hidden or closed (#2866).

- **External file changes preserve unsaved code after it has been applied to the model** (#2862).
  Open module and form code windows still raise a conflict after a cancelled close or another operation
  copies their edits into the model; saving those edits restores silent reloads.

- **A language server that exits immediately is reported as having exited** (#2752), with its stderr
  and exit code, even when it exits before Windows can assign it to its process job.

- **Corpus tests find the repository root by both project trees** (#2735), rather than mistaking a test
  project's `Corpus` source folder for the repository's corpus on a case-insensitive filesystem. The
  affected test projects share one root helper per project.

- **A ListView with Appearance 1 and no border runs** (#2730): every Appearance and BorderStyle combination
  uses VB6's measured client edge (2 pixels for Appearance 1, plus 1 for BorderStyle 1) for drawing, hit
  testing and mouse coordinates, so both saved corpus ListView forms run instead of refusing at F5.

- **ListView label editing uses the measured Report-view heights** (#2729): 17 pixels on opening and
  21 after typing, keeping the existing width calculation. Opening notifications with unchanged label
  text preserve the initial height. Zero padding, a thin border and vertically centred text keep the
  label readable inside both heights. The editor shares the label drawing font (Arial 11 DIP),
  avoiding clipping from a larger theme font.

- **Profile bundle reads retain their directory** (#2714). Replacing a bundle directory between reads
  no longer combines generations. A changed manifest refuses assembly with an internal retry code;
  the standalone loader is still not connected to IDE consumers.
  Windows now opens retained directories with list-directory access so their sharing restrictions
  prevent renaming the bundle or any ancestor while it loads.

- **New-project write replies identify the temporary working copy** (#2707). `set_control_property`,
  `add_control` and `set_file_content` explain what was written and that Save Project still asks where
  it belongs. Their descriptions distinguish a working copy from a pathless document, and
  `get_project_info` names projects with no chosen home.

- **Save Changes and File Conflict selected file names stay readable** (#2693). Both dialogs use the
  theme's highlight background and text colours whether or not the selected row has focus.

- **Completion applies server text edits and additional edits together** (#2670): accepting an item
  honours its replacement range and commits related edits as one undo step. A protected or invalid
  edit refuses the entire completion.

- **Profile containment test cleanup** (#2621): remove links and junctions before recursively deleting
  fixtures, and verify that their outside targets survive bundle cleanup.

- **Profile reader hardening** (#2621): cap each manifest and payload at 1 MiB, including files that
  grow during reading, refuse non-regular Linux files and non-disk Windows handles, and exclude
  Windows device names from bundle ids on every platform.

- **Profile reader Linux compatibility** (#2621): fall back to seekability checks when libc does not
  export `fstat` or the native stat layout is unsupported, preserving bounded reads and pipe refusal.

- **Profile reader macOS compatibility** (#2621): share the handle-relative, no-follow Unix walk with
  Linux using Darwin's open flags, preserve bounded reads and the seekability fallback, and report
  unsupported platforms as internal data errors rather than unhandled platform exceptions.

- **Composition tests stop their language servers after each test** (#2588). Recently closed document,
  workspace wiring and dock wiring tests now own and dispose their language registry rather than leaving
  bundled servers running until the test host exits. A source guard keeps new compositions under that owner.

- **A form with no focusable control raises its own focus events** (#2579). GotFocus follows
  Activate when shown; LostFocus precedes Deactivate when another form becomes active.

- **`scroll` no longer says a control has nothing to scroll when it draws its own scroll bar** (#2576). A running form's
  TreeView with rows out of view was answered as "nothing taller than its viewport". The refusal now says what `scroll`
  looked for. It names the control's own bar and its position, and the two routes that move it: `set_range_value` on
  the bar, and `wheel`.

- **`hover` says why a code window opened no tip** (#2574). "no tip opened" used to read the same for no language
  server, an empty answer, a slow one and a missed word. The reply now names the line, column and word at the point
  (or that it is below the text) and what the editor asked for there: each `textDocument/hover` request the capture
  recorded during the watch, with its server, sequence and outcome, or why none was asked, such as no server
  registered for the file's extension, a watch shorter than the editor's 400ms delay, Auto Quick Info off, or a paused
  program asking for an Auto Data Tip instead.

- **`CommonDialogFileResultTests` run on the headless session, like every other test that builds a control**
  (#2530). They were plain xunit tests, so they ran on xunit's own threads alongside the Avalonia tests.
  Building a `VBCommonDialog` there gave that thread a dispatcher of its own, and if that happened while the
  session was resetting the UI dispatcher for another test, that thread took the UI thread. The session's
  setup then failed and the Integration run hung. A Linux CI run showed this, with no language server
  involved.

- **The Integration suite runs its test classes one at a time** (#2530). Avalonia's headless session resets
  the UI dispatcher as each Avalonia test is set up. Any plain test that built an Avalonia object on another
  thread at that moment took the UI thread, the session's setup failed, and the run hung. With one class at
  a time, no other test runs during a setup. Full runs on Windows and WSL took no longer.

- **A code editor's language-server session posts to the UI dispatcher it was built on** (#2530). Its
  debounced change and its diagnostics arrive on pool threads. Each post used to ask `Dispatcher.UIThread`
  there, at the moment of posting. In a headless test run the UI dispatcher is cleared as each test is set
  up. So a session that one test never disposed could post during the next test's setup, make its pool
  thread the UI thread, and hang the Integration run. The session now takes the dispatcher when it's built.

- **The bundled VB6 server reports startup on its Language & Debug Servers card** (#2509). An
  informational message includes its name and version even with tracing off; file logging is unchanged.

- **Add-in signing outputs preserve existing files** (#2504). Key/trust-chain generation and
  revocation signing refuse to replace any existing output, including private keys. Failed signing
  and parity-harness writes remove only the output files created by that invocation.

- **Parity runs preserve existing output files** (#2504). The developer harness creates results,
  summaries and case files exclusively, refusing collisions instead of replacing earlier output.

- **Picture exports ask before replacing an existing file** (#2504). The question names the destination;
  declining or dismissing it preserves the existing bytes, including with scripted file-picker answers.

- **Partial-write tests cover project/group saves, package encoding and carried-file retries** (#2503).
  The tests check that a refused write preserves the destination and removes its staging file;
  carried-file saves retain their dirty state until a successful retry.

- **Language & Debug Servers refreshes its document counts after opens and closes** (#2485). A server's
  first document no longer leaves its card showing zero, including for Incremental sync servers such as
  ruff and texlab; closing a document or renaming it refreshes the count too.

- **A failed control preview no longer closes the form designer** (#2405, first slice). A control whose designer instance throws, while it is created, laid out or drawn, is logged and shown at its saved bounds with its name, failure reason and a localized view-only label; its canvas item is disabled. Converting the failed control to an inert carried block, including exclusion from property selection and verbatim saves after edits elsewhere, remains outstanding.

- **Running TreeViews scroll overflowing nodes** (#2359). Overflow bars, keyboard and wheel navigation, code selection and EnsureVisible now follow the measured VB6 viewport rules; Scroll False suppresses scrolling.
- **TreeView drawing leaves scrollbar layout alone** (#2359). Changing to a flat edge and repainting an overflowing tree no longer changes scrollbar layout during the render pass. Scrollbar arrangement also preserves the label editor host’s layout.

- **Stdio log identity tests keep their server alive through startup** (#2347). A test server now
  waits for an exit frame before writing stderr and exiting, avoiding a race with Windows job
  assignment. Each server's expected log callback is awaited explicitly, with received logs included
  in timeout diagnostics.

- **Toolbar dropdown arrows respond across their full strip** (#2328). Clicking anywhere in the
  full-height 13 px arrow strip raises MouseDown then ButtonDropDown, including beside the glyph. The strip is measured from the laid-out button’s right edge;
  a glyph extending onto the face no longer enlarges the dropdown hit target.

- **More TextBox keys reach KeyDown and KeyUp** (#2325). Letters, digits, Space,
  navigation/editing keys, F1–F9/F11/F12 and numeric keypad keys now carry the
  measured VB6 codes through the existing event queue and KeyPreview path.

- **Stepping off the end of an event handler leaves break mode** (#2320). The current-line highlight and inspection windows clear, the title returns to running mode, and Break is available again.

- **Missing project members share one localized load warning** (#2294). Forms, modules, classes, UserControls and property pages name the file as the `.vbp` does, without the host directory in the message. Their project entries remain preserved on save.

- **Moving a designer control preserves its size above 100% display scaling** (#2180). A drag no longer
  writes layout-rounded dimensions back into Width and Height; resizing starts from the declared size.

- **A control's Container and Parent can be read at run time** (#2064). Container returns the Frame or
  PictureBox holding it, or the form; Parent returns the form, including for a nested control. Both are
  objects, so their members can be read through the result. Moving a control by assigning Container is
  still unimplemented; the unexplained Timer and Data Container reads are unchanged.

- **A form keeps its saved MousePointer at run time** (#1970). `Me.MousePointer` reads the value loaded from
  the `.frm`, including `1 - Arrow` and `11 - Hourglass`, and the window shows that cursor, as assigning the
  property in code does.

- **MousePointer defaults to `0 - Default` in the designer** (#1970), matching the runtime on forms and
  supported intrinsic controls. Saving omits a default-valued MousePointer and retains `1 - Arrow`.
  Reading MousePointer on a Shape or Line raises error 438.

- **The Object Browser fills its VBA library when a language server becomes ready** (#1957). A browser
  opened before the server starts replaces its status row with built-ins without requiring VBA or All
  Libraries to be selected again.

- **Unsaved projects give language servers no invented workspace root** (#1382). Servers requiring a
  workspace launch argument wait with a reason and start when the first project save completes, without
  reopening a document. Scratch file storage never becomes a workspace or artifact root, including on
  subsequent opens and later unsaved projects.

- **Saved FlatScrollBars open without an unsupported-control warning** (#1097), while their designer
  placeholders remain view-only. FlatScrollBar and UpDown share the MSComCtl2 component library.

- **Saved FlatScrollBars are selectable in the designer** (#1097): blocks with supported properties load
  as real controls, keep their saved values and round-trip byte for byte. Unmodelled blocks remain carried;
  own property fields stay unavailable, as for RichTextBox.

- **Animation projects open without an unsupported-control warning** (#1096) for the
  top-level blocks the runtime supports. Their designer placeholders remain view-only.
  Animation shares the MSComCtl2 library with UpDown and the other Common Controls-2 controls.

- **Splitting a described declaration's trailing comment keeps its attributes** (#1037). Enter, Shift+Enter,
  paste, Insert File and `type_text` move the remaining comment after the attribute run, leaving the caret
  before it. Add-in range edits that would separate the declaration from its attributes are refused.

- **Rename can update several modules together** (#1024). Every edited member opens in a code window,
  with one undo step per module and a status message naming the module count. The whole rename is
  refused if any target is unresolved, read-only, protected or stale; edits against disk also require
  no unsaved changes. Versioned document edits are now declared and accepted from language servers.

- **VB6 build timeout message** (#979): a build stopped after 180 seconds now says so and explains that
  vb6.exe may have been waiting on a dialog, instead of blaming the project file for an empty log.

- **A Property Get, Let and Set are reached by their name** (#977). A standard module's `x = PG` read Empty with no error,
  and inside a class or form its own `Full = First & "!"` gave `"!"`. Reads, calls and assignments now reach the accessors:
  a standard module's from anywhere, bare, with parentheses or through the module's name, with parameters and array
  results, and a class's or form's own inside it, before a standard module's of the same name. A property with a Let and
  no Get is assigned to. The invalid uses raise vb6.exe's errors when they run; a Let into a property whose Get returns a
  live object, with no Let, is not measured and is refused. Measured native and p-code. With Codex.

- **A Font changed through a retained reference keeps VB6's size and stays shared** (#934). Setting an Arial
  font's Size to Integer 14 through `Set f = Label1.Font` reads back Currency 14.25, as vb6.exe gives it, and
  reaches every control sharing that font.

- **PictureBox AutoSize fits bitmap pictures in the designer** (#922, first slice). Assigning a bitmap resizes the box
  to its pixels plus its border in the same undo step: a 40 by 30 bitmap gives 44 by 34 pixels with the default border
  and 40 by 30 with none, saved as 660 by 510 and 600 by 450 twips as VB6 writes them. Loading a form, clearing its
  picture and assigning Width keep the saved or assigned size. A flat Fixed Single border or a non-bitmap picture,
  whose sizes aren't measured, refuses once as not implemented. Label and runtime AutoSize remain pending.

- **Control captions use grayscale antialiasing** (#917). Designer previews and running CheckBox and
  OptionButton captions no longer render outline fonts with jagged edges and broken-looking spacing.

- **Debug commands grey out when their handlers cannot act** (#733). Toggle Breakpoint and Run To Cursor require an active code window, and Edit Watch requires a selected watch. With the interpreter, Set Next Statement requires a code window and a paused statement, and Show Next Statement requires a paused statement. Enablement refreshes on tab, debugger and watch-selection changes; external-debugger command paths keep their existing enablement.

- **Save pickers for new forms and modules start in their saved project's folder** (#498). In an
  unsaved project, each picker after the first starts in the folder chosen by the previous picker in
  that save. The first picker's platform default is unchanged.

- **Form Editor is listed in the toolbar band's context menu** (#417). Its checkbox toggles the same persisted visibility setting as View > Toolbars.

- **User themes load without rebuilding** (#413). Place a JSON pack in the active user-data
  directory’s `themes` folder and select its filename in Options → Environment → Theme after launch.
  Shipped themes keep precedence; unreadable or invalid packs revert to Classic.
  Recovery mode (`--profile none`) skips user themes.

- **Polish tool-window translations retain their diacritics** (#350). Restored accents in 22 early
  entries, including Object Browser tooltips, project commands, properties and debugger columns.

- **Greek captions no longer show stray ampersands** (#347). Language and translation labels and
  designer and code-editor context menus omit access-key markers, following the non-Latin script
  convention. A pack guard preserves only the three keys that use literal ampersands.

- **Windows paths in language-server configuration explain their JSON escapes** (#263). Invalid escapes
  keep the parse location and suggest forward slashes or doubled backslashes; legal escapes that produce
  control characters in path fields, array arguments, and environment values warn with the field, index or
  variable name and likely intended path, leaving the value unchanged.

- **Save and Save As in a module code window write the module** (#244), including UserControls with a designer half. Both commands retain format-on-save instead of silently taking the form-only save path.

- **Numeric comparisons compare in VB6's measured pair domains** (#229), including Single/Double, Single/Long, Currency/Double and Decimal/Double. Boolean ordering treats True as -1 and False as 0.

- **Find and Replace remember the search text and options when reopened** (#81). The dialog reuses its view model, preserving replacement text, search scope and direction too.

- **Reopening a project restores its open editors and designers** (#51). Tab order and the active
  document are remembered on project close or clean IDE exit, in the user's configuration directory.
  Missing members are skipped; recovery mode leaves the saved session untouched.

- **Japanese and Chinese access keys** (#41): menu, dialog and editor labels now carry the English
  accelerator in parentheses, so Alt access keys remain available in Japanese, Simplified Chinese
  and Traditional Chinese.

- **Object Browser kind icons** (#11) now use cached, theme-tinted Fluent vector images in the
  classes, members and workspace search lists. The description and Copy Signature show the plain
  member signature without a placeholder glyph.

- **Toggle Breakpoint in the code window's context menu is enabled** (#8). It uses the same command and
  keymap gesture as the Debug menu, toggling a breakpoint on the active editor's caret line.

- **Shift+F2 opens View Definition** instead of Previous Bookmark in the default keymap (#3).
  Previous Bookmark has no default shortcut; F12 still goes to the definition.

## [0.4.0] — 2026-11-02

### Added

- **Read-only project resource reader** (#2625). Runs load the project's `ResFile32` file relative to
  its folder. The Win32 RES reader handles named and ordinal entries, counted string blocks and raw
  data, custom and bitmap resources. Multiple-language lookups are explicitly refused pending
  measurement; the `LoadRes*` intrinsic calls remain #2626.

- **`ObjPtr` supplies object identities** (#2622, first slice): Nothing returns zero, aliases share a
  non-zero Long, and different objects have different identities. These numbers support identity keys;
  they are not native addresses.

- **`StrPtr` and `VarPtr` supply String buffer and variable identities** (#2622): null and assigned
  empty Strings remain distinct, copies and ByVal parameters have separate identities, ByRef aliases
  share them, and Long, Integer, Currency and Variant array elements retain their measured steps.
  These Long numbers are identities for comparisons, not native addresses.

- **`get_process_windows` reads the windows of a program a VB6 program started with Shell** (#2591). Pass the process ID
  `Shell` returned to get each top-level window's title, Normal, Minimized, Maximized or Hidden state, bounds and
  whether it has the foreground. The processes it started are included, so a launcher that hands off still resolves.
  Only processes `Shell` started can be read, and nothing is sent to any window. Omit the ID to list what was started.

- **A hover can stay, so a snapshot shows what is drawn only under the pointer** (#2562). `hover` takes `stay`, which
  leaves the pointer on the control. Its pointer-over look, such as a flat toolbar button's hot image, and any tip it
  opened then appear in `take_snapshot`, which now draws an open tip with the window. The reply says whether the control
  reads as under the pointer, and `inspect_element` reports `isPointerOver`. The next click, drag or hover in that
  window ends a staying hover first.

- **`Width #` controls `Print #` line wrapping** (#2554). Widths from 0 to 255 use
  VB6's measured rounding and validation; items stay whole, commas wrap at the limit,
  and trailing semicolons retain the column. `Write #` remains unwrapped.

- **The tools that run, step, break and stop a program say what it printed** (#2531). `run_project`, `stop_project`,
  `continue_program`, `break_program`, the steps and `run_to_cursor` give in `printed` what the program wrote with
  `Debug.Print` since the run began, or since the last reply that reported its output. Their note says how much, or that
  it wrote nothing. Reading a program's output used to take finding the Immediate window's editor and inspecting it.

- **Partition buckets values into padded ranges** (#2526), including CLng argument conversion, a Null Number or Start giving Null, and the measured invalid-argument errors.

- **SLN and SYD depreciation functions** (#2524) return Double results matching every measured
  VB6 row to the bit, including negative SLN life and fractional SYD period. Zero SLN life and
  out-of-range SYD periods raise error 5. Named calls remain explicitly unimplemented; DDB stays
  refused because its measured precision is not yet reproduced.

- **`NPer`, `IPmt`, `PPmt` and `Rate` run measured financial calculations** (#2523), preserving
  VB6's exact Double results, signed zero and measured errors. Unmeasured argument edges refuse explicitly.

- **`Pmt`, `FV` and `PV` run measured loan and savings calculations** (#2523), retaining precision
  between the rounded base and the Double result. Unmeasured argument edges refuse explicitly.

- **`Shell` starts a program and returns its process ID as a Double** (#2522), as a function or a
  statement with an explicit measured window style. Window styles set the new process's show state on Windows; Linux and macOS accept the
  styles without changing window state. Missing programs, empty paths, folders and Null arguments
  report the measured VB6 errors.
  Unmeasured styles, omitted-style launches, non-string path conversions and other launch failures
  remain explicitly not implemented.

- **CVErr creates Error Variants** (#2520), with measured argument rounding and range checks,
  type inspection, explicit conversions and ordered Error comparisons. Print, Write, Debug.Print
  and MsgBox display Error values. Comparing an Error selector with a number raises Type mismatch
  and Resume Next runs that Case's body. Implicit numeric and string uses raise Type mismatch;
  unmeasured conversions remain explicitly unimplemented.

- **CallByName** (#2519) calls class methods and reads or writes fields and properties, including object
  properties, ByRef writeback, Optional and ParamArray arguments. Expressions and statements, including
  `VBA.CallByName`, also support Collection `Add`/`Item` and `Err.Number`. Unmeasured combinations refuse
  explicitly rather than returning a guessed value.

- **`FormatDateTime` formats dates and times in the program’s locale** (#2516), with all five named formats, date serials and strings, Empty and Null, and measured argument conversions and errors.

- **Corpus project open/save smoke checks** (#2505, open/save lane): a headless test opens each
  in-tree corpus project and projects under `HEXIDE_ROUNDTRIP_CORPUS`, saves a scratch copy through the
  real project service, and reports crashes, refusals and byte differences, including companion files.
  It retains exact before/after evidence for differing files and runs in the normal suite and CI.
  Five hand-authored demo forms now use VB6's recorded trailing spaces on block openers, resolving
  their 66 cosmetic line differences.

- **Corpus project startup and Make smoke checks** (#2505): the sweep runs bounded headless startup
  through the Standalone runner entry point and checks Make in the scratch copy, reporting completion,
  time limits, refusals and crashes per project. `VB6_TEMPLATES` joins the optional corpus roots.

- **`inspect_element` reports the mouse pointer a control shows** (#2453). Nothing did, so a program's MousePointer and
  `Screen.MousePointer` over it could not be checked in the running IDE. `pointer` gives the MousePointer by number and
  name, the pointer drawn, where it is set, and whether it is the control's own, an override above it, or a style's.

- **The status bar shows that the automation server is listening** (#2451). A Debug build started with `--server-port`
  shows `MCP :5140`, with the session after it when started with `--session`, so several sessions' IDEs can be told
  apart. Hovering shows the endpoint, the process and build directory, that anything on the machine able to open the
  port can drive the IDE, the last call, and calls refused from other sessions. A dot lights while a call runs. A
  release build has no server and no section.

- **`inspect_element` gives the text of every item a list holds** (#2450). A list makes rows only for what shows, so a
  dump saw ten of Options' 31 languages, and nothing said what the rest were called. A list, open dropdown or tab
  control now reports `items`, each one's text as `select` matches it, rows out of view included.

- **`answer_next_file_dialog` can answer a multi-select Open with several files** (#2408). `paths` names every file of
  one answer, in order, and only an Open that allows several takes them all, so Add File, and a running program's
  multi-select Open, can be driven with several. A save, or an Open that takes one file, answers it as cancelled rather
  than with its first file, and a reply says so.

- **Language servers can import the current project through a declared command** (#2363). Imports run
  after initialization and on debounced project changes, replacing generated workspace files. Reply
  notes appear in server output, failures appear as configuration problems, and open-document diagnostics
  are refreshed until the server starts requesting refreshes itself.

- **TreeView labels can be edited with a click or from code** (#2360). A click on the selected label
  opens the shared editor after the host double-click interval; double-clicks and manual-mode clicks
  do not edit. StartLabelEdit works in either mode. The editor selects the original text, grows with
  typing, and supports cancellable BeforeLabelEdit and AfterLabelEdit events and a mutable NewString.

- **`get_window_state` and `set_window_state` reach any window** (#2357). Both take the optional `window` the tree
  tools take, and act on the IDE's own window when it is omitted, as before. A running form is minimized, maximized,
  restored, moved or resized as its caption buttons and frame would do it, so its Resize and Activate run, and the reply
  waits for the program. Anything a person couldn't do is refused: a state the form has no button for, resizing a fixed
  border, or changing a disabled window or one under a modal dialog. The reply's `name` says which window was read.

- **Toolbar buttons can select images from a bound ImageList at run time** (#2334). Index and key selectors
  retain their measured types and reject missing images without changing the previous value. Unbinding clears
  button images, and bound lists reject removal and clearing. Saved Toolbars now bind their named ImageList at form load, including a list later in the file, while
  preserving the form and companion byte for byte. Empty lists raise the measured error; replacing a bound list
  clears the image selectors and resizes the buttons for 16 or 32 px images, keeping the caption-width rule.
  Bound images now draw at the measured offsets, with paint-time masking, flat hot images and disabled images.
  An index absent from the selected alternate list draws nothing.

- **Design controls on SSTab pages** (#2301). Click a caption to switch pages, draw a control onto the
  current page, or move one between pages by cut and paste. Saving maintains page lists and the measured
  75000-twip offset for hidden controls. Page switching does not add an undo entry; VB6's designer undo
  behavior has not been measured.

- **CommonDialog.ShowColor uses the IDE’s managed RGB chooser** (#2299). Flags 0 starts at black;
  cdlCCRGBInit starts at Color. OK writes the selected colour back, and Cancel preserves it, raising
  32755 under CancelError. Other colour flags and system-colour initialization remain explicitly
  unimplemented. Action 3 uses the same chooser.
- **CommonDialog.ShowPrinter uses a managed dialog** for the measured Flags 0 configuration, including
  through Action 5. OK returns Copies 1, Orientation 1 and hDC 0; Cancel preserves values and honours
  CancelError. Actual printing, native printer DCs and unmeasured configurations remain unimplemented.

- **`set_lock_key` sets Caps Lock, Num Lock, Insert or Scroll Lock on or off as programs running in HexIDE read it**
  (#2296). It exists so a StatusBar key panel's on state can be live-checked. On Windows a StatusBar reads the toggle
  the operating system keeps, which `press_key` can't change. The machine's own keyboard is untouched, and `Keyboard`
  returns a key to it. Every reply lists all four keys with their state and its source (`Set`, `Keyboard` or `Window`).
  A StatusBar on screen repaints at once. DEBUG-only, like the automation server.

- **File creation notifications reach matching language servers** (#2248). First saves and Save As to
  new files report creation after writing succeeds. Create, rename and delete senders respect server
  filters, the registry routes them across language claims, and initialize advertises support.
  Disk rename and delete hooks remain outstanding; explorer name and membership changes leave files in place.

- **A drag can hold its button between calls** (#2231). `interact click "20,20 to 100,60 hold"` stops after its held
  moves with the button still down, so `take_snapshot`, `dump_visual_tree` and `inspect_element` see what shows only
  mid-drag: the designer's draw preview, Dock's drop targets, a control's outline as it moves. A new `release` action
  lets it go, at an optional point it moves to first, with an ordinary drag's reply. While a button is held, every
  reply carries a `heldButton` note, and `click`, `double_click` and `hover` are refused. With no call for 120 s the
  hold is abandoned: Escape, then a release where it was pressed. A designer draw still places a control then, and a
  resize snaps to the grid; the note names any undo step the designer recorded.

- **View conditional branches as twinBASIC 32-bit or 64-bit** in the code window (#2154). The preview uses measured compiler constants and the known VB6 project type, leaving unknown build information ungreyed; F5 and language-server diagnostics are unchanged.

- **Code editors use a language server's semantic colours** (#2054). Full semantic tokens from the highest-priority provider override lexical colours on their ranges, with lexical colouring retained elsewhere and after an empty or failed response.

- **Preview a form without running the project** (#2003). The designer's Preview Form command opens a
  live window for checking layout, resizing and tab order without executing VB code. Closing the preview
  leaves the design unchanged.

- **Invisible controls are dimmed in the form designer** (#2002). Controls with Visible=False use a
  theme-supplied dimming mask while remaining selectable and editable.

- **The form designer can show tab order** (#2001). Enable the tab-order toggle to see each modelled
  control's TabIndex over it; a crossed-out index marks TabStop off. The overlay is read-only.

- **Reopen closed windows** (#2000). The Window menu lists the last 20 closed code, designer and tool
  document tabs for this session. Reopen Closed Window (Ctrl+Shift+T, Cmd+Shift+T on macOS; rebindable)
  restores the newest tab and its code caret. Removing a document or closing its project prunes its history.

- **Recent Edits** (#1999): a View menu panel lists the latest edited code locations with their module,
  line and preview. Select a row to return to it. Nearby edits within 10 lines replace the newest entry;
  the session keeps up to 50 locations, follows text moving above them, and drops deleted lines or removed
  documents. Closing and reopening a code tab keeps its history.

- **Parentheses coloured by nesting depth** (#1996). The VB6 code editor uses the theme's three-colour palette for matching pairs and marks unmatched parentheses. Editor → General can turn the colouring off.

- **Code-window indent guides** (#1995). Faint theme-coloured guides follow indentation, with the caret's innermost block emphasised. Turn them off in Options → Editor → General.

- **Sticky scroll in code windows** (#1994). Enclosing block headers supplied by the language server stay
  above the code while scrolling; clicking a header navigates to it. Editor → General offers an off switch
  and a maximum depth, defaulting to three headers.

- **Paste as Comment** in the code window's Edit menu (#1993). Paste clipboard lines prefixed with an
  apostrophe at the paste's indentation, as one undo step. Keymap packs can bind `PasteAsCommentCommand`.

- **An archive project's `.twin` sources grey their inactive `#If` branches** (#1691), as their compiler
  compiles them at 32-bit: its built-ins as measured on beta 1024, a call to a VB function reading 0, and the build
  type from the project's settings. A branch on something the archive does not record, such as the build number,
  stays ungreyed rather than guessed.

- **Window frame inspection and snapshots** (#1595, #2182). `inspect_element` reads native Windows style masks,
  and `take_snapshot` accepts `includeFrame: true` to capture the whole window, caption and border included, as
  Windows renders it, so a window covering it is not in the image, with its open popups drawn over it. Should
  Windows render nothing, the rectangle is copied from the screen and the note says how much of it other windows
  cover. Unsupported captures explain why instead of returning a client-only image: a minimized window is told to
  restore it with `set_window_state`, and a refusal no longer describes an image it never took.

- **`Controls.Add` and `Controls.Remove` run** (#1556), as vb6.exe runs them: a control made at run time from its class
  name, at its class's size, hidden, in the form's font, into the form or a Frame or PictureBox, and taken out again
  with everything it holds. Every refusal is vb6.exe's, measured.
- **A control held in a form's `WithEvents` variable raises the variable's handlers** (#1556), after its own and the
  one set last first. That holds for a design-time control too, where the variable heard nothing before.

- **Token scanning before commits and in CI** (#1224). A pinned, checksum-verified gitleaks binary
  scans pull-request commits with redacted output. Its publisher checksum is pinned in CI, and
  new-branch pushes scan only commits since their merge base with main. Contributors can enable a
  staged-change hook that blocks commits on findings or a missing scanner; default rules remain enabled
  without broad exclusions.

- **Inactive conditional branches are greyed in the code window** (#1113). A selector after the Procedure box
  previews VB6, VBA 32-bit or VBA 64-bit constants. It appears only in modules with `#If`, defaults to VB6,
  and stays in that window for the session. It changes neither F5 nor language-server diagnostics.

- **Managed class libraries named by a project's references** (#1107). The shared library model now
  supplies class factories and enums as well as controls. Referenced GlobalMultiUse classes are created
  on first use, shared until Sub Main returns, and resolved in reference order behind project procedures
  and ahead of VBA. `New` and `CreateObject` make separate managed instances; unknown libraries keep
  their existing behaviour.

- **The Components dialog adds an in-box control library to a project** (#1103). It lists MSCOMCTL.OCX and
  COMCTL32.OCX under VB6's own descriptions, and writes or drops their `Object=` lines where VB6 does. The toolbox then
  offers the library's ProgressBar, and placing one declares the library in its form's header. Unchecking a library a
  form uses is refused with VB6's message.

- **RichTextBox RTF groundwork** (#1100): an internal document reader and writer reproduces
  the measured empty, plain-text and formatted Arial/Courier New RTF shapes, with character formatting,
  font/colour tables, ANSI escapes and tabs. Paragraph formatting retains alignment, indents, tab stops and the measured bullet groups.
  CR LF text writes paragraph breaks; selection output reproduces the measured empty and single-format
  documents with reduced tables. Unsupported RTF and unmeasured selection output are refused rather than flattened. A minimal RichTextBox form now runs: code can load RTF, edit its text and selection, apply character formatting and paragraph alignment, and read TextRTF or SelRTF back. The default member is TextRTF. The measured RichTextBox form and RTF companion now round-trip byte for byte. Inline TextRTF moves to the companion, single-line boxes keep their first paragraph, and toolbox placement seeds the control name. Saved own properties are carried without editable designer fields; unsupported inline RTF keeps the designer read-only. A first input/drawing slice accepts typing, Enter and Backspace with the measured key/selection/change order, respects saved ReadOnly/MaxLength and protected text, and draws character formatting with inverse selection. Click/double-click selection, the measured Select All/tab/alignment shortcuts, plain-text copy/paste, Undo and caret scrolling now work. Saved background, disabled text/background and flat/inset borders now draw. Enabled works at runtime; Appearance and BorderStyle read their saved values and reject writes with error 383. Scalar SelColor reads, other runtime members, unmeasured mouse-selection edges, formatted clipboard transfer and paragraph drawing remain unimplemented.

- **RichTextBox keyboard selection** (#1100): Shift navigation includes paragraph breaks and the hidden final break; command arrows follow the measured punctuation word stops, and plain arrows collapse a selection to the pressed side. Wrapped vertical and non-ASCII word endpoints remain refused.

- **RichTextBox runtime editing limits** (#1100): Locked and SelProtected now control real input
  while allowing code edits. MultiLine and ScrollBars read saved values and reject runtime writes.
  MaxLength supports the recorded limits, truncates assigned Text and drops SelText appended at a full
  limit; unmeasured RTF truncation and other limit edges remain refused.

- **MaskedEdBox runtime foundation** (#1098): MSMask's measured library identity and 66 type-library
  constants, plus a runtime component for code-assigned mask text, prompt-free readings, default Text
  reads, selection reads and Change dispatch. Keyboard input now inserts, removes and navigates across
  mask literals, with measured key event order and ValidationError dispatch. The measured `##-##` SelText
  writes insert, truncate overflow and reset the caret to zero. Clipboard shortcuts now copy/cut with
  ClipMode and paste with measured insertion, skipped characters, truncated overflow and validation.
  Saved forms now retain VB6’s property order and duplicate OLE modes, always write PromptChar, omit Text,
  and preserve an unedited save. Formatting, toolbox placement, designer support and runtime loading
  of saved own properties remain unfinished.

- **DTPicker's date object model** (#1094, first slice): preserved minimal MSComCtl2.DTPicker blocks
  can run with Value, date parts, ranges, checkbox Null state and format settings. Input, drawing
  and editable file persistence remain pending.

- **DTPicker calendar colours** (#1094, part A continuation): calendar colours now read their measured system defaults as Longs. Recorded MousePointer
  and OLEDropMode values, numeric dates, default Value access and part-conversion errors are supported;
  minimal carried blocks are labelled view-only in the designer.

- **MSCOMCT2.OCX is recognised as an in-box control library** (#1093 prerequisite). Project > Components
  can select its reference under Microsoft Windows Common Controls-2 6.0 (SP6). UpDown, DTPicker,
  MonthView, Animation and FlatScrollBar are catalogued; their implementations are tracked separately.

- **UpDown's runtime object model** (#1093, part A): an unbound `MSComCtl2.UpDown` on a form runs,
  and code can set its range and value and bind a TextBox or Label buddy. Value assignments raise Change
  even when the value stays the same; reversed ranges, buddy synchronization and binding geometry follow
  the VB6 measurements. Editable file persistence remains for part C.

- **UpDown mouse input and drawing** (#1093, part B): spin buttons step on press, repeat while held,
  and raise UpClick or DownClick after MouseUp, including a release outside the control. Increment
  snapping, reversed ranges, wrapping and synchronized buddy text follow the measured VB6 behaviour.
  Vertical and horizontal buttons render with disabled arrows; Up moves focus to the preceding control.

- **UpDown saved forms** (#1093, part C): saved range, orientation and buddy bindings load without
  changing the file's geometry, including a buddy declared later in the form. The original control
  blocks survive saving and form edits verbatim and remain read-only in the designer. The toolbox
  offers the measured 255 × 750 twip default.

- **SSTab runtime pages** (#1090): minimal SSTab blocks run as containers, and programs can switch tabs,
  edit indexed captions and flags, and observe page positions, TabStop changes and Click(PreviousTab).
  The remaining object-model members are still outstanding; unsupported members
  refuse explicitly.

- **SSTab saved pages** (#1090): VB6-designed forms load their page lists, captions and implemented
  properties, including HIMETRIC dimensions and the tab-zero load quirk. Both measured saved forms
  round-trip with their companion pictures; extender edits retain the measured property order and
  saved page lists and flags, and TabHeight is always written. Designer edits remain read-only until
  page membership can be maintained.

- **SSTab tab strip** (#1090): running forms draw captions and tab rows, bringing the active row
  forward. Style controls caption widths and active bolding; TabHeight, TabMaxWidth, hidden-tab gaps,
  horizontal clipped side captions, wrapping and the focus rectangle follow the measured behaviour.
  Appearance/picture binding and the saved-state designer preview remain for later slices.

- **SSTab input** (#1090): caption clicks switch pages between MouseDown and MouseUp, with
  Click reporting the previous tab. Arrow keys and Ctrl+Tab switch while the SSTab has focus;
  Alt caption access keys switch from page controls and focus the SSTab. Disabled captions take
  focus without changing pages, and page clicks do not raise Click.

- **TabStrip collection groundwork** (#1089): an internal Tabs/Tab model reproduces the measured
  case-sensitive keys, rounded indexes, insertion and removal selection rules, and code-driven
  BeforeClick/Click cancellation.
- **TabStrip interpreter binding** (#1089): a form holding an MSComctlLib.TabStrip can run,
  add tabs and switch selection from code. Tab properties, scalar tags and
  integer/Boolean strip properties are reachable; code BeforeClick cancellation still raises Click.
  Unsupported members remain refused.
- **TabStrip keyboard selection** (#1089): Left, Right, Home and End select tabs through BeforeClick
  and Click; cancelling an arrow-key selection keeps the old selection and suppresses Click. Alt plus a caption's
  mnemonic selects its tab and takes focus.
- **TabStrip mouse selection** (#1089): MouseUp sees the new selection, and cancelling BeforeClick
  still raises Click. Selected-tab and right clicks skip BeforeClick; Style 1 MultiSelect supports plain
  and Ctrl clicks. Double-clicks raise a second MouseUp and Click without MouseDown, and client-area
  clicks raise nothing.
- **TabStrip top-row drawing** (#1089): selected tabs appear raised, selected buttons pressed, and flat
  buttons support separators. Caption mnemonics are underlined; disabled tabs draw like enabled ones.
  Other layouts and TabStyle 1 drawing remain refused.
- **TabStrip saved files** (#1089): measured property bags round-trip with VB6's property order,
  typed tab images and the mandatory Tabs block. A missing ImageKey for ImageVarType 8 refuses the
  whole form. Saved scalar properties and plain tabs load at run time, with tab sizes converted from
  HIMETRIC; saved ImageList/Font runtime loading remains refused.

- **The Toolbar's runtime model** (#1088): MSComctlLib.Toolbar now loads with its measured scalar defaults,
  Style and TextAlignment validation, and size assignments that leave its size unchanged. Runtime Buttons and
  ButtonMenus now support collection operations, scalar properties and measured errors. Measured single-row
  geometry supports the probed Alpha caption, separators and placeholders, repositioning
  buttons after collection, visibility, style and placeholder-width changes. Arbitrary caption sizing,
  ImageList binding remains unimplemented. Runtime buttons now draw their captions, check/group
  values, separators, placeholders and dropdown arrows without images.
  Toolbar clicks now raise the measured mouse/Click/ButtonClick sequence, update check/group values,
  suppress ButtonClick for an already pressed group button, and open dropdown menus with ButtonDropDown.
  Menu activation raises ButtonMenuClick alone; double-click's second press raises ButtonClick alone.
  The VB6-saved Toolbar form and ImageList companion now have byte-for-byte preservation coverage,
  including a save after editing the form's caption. Configured Toolbar blocks remain carried verbatim;
  designed top-level bars now load the measured button/menu properties at run time, including numeric
  image indexes, tooltips and twips placeholder widths. ImageList binding and designer property-bag editing
  remain unfinished.

- **StatusBar drawing and events** (#1087, part B): panels draw their text and borders, key indicators grey out while off, and Simple style displays SimpleText. PanelClick and PanelDblClick follow VB6's measured mouse-event order, for either button, with no panel events in Simple style and no events on the size grip. Native file persistence and panel pictures remain for part C.

- **The StatusBar object model** (#1087, part A): Microsoft Windows Common Controls 6.0 offers a StatusBar in the toolbox, with Panels, a panel's default Text member, measured collection errors and fixed Width/MinWidth rules. Drawing, events, layout-derived values and native file persistence follow in later parts; unmeasured members refuse explicitly.

- **StatusBar spring layout values** (#1087, first part B slice): panels share spare width above their minimums, reserve the size grip, and keep fixed widths when they overflow. Count and panel Index now return the measured Integer type. Drawing, pointer events and nonempty Contents sizing remain for the rest of part B.

- **StatusBar saved panels** (#1087, first part C slice): saved panel values load with HIMETRIC widths, and the measured forms and picture companions save byte for byte. TextSave snapshots and panel picture records are preserved.

- **StatusBar panel pictures at run time** (#1087): saved bitmap and icon pictures can be read, assigned between panels or loaded from a file with LoadPicture, drawn beside the text, and cleared with Nothing. Saved panel blocks retain their original bytes; unmeasured picture members refuse explicitly.

- **TreeView programs can build and walk a tree on a form** (#1086). MSComctlLib.TreeView owns its
  Nodes collection, with measured placement, navigation, subtree moves/removal, Integer count/index
  wrapping, expansion, selection, checkbox resets and independent root/child sorting. Code can read and
  write Style, LineStyle, Indentation, LabelEdit, HideSelection, Checkboxes, Sorted, SelectedItem and
  PathSeparator. Runtime trees draw their visible labels, lines, expansion buttons, checkboxes and
  selection, following Style, LineStyle and Indentation. Mouse and measured keyboard input now
  raise node, expansion and click events, including SingleSel ordering and code-driven expansion.
  Native TreeView forms now save their own properties in VB6's order, preserving HIMETRIC Indentation,
  ImageList references, Font and OLE settings, with the saved form and companion reproduced byte for byte.
  Owned values remain unavailable for designer editing. ImageList binding, label editing and remaining
  runtime members follow later.

- **ListView begins its object model** (#1085): MSComctlLib ListViews now expose ListItems and item text, keys,
  selection and checkbox state, including VB6's first-item selection and retained SelectedItem pointer. ImageList binding,
  mouse input, label editing and file persistence remain for later slices.

- **ListView begins keyboard interaction** (#1085): Down and Home select items, Ctrl+Down moves only
  the focus, and Space toggles a focused checkbox before raising ItemCheck and ItemClick.
  Mouse input, label editing and file persistence remain for later slices.

- **ListView upward keyboard navigation** (#1085): Up selects the previous item and raises ItemClick;
  Ctrl+Up moves focus without changing the selection or raising ItemClick.

- **ListView columns, sub-items and sorting** (#1085): the measured object model now includes ColumnHeaders,
  ListSubItems, SubItems, control properties and FindItem. Sorting preserves case-only ties and defers newly
  added sorted items until the dispatcher turns at DoEvents. ImageList binding and files follow separately.

- **ListView draws its four views** (#1085): item text, Report headers and subitems, selection and focus,
  and checkboxes now render. Report columns support alignment, grid lines and full-row selection. ImageList
  icons await #1083; mouse input, label editing and saved files follow separately.

- **ListView mouse interaction** (#1085): labels select items with ItemClick, checkboxes raise ItemCheck,
  and headers raise ColumnClick alone. Right-click selects and raises Click; Ctrl/Shift selection and
  double-click event order follow the measured VB6 behavior. Label editing and saved files follow separately.

- **ListView label editing** (#1085): StartLabelEdit and automatic selected-label clicks open an inline editor.
  BeforeLabelEdit and AfterLabelEdit can cancel; changed Enter commits after the handler, while Escape and
  unchanged Enter leave the label alone. Navigation now raises KeyDown before item events and KeyUp afterwards.

- **ListView begins loading designed properties** (#1085): text-only saved controls load their scalar state,
  font name and size, and flat columns with HIMETRIC widths. Missing lines use the measured file defaults,
  and renamed properties follow VB6's file names. ImageList bindings and file writing remain refused.

- **ListView saves preserve designed controls** (#1085): saved property runs and columns round-trip with their
  binary companions, and designer geometry, name, tag and visibility edits keep the carried data intact.
  The designer shows the control name and optional checkbox. Own-property and column editing remains unavailable.

- **MSComctlLib ImageList** (#1083): the picture collection supports indexed and keyed lookup, insertion, removal, tags and enumeration. VB6's saved BMP/ICO images and their `.frx` records survive a save byte for byte. The toolbox places the invisible control at its measured size; native handles, drawing, overlays and icon extraction remain explicitly not implemented.

- **Tests and a spec for selection at an unterminated folded member attribute run** (#1019).
  Pin the retained behavior: Select All includes the run but leaves the caret at the declaration's end;
  select-to-document-end stops there and leaves the run out.

- **Named-pipe language-server stdout is captured** (#724) as its own `StandardOutput` kind, alongside
  stderr and exit codes in the Protocol Inspector and `list_lsp_messages`, including startup failures.

- **Unsaved work survives a crash** (#499). While the IDE runs it keeps a private copy of every unsaved document,
  outside the project and its sidecar. After a crash, a kill or a power cut, the next start offers it back. A project
  that was never saved is offered at start; a saved one when it is opened, matched by its path or, once the project
  has moved, by its project file. Restored work comes back unsaved, with the files on disk untouched, and the dialog
  names any file changed since the copy was taken. File → Recover Unsaved Work lists whatever is still waiting.
  [`docs/crash-recovery.md`](docs/crash-recovery.md) has the details.

- **Add-in capability declaration proposal** (#459): draft vocabulary, signed manifest field,
  legacy-manifest alternatives and contracts for consent and disclosure, awaiting security review.
  No add-in behaviour changes yet.

- **Language servers can request generated workspace files** (#455). Per-server, per-workspace consent
  is resettable in Options; existing files are protected by recorded content hashes and paths are checked
  through links. The first provider generates clangd compilation databases from carried C/C++ files and
  compiler arguments. Material project changes regenerate the file; watched-file notifications await #456.

- **Find searches the current project by default** (#372), including closed files and unsaved edits in
  open editors. Current Procedure and Selected Text join Current Module and All Open Documents;
  All Projects appears for a loaded project group. The dialog names the current project, structural
  scopes use the document's language server with a whole-document fallback, and Replace All asks
  before changing matches across files.

- **Preserved project items are visible** (#44). Project Explorer shows missing files and unsupported
  UserDocuments with distinct overlays and localized labels, retaining their paths and project-file entries.

### Changed

- **A `dump_visual_tree` reply with an empty tree says why** (#2725): the window holds no controls, with a pointer to
  `take_snapshot` for what is drawn on it, or `interactiveOnly` left out so many parts that show, with how to see them.

- **Replies around a running program's waits say three things a caller used to guess** (#2720):
  - a handler found running, at a MsgBox or paused at `Stop`, that the action or `continue_program` let finish: `(Command1_Click finished)`;
  - a form the program opened, by its name, with its caption where that differs: `the program opened Form2 ("Second")`;
  - which `window` reaches a window that holds a handler: `window "Question" reaches it`.

- **A Make run through `invoke_menu_item` says what it made, or why it made nothing** (#2671). The reply used to say
  only "Invoked". It now waits for Make to finish:
  - when Make wrote a program, it names the program and the project beside it, with their sizes, and says whether the
    program wrote over a file that was already there;
  - when it wrote nothing, it says why, such as a missing standalone runner, a cancelled dialog or a form HexIDE can't
    write as it was read, and whether a message box saying so is open;
  - a Make waiting at a save dialog that no answer was armed for is reported as that, at once.

- **`open_file` says when its caret is where `type_text` would be refused** (#2578). A caret put in a form's header or a
  member's Attribute lines now comes with a note naming that part and the nearest place that can be edited, by line,
  column and offset. The refusal from the next `type_text` used to be the first a caller heard of it.

- **`take_snapshot`'s reply gives the coordinate mapping with its own numbers** (#2565). A new `units` field maps
  `inspect_element`'s `boundingRect` into the image and the inline copy, and `pathNote` says each call writes a new file
  that nothing deletes. The description gave the formulas for a caller to fill in, and is now within its budget.

- **ParamArray forwarding with empty parentheses is covered by interpreter tests** (#2532).
  `T a()` already passes one element holding a copy of the array; the tests pin that shape and
  show that writing through the callee's element leaves the caller unchanged. The language
  inventory and interpreter spec now describe this supported case.

- **Absent language-server hover results explain their origin at debug level** (#2302): a missing
  connection, incomplete initialization, unavailable capability, or the server returning null. The
  notification-flood test includes client logs and server receipt in its failure diagnostics.

- **CI keeps evidence when the macOS runner runs out of memory.** A watchdog records free memory and the largest
  processes during the macOS test steps, and ends a run that is about to starve the runner, so its log survives. The
  ViewModel tests also name any test still running after two minutes (#2128).

- **`hover` reports where an opened tip is** (#1303). A tip closes when the hover ends, so no snapshot could show where it
  had opened. The reply now gives `tipBounds`, the tip's x, y, width and height in the window's device-independent units,
  as `inspect_element`'s `boundingRect`, and its offset from the point hovered. `hover`'s move through the window's input
  is now measured live on Windows and Linux: toolbar tips, quick info and Auto Data Tips, a disabled button, and the real
  mouse afterwards.

- **Toolbar designer persistence coverage** (#1088): a headless regression verifies that carried Toolbars
  offer no Properties-window edits, and that a surrounding form edit survives save and reload with the
  Toolbar blocks and companion bytes intact. Toolbar scalar properties and Buttons remain view-only
  until their property bags can be written faithfully.

- **Image Click coverage now pins VB6’s measured hit area** (#861): real pointer input tests cover an empty Image’s centre and far corner, a point past its edge, and Image versus Frame dispatch inside a Frame. The existing runtime behaviour already matches these measurements.

- **Documented the Linux program-locale limitation** (#798): separate `LC_TIME` and `LC_NUMERIC`
  overrides are not applied to date and number parsing and formatting. Runtime behaviour is unchanged.

- **CI cancels a pull request's superseded run when a newer push arrives.** Each push used to start a full run while the
  older one kept going, and superseded runs held the few macOS runners the whole queue shares. Pushes to a branch are
  never cancelled, so every commit on main is still built.

- **A hung test in CI fails its step after 30 minutes, and keeps its log.** Every test step in `build.yml` now
  has a timeout. A hang used to hold its job for GitHub's six-hour default, and cancelling the job to free the
  merge queue threw its log away, so nothing said which test hung. `WorkflowActionTests` checks that every
  test step keeps one.

- **twinBASIC and RDCore may be named anywhere in the tree, with attribution.** The hygiene check no longer limits
  either to a list of agreed files. The README carries their attribution, and the check fails if it goes missing.
  Every other third-party project is still named a file at a time (#2071).

- **Two PRs that each add a line to the fidelity oracle's index now merge without a conflict.** The index takes one line
  per subject at its foot, so any two PRs that both measured something collided there, though keeping both lines was
  always the answer. `.gitattributes` now merges that one file with git's built-in `union` driver.

### Fixed

- **Shell's quoted-program test retries temporary-directory cleanup** (#2741). A copied helper executable
  briefly held open after exit no longer fails the test; persistent access or I/O failures leave the
  directory for the OS temp cleaner.

- **Hover tests wait for the tooltip state they assert** (#2740), with a five-second bound and timeout
  diagnostics naming the condition, elapsed time, open state and tooltip content, instead of assuming
  the runner finishes within a fixed delay.

- **What `type_text` writes into a TextBox is drawn at once** (#2737). In its default mode, a write into a focused box,
  such as the Find dialog's, left the box drawing its previous text, though it held the new one and the app acted on
  it, so a snapshot showed the box empty. The write is now committed in the order the TextBox's own typing uses.

- **Make's question before replacing an existing archive is reported** (#2718). While Make asks, the reply to
  `invoke_menu_item` says so within about a second, naming the archive, where it used to wait 60 s and say Make was
  still writing. The `interact` that answers the box reports what Make then did. A No is reported as declining to
  replace the archive, where it read as a cancelled save dialog.

- **The Find dialog's boxes are named by their captions** (#2717): Find What, Replace With and the Search scope list now carry
  their localized caption, without the access-key underscore, as their accessible name. A screen reader announces which box
  it is, and automation reaches the Find What box as `Edit[Find What:]` rather than by position.

- **A `window` name shared by a dialog and the message box over it reaches the box** (#2712). The Find dialog's
  message box has the dialog's own title, so `window: "Find"` was refused with advice to name one by a title only it
  has, which neither has. The name now reaches the window on top, as a person can use only that one, and the dialog
  again once the box closes. Two windows of one name side by side are still refused, and the refusal now says which
  of them `auto` reaches.

- **Code-window selections now reach Find and add-ins** (#2711). Selecting text with the keyboard or mouse keeps the view-model in step, so Selected Text searches use the selected span and the add-in API reports it.

- **The Locals window and `get_locals` type a row as VB6's Locals window does** (#2700), from hexide-int's measurements of
  `vb6.exe`:
  - **A live object** reads as its declared type, then its class: `Object/Class1`, `Class1/Class1`, or
    `Variant/Object/Class1` in a Variant. A control under `Me` reads `Timer/Timer`, a Timer's `Parent` `Form/Form1`, and
    an `Item` row `Variant/Object/Timer`.
  - **`Nothing`** reads as the declared type alone, and a Variant's value as `Variant/String` or `Variant/Empty`.
  - **An array** is named without parentheses and typed by its element type and bounds, as `Class1(1 to 2)`.
  - **A class instance's variables** are sorted by name, Private included.
  - **A standard module** is listed by its name, typed `Module1/Module1`, with a `<No Variables>` row when it has none.

- **Options accessible names omit label colons** (#2680). The sticky-scroll depth spinner now has its
  row's localized name, and spinner buttons use numeric increase/decrease wording in Czech, Danish,
  Dutch, Finnish, German and Indonesian.

- **Saving a new project asks where to save its scratch forms and modules before the project file**
  (#2678). Save Project As and the first Save Project now write members at the chosen destinations,
  rather than leaving the project pointing into TEMP. Cancelling any picker writes nothing, and
  scratch files no longer read as saved.

- **Automation edits to a new project persist to its scratch files without opening a save picker**
  (#2678). Explicit Save commands still ask for a permanent destination.

- **Formatting and auto-close follow the editor’s Tab Width** (#2669). Formatting requests, including
  format-on-save, send the configured width and use spaces like the editor. Enter after a block opener
  indents the body by that width and keeps the closer aligned with the opener.

- **Unset optional LSP members are omitted from JSON** (#2668), including formatting's
  `trimTrailingWhitespace` and initialize's `foldingRange` capability. Members whose protocol types
  allow null retain it, and explicit values are preserved.

- **Picture properties can be loaded in the designer** (#2653). The Picture, Icon, DragIcon and MouseIcon
  rows now have an ellipsis button opening the IDE file picker. Pictures accepted by the existing reader
  replace the old picture as one undo step and save in the form’s companion file; unreadable files are
  refused without changing the old picture.

- **Unedited files brought in with Add File no longer ask to save when removed** (#2644). Forms,
  modules, classes, UserControls and property pages now establish the same unchanged baseline as
  members loaded with a project.

- **Signature help marks the active parameter in bold** (#2632), preserving the label's optional-parameter brackets instead of adding misleading brackets of its own.

- **ErrObject assignments and creation match VB6** (#2627). Assigning a Collection to `As ErrObject`
  raises 13 and preserves its reference; `New ErrObject` raises trappable -2147221164,
  "Class not registered", instead of a compile error.

- **`Mid$`, `MidB` and `MidB$` statements run** (#2623). Byte writes preserve untouched UTF-16 bytes,
  including writes across characters. `Mid` and `Mid$` raise error 94 for a Null target or replacement.

- **Pointer identities no longer enlarge every interpreter value** (#2622): String buffer identities
  share the value's existing payload slot, restoring the stack footprint used before `StrPtr` and
  `VarPtr` were added while preserving their identity relations.

- **Signature help keeps a trailing list highlighted for every argument past it** (#2599), as in `Array`,
  `Choose` and `Switch`. An extra argument to any other function still marks no parameter, since VB6 refuses it.

- **Serialization requirements are visible to OpenSpec** (#2587). Move the trailing requirements above
  Out of Scope without changing their content, and guard every live spec against requirements outside
  its Requirements section, reporting the file and line.

- **InputBox buttons follow the IDE language** (#2586), using the same OK and Cancel translations as the other runtime dialogs.

- **A line number or label on `End Sub`, `End Function` or `End Property` works** (#2561). `90 End Sub` stopped the module
  loading, and `Done: End Sub` read `Done` as a call. A `GoTo` to one now returns from the procedure, with the value a
  Function had, as vb6.exe does, measured native and p-code.

- **TreeView SetFocus, Move and ZOrder reach the shared control implementations** (#2557).
  Remaining method refusals name the member and its tracking issue, #1086.

- **Classes with `VB_PredeclaredId = True` have a default instance** (#2555). The class name creates it
  on first use, recreates it after `Set Class1 = Nothing`, and holds it until the program ends.

- **Lock and Unlock run instead of stopping the program** (#2553). Whole-file and record ranges
  prevent another file number in the program from reading or writing locked records; Close releases
  the locks. Both parsers now accept an omitted range start, such as `Lock #1, To 4`.

- **App file logging runs** (#2552). `StartLogging`, `LogEvent`, `LogMode` and `LogPath` follow the
  measured VB6 file output and mode values, including mode 18 disabling logging without overwriting.
  Default and NT logging deliberately write no Windows event, avoiding administrator-only event-source
  registration on the developer's machine.

- **App.HelpFile, App.StartMode, App.TaskVisible and IMEStatus are available** (#2551). The application
  properties retain measured types and writable values; IMEStatus reports Long zero without an IME.
  Unmeasured project help files and assignment conversions are refused explicitly.

- **Conditional-compilation greying tests wait for evaluation to finish** (#2533), with a ten-second
  upper bound instead of assuming the debounce has completed after 350 ms on a loaded machine.

- **A line number or label on a closing line works** (#2529). `30 Next`, `30 End If`, `40 Case Else` and the rest
  were syntax errors, so a module numbered on every line did not load, and `Skip: Next`, the usual way to go round a loop
  early, read `Skip` as a call. Now both parse, and a `GoTo` to such a line does what vb6.exe does, measured native and p-code:
  from inside, the block ends as if it had run to its end; from before, an If, Select Case or With is skipped and a Loop or
  Wend tests its condition. A `GoTo` from outside a For loop to its `Next` is refused, since vb6.exe hangs on it.

- **`Erl` runs** (#2528). An error handler that reported the line number, as numbered production code does in nearly
  every handler, stopped the run, so a handled error became a fatal one. `Erl` now answers as vb6.exe does, measured
  native and p-code: the line number at or above where the error was raised, in source order, in the procedure that
  trapped it, cleared where VB6 clears `Err` itself. A number on a closing line such as `30 Next` still stops the module loading (#2529).

- **Error handlers can read Err.HelpFile, Err.HelpContext and Err.LastDllError** (#2527).
  Raise accepts help arguments and supplies the measured default help topic; Clear resets the help fields.
  LastDllError is a read-only Long fixed at zero while Declare calls remain unsupported.

- **Reset closes every open file and flushes buffered writes** (#2521). `FileAttr` now returns the
  measured Output, Append, Random and Binary modes as Long values, with the measured argument and
  closed-file errors. Input mode remains explicitly unimplemented pending a VB6 measurement.

- **`LSet` and `RSet` justify String variables and Variants holding text or an Integer** (#2517).
  They preserve the target's current length, pad with spaces and keep the leftmost characters when
  truncating. A Null source raises error 94 and leaves the target unchanged. Fixed-length String
  declarations and UDT copying remain unimplemented.

- **A held button is abandoned after its idle limit even when the timer fires early** (#2514). A timer could fire a
  few microseconds before the clock said the limit had passed. The check then kept the hold, and nothing armed the
  timer again, so `click … hold` stayed held until the next tool call. The check now arms the timer again for the time
  left. This was also the intermittent timeout in the held-button idle test.

- **`match: "TextEditor"` finds the Immediate window's editor, and `inspect_element` reads its text** (#2513).
  `dump_visual_tree`'s description promised the first, but the editor was folded out of the tree, so a caller reading a
  program's `Debug.Print` output found nothing and could not tell an empty window from an unreachable one. The editor
  is now the node `…/None[Immediate.Editor]`, labelled with the window's name, and its `value` is the window's text,
  with `isReadOnly` beside it. A code window's editor still leaves its file to `get_file_content`.

- **Corpus smoke checks locate the repository on Windows** (#2505): root discovery now requires both
  `IDE/` and `LspServer/`, so the test source folder `Corpus/` cannot be mistaken for the in-tree corpus.

- **Corpus smoke saves account for measured reference-path rewrites** (#2505): expected bytes make
  same-drive reference paths relative, with each applied change listed in the report. Companion file
  paths compare using the host's case rules, avoiding false differences for VB6 template member names
  on Windows and macOS. All other byte differences still fail.

- **Make asks before replacing its derived project archive** (#2504). The question names the existing
  `.dll`; declining leaves both the archive and executable untouched. Saves use unique staging names,
  preserving user files at the former `.tmp` and `.hexide-tmp` paths.

- **Conversation exports preserve earlier files** (#2504). The Protocol Inspector asks before replacing
  either the messages or its derived manifest, and MCP exports use a fresh temporary directory per call.
  The file-safety audit records the remaining command risks and VB6 prompt measurements still needed.

- **Project and carried-file saves, Make outputs, exports and project sidecars flush before replacing
  each destination** (#2503). They share one writer that stages bytes in a unique sibling file and
  attempts cleanup after a refused write. Make keeps the runner's Unix permissions. External VB6
  compiler output still needs a measured staging contract.

- **Save-failure regression tests use portable failure injection** (#2503). Sidecar migration
  retries are tested through the atomic writer, and replacement-refusal assertions accept
  both I/O and access-denied errors while checking destination preservation and cleanup.

- **Forms terminate in project order at a run's end** (#2497), with the newest instance first within each form, as measured on VB6, instead of following instance creation order.

- **The `Forms` collection runs** (#2496). `For Each f In Forms: Unload f: Next`, the usual way a program with several
  forms closes them all from its main form's Unload, stopped the run as the program ended. `Forms`, `Forms.Count` and
  `Forms(i)` now answer as vb6.exe does, measured native and p-code: the loaded forms in the order they loaded, a For Each
  that walks the forms held when it began, and `Unload Forms(i)` by index.

- **A declared array passed as `arr()` passes the whole array** (#2474). Calls and expressions
  retain ByRef sharing and ByVal copying; `v()` on a Variant holding an array is refused with VB6's
  "Expected Sub, Function, or Property" error when the statement runs.

- **A procedure declared with a `ParamArray` runs.** Every call to one stopped the program with "ParamArray parameters are
  not yet supported", so a `Sub Log(ParamArray args())` or a `Function Max(ParamArray v())` never ran. The procedure now
  gets its remaining arguments as a Variant array from 0, and each element is its argument ByRef, so a store through one
  reaches the caller's variable, converted to its type, as in VB6.

- **The stdio process lifecycle test tolerates a server exiting during its Linux process check** (#2461).
  A disappearing `/proc` entry now counts as the process being gone rather than failing the test.

- **`type_text` types into a control that takes typing itself** (#2460). In keyboard mode, a running form's RichTextBox
  was refused as having no text surface, because the check went by the control's class. A control that takes focus is
  now sent the keys as a person's keyboard sends them, and the reply says if it took none of their text.

- **Saving an ActiveX EXE adds a missing `Retained=0` in VB6's measured place** (#2459), between adjacent `Unattended=0` and `ThreadPerObject=0` lines. Existing values, other project types and unmeasured layouts are preserved.

- **`get_window_state` says what its numbers measure** (#2454). It gave `x` and `y` in screen pixels and `width` and
  `height` in device-independent pixels, with nothing to say so or which edge `x` and `y` were. The reply now adds
  `scale`, the window's `outer`, `frame` and `client` rectangles in device-independent pixels, and a `units` line
  saying which is which.

- **Options lists expose their localized labels to accessibility and automation** (#2449). Language,
  Region, Theme and Keymap remain named even when disabled or empty; the rendered-surface guard now
  catches unnamed combo boxes and visits Options pages. The sticky-scroll depth spinner buttons also
  have localized Increase/Decrease names.

- **An array sent as text by a client with a stale schema is refused naming the cause** (#2446). A session that loaded a
  tool before it took an array parameter sends that array as a string, and was told only that it sent "a long string",
  and to read the schema it held, which was the stale thing. The refusal now says a client holding an older schema sends
  that, and that a new session is needed; and a long string is shown by its length and start.

- **A form’s own `ActiveControl` remembers its last focused control** (#2437, first slice), including
  while inactive or hidden. A form loaded but never shown, or loaded again after unloading, reads Nothing.
  Restoring focus and raising GotFocus on reactivation remain outstanding.

- **A shown form focuses its first eligible control in tab order** (#2436), after `Form_Activate`:
  disabled, hidden and non-tab-stop controls and Labels are passed over. Startup forms and modal
  forms follow the same rule. `Me.Show` inside `Form_Load` raises Activate and the initial GotFocus
  there, before a subsequent `SetFocus` moves the focus.

- **Bundled-server completion no longer waits behind document analysis** (#2434). It answers from the
  last parsed declarations, or static keywords and built-ins during the first parse, while diagnostics
  keep their existing scheduling. Debug logs separate queue
  waits, SLL/LL parse stages, diagnostics and completion time.

- **The Screen object runs** (#2431). `Screen.Width`, `Height`, `TwipsPerPixelX` and `Y`, `MousePointer`, `ActiveForm`,
  `ActiveControl`, `FontCount` and `Fonts` stopped every program that used them; they now answer as vb6.exe does, measured
  native and p-code. `Screen.MousePointer = vbHourglass` shows the hourglass over every form. `MouseIcon` is still refused.

- **`press_key` types the character a key types** (#2428). It sent the key's events alone, so Shift+K on a running
  TextBox raised no KeyPress and typed nothing, where a person's press types K. The character now goes between the
  key's KeyDown and KeyUp, except with Ctrl, Alt or Meta held and for control characters, and the reply says what was
  typed. In a code window a protected line refuses it, as it refuses typing.

- **End after Select All in a running single-line TextBox leaves the caret at the end** (#2423), so Backspace deletes the last character. Home collapses the selection to the start for Delete.

- **`press_key` and `type_text` press each modifier's own key around the key** (#2422). A person's Shift+K is Shift
  down, K down, K up, Shift up; the tools sent K alone with Shift as a flag, so a program never saw Shift's own
  KeyDown 16 or its KeyUp with mask 0. Each modifier now goes down before the key and up after it, and the reply
  names them.

- **A left click ends with MouseMove, as in VB6** (#2417). Forms, CommandButtons, Labels and Images raise one Button 0 move at the release point, on the control or form beneath the pointer. A Form, Label or Image double click raises none after its second release.

- **`take_snapshot` refuses a minimized window instead of returning its last frame** (#2416). The default capture draws
  through the compositor, which still held the frame from before the window was minimized, and returned it as if
  current. It is now refused, as the frame capture already was, with the `set_window_state` call that restores it.

- **`App.Title` uses the project file's name when `Title=` is absent** (#2413), matching VB6 under F5 even when `Name=` and `ExeName32=` differ.

- **A declaration with a type character takes that type** (#2409). `Dim s$` stopped its whole module loading, a
  local one stopped the run, and so did `Property Get P$()`, while `Sub F(n%)` ignored the character and took a
  Variant, so `F 2.6` gave `n` 2.6 instead of 3. Each now declares the type its As clause would: on `Dim`,
  `Private`, `Public` and `Static`, arrays included, on parameters, and on a Property Get's return. A character
  beside an As clause is VB6's compile error, as vb6.exe reports it.

- **`interact`'s `click` moves the pointer there before it presses** (#2407). A person's pointer arrives before it
  presses, so a running form's MouseMove comes before its MouseDown; a click raised none, so no program's MouseMove ran
  from one. A click where the last one left the pointer moves nothing first, as a still mouse sends no move, and the
  reply says which. Checked against real X input on Linux: the same events, in the same order.

- **`open_file` puts the caret at a line in a carried file** (#2403). It refused a line for a carried file and opened
  nothing, so a caller walked the caret there a key at a time. It now places it as in a code window, against the text
  `get_file_content` returns, opens a fold over it, and reads it back in the note.

- **One Next may close several loops, `Next j, i`** (#2393). It stopped its whole module loading, and the editor
  underlined it. It now runs as `Next j: Next i`, which is how vb6.exe runs it, for For and For Each loops alike and for
  any number of names. A list with a name missing, `Next j,` or `Next , i`, is still a syntax error, as it is in vb6.exe.

- **Running forms raise one Resize per window change** (#2389). Maximizing, restoring and dragging a
  corner report the settled client size once. Paint follows a native resize when the client grows;
  restoring from minimized does not reactivate the already active form.

- **Closed split tools keep their place across a restart** (#2387). Showing one again restores its own dock and saved split proportions, including late-registering add-in tools.

- **Docs-only pull requests report the Windows and macOS build checks** (#2382). Lightweight Ubuntu
  jobs report the same check names while the real builds stay skipped, so branch protection can finish.

- **`hover` says what took the tip** (#2376). The real mouse, resting over the IDE's window, gets moves from the platform
  as windows change around it, and the tip goes with them, as it does for a person. The reply offered that as one of two
  possible causes, and none when no tip was declared. It now reads the window's input during the watch and says whether
  the real mouse or another hover running at the same time moved the pointer, where to and over what, and what to do.

- **Absolute project paths work on Linux and macOS** (#2375). A path beginning `/` now opens the project
  instead of being silently ignored; recognized slash-prefixed flags still work.

- **Toolbar buttons size to their captions** (#2373). Buttons share the widest caption's width in the host font, update when captions change, and retain their dimensions after Clear. Narrow bars wrap when Wrappable is enabled; tabs and line breaks take the measured space without drawing on separate lines.

- **The held-button idle-limit test waits for abandonment to finish** (#2368), allowing up to 30 seconds
  for the timer and dispatcher under load instead of failing after two seconds.

- **`press_key` refuses a disabled control** (#2366). A disabled control can't take focus, so the tool raised the key
  on it as a routed event, which no person's keyboard could do, and reported `"success": true`. It now gives the refusal
  `interact` gives a disabled target (#2223), naming a container that disables it. `inspect_element`
  reports `isKeyboardFocusable` false for such a control, where it read true.

- **Edits cancel superseded language-server analysis before sending the changed text** (#2365).
  Diagnostic pulls, semantic tokens and folding requests for that document are asked to stop
  before the changed text is sent; completion and hover remain outstanding.

- **Language servers see existing source folders outside a project's directory at startup** (#2364).
  The project's own folder stays first; missing sources add no folder and shared folders are listed once.
  Servers opting into folder changes receive additions and removals before any project import,
  on the same debounced project-change trigger.

- **Project import notes reach the server log as readable text** (#2363). Diagnostic refresh support is
  declared during initialization; a server's refresh stops import fallback pulls only on its connection.

- **`set_tool_window_visible` hides only the window it names** (#2362). Hiding a tool window closed the whole dock it
  was in, so every tool tabbed with it closed too, while the reply named only the one asked for. It now closes that
  window alone, as its tab's close button does, and an add-in's tool window that unregisters does the same. The reply
  names the window as `get_tool_windows` does, says when nothing changed, and names any other window that opened or
  closed with it.

- **AI Chat widens a narrow dock on first display** (#2361). Its usable width comes from measuring
  the prompt, Send and New row. The document keeps its minimum width, and later user resizing is retained.

- **Read-only greying tests preserve their execution context while draining dispatcher jobs** (#2346),
  preventing a previously queued job from leaving a disposed test context behind for later delays.
  Pre-debounce assertions also run before dispatcher pumping can fire the timer.

- **`hover` reports a tooltip that is a control by the text it shows** (#2336). It read a tip by its `ToString`, so the
  designer's box for a carried control, whose tip is a StackPanel of three text blocks, answered
  `tip: Avalonia.Controls.StackPanel`. A tip that is a control now reads as its visible text blocks, in order, joined
  with ` / `, for an open tip and for a declared one. A tip with no text to read says so, rather than give a type's name.

- **Toolbar caption widths use GDI on Windows** (#2334), matching the measured whole-string
  extent of the control's font. Other hosts retain rounded per-glyph advances; ampersands still count.
  Exact Segoe UI regression widths are now gated on the oracle font build; other Windows
  builds are checked against their installed font’s GDI metrics.

- **Disabled Toolbar images keep their original colours** (#2334). A DisabledImageList image
  now paints at full opacity, while the disabled caption keeps its existing appearance.

- **The Locals window and `get_locals` list a Timer, a control array and a form's `Me` as VB6's Locals window does**
  (#2329), from hexide-int's measurements of `vb6.exe`:
  - **A Timer** lists VB6's seven rows: `[_Default]`, `Enabled`, `Index`, `Interval`, `Name`, `Parent` and `Tag`. Each
    has the member's declared type, so a Timer in no control array reads `Index` as `<Object not an array>`, with type
    `Integer`. Its `Parent` opens to the form.
  - **A control array** opens to `Item 1`, `Item 2` and on, counted from 1 whatever its elements' Index.
  - **A running form's `Me`** starts with `[_Default]`, then lists its properties, controls and own variables as one
    list sorted by name, then an `Item` row per control, in the order the form's file holds them.
  - **`get_locals`** marks a row that reopens an object already open above it with `repeats`, and leaves its children
    out.

- **A Toolbar no longer opens as unsupported** (#2327). Opening a project no longer says a top-level Toolbar "is not
  a supported control class". It runs, and a CommonDialog already loaded without the warning for the same reason. The
  designer's box for each now says "View-only in the designer" instead of "Not supported in HexIDE". A Toolbar
  holding controls, or one in a control array, still doesn't run, and keeps both the warning and the unsupported box.

- **Immediate-window output tests no longer race over the static Debug.Print sink** (#2326).
  The display and debug-console tests share a collection with parallelization disabled.

- **TextBox KeyDown and KeyUp handlers begin receiving input** (#2325, first slice).
  The measured k/K, Ctrl+A, Alt+X, Backspace, Delete, Left, F2 and modifier keys
  carry their VB6 key codes and Shift masks. Other controls remain pending.

- **TextBox KeyPress handlers can filter typing** (#2325). Setting KeyAscii to zero
  swallows a character; changing it changes the character typed. Form KeyPreview
  raises each form event before the control's, and Form KeyCode = 0 suppresses
  only the control's KeyDown.

- **`interact` `click` with `double` sends its second press when the first click replaced what it landed on** (#2324).
  A Toolbar rebuilds its buttons on each release. The second press was refused as "hidden or closed, or detached"
  because the element the first press landed on was gone, even when the addressed control was still there. So the
  Toolbar's measured double-click couldn't be checked live. Now the second press goes to whatever takes the pointer at
  that point by then, with a click count of 2, as a person's would. It is refused only when the window has gone or
  nothing is there, and the reply names the element when it differs from the first press's. It waits first for the
  window's next frame and for the render thread to apply it, as a person's second click comes after one, since hit-testing
  read the render thread's picture and missed a just-rebuilt button about one time in three.

- **An open flyout attached to a button is in `dump_visual_tree` and `take_snapshot`** (#2323). The dump and the
  snapshot reach a control's flyout from the control, and read `FlyoutBase.GetAttachedFlyout` only for controls
  other than buttons. A running Toolbar's dropdown is a MenuFlyout attached to its button, so the open menu was in
  neither: the snapshot left it out with no note, and `match: "First"` found nothing. The menu was open all the same.
  Now its items are under the button, addressable, and the snapshot shows the menu.

- **Integration tests name the test that leaves a culture behind** (#2322). The suite checks the current
  thread's culture and UI culture and both process defaults after each test against their startup values,
  so a culture leak fails the leaking test rather than only its next neighbour.

- **`invoke_menu_item` reaches an item whose header is a control, and a submenu filled when it opens** (#2321). The tool
  read a header by its `ToString`, which for a TextBlock is its type's name: such an item couldn't be reached, and a
  miss listed "Avalonia.Controls.TextBlock". It is now matched by its automation name, which `dump_visual_tree` shows
  it by, or else by its text. The tool also read a submenu's items without opening it, so one filled by its
  SubmenuOpened handler still held its placeholder, "It has no items", until something had opened it once. Each
  submenu on the path now gets its SubmenuOpened before its items are read, as opening it does, without a popup.

- **End remains available on both toolbars while a running form has focus** (#2319), so stopping a run no longer needs focus returned to the IDE first.

- **Workspace artefact debounce tests use controlled time** (#2305), awaiting regeneration instead of
  assuming a loaded runner finishes within a fixed wall-clock delay.

- **New SSTab page properties save at their block’s indentation** (#2301), including inside containers.

- **SSTab designer previews use their saved tab strip** (#2301, first slice). Saved captions, selected
  tab, counts, style, orientation and implemented layout properties now appear in the preview.

- **Desktop builds with `--artifacts-path` copy the bundled language server's dependency from its actual output** (#2298), so a fresh checkout no longer needs a previous build in the default output directory. The same path is used for publishing.

- **A language server's children are ended after a clean server exit on Linux and macOS** (#2297).
  The launch guard terminates the remaining process group, escalating after two seconds for children
  that ignore SIGTERM, while preserving the server's exit code.

- **Tool docks keep their size and split arrangement when shown again and after a restart** (#2295).
  Repeated close/show cycles no longer shrink a lone dock, and a closed member of a split returns to
  its own dock. Late-registering add-in tools restore their saved dock and ancestor proportions;
  tools in unrecognized arrangements still restore open in their home region.

- **`take_snapshot` shows text that a control draws after popping a clip, above 100% scaling** (#2293). It drew
  its image with a `RenderTargetBitmap` at 96 × scaling DPI, where Avalonia.Skia scales the first transform after a
  popped clip twice. So a running StatusBar's later panels came out blank while the screen showed them, and a live
  check reported a fault that wasn't there. The window and each popup are now the compositor's own snapshot, which is
  what the screen shows. If the compositor gives no picture within 5 s, a render target draws it, and the reply's
  `note` says so.

- **AI Chat fits a narrow dock pane** (#2291). The prompt box narrows with the pane, keeping Send and New visible when the panel is docked on the left.

- **Paused watches respect their context** (#2290). Module-wide watches exclude procedure locals,
  and procedure-scoped watches read a caller's frame while it remains on the stack. Undefined names
  and returned procedures display the measured VB6 messages with type `Empty`. Design-time and
  after-End resolution remain to be implemented.

- **Locals expands a control whose property can't be read** (#2289). A Timer's Left and Top raise 393 when read, as
  VB6's do, and that raise failed the whole expansion. So `get_locals` at its default depth failed on any form with a
  Timer, and the Locals window gave Timer1 no expander. Such a property is now listed with the raised error's own
  description in angle brackets, `<Get not supported at runtime>`, and no type, and the control's other properties are
  listed as before. The angle brackets are VB6's own convention for a member its Locals window lists whose read raises,
  as measured on #2289. VB6 lists no Left or Top for a Timer at all. Listing the members a control's type has, as VB6
  does, is #2329.

- **`inspect_element` reports what a tree has selected** (#2288). A TreeView is no `SelectingItemsControl`, and its
  peer offers no selection provider, so `selectionItems` came back `[]` whatever was selected. In the Watches, Locals,
  Project Explorer and Options trees, that read as nothing selected. The tree's own selection is now read, and each row
  is named as `remove_from_selection` names it.

- **Project saves write reference paths and component lines in VB6's order** (#2274).
  Libraries on the project's drive are named relative to the saved project on every
  host, including system libraries. Other-drive and UNC paths stay absolute; empty paths stay empty.
  Unedited saves preserve line order, including late component and reference lines.
  Accepting the References dialog, even unchanged, groups references before read
  components and members. The corpus check compares only reference paths by the file
  they name; templates retain the same strict line-order comparison as saved projects.

- **Project reference locales are read and written as hexadecimal** (#2273). `409` now means locale 1033,
  and references with letters in the locale, such as `c0a`, enter the project model instead of being kept
  only as unknown lines. Saves use lowercase hex without padding, as VB6 does.

- **In-box control corpus states are checked for merge leftovers** (#2272). Tests reject a control folder in both
  `pending/` and `saved/`, identical files at the same relative path, and README folder listings in the wrong state.
  State-prefixed README rows cover every current control folder; ImageList's original probe pictures live with
  the authored inputs.

- **The Properties window updates its descriptions and category headers on a live language switch** (#2270), preserving the selected property and collapsed categories.

- **Foreign-server stderr assertions wait for their expected lines** (#2269). The untitled-document
  tests drain and poll with a bounded deadline before reading clangd's URI refusal and ruff's dynamic
  registration warning, avoiding a race with the stderr reader.

- **`set_ide_language` saves the language when Keep is pressed** (#2268). Only the Options dialog's OK saved it, so
  a language kept through the tool lasted for the session and the next start came back in the one saved before. The
  reply now says Keep saves it and Revert saves nothing, and asking for the language already in use no longer claims
  a confirmation is open.

- **Avalonia-dependent IDE tests run on the UI thread** (#2267). A source guard rejects plain facts and
  theories that touch Avalonia directly or through helpers in the same class.
  Regression cases also check the three reported folding theories against the guard and require their
  UI-thread attributes.
- **Command requery listeners survive garbage collection while their owners are alive** (#2267).
  The Format selection regression now forces collection, reproducing the notification loss that only
  appeared intermittently in full test runs; unsubscribing also removes the original weak subscriber.

- **ImageList draws a raised designer icon instead of a hatched character** (#2266). The measured
  38 × 38 box contains HexIDE's own vector filmstrip glyph, with theme brushes for Classic and dark themes.

- **A bare `As ProgressBar` resolves when its control library is referenced** (#2265, first slice). The first
  `Object=` library in the project supplies the type; `TypeOf` follows that binding, and assigning the other
  library's ProgressBar raises error 13.

- **Local test runs enforce the same test-count floors as CI** (#2264). `scripts/test.ps1` reads the
  floors from the workflow, uses a floor of one for filtered runs unless the caller supplies one, and
  prints a final PASS/FAIL from the exit code even when the test host prints a misleading pass.

- **The DAP timeout test gives its follow-up request time to complete** (#2262). Requests can override
  the connection timeout individually, keeping the one-second bound on the request under test while
  allowing the follow-up the usual test patience on loaded runners.

- **Only one writer maintains a server's workspace artefact** (#2248). Servers with `workspaceArtifact`
  receive no file-operation notifications; servers without it still receive matching notifications.

- **Failed-save notification tests accept both host error types** (#2248). A directory used as a file
  destination can raise either an I/O or access-denied exception. A wire test confirms the failed save
  sends no file-creation notification.

- **A control inside a disabled Frame or PictureBox reads Enabled False** (#2245), including through nested
  containers and `Me.Controls`. Its own setting is kept for when its containers are enabled again.

- **Lost-connection tests wait for the warning to be logged** (#2244), as well as for the client to stop,
  avoiding a race when a server drops a reply or sends a malformed frame.

- **Tool windows stay open after restarting following a far-left dock drop** (#2239). A live tool in an unrecognized dock arrangement is saved as open in its home region instead of being recorded as closed.

- **The Toolbox reappears after closing and reopening it** (#2238). Runtime-created left docks are
  initialized after their tools are added, so Dock no longer treats them as empty.

- **A drag that could not have docked no longer says "nothing was docked"** (#2232). `interact`'s `click … to …`
  reports Dock's outcome only when the drag moved a tool or document, or was pressed on a tab or a tool window's
  title strip. A form designer drag used to end every reply with it, which read as the drag having failed.

- **The designer's draw preview, rubber band and grab handles are in `dump_visual_tree`** (#2231). The dump folded the
  first three away as unnamed wrappers, and a selected control's grab handles sat in an adorner layer far from the
  control. They now carry AutomationIds, and an adorner is listed under the element it adorns, so
  `…/ListItem[Command1]/None[ResizeAdorner]/None[PART_BottomRight]` addresses a handle and `inspect_element` reads
  the preview's bounds.

- **A hidden control's refusal names showing copies in the same window** (#2230). `interact` gives
  the path of a copy with the same type and label or automation ID, or the count and first three paths
  when several show, so callers can target one directly. With no showing copy, the existing guidance remains.

- **`interact` replies identify form controls and toolbar buttons** (#2229). Descriptions fall back to
  the automation id when there is no Avalonia name, keeping the type alongside the identifier used in
  `dump_visual_tree`, including a running control array's index. Click replies and modal refusals now
  say which control they concern.

- **The Properties window's category boxes show + and −** (#2228). In the Categorized view, the box beside each
  category drew as a plain grey square, filled while the category was open, because its theme named a resource that
  nothing defined. It now draws − while the category is open and + while it is closed, as VB6's does.

- **Completion sees the character just typed** (#2227). The editor sends its pending document change
  before requesting completion, so member lists no longer use the source from before the keystroke.

- **Language servers receive the IDE UI language at initialize** (#2210), including the resolved
  system language and English for pseudo-locales. Reconnect after changing Options → Language;
  switching language does not automatically restart servers.

- **Transient diagnostic pull failures are retried** (#2209). ContentModified and retriggerable
  ServerCancelled replies use a short, capped back-off so an opened document does not stay without
  diagnostics until edited. Closing or changing the document stops the old retries.

- **Language Servers reports replace plain local paths in failure details and configuration problems**
  (#2205). The shared export redactor also handles absolute drive-letter, UNC and Unix paths in server
  prose, using the same names as other redacted paths.
  Sensitive home, temp and report workspace roots are replaced before matching prose paths, including
  roots containing spaces, alternate separators and URI encoding.

- **Completions from servers returning a bare item array now reach the editor** (#2204).
  The client accepts both LSP completion reply shapes, preserving each item's detail and insertion text.

- **Automation can clear a single-selection list or tree** (#2203). `remove_from_selection` reports
  the resulting selection, including when empty, and says when the target was not selected.

- **The completion popup budget test advances time explicitly** (#2200). Its delay and late-answer
  check now share an injectable clock, avoiding wall-clock timeouts on loaded runners.

- **The Timer event-order test preserves its execution context while draining dispatcher work** (#2194).
  It captures cancellation before starting the form, avoiding reads of an earlier test's disposed
  `TestContext` during polling. The wider async headless-test lifetime question remains tracked in #883.

- **`press_key` takes a chord written as one key** (#2189). A `key` such as `Ctrl+H` used to be refused as an unknown
  key, which sent the caller to the key names. It is now read as key `H` with modifiers `Ctrl`, and the reply says so.
  A chord whose leading part is not a modifier, such as `A+B`, is refused naming that part. The reply now writes
  combined modifiers as `Control+Shift+End`, not `Control, Shift+End`, which read as two presses.

- **Adding a file whose project line was kept no longer moves the other kept lines** (#2187). Their
  original `.vbp` positions survive when the restored file's line is removed from the kept list.

- **Signature help accepts parameter labels given as offsets** (#2186). The popup slices the signature
  label and highlights that exact range. Replies that fail result deserialization appear as failed
  exchanges in the protocol inspector, with an explanation that the answer was dropped.

- **`set_window_state` says when no window manager is running** (#2185). On an X11 display with none, a minimize or
  maximize went unconfirmed with "the window manager has not confirmed" and advice to re-read, though nothing would
  ever apply it. The reply now says no window manager is running, and that Normal with a position and size still
  works. HexIDE reads this from the root window's `_NET_SUPPORTING_WM_CHECK`, only when a change goes unconfirmed.

- **`interact` explains why a disabled control cannot be clicked or invoked** (#2184). A blocking modal
  dialog is named in the refusal, with instructions to answer it first, instead of blaming the click's
  coordinates or reporting an invocation that a person could not make.

- **Layouts saved by a newer build no longer prevent startup** (#2183). Unknown tool-window keys are
  skipped and logged once per restore, while known windows keep their saved positions and sizes.

- **Designer Ctrl/Shift clicks across containers leave the selection unchanged** (#2181), matching measured VB6 behavior and preventing those clicks from creating a mixed selection that Align Lefts moves outside a Frame.

- **Break stays available while a running form has focus** (#2179). The Standard and Debug toolbar
  buttons can pause a handler looping with `DoEvents`, and follow pause/continue state.

- **Acting on a disabled control explains why it was refused** (#2178). Every `interact` action except
  the two reflection actions uses the same refusal, naming a disabling container or blocking modal
  dialog when present, and confirms nothing was done instead of reporting a peer exception.

- **Selecting a hidden property by its row path names the collapsed category** (#2177). The refusal tells
  the caller to toggle the Button in that category, using its displayed name, and no longer suggests
  another visible copy without evidence that one exists.

- **An overflowing tool argument names the storage limit it exceeds** (#2176), leaving the
  parameter's own bounds to its description instead of presenting its C# type's range as accepted input.

- **MCP: `interact`'s drag can dock a tool window, and says what Dock moved** (#2175). Dragging a tool window's
  title strip onto another dock did nothing, and the reply read as a drag that worked. The held moves now arrive
  one at a time with layout between them, as a real pointer's do. A drag in the dock layout names what moved and
  where, or says the layout is unchanged.

- **Procedure boundary breakpoints now pause the interpreter** (#2172). A Sub declaration breakpoint
  stops before the body; breakpoints on natural `End Sub`, `End Function` and Property Get's `End Property`
  stop before return. Stepping from a called Sub or Function's last statement also stops on its End line.
  Startup stepping still advances from Initialize's last statement into Load's first statement.

- **Opening a code window asks the language server for folds once** (#2154), avoiding a delayed duplicate request while choosing a conditional-compilation preview.

- **Launched language servers end after an unclean IDE exit on Linux and macOS** (#2147).
  A guard process bounds the lifetime of stdio and launched pipe servers and their process group,
  preserving protocol streams and server exit codes. Windows keeps its kill-on-close job object.

- **The Object Browser refuses remote and device type-library paths** (#2123). References load only
  from fully qualified local files, using the shared path check, and reading a library never registers it.

- **Reject three constructs that VB6 refuses to compile** (#2121): `Continue Do` and `With Debug`
  raise "Syntax error", and assigning through `Me.` to an explicitly Private scalar class field raises
  "Method or data member not found". The interpreter reports these as it reaches the statement.

- **Procedure calls no longer copy every name in their module or instance** (#2120). Parameters,
  locals and the return name live in the call's own scope, with module and instance names looked up
  through the enclosing scope. Small helpers in modules with many variables or controls avoid the
  per-call dictionary copy; the Locals window keeps its existing grouping.

- **Corpus parity compares Immediate output lines and records the program locale** (#2119). The dump preserves printed Null and item formatting; the runner distinguishes locale differences, recognises application errors, launches declaration-only modules through an empty entry procedure, names projects per case, and retries missing-entry failures alone after a parallel pass.

- **Format expands large numbers under fixed masks** (#2118). Values beyond Decimal's range now keep
  VB6's 15 significant digits and pad with zeros, including grouping, negative sections and Standard.

- **`Randomize n` preserves part of Rnd's current state** (#2117), matching measured VB6 sequences rather than restarting from the seed alone. Negative `Rnd` arguments now fold their Single bits as VB6 does, so `Rnd(-1)` followed by `Randomize n` repeats the measured sequence.

- **Dates and times use ordinary spaces before AM and PM on Linux** (#2102). The program locale
  replaces ICU's narrow and ordinary nonbreaking spaces in date/time patterns and AM/PM designators,
  so date text no longer contains an invisible difference from Windows and VB6.

- **Opening a refused `.twinproj` reports the file and the reader's reason** (#2101). The project picker keeps existing projects and documents open when opening an archive.

- **IDE dialogs stay separate from a running program in automation replies** (#2094). Owning a dialog
  does not make it part of the program; only the program's own MsgBox and InputBox calls opt into its wait.

- **The designer's tool drag preview matches the control placed on release** (#2092). It uses the starting
  container's grid and limits, snaps to the nearest grid line, and includes the far corner's extra pixel.

- **MCP: a target that is no path says where paths come from** (#2080). An empty target, or one not starting with
  `Window`, is now refused with the next step: `dump_visual_tree` gives every control its path, and `match` finds one
  by name. A guessed path also gets a call to send as it stands, matching its last segment in the window it
  was looked for in.

- **MCP: a waiting dialog's buttons no longer include its check boxes and radio buttons** (#2079). Tools > Options
  listed "Prompt for project" beside OK and Cancel, in the `modalDialog` note and every text that describes a dialog.

- **`take_snapshot` explains the missing title bar and names the captured window's title** (#2078).
  The description and reply identify the client-area capture; `title` reports the actual window title,
  including the IDE's. `activeDialog` remains for compatibility.

- **A Shape's BackColor can be read at run time** (#2070). Reading the stored colour through a control
  variable no longer stops the run with “Method or data member not found”.

- **A Timer's Left and Top reads raise run-time error 393** (#2069), as measured in VB6, instead of returning 0 for a position that belongs only to the designer.

- **A Timer with no Interval line stays quiet** (#2068). Its default is now 0, as in VB6,
  instead of 1000. Newly added designer Timers use the same default; saving omits 0 and retains 1000.

- **A form accepts bang reads of its controls** (#2066). `Me!Name` now reaches the same control as
  `Controls!Name`, so reading a member such as `Me!a2.Name` no longer stops the run.

- **A program can click its CommandButton** (#2065). `Value` reads False, and assigning True raises
  Click before the next statement, with the button's own handler followed by its WithEvents handlers.

- **A Frame's Caption can be read at run time** (#2063), returning its saved caption or the empty string instead of stopping with “Method or data member not found”.

- **Controls without a Font block inherit the form's font on load** (#2062), including inside nested Frames and PictureBoxes. A container's own font does not replace the form's, and changing the form's font later leaves its controls' copies unchanged.

- **A control drawn in the designer is the size VB6 makes it** (#2058). Its corners go to the nearest grid
  line, not the one below, and it ends one pixel past its far corner, with the grid on or off. Each drawn control
  used to be 15 twips smaller each way than VB6 would make it.

- **Selecting a property hidden by a collapsed category names the category and how to open it** (#2056).
  The refusal tells automation callers to `toggle` the Button in that category's row, using its displayed name.

- **MCP: `interact` `toggle` no longer reports a refused change as done** (#2050). It reads the state back once the
  work the toggle set off has run, so a box its dialog puts back is reported as put back. When a dialog opened during
  the call, the reply says the state may still change once it is answered.

- **Format's `AMPM` token uses the user's AM or PM designator** (#2040), in any letter case,
  and switches hours to the twelve-hour clock even when the designators are empty.

- **A control drawn inside a Frame or PictureBox goes into it** (#2039). It goes into the innermost container
  under the point the drag began from, and the drag is held to that container, as VB6's designer does. Before, it
  landed on the form, drawn over the container but not in it. `add_control` places the same way from its top-left.

- **String-building modules start faster** (#2038). The interpreter tries SLL parsing first and retries
  with LL when needed, including Immediate-window expressions and statements, preserving syntax errors
  and the nesting guard.

- **Keyboard `type_text` no longer counts the key that opens a dialog as an applied edit** (#2035).
  The reply identifies the key sent, warns that it may not have landed, and asks the caller to answer
  the dialog and check the text before deciding what to send next. No later keys are sent.

- **Large visual-tree replies spend their budget on showing controls first** (#2033). Hidden nodes keep
  their paths but lose their children first. Further depth cuts preserve the active document and its
  controls while shortening other branches; the note explains each cut and how to retrieve the rest.

- **Visual-tree searches explain which tab and Options page contents were not searched** (#2032).
  Match replies name unselected document tabs and Options pages and say how to bring them into the tree,
  including when some nodes matched.

- **MCP: focus in a flyout counts as in its window** (#2030). With a text box's Cut/Copy/Paste flyout open,
  `dump_visual_tree` reported no focus, and `press_key` moved the focus out before pressing, so Escape closed the
  dialog instead of the flyout.

- **Signature help uses the highest-priority non-empty answer from concurrent servers** (#2027).
  Typed triggers reach only servers advertising that character; explicit parameter info asks all
  claimants, within one shared one-second budget.

- **MCP: `inspect_element` names a selected item that has no row by its row's name, not its type** (#2026). A
  Properties list too short to show a row answered `HexIDE.VisualDesigner.PropertyViewModel`.

- **Stdio language servers get time to exit cleanly** (#2023). HexIDE waits up to two seconds before
  killing a remaining server's process tree, so wrapper children are terminated too. The conversation
  records the exit code during shutdown as well as after an unexpected exit; real-process tests cover
  clean exits, ignored exits, wrapper children and crashes.

- **Hover replies in legacy LSP forms now show their text** (#2022). Markdown strings, language-tagged
  code blocks and arrays of marked strings are accepted alongside markup content.

- **Watch context labels follow language changes** (#2021). Existing Watches rows and the Add/Edit Watch
  dialog refresh the all-procedures placeholder without changing named module/procedure contexts.

- **Controls inside hidden containers are dimmed in the form designer** (#2002). Changing a Frame's
  Visible property updates its children's previews while keeping them selectable and editable.

- **Tab-order badges clearly mark TabStop off even for 4** (#2001). A diagonal slash replaces the
  horizontal strike that could disappear into the digit’s crossbar.

- **Indent-guide tests no longer depend on Avalonia's dispatcher thread** (#1995). Guide calculations use plain text lines, so their unit tests run independently of UI thread ownership.

- **Paste as Comment keeps following code uncommented** (#1993). Pasting before existing code ends
  the comment with a line break, preserving the code on its own line at the paste's indentation.

- **A filtered grid's rows appear once in `dump_visual_tree`** (#1977). Recycled DataGrid rows and their
  stale cells are left out, as released list rows already are.

- **Running-form automation replies distinguish active and queued handlers** (#1976). Events with no
  handler are omitted, and queued handlers are named as waiting to run rather than still running.

- **SIGTERM shuts down a Debug IDE started with `--server-port`** (#1973). The embedded server no
  longer owns process signals; the IDE stops the running project, closes dialogs and closes its main
  window on the UI thread, using the same cleanup as `shutdown_ide`.

- **Properties category rows support expand and collapse through automation** (#1967). Inspection reports their expansion state, and each category toggle has the localized category name.

- **`dump_visual_tree` lists virtualized rows in item order** (#1966). Scrolling to a selection no longer
  lists rows in their containers' creation order; their paths still resolve to the corresponding rows.

- **A tool argument too large for its integer reports the whole-number range** (#1965), rather than a
  .NET serializer message. The refusal includes the parameter's declared guidance, such as hover's
  0 to 10000 ms dwell limit, and also explains values below the integer's minimum.

- **Desktop startup no longer waits for window activation** (#1964). On an X display without a window
  manager, `--newproject` now creates its project, and opening a project or the startup dialog works too.

- **Language-server progress names the server** (#1961). The status bar uses the registration’s display
  name and separates the task title from its message, with absent parts left out in every shipped language.

- **Object Browser, Locals and Watches follow language changes** (#1948). The all-libraries entry and
  members header are translated, and ready/out-of-context placeholders update immediately.

- **Completion from multiple language servers stays responsive and removes duplicates** (#1918).
  The popup waits at most one second, keeps the higher-priority item for each label and kind, and drops
  late answers with a debug log and protocol-inspector note. Advertised trigger characters are combined
  across claimants and ask only the servers that advertise them.

- **Formatting takes a deleted declaration's Attribute run with it** (#1890). After protected lines
  are trimmed from the formatter's answer, deleting a whole logical declaration removes its run in the
  same undo step, without disturbing the other formatting edits.

- **Choosing a caller in the built-in Call Stack window shows its calling statement** (#1866), with a green call-site triangle while the current execution statement stays in place.

- **A placed UserControl's run-time members follow its `.ctl` settings** (#1631, part A). CanGetFocus False
  removes focus members, InvisibleAtRuntime restricts the extender and makes Left/Top reads raise 393,
  and missing members distinguish early and late binding. Windowed hWnd is explicitly unimplemented;
  windowless controls expose no hWnd.

- **UserControls take part in tab order and access keys** (#1631, part B). CanGetFocus and ForwardFocus
  select the focus destination; forwarded keys raise AccessKeyPress on a receiving UserControl.
  DefaultCancel supports Default and Cancel, Enter and Esc, and Ambient.DisplayAsDefault notifications.

- **UserControl containers, bottom alignment and transparent backgrounds run as measured** (#1631, part C).
  Container assignment preserves coordinates and refuses ineligible controls with error 425. Focus and
  lifecycle events follow the measured order, including windowless and invisible controls.

- **UserControl instances save their measured property subset** (#1631, group 2A, first slice).
  Nonfocusable instances omit TabIndex, invisible instances retain only position and saved extents,
  and windowless siblings follow windowed controls on forms containing UserControls.

- **PropertyPage HelpContextID can be edited and saved** (#1631, group 2B storage slice).
  The designer lists the help context number, and `.pag` saves omit the invalid StandardSize line.

- **Single-view form runs start again** (#1631). Initial window visibility no longer starts UserControl
  lifecycle events before the form has code and has loaded.

- **Forms with invisible UserControls missing saved extents open read-only** (#1631). Dirty checks no
  longer throw while opening the designer; saving is refused because the size cannot be reproduced.

- **`TypeName` of a scroll bar is `HScrollBar` or `VScrollBar`** (#1556), where it was `ScrollBar`, so
  `TypeOf c Is HScrollBar` was False.

- **Err.Source reports the raising project's name** (#1483), including errors in classes, independently
  of the project title. A sourceless `Err.Raise` fills an empty source and keeps one already set;
  explicit sources survive trapping and propagation across managed library calls.

- **MCP can drag across a running form or the designer** (#1402). `interact`'s `click` accepts `to x,y` or
  `to <path>:x,y` after its press point, button and keys. It waits for the press's work, moves with the button
  held and releases to the pointer capturer, or what is under the release point. The reply names both points
  and the release recipient. A path can be pasted from `dump_visual_tree`, including spaces; `double` with
  `to` is refused with an explanation.

- **The reset prompt holds the IDE and running forms together** (#1366). Other desktop windows are disabled while
  it waits, then regain their previous enabled state, including when the IDE is minimized.

- **Selection verification tests preserve their execution context when draining dispatcher jobs** (#1296).
  Queued work can otherwise replace the test's context before its later awaits and cleanup. A deterministic
  regression checks that the caller's context survives the drain.

- **Referenced libraries retain the Components dialog metadata** (#1107, #1103). The shared runtime
  library model preserves control-library descriptions and project and form reference lines.

- **RichTextBox disabled-text rendering checks tolerate anti-aliasing** (#1100): the test verifies
  the text-run brush is GrayText and finds neutral grey glyph pixels darker than the button face,
  without requiring a pixel to match the brush exactly on Windows.

- **RichTextBox forms open visibly and run with saved decimal colours** (#1100): the designer
  shows labelled, view-only placeholders, and runtime BackColor accepts the decimal spelling VB6
  saves. Plain navigation without a selection follows the recorded Shift endpoints; unmeasured
  line and selection endpoints explicitly refuse.

- **UpDown input accepts the newly measured edge cases** (#1093): Increment 0 leaves Value unchanged
  and raises UpClick or DownClick without Change. Acceleration is stored without affecting stepping or
  repeat timing. Synchronized buddies read and write Label Caption and TextBox Tag as well as Text,
  with invalid strings treated as zero.

- **SSTab MouseDown sees the old tab** (#1090, #2358). Caption presses switch pages after the
  MouseDown handler finishes, preserving MouseDown, Click(PreviousTab), MouseUp order even when
  the interpreter yields.

- **TabStrip designer previews and focus events** (#1089): saved ImageList and Font properties no longer
  throw when the designer opens a form. Runtime refusal remains. GotFocus and LostFocus now fire,
  with mnemonic focus acquisition preceding selection events.

- **Picture function named arguments** (#1087): LoadPicture and SavePicture now declare their measured parameter names and required counts, with matching editor signatures.

- **TreeView rows use the measured 16-pixel height** (#1086), keeping drawing and pointer hits aligned.
  GetVisibleCount reports row capacity, including 12 for the oracle's control, rather than node count.

- **TreeView capacity uses its client area, including before layout and in Form_Load** (#1086).
  Saved Appearance and BorderStyle choose the measured edge; drawing and pointer hits begin inside it.

- **TreeView mouse coordinates start inside its edge** (#1086). MouseDown, MouseMove and MouseUp
  report client-area twips, matching the drawing and hit-testing origin.

- **ListView mouse tests follow the drawn label bounds** (#1085), avoiding host-font-dependent click
  coordinates. Drawing and mouse selection share the label rectangle, with coverage at its edges.

- **ListView mouse coordinates start inside its edge** (#1085): MouseDown, MouseMove and MouseUp
  report client-area twips, and drawing and hit testing share the default 3-D or flat inset.

- **ListView coexists with the newer in-box controls** (#1085): its runtime bindings, toolbox entry and
  saved forms are retained alongside ImageList, StatusBar, Toolbar, TreeView, TabStrip, SSTab, CommonDialog, RichTextBox,
  UpDown and MaskEdBox support from main. Duplicate pending corpus copies are removed after
  comparison with their saved counterparts.

- **ListView disabled drawing and label editor sizing** (#1085): saved background colors remain visible,
  disabled Report rows use button face without repainting the empty area, and the label editor measures
  its text and template without scrollbars. The unmeasured Appearance 1 / BorderStyle 0 edge refuses at
  F5 instead of reporting guessed mouse coordinates.

- **CommonDialog loads through its MSComDlg library and registered component** (#1084, #1962), using the same
  mechanism as the other in-box controls. Its saved scalar properties remain carried verbatim. Color reads now
  retain the measured unsigned Automation Long value and VarType 19, and assigning -1 raises overflow; unmeasured
  numeric conversions are refused as not implemented.

- **CommonDialog runtime property reads follow the measured object model** (#1084). Reading its write-only
  Action, including assigning the control as a value, raises 394. Left and Top raise 393 on reads and 382 on
  writes; absent extender properties raise 438 on reads. FontName ignores a missing face and preserves an
  accepted name's spelling.

- **CommonDialog scalar properties use their measured defaults and assignment checks** (#1084).
  Adds the page, printer, help and font-effect property storage, rejects invalid FilterIndex and MaxFileSize
  values, and reports read-only FileTitle and hDC assignments as error 383.

- **CommonDialog single-file results follow the measured Open/Save behavior** (#1084).
  Implied Flags survive Cancel, picks report ExtensionDifferent even with an empty DefaultExt,
  Save uses a simple selected filter extension when DefaultExt is empty, and an undersized Open file buffer raises 20476.
  Save extension completion refuses unavailable filter information rather than guessing.

- **CommonDialog Open preserves multiple selected files** (#1084). AllowMultiselect reaches the host picker,
  and FileName uses the measured Explorer NUL-separated or old space-separated format with an empty FileTitle.
  Unmeasured selections across folders and old-format paths containing spaces are refused.

- **CommonDialog Action = 1 opens the file picker** (#1084). The assignment waits for ShowOpen to finish,
  returning its file properties and CancelError result. Measured invalid Action values raise error 380;
  unmeasured dialog mappings and conversions remain explicitly refused.

- **CommonDialog saves omit default properties in VB6’s measured order** (#1084). The four-control VB6 save
  now participates in the byte-for-byte corpus checks, with separate font lines and the original control order preserved.

- **CommonDialog Action 2–6 dispatches to its Show methods** (#1084). Save and Font assignments await
  their dialogs and preserve CancelError behavior. ShowHelp returns without error for measured commands
  0, 2 and 3. Color and Print still report not implemented pending host dialogs and measured writeback.

- **A minus sign applies after a power** (#1073): `-2 ^ 2` now gives -4. Numeric literals
  take their type from the digits before negation, so `-32768` is a Long and `-2147483648`
  a Double. Subtraction without spaces (`x-1`) also parses correctly.

- **A running control keeps its measured VB6 minimum size** (#1029). Existing intrinsic controls apply a
  floor rather than snapping sizes; TextBox and CommandButton use the recorded font and border cases,
  and assigning a ComboBox's Height raises 383. The unmodelled file-list and Data controls remain outstanding.

- **Rename refuses edits reaching other documents** (#1024). The code window leaves the buffer unchanged
  and names the affected members (or their URIs), instead of silently applying only its own part.

- **Server folds honour character offsets** (#1022). The declaration stays visible, described procedures
  keep both their procedure and attribute folds, and folds sharing a start retain their own folded states
  when a server answers again or a neighbouring fold disappears.

- **Rename refusals explain why no edit was made** (#1015). The bundled server returns RequestFailed for
  keywords, protected lines, designer names and invalid new names; the editor shows remote refusal messages.

- **A Function returning an object array checks what is stored into its name** (#999). `As Object()`,
  `As Collection()` and class-array returns reject a Variant array with error 13, leaving the caller's
  target unchanged. Direct array assignments require the same declared element type; through a Variant,
  any object array is accepted, as measured on VB6.

- **Form Layout thumbnail follows the theme** (#958): its face, label and title strip use theme brushes,
  keeping the form name readable under Dark while preserving Classic colours.

- **Window-state automation waits for the window manager** (#946). `set_window_state` reads back confirmed
  state and geometry, reports an unconfirmed request with a recovery note, and checks off-screen positions
  before restoring.

- **A control's Font is an object** (#934). Font-bearing controls expose a stable Font reference,
  with Name as its default member and Size as Currency. Sharing a font with `Set` shares later
  changes; `Set Font = Nothing` raises 380. Controls without a Font raise 438.

- **Align and Make Same Size require two selected controls** (#930). The designer rechecks menu and toolbar
  commands when selection changes. `invoke_format_command` refuses selections below each command's minimum and
  explains how to select more controls.

- **Short test runs fail instead of reporting a clean green** (#883). CI's four main-suite count floors
  are refreshed to about 95% of measured totals, and the WSL test runner uses the same floors. Filtered
  runs require at least one test. The async test-context lifetime fix is tracked separately in #2194.

- **String functions validate compare modes at their measured VB6 validation points** (#881).
  InStrRev, Split and Replace treat vbDatabaseCompare as text; InStr and StrComp
  reject it. Negative modes raise error 5, and locale modes are refused explicitly.

- **A running form's Left and Top move its window** (#852). They read the outer position in twips,
  whatever its ScaleMode, retain assigned twips between pixels, and CenterScreen takes effect at Show.

- **BOM-less UTF-8 keeps its encoding after its last character above U+00FF is removed** (#846).
  Save Project records ambiguous UTF-8 members in a trailing `[HexIDE]` section of the `.vbp`, so a
  fresh open reads accented text correctly without adding a byte-order mark to the source file.

- **Project Explorer removal offers to save unsaved forms and modules** (#835, first slice). Standard modules,
  classes, UserControls and property pages now have the same removal route as forms. Removing a member
  closes its editors and leaves its file on disk; the next project save drops its entry. Designers and
  related documents remain to be implemented.
- **Project → Remove now removes the member its header names** (#835). The menu uses the Explorer's
  save/cancel flow for the selected or focused form or module, and is disabled when there is none.

- **Timer members follow the measured VB6 runtime table** (#801). Absent members raise 438
  (TabIndex and ToolTipText reads retain the missing-member compile error), designer-position writes raise 382, Interval reads as Long and Parent returns the owning form.
  Unmeasured Timer members and scroll-bar colours refuse explicitly.

- **Locals omits unavailable control properties** (#801): Timer designer positions and absent members,
  and scroll-bar colours, no longer appear as error rows.

- **Hex and octal Strings convert at VB6's measured widths** (#788). CInt and Val use signed
  16-bit values through &HFFFF, conversions use signed 32-bit values through &HFFFFFFFF,
  and larger values follow each function's measured wrapping or overflow rules. Numeric
  conversions refuse a trailing `&` with error 13.

- **A date with a fraction of a second rounds to the second, as vb6.exe shows it** (#783), where the fraction was cut
  off: 12:00:00.6 is `12:00:01`, and 23:59:59.6 the next day. A Date keeps the serial it was given exactly, and display,
  the date functions and `Write #` read it rounded by the rule measured on vb6.exe across 418 serials. `DateAdd` counts
  toward zero, as vb6.exe does, where it rounded, and `Int` and `Fix` of a Date return a Date, where they returned a
  number.

- **Made programs report fatal errors** (#757). An unhandled run-time error shows a warning titled with the
  program's name and OK only, freezes events and Timers, and exits on dismissal without unload or terminate
  events. A RaiseEvent sink's error cannot reach the raiser's handler. Compile errors, unimplemented constructs
  and engine faults also surface.

- **A name read through its type character is read, as vb6.exe reads it** (#742). `Debug.Print s$`, `i% + 1`, `arr%(1)`,
  `UBound(a%)` and `Bump i%` stopped the run with "Type hint is not supported". The character is now checked against the
  name's type: the declared one, a Const's value's, an Enum member's Long, or an array's element type. A mismatch, or any
  character on a Variant, an object, a Byte, a Boolean or a Date, is VB6's compile error. A name never declared is declared
  by the read with the character's type, ahead of a DefType, and a ByRef parameter given `i%` writes into `i`.

- **A Function declared with a type character loads and returns that type** (#740). `Function GetName$()` and
  `Function Twice%(…)` stopped their whole module loading. Each of `% & ! # @ $` now declares the return as its `As`
  clause would, ahead of a DefType, and a call may carry it, `Twice%(2)` or `Twice% + 1`, checked against the
  return type as vb6.exe checks it.

- **Assignments and For counters through type characters update the declared variable** (#739). `s$ = "x"` wrote
  a second variable named `s$`, and `For i% = 1 To 2` ran on one, so the value was lost with no error. Both now reach
  the variable of the bare name, at any scope, checked against its declared type as vb6.exe checks it, and an
  undeclared name takes the character's type. `Next i%` runs too, where it stopped the program, and a Function's
  return assigned through its character, `F% = 7`, sets it.

- **VB6 syntax highlighting is authored clean-room under MIT** (#715), using HexIDE's MIT lexer grammar and the existing theme palette names. Keywords match regardless of case (#716); comments, strings, numeric and date literals, type suffixes and line continuations receive syntax colours. The licence guard now rejects non-permissive or unknown licence declarations in tracked files, with named third-party credits as exceptions.

- **VB6 block terminators use the keyword colour** (#715). `End`, including in `End Sub`, `End If` and the other lexer-defined block terminators, now uses keyword blue in every theme.

- **Project-load warnings use the selected language** (#698). Missing forms and failed form or module loads now use translated messages, retaining file paths and failure details.

- **Language confirmations block Options even when automation opens them** (#623). The gate belongs to
  the topmost open owned window, preventing Language from silently snapping back and Region from changing
  the applied language underneath the confirmation.

- **The automation gap catalog now records new documents as unsaved until their first save** (#597).
  The existing `get_file_content` description and save behavior already follow the decision to leave
  new documents without files; regression coverage now checks all five document kinds.

- **Launched language-server exits remain observable during disposal** (#491). Both stdio and named-pipe
  transports keep their exit handlers attached until the exit has been recorded once, log deliberate
  exits at information level with the server identity, and report when a timeout forces a kill.

- **Workspace artefact regeneration preserves unchanged files** (#455). Changed content is written
  atomically so an interrupted write leaves the previous file intact. Refusals and failures appear on
  the server's connection in the protocol inspector while the server still launches.

- **Workspace artefact notes keep local paths out of conversation exports** (#455). Notes name the
  configured relative file and exception type; full exceptions remain in the application log.

- **Unknown add-in menu locations are logged and dropped** (#416). The warning names the contributing
  add-in and requested path instead of silently placing the item under AddIns. Tools and AddIns remain
  the supported locations; separately registered commands remain available.

- **Launched language servers end with HexIDE on Windows** (#406). Stdio and launched pipe
  servers use the shared kill-on-close job, including after a crash or forced stop. Descendants
  created after assignment are covered; externally owned servers are left alone. Linux and macOS
  watchdog teardown remains a follow-up.

- **The launched-server lifetime test helper starts with its own dependencies** (#406).
  Stdio and pipe readiness checks also run on Linux, so helper startup failures cannot hide
  behind the Windows-only job-object checks.

- **A member used on a non-object Variant raises error 424** (#257) for the measured Empty, Null,
  Integer, String and array receivers, so `On Error Resume Next` records 424 in `Err.Number` instead of
  zero or a member-not-found compile error.
  Nothing continues to raise 91, and an unknown Collection member 438. A missing form member through
  Object now raises 438 too.

- **Numeric `<=` and `>=` compare in VB6's measured pair domains** (#229), including Single/Double, Single/Long, Currency/Double and Decimal/Double. Boolean ordering treats True as -1 and False as 0.

- **Arrays of a user-defined type, and array fields inside a Type, now run** (#178). Each element owns
  its fields; whole-record assignments copy nested records and arrays independently. ReDim Preserve
  keeps surviving records, ReDim and Erase reset them, and passing an element ByRef writes through
  while locking its array. Indexed field assignments retain their subscripts, and whole-array field
  assignments use the same type checks as array variables. Nonliteral Type-field bounds remain refused.

- **Procedure calls reclaim their storage when they return** (#79, phase 1), including error unwinds and
  failed parameter binding. ByRef aliases and Static locals keep their storage. Freed slot numbers are
  never reused, stale debugger frames are safe to inspect, and slot-counter exhaustion raises error 7.

- **Add-in tool windows retain their saved layout** (#50). Late registration restores the saved region,
  order, size and open state; pending entries survive saves before the add-in loads.

- **Reset Window Layout keeps add-in windows open** (#50). Open add-in tools return to the default right
  column instead of disappearing; closed add-in tools stay closed.

- **Missing modules stay missing on save** (#44). Standard modules, classes, UserControls and
  PropertyPages whose files are absent remain preserved entries with missing-file markers, rather than
  empty live modules that Save writes to disk. Sidecar marks stay carried when a preserved missing module
  shares a loaded document's name.

## [0.3.0] — 2026-10-26

Most of this release is about running real programs. Files, the registry, conditional compilation and the
byte-string functions now run; the ComboBox, ListBox, TextBox and CommonDialog gain the events and properties
programs rely on, each measured against vb6.exe; the ProgressBar arrives as the first of VB6's in-box ActiveX
controls; and a made program starts. Windows gets an installer beside the archives, and the code window gains
folding, keymaps and a mark on every tab with unsaved changes.

### Added

- **MCP: `get_document_tabs` and `get_open_editors` say whether a tab has unsaved changes** (#1945). Each
  tab that can be saved carries `isModified`, the state its `*` marker shows, which the title leaves out. A tool
  tab and the read-only project and archive views have none, since they hold nothing to save.

- **`LenB`, `AscB` and `InStrB` run, and `MidB`, `LeftB` and `RightB` where their result is whole characters**
  (#1510). Each counts bytes, as measured on vb6.exe: `LenB("abc")` is 6, `InStrB` searches by byte, and `LeftB("abc", 4)`
  is "ab". A result of an odd number of bytes, and so `ChrB`, is refused, where all seven stopped the run as undefined.

- **Isolated parse-depth probes** (#1223) measure long operator chains, line continuations,
  interpreter execution and language-server tree walks in separate processes, with a recorded
  matrix of results and generated modules for live IDE checks.

- **The VB6 behaviour oracle is mirrored to its neutral home** (#1216). Changes to the working copy in
  HexIDE publish to hexide-io/vb6-behaviour, with CC BY 4.0 for measurements, prose and tables and MIT for
  probe code. A missing mirror credential fails visibly.

- **The ProgressBar, the first of VB6's in-box ActiveX controls** (#1082). A form holding one from MSCOMCTL.OCX or
  COMCTL32.OCX opens, runs and saves byte for byte, and keeps the library it was read under. Its members, errors and
  constants are VB6's, measured on vb6.exe, and it is drawn as the Windows progress bar. A form holding any other
  in-box control is refused with a message naming the issue that tracks it.

- **Toggle Fold in the code window** (#1014): Edit and context-menu commands, with Ctrl+M (Cmd+M on macOS),
  fold or expand the innermost section at the caret or starting on its row. An expanded member attribute run
  can be folded again without folding its procedure or reopening the window.

- **Unsaved-change markers on document tabs** (#901): designer edits, code edits and carried-file edits now
  light Dock's modified marker; saving clears it using the existing dirty-state checks.

- **Add-Ins → Add-In Manager…** (#898) opens Options at Add-Ins, including when no add-ins are installed. Contributed commands follow the manager after a separator.

- **Profile bundle design** (#504): records the approved versioned directory format, name/path/safe-mode
  selection and replacement for `--personality`, with built-in compatibility and separate implementation
  tasks. Profile loading and CLI migration remain future phases.

- **Rename modules in the Properties window** (#493). Selecting a module, class, UserControl or PropertyPage
  in Project Explorer offers `(Name)`, with the existing project naming checks. The filename stays unchanged;
  a designer root rename also keeps its module name and `VB_Name` together.

- **Diagnostic tooltips** (#451). Hovering a squiggle shows every overlapping message and its source
  when supplied, alongside quick info, in every personality and with Auto Quick Info disabled.

- **Icon geometry contract and guard** (#420). The live spec permits attributed, permissively licensed icon
  sets and requires keyed single paths without a fill for host tinting. Tests guard the shipped geometry
  resources; artwork extracted from another application remains forbidden.

- **User keymap packs** (#414). JSON files in the active user-data directory's `keymaps` folder appear in
  Options → Keymap on startup and apply without a rebuild. Built-in Default and VB6 remain available.

- **One-answer language-server routing is recorded** (#407). Skipped advertisers record which server
  has priority for folding, document symbols, formatting and rename, once per capability per connection.

- **Language-server argument arrays and environment overrides** (#385). Stdio and launched pipe servers
  accept an argv array alongside the existing command-line string, and an environment map layered over
  inherited variables. Pipe placeholders expand within each argument.

- **Incoming WebSocket language servers** (#384). Set `websocketRole` to `listen` to let a server
  dial HexIDE at the configured endpoint; the default remains `connect`.

- **Language-server work progress** (#360): attached servers can create progress tokens and report
  indexing in the status bar. Progress finishes immediately on end or disconnect; titles and messages
  are flattened and capped, with a localized prefix in every shipped language.

- **Release CI coverage** (#354). Both shipping projects compile in Release, and CI checks the Desktop
  output for automation server code, MCP dependencies and AspNetCore framework references.

- **A language server can be given extra arguments without replacing its entry** (#262). Name the server's id
  in `lsp-servers.json`'s top-level `arguments`, and those arguments are added after the entry's own. This is
  how the bundled VB6 server takes an extra argument: its command is found when HexIDE starts, so replacing the
  entry meant writing a path a user cannot know. See "Adding arguments to a server without replacing it" in
  `docs/language-servers.md`.

- **Export picture properties** (#159). Right-click a framed picture property in the Properties window to save
  its image payload without changing the form or its companion. PictureBox now peels the same framing before decoding (#156).

- **Windows x64 installer** (part of #77): Inno Setup packages the self-contained build for all
  users in Program Files, with a Start-menu shortcut and an uninstaller. Portable archives remain
  available; auto-update and file associations are not included.

- **Code printing proposal** (#45): documented platform print paths, scope and page setup choices,
  dependencies and verification for review before implementation.
- **Code printing contracts** (#45): recorded the accepted platform paths, scope and page setup
  defaults in an OpenSpec change with phased implementation and verification tasks; printing remains
  unimplemented.

- **Owner PID for launched pipe language servers** (#406). `{pid}` in `arguments` expands to HexIDE's
  process ID, so a server that watches its owner can exit after a crash or forced IDE shutdown.

- **Release download and run instructions** (#863): README now covers Linux asset selection, extraction
  into a separate folder, launch and missing-`tar` alternatives, with the measured openSUSE GNOME result.
  The next release's download notes link there, name the plain .NET 10 Runtime for smaller builds on
  every platform, and include ICU among Linux's native dependencies.

- **`Declare PtrSafe` parses** (#1548) in the interpreter and language server. VBA7 declarations using existing
  types now let a module load; external API calls remain deferred. `LongPtr`, `LongLong` and their conversions
  are follow-up work.

- **MCP tool table drift guard** (#1339). Tests check CLAUDE.md's curated signatures against the tools,
  including parameter order, optionality and every `interact` action. Corrected missing `project?`
  parameters on `open_file` and `view_designer`, and the optional `armed?` parameter on `arm_lsp_capture`.

- **CI keeps test-host crash logs** (#1309). Failed test jobs upload their `TestResults` directories
  as artifacts named for the job and operating system, retained for seven days.

- **Start automation with an unsaved project** (#502). `--newproject-unsaved` skips the startup dialog without
  writing project or component files, so `untitled:` language-server URIs can be exercised from launch.
  `--newproject` still saves to a temporary directory; `add_file` already leaves new documents pathless (#500).

- **A Type field declared `As New C1` makes its object on first use** (#1488), as measured in VB6. Declaring the Type and writing another field make nothing; copying it shares the object, which terminates when the procedure exits.

- **Compiler exchange recording and replay tooling** (#1218): versioned JSON-lines captures, explicit run-value
  placeholders, redaction checks and an offline synthetic preparation exchange. Real beta recordings follow in #1689.

- **Keyboard parameter-info regression tests** (#1262). Headless tests cover typing `MsgBox(`, the signature-help
  request position, and parameter info being open before the typing reply when the server answers after a delay.

- **Random and Binary files open, and Get and Put run** (#1646). They were refused at the `Open`, so no program that
  keeps records or structs in a file got past it. Measured on vb6.exe first, in eight batches: the bytes of every
  type, String, Variant, array and Type; records and `Len =`; EOF; a second handle and the `Lock` and `Access` clauses;
  and how, after a read past the end, the next `Put` appends where the file stopped. Line Input, Input # and Input read
  a Binary file too.

- **LOF, Loc, Seek and the Input function run** (#1645). Each stopped the program, so `Input(LOF(f), f)`, the usual
  way to read a whole file, never ran. All four were measured on vb6.exe first, with the `Seek` statement, line breaks,
  a Ctrl+Z, the code page and Output and Append files, and run as measured. `Input$` is `Input`; `InputB` waits on byte
  strings (#1510).

- **GetSetting, SaveSetting, DeleteSetting and GetAllSettings run** (#1562). A program that remembered anything between runs used to stop, often in `Form_Load`, before its first form appeared. All four were measured on vb6.exe first. On Windows they use the registry key VB6 itself uses, so a program run in HexIDE and the same program compiled by VB6 share their settings. On Linux and macOS they are kept in `program-settings.json` in HexIDE's user-data directory, which `--user-data-dir` moves.

- **`Like` runs** (#1547). Any program that used it stopped there. It now matches as vb6.exe does: `?`, `*`, `#`, `[list]` and `[!list]`, under the module's `Option Compare`, with error 93 for a pattern it cannot read. That behaviour was measured over about 190 rows, native and p-code. One known difference remains. Under `Option Compare Text`, vb6.exe takes a ligature or a sharp s for the letters it stands for, so `"ß" Like "ss"` is True there and False here (#1479).

- **VB6 filesystem operations** (#1561): `CurDir`, `MkDir`, `RmDir`, `FileLen`, `FileDateTime`, `GetAttr`, `SetAttr`, `FileCopy`, `Name`, `Kill` and stateful `Dir`, using compiled VB6 measurements.

- **Conditional compilation runs: `#If`, `#ElseIf`, `#Else`, `#End If` and `#Const`** (#1112). A module holding any
  `#If` stopped the program as it loaded, and `#Const` did not parse. Now each branch is chosen as vb6.exe chooses it,
  measured with `/make`, native and p-code. The names are the module's `#Const`s, the project's Conditional Compilation
  Arguments (`CondComp`) and VB6's `Win32` and `Win16`. An inactive branch is never parsed, so code written for another
  compiler, such as VBA7's `Declare PtrSafe`, runs unchanged. A directive's error stops the program as it loads, even in a
  branch never taken, as vb6.exe refuses to build. The module saves exactly as written: the selection exists only for the
  parser. Every personality uses VB6's constants for now (#1548).

- **The language server no longer squiggles code vb6.exe never compiles** (#1112). An inactive `#If` branch is no longer
  parsed, so a VBA7 `Declare PtrSafe` behind `#If VBA7 Then`, or a procedure whose `#If` gives it two headers, has no
  error marks. The branches are the project's: the server reads `CondComp` from the `.vbp` that lists the document. A
  directive out of place is reported on its line in vb6.exe's words. Where a condition is beyond the server's reduced
  evaluator, such as a string comparison or a function, nothing inside that block is marked.

- **A control's `ZOrder` method** (#1503). `ZOrder 0`, or no argument, brings a control to the front of the controls
  like it in its container, and `ZOrder 1` sends it to the back, as measured on vb6.exe. A Label never rises over a
  windowed control, a container takes its contents, and the position is 0 or 1 or it raises VB6's error. A program
  that called it used to stop as not implemented.

- **A control HexIDE does not model is shown in the designer** (#157). An ImageList, a Toolbar or any other control
  HexIDE carries without modelling used to be invisible, so a developer could move a button onto it unknowing. Now
  each is a box where VB6's IDE puts one: at its position, sized by its `Width` and `Height`, or 1200 by 480 twips
  when it records neither, as VB6 measures it. The box names the control's class and says HexIDE does not support
  it; it cannot be selected or moved, and the control is still saved exactly as it was read.
- **A ComboBox raises Click, Change and DropDown** (#1429). It raised none, so a program's `Combo1_Click` and
  `Combo1_Change` never ran, whatever the user or code did. Now each comes where vb6.exe raises it, measured with real
  input, native and p-code:
  - **Click** for every item chosen, by the mouse or an arrow key, even the one already selected, and for code's
    `ListIndex` when it moves the selection;
  - **Change** for typing, and for code's `Text` when it changes, but not for choosing an item;
  - **DropDown** as the list opens.

  Typing an item's text into the box selects nothing, as in VB6.
- **A ComboBox has a Text** (#926). It had none, so code reading `Combo1.Text` stopped, and a combo's Text could be
  neither set in the Properties window nor drawn. Now a Dropdown Combo's and a Simple Combo's Text works as vb6.exe's
  does:
  - code's Text selects no item, even one it matches;
  - choosing an item puts its text in the box.

  A Dropdown List's Text is refused at run time until its Style is modelled (#1428), and is never saved, as in VB6. A
  newly drawn TextBox or ComboBox starts with its name as its Text, as VB6's designer gives it.
- **A ListBox's MultiSelect** (#1413). A list set to Simple or Extended used to run single-select, and its `ListIndex`
  read -1 where VB6 reads 0. Now it selects as vb6.exe's does, with real input measured, native and p-code:
  - **Simple** toggles the item clicked, and Space toggles the focused one;
  - **Extended** selects the item clicked alone, Ctrl+click toggles it, and Shift selects a range from the anchor;
  - **`ListIndex`** is the focused item, and `Selected(i)`, `SelCount` and `Text` read and set the selection as VB6's do.

  MultiSelect is in the Properties window, saved as VB6 writes it, and read-only to a program, as in VB6.
- **Shared DAP protocol capture** (#1166). The DAP library can record wire traffic and process diagnostics
  in the existing inspector's conversation log, with bounded retention and source-path pseudonymisation on
  export. A host that launches external debug sessions from the IDE remains subsequent work.

- **DAP adapter process ownership** (#1162). The client library launches explicit adapter commands, retains
  bounded stderr diagnostics and exit status, and cleans up unresponsive processes. Backend selection,
  protocol-inspector capture and external debugging through the IDE remain subsequent work.

- **DAP wire client foundation** (#1160). A stream-based client library supports framed requests, ordered
  events, adapter errors and bounded connection teardown. External debugger launch and IDE integration remain
  subsequent work; this does not yet change F5 or expose an external debugger in the UI.

- **Text clipboard operations** (#1156). `Clipboard.Clear`, `SetText`, `GetText` and `GetFormat(vbCFText)` now
  use the host clipboard, enabling Notepad's Edit menu, Cut, Copy and Paste. Defaults, ANSI conversion, NUL
  truncation and argument errors follow measured VB6 behavior. Non-text operations remain explicitly unsupported;
  setting text over non-text formats is refused until they can be preserved (call Clear first).

- **A TextBox's `MultiLine` and `ScrollBars`** (#1340). They were kept in the file and ignored, so Enter added
  nothing, no long line wrapped and no box drew a scroll bar. Now a MultiLine box takes Enter as a CR LF on every host,
  wraps unless it has a horizontal scroll bar, and draws the bars it asks for. A single-line box draws none, which also
  ends the vertical bar fragment a short one showed (#914). Both read back at run time and refuse a write with 382, as
  vb6.exe measured.
- **A TextBox's `SelStart`, `SelLength` and `SelText`** (#1150). They raised 438. They now read and write as vb6.exe
  measured: setting SelStart drops the selection, positions past the end clamp, a negative one is 380, and SelText
  leaves the caret after what it put in.
- **A form's `WindowState`** (#1152). Reading or setting it stopped the run, and a form saved maximized opened at its
  normal size. It now reads and writes as vb6.exe measured: 0 until the form is shown, then the state it is in, with
  380 for a value other than 0, 1 or 2. A form saved minimized or maximized shows that way.
- **The CommonDialog control** (#1084). A form holding one used to be refused at run time. Now `ShowOpen`,
  `ShowSave` and `ShowFont` show the IDE's own dialogs, and an automation client can answer the pickers with
  `answer_next_file_dialog`. Cancel and `CancelError`, `FileName`, `FileTitle`, `DefaultExt` and the Font properties
  behave as vb6.exe measured, and the control's 102 constants resolve in a project that references it. The form still
  saves byte for byte. `ShowColor`, `ShowPrinter` and `ShowHelp` are still to come.
- **`Command`, and `Left$` in a form's code** (#742). Both stopped a run. `Command$`, `Command` and `Command()`
  now give the project's command line arguments, empty where it has none. `Left$("abc", 1)` in a form's code is
  VBA's `Left$`, as vb6.exe measured.
- **Text files** (#1145). `Open` For Input, Output and Append, `Line Input #`, `Print #`, `Close`, `FreeFile` and
  `EOF` used to stop a run at the first of them. Now they read and write as vb6.exe does, byte for byte:
  - lines end at CR or CR LF, and Ctrl+Z ends the file;
  - numbers are printed with their sign's space, and commas move to 14-column zones;
  - text is in the ANSI code page;
  - the errors are VB6's: 52, 53, 54, 55, 62, 75 and 76.

  Every rule was measured, native and p-code. Random and Binary files, `Input #` and `Write #` are still to come.
- **The Line control** (#163). A form holding one used to be refused at run time, since #857. Now:
  - it loads, runs and saves byte for byte, VB6's About Dialog included;
  - it draws pixel for pixel as VB6 does: dashes, widths, and which of two lines is on top;
  - its members read and write from code, with VB6's types and refusals.

  The designer draws a Line and moves it by the rectangle it covers. Every rule was measured on vb6.exe. Still to
  come: the toolbox entry, and dragging one endpoint at a time.
- **`RGB` and `QBColor`.** They stopped a run with "Sub or Function not defined"; both now return VB6's Long,
  with its rounding, clamping and errors, measured.
- **The protocol inspector says when a server's bytes actually moved**, not only when a message was prepared. For
  a server started over standard input and output or a named pipe, the timeline now shows when the first message
  began to be written, when it was handed to the server, when the IDE began waiting for a reply, and when the
  server's first bytes arrived. A server that seems to ignore the IDE can now be told apart from a message that
  never reached it.
- **`--ansi-code-page <n>`, in Debug builds**, reads and writes VB6 sources as a machine whose ANSI code page is
  `n` would, so a file from, say, a Japanese machine can be checked on a Western one.

### Changed

- **Silent-server warning test failures include the connection attempt and recorded logs** (#1937),
  including exception details, so an early initialize failure can be distinguished from the expected timeout.

- **Headless font failures report their stage at startup** (#1578). The Integration test app probes the
  default Bold face once and reports the family name and whether glyph creation returned null, so a
  recurrence of the intermittent macOS failure carries evidence. Its underlying cause remains open.

- **Changelog entries are one file per change** (#1375). Each change records its entry under `changelog.d/`,
  named for its issue, and `scripts/changelog-gather.sh` folds them into this file at release, so pull requests
  no longer conflict with each other here on every merge. `ChangelogFragmentTests` checks each fragment.

- **Merges wait for every head-commit job, including advisory macOS** (#1331). The contributor and agent
  guides now require all jobs to finish without red and main's latest run not to be red; a known flake
  must have its run posted on its issue and be re-run green first. The workflow comment records that
  Windows is now required by branch protection and why macOS remains advisory.

- **The VB6 fidelity oracle is split by subject** (#1216). Its index and probe harness are in
  `docs/vb6-fidelity-oracle/README.md`; the measured rows are preserved in separate subject files.

- **MCP restart test diagnostics** (#778): the first call after a restart reports phase timings and
  the full exception chain on failure. Passing runs keep debug timings in their test output. The test
  uses the SDK's original HTTP transport and states that reconnect attempts are unavailable from the
  SDK; the 20-second bound is unchanged.

- **MCP SDK 2.2.0** (#764). The automation server supports discovery and the sessionless 2026-07-28
  protocol, while keeping legacy clients stateless across IDE rebuilds.

- **Native calls use source-generated marshalling** (#608). All P/Invokes now use `LibraryImport`,
  with explicit string and Boolean marshalling. The three interop projects now permit generated unsafe
  marshalling, with a test guard against handwritten unsafe code in those projects.

- **Personality specification matches its implemented scope** (#419): personalities control menu entries
  and project types; removed the unsupported claim that they control toolbar buttons.

- **Shutdown wire documentation** (#368) records rumdl’s rejection of `"params":null` and distinguishes
  it from StreamJsonRpc’s null argument object, which omits the member. The client is unchanged.

- **Full-text language-server sync is deliberate** (#282). Documented that servers declaring Incremental
  receive full-document changes too, as LSP permits. Incremental sync is deferred until a server needs it
  to justify the risk of desynchronizing document copies; client behavior is unchanged.

- **The Windows installer is `hexide-windows-amd64-setup.exe`** (#2051). Its name used to carry the version,
  so hexide.io, which links every download through the latest release, could not link it. The name is now
  fixed, like every other download. THIRD-PARTY-NOTICES.md now credits Inno Setup, whose setup code the
  installer carries.

- **The automation server’s loopback gate is exercised through real HTTP requests** (#773). The IDE and
  the Kestrel test server share its middleware wiring; foreign Host and Origin headers are refused on
  `/mcp`, and a foreign Host is refused on `/health`, while loopback clients are answered.

- **The code window shows the whole file, header included, and one line number now means the same thing
  everywhere** - to the editor, to a language server, to the interpreter and to the debugger. A form's
  designer block and a module's `Attribute` header are no longer hidden from the code window.
- **That header opens folded**, into one line at the top of the window, so a form's code still starts where
  it did. Expand it and it stays expanded in that window, through formatting, a change in the form designer
  and a reload, until you fold it again. It needs no language server. A module whose header is a single line
  has nothing to fold.
- **The header and a procedure's `Attribute` lines are drawn in grey**, so the lines only the IDE writes look
  it. Each theme sets its own grey, and each stays legible on that theme's editor. A folded section's label
  takes the same colour, which makes those labels legible on a white or Dark editor, where the old grey was
  not. A web or mail address in those lines is greyed with them and is no longer a link. A theme pack sets
  the colour as `ReadOnlyText`.
- **Undo in the code window never undoes a designer change.** A change committed in the form designer
  reaches the code window as a rewrite of the header at the top of it, and Ctrl+Z there undoes the last
  thing typed in that window, exactly as before. **One consequence is worth knowing:** undoing a code edit
  made *before* a designer change costs the redo for it. The header has to be put back afterwards, and
  putting anything back is itself a change, which is what clears a redo stack. The alternatives were worse -
  discarding the whole history, or refusing to undo past the designer change at all.
- **Opening a file leaves nothing to undo.** Previously the first Ctrl+Z in a newly opened code window
  emptied it, because loading the text counted as an edit.
- **Reloading a file changed outside the IDE discards that window's undo history**, as reloading it into
  the form designer already did. The history described a document that is no longer there.
- **Only the IDE rewrites a file's header or a procedure's `Attribute` lines.** Now that the code window
  shows them, the commands that write into it keep off them. Formatting leaves them as they are. Find and
  Replace do not search them, as VB6's Find never searched the header it hid: searching a form's code for
  `Command1` finds it in the code rather than on the control's line in the designer block, and replacing
  every `Command1` does not rename the control behind the designer's back. Insert File puts its text after
  them. A rename that would reach them is
  refused with a message saying why - except for the renamed procedure's own `Attribute` line, which
  follows it. Add-ins and automation clients are refused the same writes, and told so. Typing keeps off
  them too, and cannot split a procedure from its `Attribute` lines: nothing can be typed at the start of
  one, and Delete at the end of a declaration cannot join the line below onto it. Nor can Replace, a
  rename, formatting or an add-in. Deleting or cutting a whole procedure takes its `Attribute` lines with
  it.
- **The bundled language server keeps to the same rule itself**, rather than leaving the code window to
  discard what it should not have sent. It reports nothing inside a header or a procedure's `Attribute`
  lines, its formatting touches only the lines that change, and rename and highlight leave those lines
  alone. So renaming a local that shares its name with a property the layout sets - a `Caption`, a `Text`,
  an `Index` - renames it in the code instead of being refused because the layout uses the same word. A
  control's or the form's own name is still not renamed from the code, and the code window now says so
  before asking for a new name: rename it in the Properties window. Another language server still gets the
  code window's protection.
- **The warning above the code of a form HexIDE cannot save now says what it means**: the file will not be
  saved, its code included, so typing in that window is refused. Typing now is refused everywhere in it:
  Enter, and accepting a completion, used to write a line break or a word there despite it, and an automation
  client's `type_text` and `press_key` are refused with the reason. It used to say the code could not be edited,
  which read like the header's read-only lines and was not true: Replace All, formatting, a rename, Insert File,
  undo and redo, an add-in or an automation client's `set_file_content` can still change the code there, and
  nothing they change is saved ([#701](https://github.com/hexide-io/HexIDE/issues/701)).
- **No breakpoint or bookmark can be set on a file's header or a procedure's `Attribute` lines**, by F9,
  Ctrl+F2, a click in either margin or an automation client; the status bar says why. Those lines never run.
  One already there can still be removed, and one found there among a project's saved marks is dropped as the
  project opens, with a note in the log.
- **Bookmarks and breakpoints saved by an earlier HexIDE stay on the statements they were set on.** They were
  counted from the first line of code and now count from the top of the file, so the file a project keeps them
  in (`<project>.user.hexproj`) is migrated as the project opens and rewritten once, as version 2, with the
  marks under new keys, `fileBookmarks` and `fileBreakpoints`. A mark for a document whose file is missing is
  kept as it is, and moved by the first opening that finds the file. A mark the old code window allowed on what
  is now a read-only line, such as a form's `Attribute VB_Name`, is dropped instead. **Going back to an earlier
  HexIDE afterwards costs those marks:** it shows none of a migrated file's bookmarks or breakpoints, and HexIDE
  0.2.0 and earlier delete them the next time they write that file, which saving the project or setting or
  clearing any mark does.
- **Editing code while a program is paused asks about resetting it only when the edit actually lands.** A
  keystroke in the header writes nothing and no longer asks, and nor does a change made in the form designer.
  Paste, cut and deleting a selection now do ask: until now they slipped past the prompt by every route, the
  keys, the menus and the toolbar alike.
- **For automation clients: `get_file_content` returns a form's, module's or class's whole file**, header
  included, whether or not it is open in the IDE, where it used to return the code alone. Its line 1 is the
  file's first line, as the breakpoint, diagnostic and debugger tools count, and an editor offset indexes it.
  `set_file_content` takes that text back unchanged, or the code alone as before. A whole `.frm` is no longer
  refused for being one: only a header that differs from the document's is refused, and nothing changes. Its
  reply now counts the lines the document holds from the top of the file. `hasUnsavedChanges` means what it
  did. A client that edits what it read and sends it back needs no change; one that searched `content` for
  line numbers now finds them counted from the top of the file.
- **For automation clients: every tool that takes a form, module or class by name finds it the same way** -
  in any loaded project, without regard to case, with an optional `project` for when a group holds two of one
  name. Without `project`, such a name is refused and the refusal lists both. `set_control_property`,
  `move_control` and `add_control` were the exceptions: the first looked only in the startup project, and the
  other two used whichever open designer of that name came first. So with a group open, a bare name those two
  accepted may now be refused as ambiguous; pass `project`. `add_file` takes `project` too, for the project to
  add to. The reply of every tool that takes a document's name now names what it found in `project` and
  `document`, spelled as the IDE spells them, and so do `add_file`'s reply and each `get_diagnostics` item; a
  diagnostic for a file two projects of a group share names neither. Where a reply also carries a `uri`, the
  tool's description now says what it is: the name the language server knows the document by. `get_debug_state`
  and `get_call_stack` name the running project. Not yet: the run-control replies' "Paused at" note, the
  locals' and watches' `context`, the designer undo, redo and format tools, and the tab tools, which take and
  report a tab's title, still name a form or module without its project.
- **For add-in authors: `AddinDocument.Content` is now the document's whole file**, as the code window shows it - a
  form's designer block, a class's header and the leading `Attribute` lines first, then the code - where it used to
  be the code alone. Every position on the add-in surface counts from the top of that file - selections, edits,
  navigation and diagnostics - where in 0.2.0 it counted from the first line of code, so line N of `Content` is
  line N everywhere. An add-in that counted lines itself is out by the header's length until it counts them in
  `Content`. `SetContent` takes `Content` back unchanged, or the code alone, and keeps the header either way; a header
  that differs is refused. **New `TrySetContent`, `TryApplyEdits` and `TryNavigateTo` say why a call was refused**:
  an unknown or ambiguous name, a header the call would change, or a line the document does not have. **New
  `IDiagnosticsAccess.TryGetFor` says why a name found no single document**, where `GetFor` answers an empty list for
  that and for a file with no diagnostics alike. The existing members keep their signatures and answers, so a
  packaged add-in keeps running; and the new ones have default implementations, so a hand-written `IEditorAccess` or
  `IDiagnosticsAccess` keeps compiling. A line outside the document passed to
  `NavigateTo` now moves nothing, where it closed the IDE, and navigating to a document open behind another tab
  brings it to the front, where the caret used to move out of sight.
- **The AI Chat panel is told, and tells you, when the IDE refuses an edit.** It is shown the whole file, header
  included, and told the header is read-only. An edit it asks for, or a block you apply, that would change the
  header is refused: the reason is shown in the transcript and the assistant is told it, on both paths, where
  before the edit was reported as done whether it was or not. Asking for the diagnostics of a file name two
  loaded projects share, or one none has, is refused with the reason rather than answered with no diagnostics.
  Its privacy notice now says the active file's contents are sent, layout and captions included, and is
  shown once more to anyone who saw the old one, which said "code".

### Fixed

- **MCP: `dump_visual_tree` cuts a tree too large for a client to take inline, and says so** (#1982). The whole IDE
  window ran to 66,000 to 84,000 characters, which Claude Code saved to a file instead of showing. A tree over 40,000
  characters is now cut at the most levels down that fit, and the `note`, written first, says where and how to see
  the rest.

- **MCP: `dump_visual_tree` no longer lists a row a long list has scrolled away from** (#1981). The list keeps the
  row a Tab into it would land on, usually the selected one, realized out of view, and the dump listed it with
  `isOffscreen: true`. It is now left out, as other rows out of view are, unless it has keyboard focus, and `select`
  with its value scrolls to it first.

- **MCP: every reply that names a waiting dialog says what it is** (#1975). The reset prompt and the run-time error
  dialog are both titled "HexIDE". Four replies named a dialog by its title alone: the program wait, keyboard typing's
  stop, the key refusal and `close`'s refusal. They now give its kind, first line and buttons where it has them, as
  the `modalDialog` note does since #1624.

- **A program reads and sets a control's TabIndex and TabStop** (#1974). Reading either stopped the run with "Method or
  data member not found". Setting TabIndex now moves the control in the form's one tab order, renumbering the rest, as
  vb6.exe does, and the running form tabs in that order.

- **A made program starts** (#1971). File → Make writes the standalone runner, renamed, beside the project
  archive, and that runner is now a single self-contained executable, with .NET and the native libraries
  inside it. So a made program is one file plus its archive, and it runs on a machine with neither .NET nor
  HexIDE installed. Since the runner stopped being compiled AOT (#30), Make had been copying an executable
  that needed `HexIDE.Standalone.dll` and the rest of its publish folder beside it. Every program made that
  way exited at once with `0x8000809A` ("The application to execute does not exist"). **Programs made with
  v0.2.0 don't start, and need making again with this release.** The framework-dependent download grows
  accordingly, since its runner now carries a runtime of its own. A made program on macOS hasn't yet been
  started, so it is unverified there.

- **MCP: `take_snapshot` no longer throws "Positive number required" for a popup it cannot place** (#1960). A popup
  reported on no screen, or so far from the window that the image would pass 16,384 × 16,384 pixels' worth, is left
  out, and the reply's `note` says what it held, where it was and why. The window and every other open popup are
  still drawn.

- **CI actions use their supported Node 24 releases** (#1950). Build and publish workflows use the
  current GitHub action majors, and the release-writing action is pinned to a full commit SHA.

- **Active-form Save integration tests wait for completion** (#1906). Save, focus and command-requery
  assertions use bounded condition waits with the last observed state in timeout failures, avoiding
  timing failures under contention. The requery observer stays attached through the Save command's
  retained subscriber while waiting.

- **Long addition chains no longer crash the bundled language server's symbol and declaration walks**
  (#1894). Bound visitor recursion also protects Option Explicit checks while retaining declarations
  and symbols after the expression.

- **Long operator chains raise run-time error 28 instead of crashing the IDE** (#1893). The interpreter checks
  available stack space during expression execution, and declaration collection skips expression subtrees.
  Conditional-compilation expressions also check finished-tree depth before evaluation, refusing excessively
  deep chains through the existing not-an-expression path instead of terminating the host.
  Module-level constant-expression validation also checks available stack space before recursing, including
  on smaller Windows-sized stacks.

- **The tree hygiene guard detects C1 controls in Git for Windows' UTF mode** (#1881). Its pattern
  matches Unicode code points explicitly; the selftest exercises UTF matching on Linux too, including
  invalid UTF-8 alongside a control and ordinary punctuation that must pass.

- **Insert now toggles overtype in the code window** (#1870). The status bar switches immediately
  between its localized INS and OVR labels, without waiting for the caret to move.

- **Object Browser inputs and lists have localized automation names** (#1869). Screen readers and automation can identify the library selector, search field, search results, classes and members without relying on position.

- **Scroll bar buttons use the IDE language** (#1868). Screen readers and automation now receive localized
  line and page action names on vertical and horizontal scroll bars, including after a language change.

- **New event handlers keep the caret in their body** (#1865). A diagnostics refresh no longer reselects the
  Procedure box entry and moves typing onto the `Sub` declaration.

- **A form's `Move` runs** (#1569), where it stopped the program as not implemented. As measured on vb6.exe, it takes
  twips whatever the form's ScaleMode, checks every value before moving anything, and raises one Resize for a change of
  size, where assigning Width and then Height raises two.

- **Code windows and designers stay in the IDE** (#1361). Their tabs no longer offer Float or Float
  all, and float attempts keep the document docked instead of losing it in a hidden window.

- **The edit-while-running reset prompt** (#1360) uses VB6's measured wording and OK/Cancel buttons. Cancel reverts the edit and keeps the run; OK keeps the edit and ends the run. Updated all shipped translations.

- **Quick info during an external run** (#1347): hovering requests language-server quick info while the external
  program runs; a selected stopped frame still takes precedence for data tips. Headless regression tests cover
  this routing and hovering a visible identifier after scrolling.

- **Integration tests close the windows they open** (#1332). Dialogs and hidden windows no longer leak
  into later tests; a suite-wide guard reports any window left open and the test that opened it.

- **Running-form replies wait for loops resumed after a dialog, even after an earlier DoEvents** (#1318). A watch
  taken during a busy loop also stops attributing an unrelated dialog left open earlier to the action.

- **Call Stack row automation names follow the IDE language** (#1260), including the line label announced by screen readers and used in automation paths.

- **Selecting a Watches child no longer edits or deletes another watch** (#1229). Edit and Delete act only on a selected top-level watch; rebuilding the list clears selection.

- **A language server that stops reading can no longer hold HexIDE open when it closes** (#1221). Stopping a
  server waited two seconds for its answer to `shutdown`, but sending `exit` had no deadline. A server that had
  stopped reading left the client's last write unfinished, and `exit` waited behind it for good. Sending `exit`
  now has the same two-second deadline, and the connection is closed after it. A new test server that misbehaves
  on demand drives this and the client's other failure paths. It ignores `shutdown`, stalls or dies halfway
  through a reply, and sends malformed frames and floods.

- **Disposing a debug adapter during a request write reports `IOException` consistently** (#1192), rather than
  exposing a scheduling-dependent `ObjectDisposedException` from the disposed process pipe.

- **The minimap follows code folding** (#1131): hidden lines take no space, the viewport marker spans the visible rows, and clicks target visible lines. Folding and unfolding redraw the map.

- **Pasting a declaration with its attribute run at another described declaration's end keeps both runs separate** (#1041). The pasted declaration now starts after the existing run, so saving cannot give both members' descriptions or dispatch ids to one member.

- **Deleting a described declaration through Replace, Replace All or an add-in range edit takes its Attribute lines with it** (#1038), matching deletion in the code window. Non-empty replacements keep the run.

- **Toggle Fold leaves Cmd+M to Minimize on macOS** (#1014). The command has no default shortcut or menu
  gesture there; Ctrl+M still toggles folds on Windows and Linux.

- **The diagnostics reopen regression waits for the reopen answer** (#963). Its scripted server now
  distinguishes the initial answer from the fresh one, so a slow run cannot mistake the initial answer
  for completion and report the close's empty clear as a later publication. The failure trace names that clear.

- **Status bar caret position and insert/overtype labels follow the selected language** (#960), including live language switches, with translations in every shipped pack.

- **The code window names form handlers `Form_<Event>`** (#937). Its Object box lists `Form` and
  `UserControl` rather than the root component's name; form events include Load and Resize, and an
  existing handler is selected instead of adding another stub.

- **The last control added to the designer selection is the reference** (#928). Its primary handles and Properties follow the selection, and Align and Make Same Size use it, including after reselection.

- **Short TextBoxes keep their text visible** (#914). Their vertical padding now follows the measured
  font line height, so single-line boxes at 285 and 315 twips also hold the taller default Windows font
  in the designer and running forms.

- **The Font dialog selects an uninstalled current family** (#912). The family is offered in sorted order,
  including MS Sans Serif, and OK keeps its name. The property picker passes the stored name without rendering fallbacks.

- **The Object Browser and Properties object box show control class names** (#905), such as TextBox and CommandButton, while new controls keep their existing default-name prefixes. Object Browser search also finds those class names.

- **Object Browser project classes stay current** (#904). The class list follows form and module additions, removals and renames, along with project renames. Deleted classes are removed from navigation history.

- **The Object Browser loads VBA built-ins** (#903). A capable running language server supplies the Globals members; before one starts, the browser explains why they are unavailable and retries when VBA or All Libraries is selected again.

- **Object Browser status rows stay under VBA** (#903). All Libraries shows only real classes, so opening the browser before a language server starts no longer adds a no-server entry to the combined class list.

- **Project Explorer Save and Save As now save the selected form** (#902), through the same service as the designer. Project → Add MDI Form is disabled until MDI forms are implemented.

- **Designer tab stays marked as saved after deleting a control** (#901): releasing a pointer selection now
  ends the designer's drag, so a later Delete key commits the deletion, records its undo and shows the tab's
  unsaved-change marker.

- **Docked panes keep their full opacity after switching tabs or reopening tools** (#900). Disable Dock's
  reveal animation, which could leave the designer and tool contents dimmed at 85% or 72.25% opacity.

- **Save Form and Save Form As follow the active tab even while a tool window has focus** (#899).
  The shell delegates to the active designer or form code window, preserving format-on-save. Switching
  tabs refreshes the commands without requiring a focus change.

- **Start with VB6 shows its shortcut once** (#897). Removed the embedded Alt+F5 from the menu label in
  English and all 29 translations; the gesture column continues to show the live keymap's shortcut.

- **The form designer paints its title bar** (#896). It now uses the active title-bar brush directly,
  restoring a readable white caption on Classic's navy bar and removing a failed MDI ancestor binding.

- **Named-pipe process tests tolerate a loaded runner** (#892). Wait for stderr, exit and close callbacks
  directly with a two-minute safety bound, and name the missing callback on timeout rather than implying
  that an exit code was lost.

- **Bookmarks and breakpoints survive a conflicted external header change and a reopen** (#884).
  Sidecar version 3 counts code marks from the end of each document's header, with separate file-relative
  entries for existing header marks. Earlier marks migrate on open; older builds preserve the new keys.

- **Break mode shows in the IDE title** (#837). Paused programs show a localized `[break]` tag and clear the running status message. Design and run tags and the no-project title are localized too, and refresh when the language changes.

- **Program message box buttons follow the IDE language** (#828), with all seven captions translated in every
  shipped language pack. The standalone runner keeps English.

- **Made programs leave carried files out of their package** (#750). Their project item lines are omitted,
  including lines reclassified from modules or classes, so they cannot publish paths back to the developer's
  source tree. Other project entries keep their order, and ordinary project saves still include carried files.

- **Make Project messages follow the IDE language** (#747). All five messages are translated. An unsupported
  platform message now names supported systems, and a failed build says the program was not made with an Error icon.

- **Carried files keep their bytes when saved** (#745). Invalid UTF-8 is read and written as Latin-1,
  preserving untouched bytes; saving an unchanged buffer does not rewrite the file.
- **Carried-file save refusals explain why nothing was written** (#745). An edit the file's encoding cannot
  hold now shows the source-encoding warning, naming the file, code page, character and line. The original
  bytes stay untouched, the edit stays unsaved, and the refusal is logged as a warning.

- **Menu shortcut labels follow keymap changes immediately** (#732), including clearing unbound shortcuts.
  Bookmark menus also derive their labels from commands, preserving platform-specific modifiers.

- **VB6 keywords are highlighted regardless of case** (#716). `Begin`, `begin` and a standalone `End`
  now receive their keyword colour, as do keywords typed with different casing from the syntax definition.

- **Light syntax colours meet the editor contrast bar** (#713). Metadata keywords use a darker magenta
  that clears WCAG AA 4.5:1 on Classic’s white editor. Tests cover every named light colour and include
  metadata keywords in both dark palettes, refusing missing or non-solid foregrounds.

- **Dark and Abyss warning colours** (#712). Warning banners now use dark amber backgrounds and visible borders;
  validation errors use legible light red text. Shipped dark packs are checked for every mapped colour key.

- **Event-handler navigation skips the file header** (#711). A designer caption naming the handler no longer takes the caret into the designer block or prevents a missing handler from being generated, from either a double-click or the Procedure box.

- **Delete in the code window removes the next character when nothing is selected** (#708), including through
  the Edit menu. Editing during a run still asks whether to reset the project.

- **The automation gap catalogue now records gutter clicks as supported** (#707). `interact click`
  already reaches breakpoint, bookmark and fold margins through editor-relative coordinates (#1033);
  the closed entry preserves the original observations and documents the targeting recipe and pending
  live verification.

- **Find explains protected matches** (#705). When text occurs only in a file's header or procedure
  `Attribute` lines, Find says why it skips them. Replace All reports skipped matches beside replacements.

- **Find Up visits other open documents before wrapping** (#703). From offset 0 under All Open Documents,
  plain-text Find now searches the other documents before returning to the bottom of the active document.

- **End-of-line syntax errors name the token** (#665). Whitespace-only offending tokens now read
  `end of line` instead of empty quotes in unexpected-input and syntax-error-near messages.

- **IDE timer failures reach the log** (#652). The dock-layout save, language revert countdown, minimap
  redraw and designer code-navigation follow-up log exceptions with their purpose and stack. They remain
  nonfatal; VB6 Timer events keep the interpreter's existing runtime-error handling.

- **MCP shutdown ordering** (#644): finish the reply before closing the main window, and keep the
  automation server alive when shutdown is cancelled by stopping it only on desktop exit.

- **Translated control rename refusals** (#629). Empty and duplicate names now use the active IDE language in the Properties window and `set_control_property`, with translations in all 29 shipped language packs.

- **Form Layout previews the form it represents** (#576). The thumbnail shows the form name, follows
  renames, and disappears when the form is removed or there is no form to preview.

- **Saving IDE settings preserves hand edits and other instances’ changes** (#557). Only properties
  changed in this instance are merged into the latest `settings.json`, so a window move no longer
  overwrites trust settings such as `revocationListUrl`. Settings are replaced atomically.

- **Icon-only buttons have localized automation names** (#542): Dock pane buttons and tab scroll arrows, document-tab
  close buttons, designer caption buttons, dropdown toggles and property pickers. A headless render-and-walk guard
  checks the main window, designer, Properties, Project Explorer, Object Browser and New Project dialog for type names
  and unnamed rows.

- **Localized the code window’s Rename prompt** (#537): its title and new-name label now follow the IDE language in every shipped pack. Shared dialog buttons remain tracked by #828.

- **Code-window writes keep the document's line endings** (#530). Enter, Insert File, automation typing and
  whole-content replacements (including add-ins and AI Chat) normalize new line breaks to the document's own.
  LF files stay LF; a buffer with no line break starts with CRLF. Saving does not rewrite existing terminators.

- **Command-line output redirected by a Windows batch file is preserved** (#528). Help and refusals
  write to the inherited file or pipe before attempting to borrow a console, including when the
  launching cmd has no console window.

- **Properties window values no longer scroll vertically inside their rows** (#524). Single-line text
  and numeric editors disable vertical scrolling in both the Alphabetic and Categorized lists.

- **Every routed application command can be rebound by a keymap** (#504, #415). Call Stack,
  Reset Window Layout and Go To Declaration now participate in pack bindings and Default restoration;
  a test guards the command table against missing, extra or miswired entries.

- **Foreign-server checksum mismatches fail visibly outside CI** (#487). Rejected downloads record the
  expected and actual digests for an ordinary test to report, while affected protocol tests skip with a
  checksum-specific reason instead of disappearing during discovery.

- **An unanswered language-server request no longer waits forever** (#486). Requests have a 30-second
  local deadline, compose with caller cancellation, and record a timeout while keeping the connection usable.

- **External changes are watched after first save and Save As** (#476). Watches follow loaded forms and
  modules in subfolders and shared directories, update when documents are added, removed or repointed,
  and release the directories actually attached when a project unloads.

- **Foreign-server diagnostics waits report a process crash as a crash** (#449). The lazy-start,
  configuration-file and untitled-document tests name the connection, non-zero exit code and outstanding
  requests, with the captured conversation, instead of reporting only missing diagnostics. No retry is added.

- **The tree-hygiene link scan refuses to pass if it cannot create its temp file** (#443).
  It uses `mktemp`, honours `TMPDIR`, and removes the file on exit instead of leaving a predictable PID path.

- **Hygiene selftest pins scan scope** (#442). Probes now catch broadened documentation allow-lists
  and script exclusions, ignored build output re-entering scans, and root-level Markdown links being
  skipped. Probes outside the scratch directory refuse to overwrite existing files and are cleaned up.

- **The tree-hygiene guard accepts Markdown link titles, angle-bracket destinations and percent-escaped
  filenames** (#438). Existing files linked with these forms no longer produce false dangling-link failures;
  the guard's selftest covers all three alongside a plain destination.

- **Localisation test packs stay out of the shipped assembly** (#423). The synthetic `zz` and `zz-ZZ`
  fixtures now belong to the test project; they were never offered in the language selector.

- **Protocol inspector pending count appears as traffic arrives** (#401). The visible inspector polls a
  cheap capture counter while keeping the grid still until Refresh; filters and ring eviction no longer
  distort the count of new entries.

- **Workspace folder names no longer disclose project names in conversation exports** (#397).
  HexIDE sends the folder URI's session pseudonym as the handshake's folder name, keeping textual
  body redaction intact. Names in server-authored fields remain outside this fix.

- **A wedged language server no longer blocks IDE shutdown** (#392). The shutdown request has a two-second
  deadline, `exit` is still attempted, and stdio disposal waits up to two seconds after killing the child.

- **Report unrecognised pipe roles** (#383). A misspelled `pipeRole` on a pipe language server now
  produces a configuration warning while keeping the existing `connect` fallback.

- **The tree hygiene guard catches Windows user-profile paths in LSP URIs** (#366), including
  forward slashes, case variants and percent-encoded drive colons. Clone roots under `Repos` warn
  about portability. Individual tracked and untracked path fixtures protect the check in CI.

- **Identify each stdio language server in its logs** (#364). Start, start failure, stderr and exit
  messages carry the configured server ID, so interleaved output can be traced to its source.

- **Server running commentary reaches the default log** (#359). LSP type 4 now logs at Information;
  type 5 stays at Trace. A sink-level regression and metamodel enum guard cover the logging seam
  and future protocol values; existing completion display-kind omissions remain deferred.

- **Pipe server teardown respects process ownership and bring-up** (#313). Shutdown and exit are sent
  only after initialize answers. A launched pipe server gets two seconds to exit before its remaining
  process tree is killed; a server HexIDE only connected to is left running.

- **Add-in packages enforce their manifest compatibility requirements** (#310). A newer schema, a
  newer minimum HexIDE version, or an invalid minimum version is refused even in developer mode;
  Options → Add-Ins explains the requirement. The packer stamps the schema and accepts
  `--min-hexide-version`; unknown manifest members are retained for inspection.

- **Failed add-in initialization leaves no partial registrations** (#309). Tool-window factories remain
  eager; a throwing factory records the add-in's error, removes its earlier contributions and event
  subscriptions, and lets the IDE and other add-ins continue. Cleanup failures do not replace the original
  error or stop the remaining cleanup.

- **Carried `.cls` files reach VB6 only with a VB6 class header** (#279). The first non-blank line must
  be `VERSION 1.0 CLASS` (case-insensitive); LaTeX classes keep their other extension claimants without
  spurious VB6 diagnostics. Routing is recorded on open and retained through edits until reopened.

- **A continuation separates identifier names** (#224). Splitting `val _` / `ue = 5` no longer assigns to
  `value`; the measured probe prints Long 0. Both grammar copies keep the separator between word fragments
  as whitespace, while continuations inside multi-word keywords remain legal.

- **Leading colons and labels before `End If` run** (#223). Empty `If True Then:` lines also run in the
  interpreter and parse in the language server. Jumps to labels sharing a loop terminator remain deferred.

- **Unsupported constructs fail clearly** (#181). Declaring an array of a user-defined type now stops with a
  message naming the type, instead of accepting an unusable array. Bang access in an array-result assignment
  target now names the unsupported construct instead of showing .NET's generic message.

- **Windows installer compiler verification** (part of #77): release builds always install pinned
  Inno Setup 6.7.3, checking the download's size, SHA-256 and publisher signature before running
  it, and checking the installed compiler version before packaging.

- **AI Chat reloads its settings when reopened** (#57). Changes to `chat-settings.json` take effect without
  restarting the IDE, while preserving the conversation. An in-progress response finishes with its original settings.

- **The retained Option Explicit analyzer knows designer controls and project class/module names** (#54),
  plus `vbPixels`. It uses the form header and `.vbp` declarations without cross-file binding. Live
  undeclared-variable warnings remain default-off because the baseline does not cover all external names.

- **RTL icon direction** (#40). Object Browser navigation arrows now mirror with the interface language,
  while Start keeps its right-pointing play icon. Drawn command icons and tree chevrons retain Avalonia's
  built-in mirroring without a second flip.

- **Object Browser refresh and navigation** (#24). Selecting a project type reloads its members after edits;
  double-clicking a member opens its declaration, and Escape closes the browser.

- **Standard and class module breakpoints are covered through the IDE's run path** (#10). Regression
  tests confirm that stored breakpoints stop under the correct module name and file line; the existing
  module-loading boundary is UserControl (`.ctl`) and PropertyPage (`.pag`) modules.

- **Project-load warnings follow the IDE language** (#698), including form diagnostics, the warning heading and
  overflow count, and skipped ActiveX Documents. Runtime hosts without localization retain English diagnostics.

- **The Toolbox starts on the left and remembers being reopened** (#895). Removed a dependency cycle
  that could hand the dock factory a null tool; real composition tests and constructor guards catch it.

- **Redirected command-line output starts with the text, not a byte-order mark.** `--help` or a refusal
  written to a file could begin with a UTF-8 BOM whenever something in the process had set the console to
  `Encoding.UTF8`, which also made a ConsoleOutputTests case pass or fail by test order.

- **The bundled language server counts lone CR line endings** (#1052). Diagnostics, folds, rename, highlight
  and formatting now use the editor's line numbers in files with CR, LF or CRLF, and keep off the same protected lines.

- **Reversed scroll bars run in the right direction** (#787). A bar loaded with Min greater than Max keeps
  its Value, accepts values between either endpoint, and reverses the thumb-to-value mapping.

- **Save Project keeps recognised `.vbp` lines in their read order** (#855), including renamed forms,
  missing members and reclassified carried files. A form before a reference stays before it.

- **Cross-module Const initialisation** (#893). Module-level Consts and array bounds initialise a referenced
  module's declarations on demand, in either startup order. Module cycles raise "Circular dependencies between
  modules"; a class created by the test harness's top-level code sees the startup module's completed Consts.

- **Made programs keep non-ASCII source text across machines** (#731). Make packages its source copies as UTF-8
  with a BOM; source files keep their own encoding. Standalone `--check` now reads project and form files with
  the IDE's source decoder.

- **Delete Line and word deletion ask to reset a running project** (#1025). AvaloniaEdit's editing keys now
  arm the code window's reset prompt, including Delete Line, Delete Previous Word and Delete Next Word.
  A refused edit in the file header still asks nothing, and No restores the deleted code.

- **Add-in range edits preserve member Attribute runs** (#1012). Edits that add a run, promote an orphan,
  extend a run or turn it into an orphan are refused together, naming the affected members.

- **Pasting a comment and a declaration over a described declaration keeps its attributes** (#1039). Leading
  blank lines and continued declarations work too, including through Insert File; the run stays under the
  first compatible declaration.

- **Making a project again to the same path succeeds** (#748). The new project archive is completed beside
  the destination before replacing the previous build, so the second Make includes the current source.

- **Feature catalogue corrections** (#862): distinguish unbuilt COM features from platform gates, describe refused ActiveX templates and unmodelled controls at open, save and F5, and explain the DAO Data control exclusion.

- **Unimplemented constructs name the failing statement** (#758). The runtime-error dialog now appends
  `at <statement>`, including failures inside nested blocks or called procedures, without making them trappable.

- **A form resized from code raises Resize inside the assignment** (#1570), before the next statement,
  including while hidden in Load. The first Show still raises its own Resize; layout does not repeat the assignment's event.

- **Restart stops the previous run at its time-slice yield** (#761). End followed immediately by a new run can
  no longer let the old walk continue. Faults and `End` events from an old or unrelated interpreter cannot end
  the current run, for either startup forms or Sub Main.

- **A Label's Appearance can be set at run time** (#796). It resets BackColor to the button face for 3D or the
  window colour for Flat and redraws the border, as measured on vb6.exe. The assignment was refused.

- **Data-bound controls refuse to run** (#859). F5 and made programs name the control and its DataSource before placing any controls, instead of showing its design-time value as though it were the current record.

- **MousePointer reads back the value set** (#769), including the value loaded from a form. Reading it always returned 0 even when the displayed cursor had changed.

- **Clipboard.SetText preserves other clipboard formats** (#1246). Replacing text no longer stops a run merely
  because other formats are present. A format that cannot be read is still refused before the clipboard is changed.

- **Member call statements accept a parenthesised argument without a space** (#1064). `Form2.Show(0)` and
  `Text1.Move(100)` now run as their spaced forms do, and the language server accepts them too.

- **Unimplemented faults survive reference cleanup** (#767). A raising `Class_Terminate` no longer replaces an
  engine-limit failure with a VB6 error that `On Error` can trap; termination hooks are skipped during its unwind.

- **Quiet startup bindings** (#864): Lock Controls accepts no focused form as unchecked, and the dock theme
  accepts a layout that has not arrived without logging five null-path errors.

- **Options names its Tab width, grid Width and grid Height fields for accessibility** (#950). Each name follows
  its localized label without the access-key marker, so automation can address the field by that label.

- **IDE logs survive frequent relaunches** (#1307). Pruning deletes a session only when every part was last
  modified more than seven days ago, and always keeps at least the seven most recent sessions. Logs remain
  shared across profiles; a recently written part protects its whole session.

- **AI Chat Apply preserves trailing whitespace and final line breaks** (#1068). Only the single line break
  before the closing code fence is removed; applying a whole file no longer strips its final blank lines.

- **Automation replies identify documents by project** (#886). Paused locations, locals and watches identify
  the running project; designer undo, redo and format replies name their document. Tab and editor listings
  include project and document, and tabs can be activated or closed by document name and project, with a
  code/designer choice when both are open. Ambiguous tab titles are refused.

- **Make with VB6 maps errors around continued attributes to the right line** (#968). Attribute continuations
  are hidden with their logical line; an `Attribute` line continuing code or a comment is counted.

- **WithEvents applies to each variable in a comma list** (#1021). Both parsers accept it after a comma, and
  only variables marked WithEvents bind event handlers, as measured on vb6.exe.

- **System default follows the OS display language** (#799). The UI culture is captured before the IDE
  pins its threads to invariant, so German and French systems get their language and British English
  systems get Colour Palette and Centre in Form instead of US English.

- **Untouched modules reload silently after an external file change** (#730). Not-open `.bas` and `.cls`
  files are compared in their source encoding, including a UTF-8 BOM; UserControls and PropertyPages
  use the same render comparison as forms, so their designer blocks no longer cause false conflicts.

- **Option lines no longer empty the language server’s procedure tree on a syntax error** (#939). A broken
  first procedure now retains its symbol and the same diagnostics as it does without the Option lines.

- **Debugger and language documentation corrected** (#478). Standard and class module breakpoints already
  fire in a form's run; the spec now says so, with a regression test. The `VB_PredeclaredId` rows distinguish
  an inert header from a missing default class instance, remaining VSTest filters use MTP syntax, and the
  closed MCP gap no longer calls a form's attribute header invisible in HexIDE.

- **Snapshots leave room for menus above or left of the window** (#648). The window and its popups now share
  the same image origin. `take_snapshot` reports the window offset and explains how to map inspected bounds
  into the full-size or inline image.

- **A broken assignment no longer hides later syntax errors and procedures** (#938). The bundled language
  server recovers at the next statement separator and reports each offending token once. Recovery from
  extraneous tokens and errors between procedures remains partial.

- **Bundled-server completion labels are unique and carry declaration kinds** (#940). `Date` appears once as a function; declared names take precedence over keywords and built-ins, and procedures, properties, constants, enums, enum members and types no longer appear as variables.

- **Corpus and grammar reports stay with their test run** (#1018). All four reports are written beside
  the test assembly, so separate checkouts and build output directories no longer overwrite each other's
  reports or contend for a shared temp file.

- **Corpus lanes fail when repository roots are missing** (#1016). The round-trip, grammar, header and
  region-parity checks now require `demo/` and `corpus/designer`, so losing either cannot silently reduce coverage.
  An explicit round-trip corpus still replaces the default demo root.

- **A For loop honours changes its body makes to the counter** (#841). Next reads the variable back before adding
  the step: incrementing a Long or Variant counter inside `For i = 1 To 10` now gives five passes and leaves 11.

- **Editing bundled-server tests no longer makes the server look stale** (#1017). The IDE test harness
  checks C# and grammar files in the server project only, so test edits keep the parity checks running
  and grammar edits require a rebuild.

- **The pull-diagnostics race test always exercises the race** (#812). The stub holds the fresh answer until
  the stale publication starts, so a run cannot pass merely because the fresh answer arrived first.

- **Unavailable tests report a skip** (#693). Windows-only path and file-lock checks, empty serialization
  corpus selections, and the opt-in VB6 build oracle no longer report an unearned pass. The documented
  oracle commands now use the MTP method filter.

- **The design-record guard recognises renamed requirements** (#1050). It reads the CLI’s `FROM` and `TO`
  list items, so an archived rename retires the old name and requires the new name in the live spec.

- **Foreground-window tests close their windows** (#1319). Dialogs close before their owners, so later
  headless tests no longer inherit these tests' modal dialogs.

- **Repaired three corrupted comment banners in `PropertyTextTests.cs`** (#1312). The tree-hygiene guard now
  rejects C1 control characters in text files, with a planted selftest case to catch encoding accidents.

- **The Gregorian locale test follows the platform's calendar data** (#1045). It no longer assumes ar-SA's
  first month differs from January, which failed under WSL's ICU 78 even though the program's output was correct.

- **Forced-exit cleanup order is regression-tested** (#563). A server startup failure disposes the add-in loader
  before closing consent dialogs, exits even if cleanup throws, and closes the log after the windows close.

- **A server cancelling an outdated language request no longer warns that the feature is broken** (#723).
  ContentModified and RequestCancelled replies are logged at debug, leaving the method's warning available
  for a later genuine failure.

- **Project saves and startup-project changes immediately move language servers to the new workspace root**
  (#1051), reopening every held document with its latest text even when no editor opens a new file.

- **Document changes keep rising versions** (#720). A debounced change overtaken by a flush is dropped,
  so it cannot reach the language server afterwards or replace the newer text and version replayed on reconnect.

- **An index on a class's Variant field runs** (#1435). `k.V(1)` reads the array element through a variable declared as
  the class, with error 9 past its bounds; through `As Object` the read raises 451. An in-bounds assignment leaves the
  field unchanged without error, as measured on VB6. These operations were refused as not implemented.

- **A bare `Reset` calls the module's own Sub named `Reset`** (#851), including a private sibling called from
  `Class_Initialize`, as measured on vb6.exe. It previously stopped with "Reset not implemented".

- **Library-qualified calls to missing intrinsics stop the run** (#867). `VBA.CallByName` and unknown names such as `VBA.Frobnicate`, including explicit `Call` statements, can no longer be swallowed by `On Error Resume Next` as error 461.

- **Len returns a typed scalar variable’s byte size** (#780), including Integer, Long, Single, Double, Currency, Date
  and Boolean. Strings and Variants keep their text lengths. Numeric literals and arithmetic expressions are refused
  with VB6’s measured “Variable required” compile error when executed.

- **Interpreter errors no longer print `Right(Control)` and other internal Either wrappers** (#935). Missing-member errors omit the receiver type; other type diagnostics retain the inner name and array suffix.

- **A raised For Each collection under Resume Next uses more declarations** (#969). Parenthesised calls, array
  elements, direct class methods and Property Gets, and module-qualified Functions now run the body once and raise
  92 at Next, preserving the element only for a declared array. Unavailable declarations still stop with an explanation.

- **`Val("1E+400")` raises Overflow (6)** instead of returning infinity, as measured on vb6.exe (#782).

- **An omitted `Optional o As Variant` is Missing** (#866). `IsMissing`, `TypeName` and `VarType` now
  report True, Error and 10, as measured on vb6.exe, so an `IsMissing` defaulting guard runs. Explicit
  Empty and a declared default keep their values.

- **`TypeName(Debug)` raises “Syntax error”** (#872), as measured with VB6, instead of returning the runtime proxy's class name. The error stops the executing statement even under `On Error Resume Next`.

- **Join and Filter reject allocated arrays other than one-dimensional String or Variant arrays** (#875): Join raises
  5 and Filter 13, as measured in VB6. Long arrays gave values, and 2-D String arrays raised 9. Unallocated arrays
  still give an empty string or an unallocated String array.

- **Arithmetic uses VB6's per-operator result tables** (#230). Long with Single computes as Double;
  Currency multiplied by Single or Double gives Double, while addition and subtraction convert to Currency
  first. Decimal division stays Decimal, and Byte integer division and Mod stay Byte.

- **String function error precedence** (#959): Left, Mid, Replace, Split and InStr check the measured typed value argument before reading a class object, so its error 13 (or Left's 94 for a Null length) wins over the object's 438 or default-member refusal.

- **MCP sets a non-editable dropdown by item text** (#1672). `interact set_value` uses the same case-insensitive selection as `select`, closes the dropdown and reports the selection. A miss names the available items, with a count when the list is capped. `inspect_element` reports `isReadOnly` for value providers, and other read-only values are refused with an explanation rather than a provider exception.

- **Yearless dates followed by a time** (#1445) now use the current year through `CDate`, a store into a Date and `IsDate`. Measured under en-GB with comma, slash and hyphen separators, seconds and PM; a full stop remains refused.

- **Whole-file replacement refusals report every protected region changed** (#1054). When the header and a
  member's Attribute lines differ, `set_file_content` and an add-in's `TrySetContent` now name both in one reply.

- **An empty one-line For Each over Nothing follows p-code** (#1486). Under On Error Resume Next it raises 424, keeps the loop variable and skips Next; a statement after Next on the line still runs. Other loop forms keep their measured behaviour.

- **Compiler test sockets are disposed when peer creation fails** (#1333). Loopback test helpers now own
  resources until creation succeeds, and each socket-using test checks for open handles at teardown so a leak
  fails where it occurs. Production transport is unchanged.

- **For Each locks its array until the loop ends** (#1460). ReDim, ReDim Preserve and Erase inside the loop now raise 10 and leave the array unchanged. Every way out releases the lock, so a later ReDim can succeed.

- **An Enum member named like its Enum reads qualified** (#1637): `E.E` now works in modules and classes, including across modules. Bare `E` as a value raises VB6's "Expected variable or procedure, not enum type" at use; assigning `E.E` raises "Assignment to constant not permitted".

- **Numeric Strings accept a thousands separator after the decimal point** (#1446). `CDbl("1.5,2003")`
  now gives 1.52003 under en-GB, as measured on vb6.exe SP6, native and p-code. Long, Currency,
  IsNumeric and arithmetic read these Strings too; a leading separator is refused and Val still stops at it.

- **Completion descriptions are readable through MCP, and double-click commits an item** (#1334).
  The dump reaches the description popup under the completion list; `double_click` uses the list's own
  insertion path. Snapshot composition now traverses the same description popup; its desktop rendering
  still needs a live check.

- **Automation saves explain rewritten member Attribute qualifiers** (#1043). `set_file_content`,
  `set_control_property` and `add_control` now name the old and new qualifiers in their successful reply,
  explaining why a save can write text different from what the caller supplied.

- **Named automation controls expose their visible labels** (#948). Dumps and inspection keep stable x:Name paths and add a distinct `label`; discovery searches and interaction replies use that text too.

- **A failed Let from a temporary object or App empties a Variant** (#1485, #878), as measured on vb6.exe.
  `New Collection`, an object returned by a Function, and a class with no default member used to leave the old value
  after the error. A program variable still leaves it alone, and a String destination keeps its value.

- **Procedure Consts and array bounds reject later local Consts** (#894), with VB6's measured error for
  Option Explicit on or off. Under Option Explicit, a later local Const shadowing a module Const already read by an earlier Const is
  "Duplicate declaration in current scope"; shadowing without that earlier read still works.

- **An array used as text raises Type mismatch (13)** (#879): concatenation, CStr, a store into a String, Len,
  UCase and Print # no longer use its CLR type name. A String store leaves its target unchanged. The debugger's
  own array display is preserved; a typed Long array in concatenation is refused at runtime.

- **Selection replies name the designer reference** (#951). `interact` lists the primary first when several
  items are selected and explains that Align and Make Same measure against it, including the replacement
  after removing it. Its action description explains how to choose it: select it first.

- **MCP Delete and Backspace delete the editable part of a selection reaching protected lines** (#1055).
  The key runs through the editor's own deletion path; the reply counts what was deleted and left, names
  the header or member's Attribute lines, and reports the caret and remaining selection. `type_text` also
  uses the editor's selection replacement for these spans. A wholly protected selection still refuses.

- **MCP inspection reports a window's frame state** (#1595, part 1). `inspect_element` on a Window now reports
  resizing, decorations, minimize/maximize buttons, taskbar visibility and window state from Avalonia, so a running
  form's BorderStyle mapping can be checked. Native styles are explicitly unreported. Snapshot frame capture remains open.

- **A For loop with a fractional start, limit or step runs** (#983). `For x = 0 To 1 Step 0.25` and its kind stopped
  the run whenever the counter could hold a fraction: a Variant, Single, Double, Currency or Date. Measured on vb6.exe
  first, in 80 cases: the step is added each time round in the counter's type, a Single sums in Double before it
  is rounded, as p-code does, and a Variant counter counts in the type its start, limit and step make together.

- **MCP guarded-edit refusals name the region** (#1042): the file's header or the Attribute lines describing a named member. Backward deletion explains how to remove a declaration with its Attribute lines instead of sending the caller back to the same caret offset; insertions still give a new editable offset.

- **A Double rounds to Currency from its exact binary value** (#966). Storing `1.00005`, calling
  `CCur(1.00005)` or declaring it as a Currency Const now gives 1.0001, and `CCur(0.00015)`
  gives 0.0001, as measured on vb6.exe. In `+` and `-` beside a Currency, a Double becomes a Currency the same way before the sum, so `2@ + 0.00005` is 2.0001.

- **MCP can double-click a running form** (#1389). `interact`'s `click` accepts `double` in its value, as in
  `10,5 double`, `10,5 right double` or plain `double`. It presses and releases twice, so the program's DblClick
  runs, waiting for the first click's work before the second; if the target hides or closes, it stops and says so.
  `double_click` still raises DoubleTapped and selects for the Project Explorer, but its reply now says no pointer
  press was sent and points to `click` with `double` for a running form's DblClick.

- **Module-qualified stores and array-element reads reach the module's variable** (#1006, #965).
  `Module1.G = 8` and `Module2.g(2) = 7` raised Object required, and `Module2.g(1)` read the whole array.
  Both stores now work and the read returns its element. `Set Module2.pq = New C1` holds the object,
  and `Set Module2.pq = Nothing` releases it, as measured on vb6.exe.

- **String functions honour the calling module’s `Option Compare`** (#1572). With no compare argument,
  `InStr`, `InStrRev`, `Replace`, `Split`, `Filter` and `StrComp` now use that module’s setting, including
  calls written in classes and forms. An explicit compare still wins. `InStr("ABC", "b")` in a Text module
  now answers 2, as measured on vb6.exe, instead of silently answering 0.

- **MCP paths survive growing editor text** (#1436). A collapsed layout wrapper no longer appears when its
  content begins to scroll, so the Immediate window's text-area path stays usable. Range capability keeps a
  node regardless of its current bounds. A refused path that skips a visible wrapper names it and gives the
  complete corrected path when there is one unambiguous continuation.

- **MCP project saves report unused file-dialog answers** (#1335). `invoke_menu_item` for Save Project / Save Project As and `interact` on their buttons now say when an answer armed before the call remains pending. A document save through a menu, key or click can still wait on formatting after the reply; `answer_next_file_dialog` explains that limit.

- **MCP commands bound through another view model are reachable** (#1336). `inspect_element` lists a menu item’s or button’s resolved `Command` and its binding; `invoke_command` accepts `Command`, checks `CanExecute` with the control’s `CommandParameter`, and runs it. A wrong name explains the binding and how to invoke it, including on the designer’s Delete item.

- **The code editor keeps its caret and view model in agreement** (#1608). An offset past the text now goes to its end,
  and a negative offset goes to its start; the view model reads back the position the editor took.

- **MCP keys, text and hover skip rows their list has released** (#1327). Addressing a list no longer sends input
  into a recycled row omitted from the control tree or reports the list’s path as confirmation.

- **A running form's window carries the form's own Icon, or none for (None)** (#1594). Every window carried HexIDE's
  icon, big and small, whatever the form's file said. So VB98's dialog templates, which save Icon = (None) to keep a
  dialog's caption bare, showed HexIDE's mark, and a form's own icon never appeared. A form with no Icon line keeps
  HexIDE's mark, as VB6 gives its default there. Measured on vb6.exe: the default is VB6's big icon only, (None) is no
  icon at all, and a form's own is both its big and small icon.

- **MCP shared context menus belong to the control that opened them** (#1323). A tab menu appears only under its current tab in the dump; expanding it on another tab moves it there, and collapsing it from another tab leaves it alone. Menu headers also read back opens and closes, refusing an action a handler cancelled.

- **A name declared twice is vb6.exe's compile error** (#1622, #1499). A module that declared one name twice ran,
  keeping one declaration, and so did a procedure, so `Dim n As Long` then `Static n` gave an ordinary Long. At module
  level it is now "Ambiguous name detected", and in a procedure "Duplicate declaration in current scope", parameters
  included, as the module loads. A variable beside an Enum or Type of its name, and a Property's Get beside its Let,
  still compile, as they do in vb6.exe.

- **MCP `get_form_controls` reports absent properties as null** (#1635). A Line or Shape no longer claims to be enabled when its class has no Enabled property. The summary's `visible` and `enabled` now follow `caption` and `text`: null where the control's class has no such property.

- **A double-click on a UserControl's or PropertyPage's background writes its own event** (#1632). It wrote
  `Form_Load`, an event neither root has. Now it writes `UserControl_Initialize` or `PropertyPage_SelectionChanged`,
  as VB6's designer does. The code window offers each root VB6's own events, 35 and 24, with the arguments VB6's stubs
  declare, where it offered a form's five. Measured on the release build and on SP6. HexIDE does not run a UserControl
  yet, so none of these events is raised.

- **MCP replies distinguish dialogs sharing a title** (#1365). The modal note names a message box or run-time error dialog, its first line of text and its actual buttons; other dialogs include their buttons. The window parameter explains how to discover open windows through an unknown-name refusal.

- **MCP replies name ignored arguments** (#1315). A misspelled optional parameter still lets the call run, but
  now appears in `ignoredArguments` in a JSON-object reply, or in a separate text block, with a suggested spelling
  for case, snake_case or kebab-case mismatches. Binding refusals check each parameter's actual type, so an
  overflowing `int`, numeric string or array item is named without blaming a valid `long`; serializer paths stay.

- **A Simple Combo shows its list under its edit box** (#1603). It was drawn and run as a Dropdown Combo, with a button
  that dropped its list. Its list is now always shown, in the designer and at run time, and scrolls when its items
  don't fit. A click on it picks an item as vb6.exe's does: the one already selected again, the last one from below
  the items, and a double click as Click and then DblClick, with no Change or DropDown.

- **MCP `interact set_property` reads back the value it set** (#1326), naming both sent and actual values when
  they differ. For an editor's `CaretOffset`, it reads the editor itself, so an offset the caret never took is no
  longer reported as set.

- **A numeric literal ending in its point loads, as vb6.exe compiles it** (#1615). `x = 5.` and `5.D1` failed to
  load, and the editor marked them. Both grammars now read them, as the literal with a digit after the point. A
  literal with a point and `%` or `&`, such as `2.5%`, is now vb6.exe's compile error "Syntax error", where HexIDE
  rounded it to an Integer or a Long.

- **The designer draws a Dropdown List's box with the control's name** (#1604). It drew the box empty, as the running
  control is. VB6's designer shows the name the control has now, after a rename too, and not a Text the file saved.
  A Dropdown List renamed and then set back to Style 0 writes its new name as its Text, as VB6 SP6's designer did.

- **MCP `hover` cleans up after a throwing pointer handler, reports a cover's tip over a disabled target, and refuses
  targets that are not showing** (#1328). Containers prefer a showing editor; the tool explains the real mouse's effect
  on the tip, cursor and pointer-over.

- **The arrow keys move between controls from an option button, a check box and a command button** (#1625). They did
  nothing there. Up and Left now go to the previous control in the same container and Down and Right to the next, by
  TabIndex and wrapping, as VB6's do, and an option button they land on is selected. As in VB6, a control whose
  TabStop is False is reached, and one that can't take the focus, such as a Label or a Frame, is passed over.

- **A Const declared with a type character runs, as vb6.exe's does** (#1614). `Const K% = 2.5` stopped the program as
  the module loaded, with "Const type hints not supported". The character is now the As clause it stands for: `K` is
  the Integer 2, `Const K$ = 5` the String "5", and `Const K% = 40000` is vb6.exe's compile error "Overflow".

- **MCP reports keyboard focus and presses where it is** (#1627). `inspect_element` reports `isFocused`, and `dump_visual_tree` names the focused path, or explains when no control in that window has focus. `press_key` at a container keeps the focus inside it, so Tab advances from the current control. An explicit target still takes focus first; the reply names where that move came from, since it raises a running program's focus events.

- **A `D` exponent in a numeric literal loads, as vb6.exe compiles it** (#1611). `x = 1D3` failed to load, and the
  editor marked it. `D` is now an exponent marker wherever `E` is, in both grammars. A literal vb6.exe refuses to
  build, such as `1E400`, `1E3%` or `1E20@`, is now its compile error "Syntax error", where HexIDE gave infinity, a
  Long or a Currency beyond Currency's range, or stopped with a .NET error.

- **A refused MCP call names a blocking dialog once** (#1325). Closing a form under a MsgBox, or typing or pressing a key under stacked dialogs, no longer repeats the dialog in the reply’s note. A refusal never claims the call reached past a dialog; calls that acted behind one still say so.

- **The Properties window shows Left, Top, Width and Height in VB6's units** (#1636). It showed the pixels HexIDE
  keeps them in, so a new form read 312 by 206 where VB6's reads 4920 by 3675. A control's position is now in its
  container's ScaleMode, twips by default and twips inside a Frame, and a form's own size is twips with its frame, as
  VB6's window shows them. A value typed in is in the same units. `get_form_controls`' rows and `set_control_property`
  follow the window, each row naming its unit; the summary and `move_control` stay in pixels.

- **A CommandButton, TextBox, ComboBox, ListBox and Frame have ToolTipText** (#1403). Only five controls declared it,
  so on these the Properties window did not list it, a running form showed no tip, and code could not read or set
  it. Measured on vb6.exe across every intrinsic control: these five have it, and the scroll bars, Shape, Line, Timer
  and menus do not. On all ten that have it, ToolTipText now reads and takes values at run time as vb6.exe's does.

- **A ComboBox's Style is modelled, and a Dropdown List runs as one** (#1428). Style was kept as a preserved line, so
  the Properties window could not show or set it, and a program reading or writing a Dropdown List's Text was stopped
  as not implemented. Now Style is offered with VB6's three names and reads as an Integer, and a Dropdown List's Text
  selects the item it names, or raises 383 as vb6.exe does. Setting Style to Dropdown List in the designer resets
  the Text to the control's name, as VB6's designer does.

- **MCP `type_text` refuses hidden targets before finding an editor** (#1317), in both modes, so a hidden dropdown is no longer told to expand itself. Its target description explains ambiguous surfaces and non-editable dropdowns; `select` now also refuses realized rows whose visibility cannot be read.

- **MCP command guards follow the compiled XAML binding** (#1324). `invoke_command` now finds private guards
  on base types and ignores guards below the bound method's type, so its refusal agrees with the menu.

- **A UserControl's and a PropertyPage's Properties windows list their own kind's properties** (#1585). Both listed
  a form's, Caption, Icon, Left, Top, Visible and the window's buttons among them. Each now lists only properties
  VB6's Properties window gives it: a UserControl has no Caption, and a PropertyPage has no Enabled. A line a
  loaded file holds that its root doesn't list is kept as the file's own text.

- **A Let into an array variable takes only what vb6.exe's does** (#998, #1588). It stored whatever it was given:
  `a = Array(1, 2)` left an `Integer()` a Variant array, Empty left a `String()` Empty, and `b = "ab"` left a `Byte()`
  a String. Now an array of exactly the element type is copied, a String into a `Byte()` becomes its bytes, and anything
  else is error 13 and leaves the array as it was, or VB6's compile error "Can't assign to array" where the statement
  shows the type. A Function declared to return a `Byte()` converts a String too, where it stopped the program.

- **MCP paths for indented list items resolve** (#1357). `dump_visual_tree` trims names in paths while keeping
  the reported name as drawn. Names that become duplicates after trimming use positional paths, as do blank names.

- **Ending an external debug session discards pending evaluations immediately** (#1599). A late adapter reply could
  reach the Immediate window while End was waiting for disconnect. The stopped context now expires before disconnect
  is sent, so an answer arriving during teardown cannot be shown as a current evaluation.

- **Numeric source literals keep their value on every locale** (#781). A made EXE on German regional settings read `0.6 * 10` as 60 and `1.5!` as 15; French settings could stop the program with a parse error. Literal parsing now uses the invariant culture, including suffixes, exponents and conditional compilation. Runtime string conversions retain their locale rules.

- **The Tab key stops once in each option group** (#1583). It stopped at every option button, where VB6 stops
  only at the selected one, or, in a group with none selected, at the first in the key's direction. That option is
  selected there, with Click after GotFocus, as under `SetFocus`. An option is now selected before its GotFocus
  runs, which reads it selected, as vb6.exe's does.

- **Persian words in MCP replies remain readable** (#1316). A zero-width non-joiner between Arabic-script
  letters (including their combining marks) is written as itself. Joiners elsewhere remain escaped.

- **A helper's `On Error Resume Next` no longer sees its caller's stale error** (#877). `On Error`, `Resume` and leaving a procedure from its handler now clear `Err`, as vb6.exe does, so `If Err.Number <> 0 Then` after them reads only what has happened since. While a handler runs, an error in it now goes to the caller even after `On Error Resume Next`, where HexIDE used to trap it and run on. `On Error GoTo -1` runs, and `Err.Raise` with no Description keeps the one already set, as vb6.exe's does.

- **MCP window wording matches how `auto` picks** (#1321). `interact` now says it usually picks a running form, and the unknown-window refusal describes its preference for another visible window, a dialog first.

- **A running form has the window its file describes** (#1575). Every form ran as a sizable window with a title bar,
  minimize and maximize buttons and a close box, whatever its BorderStyle, ControlBox, MinButton and MaxButton said. A
  Fixed Single or Fixed Dialog form can no longer be resized by its border, a borderless form has no frame, a form
  with ControlBox False has no close box, and the tool windows have a tool window's caption. On Windows the window is
  given the styles vb6.exe gives it, measured for 20 combinations.

- **MCP refuses arguments containing an unpaired UTF-16 surrogate** (#1337). The reply now names the tool and
  parameter, says the argument is not valid text and that nothing was done. It previously returned only the SDK's
  `-32603 "An error occurred."` before any tool ran.

- **MCP `press_key` reaches access keys and menus** (#1523). Keys now pass through the window input path,
  so Alt+W activates a button captioned `One &Wide`. The reply names `window-input`, or `routed-key`
  when focus or platform input is unavailable and the previous routed delivery is used.

- **A carried control's box is drawn in its place among the designer's controls** (#1553). The designer drew the box
  for every control it carries as text over every control it models, so a control brought in front of one was saved in
  front of it (#1498) but still drawn under its box. The boxes now stack with the controls, as VB6 stacks the control:
  over its Frame or PictureBox, and over or under each control as the file and Bring to Front or Send to Back put it.

- **`Like` runs in an `#If` or a `#Const`, and a directive orders text as vb6.exe does** (#1598). `Like` there was
  still refused as not implemented after `Like` itself ran. It now matches as text in every module, as vb6.exe's does,
  and a pattern it cannot read is vb6.exe's compile error. A directive ordered two strings case-insensitively by code
  unit, so `#If "_" < "a"` took the other branch from vb6.exe's; it now orders them by vb6.exe's measured text order.

- **The designer draws and names a UserControl or PropertyPage as VB6's does** (#1544). Each was drawn in a form's
  window frame, with a title bar and caption buttons, a PropertyPage's tab read `(Form)`, and the Properties window's
  object box gave both the class `Form`. Each is now a borderless surface, as neither has a window of its own at run
  time, its tab reads `(UserControl)` or `(PropertyPage)`, and the object box names its class.

- **Every focusable control raises GotFocus and LostFocus, and a form or UserControl saved disabled runs disabled**
  (#1101). Only the TextBox and the CommandButton raised them. The CheckBox, OptionButton, ListBox, ComboBox, scroll
  bars and PictureBox now do, as vb6.exe does: one GotFocus as a control is entered, however its items or edit box take
  the focus. The ListBox, scroll bars and PictureBox take the focus, where `SetFocus` on one was refused. An option
  button given the focus by `SetFocus` is selected, raising Click after GotFocus. A form or a UserControl's `.ctl`
  saved with `Enabled = 0 'False` dropped that line and ran enabled. A disabled form is shown without taking the focus.

- **MCP reply numbers use a decimal point in every culture** (#1550). Coordinates, sizes, scroll percentages and
  wait durations now use invariant formatting, so a fractional click point can be read and sent back unchanged.

- **A form's Width and Height are its outer size at run time** (#1072). They read and set the client area, so a
  program got a form 90 to 240 twips narrower and 345 to 885 shorter than vb6.exe reports. They now include the frame
  VB6 draws on the themed Windows desktop for the form's BorderStyle, caption bar and menu bar, read back as assigned,
  and leave the client area that is left inside the frame. `Width = (Width - ScaleWidth) + needed` lands as before.

- **Surplus call arguments are refused** (#741): procedures and intrinsics with known limits raise VB6's
  "Wrong number of arguments or invalid property assignment"; a declared scalar called with arguments raises
  "Expected array". Parameterless Variant and object results still index as before (#1476).

- **A running form raises Activate and Deactivate, and Resize once as it is shown** (#994). Activate and Deactivate
  were never raised. They now come as VB6 raises them: when another of the program's forms is shown, given the focus
  or left active by a Hide or an Unload, after the statement that did it, and not when the user switches to another
  application and back. A form raised Resize two or three times as it was shown, as the window settled. It now
  raises one, inside the Show, and after that one for each change of size or state. A form shown again after Hide
  raises none.

- **Cancelling a language-server request now reaches the server** (#944). The cancellation notification
  failed to serialize on every keystroke that abandoned a completion request. It now sends the original
  request’s bare ID, so a server can stop that work; the client still awaits the server’s response.

- **A disabled menu item says it is disabled in automation** (#1534). `invoke_menu_item` used to blame keyboard
  focus when a disabled item had a routed command. It now reads the materialised item's enabled state first;
  when the menu has not been read, the refusal says its disabled state is unknown and how to check it.

- **An automation click outside its target says so** (#1530). When the point lands on another control,
  `interact` now gives the target's size and names what took the press, rather than saying it covers the target.

- **Ctrl+S on a new UserControl or PropertyPage saves its .ctl or .pag** (#474). From its designer or its code window,
  Ctrl+S saved the designer half as a form: it asked for a `.frm`, wrote the edit there, and left the `.ctl` the project
  names unwritten. A save from either half is now the module's save. It asks for the `.ctl` or `.pag` once, and writes
  it in place after that.

- **A UserControl or PropertyPage is named by its `Begin` line, as VB6 names it** (#1411). HexIDE named it after its
  file, so `Gauge.ctl` holding `Begin VB.UserControl ctlDial` was "Gauge". A form using the control as VB6 does, as
  `Begin probe.ctlDial`, then found no such control, and kept it as text it could neither draw nor run. Where its
  `Begin` line and `VB_Name` disagree, the project now opens with VB6's warning and makes `VB_Name` agree, as #1407
  does for a form.

- **Bare Print no longer prevents a form from loading** (#993). The interpreter and editor accept its output list.
  Reaching it still stops the run at the form's unimplemented Print method (#989); standard and class modules refuse
  it at runtime, naming #993, pending a VB6 measurement.

- **Indexing a call's result runs** (#1476). `Split(s)(0)`, `Array(1, 2)(1)`, `F()(1)` and `a(1)(0) = 9` stopped the
  program. They now run as vb6.exe runs them, evaluating in its order. A parameterless Function that returns a Variant
  now reads its arguments as an index into its result, so `F(1)` is `F()(1)`; it used to drop them and return the whole
  array. A method's result indexed after its arguments, `k.Echo("m n")(1)`, used to call it with no arguments at all.

- **A form's `Controls` collection runs, and `TypeOf` knows a control's class** (#1060). `For Each c In Controls`,
  `Controls.Count`, `Controls(i)` and `Controls("Name")` stopped the run as not implemented. They now hold every control
  in the order the file holds them, menus and each control-array element included, as vb6.exe does, with VB6's
  errors for an index out of range or a name not there. `TypeOf c Is TextBox` was False for every control, so the
  usual loop over a form's controls would have done nothing, silently. It now matches a control by its class, as a
  `Control` and as an `Object`, and a form as a `Form`. `Unload c` unloads a control-array element held in a
  variable. `Controls.Add` and `Remove` are still refused (#1556).

- **A new form, UserControl or PropertyPage is the file VB6 makes, byte for byte** (#1538). A new form was 6000 × 4500
  inside and had no `ClientLeft`, `ClientTop` or `LinkTopic`. A new UserControl had a `Caption`, which a UserControl
  doesn't have, and `Attribute VB_Name` alone. Each now carries what VB6's Add Form, Add User
  Control and Add Property Page write (measured in the IDE): a form 4560 × 3015 at 120, 465 with its `LinkTopic`, and a
  UserControl or PropertyPage 4800 × 3600 at 0, 0 with its own five `Attribute` lines.

- **A new form has no code, and an event procedure is added as VB6 adds one** (#1532). A form HexIDE created started
  with an empty `Form_Load` procedure, and its first save wrote it to the file. VB6's Add Form saves a form ending at its
  `Attribute` lines (measured in the IDE), and adds `Form_Load` when the form is double-clicked. HexIDE's double-click
  wrote that procedure `Public`, in bare LF, after two bare line feeds. Now a double-click, or an event picked in the
  Procedure box, writes it `Private`, in the file's line breaks, at the end and one blank line below any code, with the
  caret on the blank line inside.

- **Object and Collection arrays** (#1482). Elements start as Nothing, accept Set with the same type checks as
  scalar variables, and release their objects on Erase. Class arrays now report TypeName "Object()", too.

- **View Code opens with the caret in the code** (#1518). It opened at the top of the file, on the folded header that
  only the IDE may change, so the first keystroke was refused and nothing appeared. Since #1369 that was every new
  form's first View Code too. Now a code window opened with nowhere asked for puts its caret on the first line below
  the header, as VB6's View Code does. Navigating to a procedure or a breakpoint still puts it there.

- **`Write #` and `Input #` run** (#1521). Both stopped the program as not implemented. `Write #` now writes
  as vb6.exe does: quoted strings, `.5` with no leading zero, `#TRUE#`, `#NULL#` and `#2003-01-02#`, with a point under
  any locale. `Input #` reads each field for the variable it fills, so a Variant comes back typed by what the field holds,
  as an Integer, Currency, Decimal, Double, Boolean or Date. A typed variable takes vb6.exe's rules: 0 for text in a
  number, and 6 or 13 leave the variable as it was. A program that saves its settings with one and loads them with the
  other now runs.

- **`CCur` and `CDec` preserve decimal precision in Strings** (#1531). Plain decimal numbers are read in the
  program's locale without rounding through a Double, including the Currency and Decimal maxima. Out-of-range
  Strings raise run-time error 6. Hex, octal and exponent forms keep their existing conversion.

- **StrComp, StrConv, Environ, Switch and Error() run** (#1560). Each stopped the program that called it. All five were measured on vb6.exe first: StrConv's case goes through the ANSI code page as VB6's does, Switch reads its conditions only until one holds, and Error(n) answers from vb6.exe's text for every number from 0 to 65535. Err.Raise with no Description now takes that same text, so `Err.Raise 340` is "Application-defined or object-defined error", as in VB6, and 21 messages that had other words have vb6.exe's. UCase and LCase now keep the case of µ, ı and four others, as vb6.exe does, where they took .NET's.

- **`Option Compare Text` compares as vb6.exe does** (#1567). A module saying it still compared strings as Binary in `=`, `<`, `>` and `Select Case`, so `"abc" = "ABC"` was False. Now those compare by vb6.exe's own text order, measured character by character: case and accents, the hyphen and apostrophe that a Windows sort sets aside, and ß, æ, œ and þ as their two letters. The same compare now serves a Collection's keys, and a compare of 1 in InStr, InStrRev, Replace, Split and Filter, which had read it as "ignore case" and kept "straße" and "strasse" apart (#1479).

- **A duplicate Collection key's error 457 has vb6.exe's words** (#1567): "This key is already associated with an element of this collection". The oracle had recorded them since the Collection was measured, and `Err.Description` still gave other words.

- **`InStr` and `InStrRev` agree with vb6.exe at the ends** (#1567). `InStr` with an empty string to find returned 0 once the start was past the end, where VB6 returns the start, and `InStrRev` found text before a start past the end, where VB6 returns 0. `InStrRev("abc", "")` was 4, not 3.

- **An intrinsic called with too few arguments raises VB6's compile error** (#1512). Calls such as `Chr()`
  now report "Argument not optional" or "Syntax error", as measured in VB6, instead of stopping with a .NET exception.

- **A control added, brought to front or sent to back stacks past the controls HexIDE carries as text, as VB6's does**
  (#1498). A control HexIDE does not model, such as an OCX's, was written back where it was read, whatever the designer
  did around it. So a button added to Web Browser.frm went in after its toolbar, and the form's ImageList was written
  ahead of a PictureBox nobody had moved. VB6 stacks an OCX control like any other (measured): a new control goes in
  front of the toolbar, and Send to Back puts it behind the ImageList. A form loaded and saved untouched is unchanged.

- **`Print #` writes a character the ANSI code page lacks as its best fit** (#1511). On code page 1252, Ā is written as
  "A", Ł as "L" and α as "a", as vb6.exe writes them, and Ж, which has no fit, as "?". Every one of them was "?".

- **`CVar` runs** (#1466). It stopped the program as undefined. Now it returns its argument as a Variant with the
  argument's own type, an object as the object, as vb6.exe's does. The result reads as a Variant's, so `CVar(5) * 7000` is
  a Long 35000 where `5 * 7000` overflows.

- **OK on the References dialog no longer drops the project's OLE Automation reference** (#1026). Its first row
  carried OLE Automation's GUID, so the project's own reference was hidden, and OK, even with nothing changed, took it
  out. The next save wrote the project without it, and VB6 then failed to build one that uses `StdFont` or
  `OLE_COLOR`. The dialog now lists what VB6's does, as measured: three fixed rows (Visual Basic For Applications and
  VB's two libraries), then every reference of the project in its order, OLE Automation among them. Nothing moves
  above the fixed rows, and it opens on the last checked row.

- **A form whose `Begin` line and `Attribute VB_Name` disagree opens as VB6 opens it** (#1407). HexIDE already named
  such a form by its `Begin` line, as VB6 does, but said nothing and saved the contradiction back. HexIDE itself wrote
  such files before #1059. Opening the project now shows VB6's "Conflicting names were found…" warning. The form's
  `VB_Name` is made to agree, and the form comes up edited, so its next save writes it, as VB6's does. Case alone
  counts as a disagreement, as it does in VB6.

- **The form designer draws a form at the size it runs** (#924). The designer drew the whole window, frame and
  caption bar included, at the form's client size, so the area controls were designed in was 8 pixels narrower and
  about 25 shorter than the running form. A layout drawn flush to the edges ran with a margin, and resizing the form
  saved a size nobody saw. The frame is now drawn around the client, and a resize saves the client it leaves.

- **Six VB6 system colours no longer draw hot pink** (#908). A control given Scroll Bars, Active Title Bar, Active
  Border, Inactive Border, ToolTip Text or ToolTip (`vbInfoBackground`) painted DeepPink, in the designer and at run
  time, because no colour was defined for them. They now take Windows 10's values, as measured on vb6.exe, and a
  system colour that still has none is named in the log.

- **A caption's `&&` and `_` are drawn as VB6 draws them** (#920). `Tom && Jerry` drew `Tom _ Jerry`, and
  `File_Name` drew `FileName` with Alt+N as its key, on buttons, check boxes, option buttons, labels and menus, in the
  designer and at run time. A Frame drew `Fra && Me` with both ampersands. Now `&&` is one `&`, an underscore is a
  letter, a trailing `&` is not drawn, and a caption marking two letters takes the one VB6 does, all as measured on
  vb6.exe. A caption with an underscore before its access key now has no key, because Avalonia would take the
  underscore as the key instead.

- **A control array's elements name themselves with their index in automation** (#1320). The Properties window's
  object selector and the designer's canvas named every element of `optSize` as `optSize`, so a caller could not tell
  which was selected, and `select "optSize(1)"` matched nothing. Each element is now `optSize(0)`, `optSize(1)` and so
  on, the spelling `set_control_property` and `move_control` take.

- **A control-array element renamed out of its array can be renamed back** (#1276). Renaming `optSize(0)` to
  `optBoard` worked, but every way back was refused as a duplicate name, so the array stayed split. A name is now
  taken by name and Index together, as in VB6: an element may take an array's name where its Index is free there.

- **The Project Explorer's Add Form adds a form as Project > Add Form does** (#468). It added a form with no file and
  opened nothing, a second Add Form of its own, and closing the IDE then left that form out of the project file
  (#1359). It now writes the form's file and opens its designer.

- **A new form is written as VB6 writes one** (#931, #932, #516). Its code section was bare LF with no final line
  break, it had none of the five `Attribute` lines VB6 writes for a form, and it had no `StartUpPosition` line, which
  VB6 reads as Manual: the form opened at the screen's origin with its title bar off the top. A form HexIDE creates now
  has all three, and says `StartUpPosition = 3 'Windows Default`. A form with no such line, as VB6 writes a Manual
  one, now runs where its file puts it rather than centred, which is how vb6.exe reads it.

- **A running form stacks overlapping controls as VB6 does** (#1497). The first block in a container is drawn on top,
  and a Label, Shape, Line or Image under every other kind of control, whatever the order. Among those, the first is on
  top, so a Line no longer goes under every Label. A control-array element loaded at run time goes under the controls
  already there. HexIDE drew the last block on top, so a form's overlapping controls came out upside down. The
  designer stacks Lines the same way, so a Line in a Frame is drawn over the Frame rather than under it.
- **The designer draws and saves controls in VB6's stacking order** (#1481). In VB6 the first `Begin` block in a
  container is the control on top, and windowless controls (Label, Shape, Line, Image) are drawn under the windowed
  ones and written after them. HexIDE drew the last block on top and wrote a new control last, so a control added here
  was the bottom one when VB6 opened the file, and Bring to Front and Send to Back each saved the opposite of what they
  showed. Now a new or pasted control is written first in its plane, Bring to Front and Send to Back move a control
  within its plane and take a container's contents with it, and a loaded form is drawn as VB6 draws it. A pasted
  container keeps its source's stacking, where VB6 turns its contents over.

- **`Debug.Assert` runs** (#1467). It stopped the program, even when its condition held. Now, in the IDE, an assertion
  that fails enters break mode at the statement, as `Stop` does, and one that holds goes on, the condition read as `If`
  reads it. A compiled program has no `Debug.Assert`, its argument not even evaluated, so the Make EXE runner skips it,
  as vb6.exe's EXE does. `get_debug_state` reports the break as `Assertion`.

- **ChrW and AscW run, and Chr and Asc go through the ANSI code page** (#1134). `ChrW` and `AscW` stopped the program
  as undefined. `Chr` and `Asc` ran, but in UTF-16 units, so `Chr(&H80)` was a control character where VB6 on a 1252
  machine gives "€", and `Asc("€")` was 8364 where VB6 gives 128. All four now follow vb6.exe, measured:
  - **ChrW:** a negative code is its unsigned unit, so `ChrW(&HF050)` is U+F050.
  - **AscW:** a signed Integer.
  - **Asc:** best-fits a character the code page lacks, so Ā is "A".
  - **Errors:** each raises 5 out of range, 94 for Null and 6 past a Long. `Asc(Null)` is 94 where it returned Null.

  A `$` form's result is now a typed String, as VB6's is, so `Select Case Mid$("9", 1)` compares text. Plain `Str` is a
  Variant, as `Mid` and `Chr` are.

- **Make Project Group is offered only with a group open, as VB6 offers it** (#746). With one project loaded it
  was offered anyway, then failed on the missing group and said nothing. It is now greyed out until a group is
  open or a second project is loaded. With a group, it used to save every project and the group under a Make
  label. VB6's builds them, which HexIDE can't do yet (#1515), so it now says the feature isn't implemented and
  writes nothing. Save Project Group still saves.
- **An undeclared variable passed ByRef takes the procedure's write** (#1505). `Bump a12`, with `a12` never declared
  and `Sub Bump(x)` adding 1 to `x`, left `a12` Empty, so the program ran on with a wrong value and nothing said why. VB6
  declares the variable where it is passed, and the write lands in it. Now HexIDE does the same for a Sub, a Function, a
  class's method and a named argument, under DefType too. A name in parentheses, or given to a ByVal parameter, is still
  a copy, as in VB6.

- **A new control is numbered from 1, as VB6 numbers it** (#540). The first button on a form was Command0, and a
  pasted control took its number from the count of controls on the form, so its name skipped a gap VB6 would have
  filled. A new or pasted control now takes the lowest number from 1 that no control on the form has. That is
  Command2 beside Command1 and Command3, Text1 beside Text5, and a deleted control's number again, as measured.
- **`DefInt A-Z` and the rest of DefType run** (#169). A DefType statement stopped the program. Now each declaration with
  no As clause takes its type from the first letter of its name, as vb6.exe does. That covers an undeclared variable, a
  `Dim` or `Static`, a field, a parameter and a Function's return, and under DefObj each is an object variable. A `Const`
  keeps its value's type. A DefType that overlaps another, follows a declaration or sits inside a procedure is VB6's own
  compile error. Two defects found on the way are fixed too:
  - a `Set` into a name never declared raised 424, where VB6 declares it, as a Let does;
  - a Function `As Object` or `As Collection` returned Empty before any Set, not Nothing, so `F = 5` in one took the
    value where VB6 raises 91.

- **A control added by double-clicking its tool takes the size VB6 gives it** (#1473). Every class came out 50 x 50
  pixels, a square CommandButton among them, and that size went into the saved file. Now a CommandButton is 1215 x 495
  twips, as are most classes, while a ComboBox, ListBox and either scroll bar each have their own size, all as
  measured. Each is centred by its own size and put on the grid, where VB6 puts it.
- **Val, Round, Split and 13 more intrinsics take named arguments** (#1475). `Val(String:="12")`,
  `Round(Number:=2.567, NumDigitsAfterDecimal:=1)` and `Split(Expression:="a b c")` stopped the program, because
  signature help had no entry for them, and so neither did the interpreter's table of names. All 16 are now measured
  against vb6.exe and listed, each with a tooltip: their names, how many are required, and what a wrong or missing name
  gives. Now, Date, Timer and the other intrinsics with no parameters refuse a name with VB6's own compile error.

- **A Let into an object variable no longer drops the object** (#1493). `k = 5`, with `k As C1` holding an instance,
  released it, running its Terminate there and then, and stored 5, so the program ran on without it. VB6 hands the
  value to the object's default member: a class with none raises 438, and `k` keeps the object; Nothing raises 91. That
  holds for `As Object`, object parameters, an object Function's return name and a class's object fields too. A
  Variant still takes the value and drops the object, as VB6's does.

- **`Static` runs, and a `Static Sub` keeps its locals** (#1491). A `Static` local stopped the program. Now it keeps its
  value from one call to the next, as vb6.exe does: shared by recursive calls, kept per instance in a class or a form,
  and released with the instance. The `Static` keyword on a procedure was read and then ignored, so a `Static Sub`'s
  locals silently started again at zero on every call. Now they keep their values too, though a Static Function's own
  return value starts again, as VB6's does.

- **`Dim o As New C1` runs** (#435). The whole module stopped loading at the first `As New`. Now a variable declared
  `As New` holds Nothing until it is used, and its first use makes the object, as vb6.exe does, for a class and for a
  Collection, at procedure and module level and as a class field. Every use counts: `If o Is Nothing` makes the object,
  so it is never True. After `Set o = Nothing`, the next use makes a new one. An array `As New` (#1482) and a Type's
  field `As New` (#1488) still stop the run, by name.

- **An empty Collection refuses an index as VB6's does** (#1492). Every index into an empty Collection is 5 in VB6: a
  position, a key, Null or Empty, for Item, Remove, and Add's Before and After. HexIDE gave what a Collection with items
  gives, 9 for a position and 13 for Null. Assigning an item, which no Collection allows, now looks the index up first,
  as VB6 does: `c(3) = x` past the end is 9, and `c("zz") = x` with no such key is 5. Only an item that is there gives
  424, and late-bound it is 451 or 438, by form, as measured.

- **A control added or pasted no longer takes the TabIndex of a control HexIDE does not model** (#925).
  Such a control, an OCX's Toolbar for one, is carried as text, and its TabIndex went uncounted, so a new control could
  be given the same number. It now counts, nested ones included.

- **VB6's Collection runs** (#1471). There was none, so a program that made one stopped at `New Collection`. Now
  `Add`, `Item`, `Remove`, `Count`, For Each and `c!key` give vb6.exe's answers and errors, each measured native and
  p-code. That includes the two that surprise people:
  - For Each walks the Collection itself, so removing the current item goes on to the next;
  - a key that isn't a String counts as a duplicate when it names an existing position, so `c.Add x, 5` is 457 in
    a Collection of five and 13 in one of four.

  Objects held in a Collection are released when the last reference goes, in VB6's order. Locals and Watch open a
  Collection to its items. Still to come: arrays of Collection (#1482), and keys
  compared as VB6's text compare does rather than only ignoring case (#1479).

- **A control added or pasted takes the TabIndex VB6 gives it** (#925). The first control got 1, a Timer or a Shape used
  a number up, a Label or a Frame was saved without one, and a pasted control kept its source's, so the file held two
  controls at one TabIndex. A control on a loaded form could also take a Label's or a Frame's number, which HexIDE
  couldn't see. Now each takes the next after the highest on the form, as VB6's designer does, measured: the first is 0,
  a Timer takes none, a Label and a Frame have theirs, and a paste numbers its container and then what it holds.

- **Center in Form, Align Centers and Make Equal spacing put a control where VB6 does** (#929). They worked in
  fractional pixels, so a control centred on an odd difference landed half a pixel off, and a save wrote it as
  `Left = 4192.5`. Each now works as VB6's does, measured in its IDE: in whole twips, halving each size on its own and
  truncating. Make Equal truncates the gap and leaves the last control where it was. A control added by
  double-clicking a tool is centred the same way, then put on the nearest grid line when Align to Grid is on.

- **Named arguments run** (#1465). `MsgBox Prompt:="Done", Title:="App"` and `Foo Count:=3` stopped the program with
  "Assign is not implemented". A named argument now goes to the parameter of its name in a call to the program's own
  procedures and methods, and to the 57 intrinsics vb6.exe takes names for, with VB6's compile errors for an unknown or
  repeated name. The arguments are evaluated in parameter order, not the order written, as vb6.exe evaluates them, so
  `Foo c:=F(), a:=G()` calls G first. A named argument to a control's, a form's or an object's method is still refused
  (#1474).

- **IIf and Choose run** (#1461, #1464). Neither existed, so a program that called either stopped there. Both now give
  vb6.exe's answers, including the two that surprise people: IIf evaluates both parts, so `IIf(n <> 0, 1 / n, 0)` still
  divides by zero, and Choose truncates its index, so `Choose(1.6, "a", "b")` is "a".

- **ReDim Preserve runs** (#1459). It was refused as not implemented, so a program that grows an array as it goes stopped
  at the first one. It now keeps the elements in range and changes only the last dimension's upper bound, and refuses
  everything else as vb6.exe does, each case measured: another bound changing is 9, too big is 7, and a Variant holding
  no array is 13, each leaving the array as it was.

- **Cutting and pasting a control keeps what HexIDE carries without modelling** (#1453). A Frame or PictureBox cut
  and pasted lost the controls inside it that HexIDE does not model, such as an ImageList, and any control lost its own
  properties HexIDE does not model. The next save left them all out, with nothing said. They now go with the control,
  with the companion records they cite. A copy takes the properties too. It still leaves the controls inside a
  container behind, because their names would repeat the originals' (#1458).

- **An array element passed ByRef is the element itself** (#1455). `Swap s(0), s(1)` swapped nothing, so a sort written
  the usual way ran to the end and left its array as it was. The element is now passed by reference, as in VB6, and
  while the call runs its array is locked: ReDim, ReDim Preserve, Erase, or a store into the array's variable raises 10.

- **A UDT field passed ByRef is the field itself** (#1451). `PL u.l`, with `PL(x As Long)` storing `x = "9"`, left `u.l`
  unchanged: the field was copied in and never written back. A procedure that fills in a record through ByRef
  parameters now fills it in, as in VB6, and a store through the parameter converts into the field's type.

- **A store into a UDT field converts into the field's type** (#221). `u.l = 5`, with `l As Long`, read back as an
  Integer, `u.dt = "1/2/2003"` stayed a String, and `u.i = 40000` with `i As Integer` stored 40000 with no error. Each
  now converts as a store into a variable of the type does, as VB6 does, and eleven corpus cases that measured it match.
- **A typed parameter converts what it is given** (#874). `Sub S(ByVal x As String)` called with `5` received an
  Integer, `B "abc"` with `ByVal x As Boolean` ran with a String where VB6 raises 13 at the call, and `NI "12"` with
  `ByVal x As Integer` received 0. A parameter, ByVal or ByRef given a literal, and an Optional default now convert as a
  store into a variable of the type does.

- **A typed Function or Property Get converts what is stored into its name** (#1444). `FS = 5`, in a Function
  `As String`, returned an Integer, `FD = "0.5"` `As Date` a String, and `FI = 40000` `As Integer` raised its Overflow in
  the caller, after the Function had returned. Each now converts at the store, as VB6 does, so a failure is trapped by
  the procedure's own handler.

- **A String stored into a Date reads as VB6 reads it** (#967, #800). `d = "1/2/2003"` was Type mismatch, and
  `CDate("36526")` was too. Now `CDate`, a store into a Date, a Date `Const` and the date functions share one reading: a
  date or time in the program's locale first, then a serial. Under en-GB, a dot between digits separates a time's parts
  (`"1.5"` is 01:05), so `"1.2.2003"` is no date, as in VB6. `IsDate` agrees with it, and `CVDate`, which was missing, is
  `CDate`. `DateValue` and `TimeValue` still take no serial, as in VB6.

- **Another module's Public Enum member reads bare** (#889). `colMax`, declared in Module2's `Public Enum Cols`, read
  as Empty in Module1 with no error, so `For i = 0 To colMax` ran once. It now reads as the Long VB6 gives it, from a
  class's Public Enum too, and sizes a module-level array or folds into a Const. Two modules' members of one name are
  "Ambiguous name detected" where used bare, as in VB6.

- **A lone CR ends a line when a program runs** (#1426). VB6 ends a line at CRLF, a lone LF or a lone CR. The
  interpreter took only the first two, so a form whose code had a lone CR, which VB6 builds and runs, was a syntax
  error to F5. A lone CR now ends a statement, a line continuation and a comment, as each was measured to.

- **A form whose OCX control keeps pictures in the `.frx` can be saved, and keeps them** (#60). A picture cited by a
  control HexIDE does not model, such as an ImageList's, or by a property it does not model was dropped with its line,
  so the form was held read-only. Now the line and the picture go back out together, and a save rewrites the citation
  to wherever the picture lands, so a picture HexIDE does model that grows moves the others without losing them. VB6's
  own `Web Browser.frm` was the last of its template forms held read-only; it now saves byte for byte, `.frx` included.
- **A control array named through its form, `Form1.Text1(0).Text`, reads and writes** (#1386). It stopped the program
  with "Method or data member not found", in code and in the Immediate window alike, because the index was dropped. A
  missing element is VB6's 340, whose message now names the index, as vb6.exe's does.
- **A `?` line in the Immediate window prints as VB6's does** (#1386). `? 5` prints ` 5 `, as Print does, and a list
  such as `? a; b` or `? a, b` prints as `Debug.Print` prints it, where it was "Syntax error". A compile error raised as
  the line is evaluated now says what it is, and only a line that doesn't parse is a syntax error.

- **A control's Name and Index can be read at run time** (#1431). Reading `Combo1.Name`, or `ctl.Name` in a generic
  handler, stopped the program with a compile error that `On Error` couldn't trap, and so did an element's `Index`. Both
  now read as vb6.exe's do, measured on every kind of control:
  - **Name** is the control's name, its array's for an element, and a menu's too.
  - **Index** is an element's index, and 343, "Object not an array", for any other control.
  - **Assigning either** is VB6's 382, "property cannot be set at run time", which `On Error` can trap.

- **Ctrl+End after a selection made in code goes to the end of the text** (#1385). After code selected text that ran
  to the end, such as the Notepad demo's Select All, Ctrl+End put the caret at the start, so a paste went in there and
  Find Up searched from the middle. Ctrl+End and Ctrl+Home now land where VB6's do, measured with real keys.

- **A project's description is saved in its project file** (#42). Project Properties set it, and nothing wrote it,
  so a description typed there was lost at the next save. It is now read from and written to the `.vbp` as VB6
  writes it: `Description="..."` with a quote inside doubled, after `HelpContextID`, and no line when there is
  none. Measured with VB6's own Save Project As.

- **A `.bas` whose lines end with a lone CR no longer loses its code on Save Project** (#1020). The header split, the
  `VB_Name` retarget, the read-only regions and the guard ended a line only at LF. So a CR-only module was one line to
  them, taken whole for its header, and Save Project wrote the file back as its `VB_Name` line alone. One stray CR lost
  the line it joined, and a CR-only form lost its whole code section on the first nudge of a control. They now end a
  line at a lone CR and a lone LF as well as at CRLF, which is what VB6 does (measured with `vb6.exe /make`). A module
  with lone CRs is written back with CRLF throughout. To VB6 it is the same file.

- **Save Project no longer writes a second header into a `.bas` or `.cls` whose first line is blank** (#472). The
  header reader looked for the header on line 0 alone. So one blank line above it left the whole file as code, and
  Save Project, which writes every module, put the canonical header in front of it, unasked. For a class, that
  header contradicted the file's own instancing. The reader now finds the header below blank lines, and keeps them.
  A save no longer adds a header to code that carries its own `VB_Name`. A class whose `BEGIN` has no `END` no
  longer loses its code to the header, or grows by a line on every save.

- **`FormCodeText.PreserveAttributes` is gone** (#686). It could weld a header with no line ending onto the code
  after it, but it has had no caller since #273's phase 3 kept a form's header with `GuardedContent` instead, so it
  was deleted rather than repaired.

- **A ListBox's `Selected(i)`, `SelCount` and `Text` work** (#1395). Each was "Method or data member not found", so
  code that read which items were chosen, or chose one by its text, stopped there. Now each does what vb6.exe does on a
  single-select list:
  - `Selected(i)` reads and sets the selection, and is 381 outside the list;
  - `Text = s` selects the first item whose whole text is `s`, without regard to case, and raises Click every time;
  - Click comes from `Selected(i) =` only when the selection moves, as from `ListIndex`.

- **Save Project As names a designer, the resource file and the build folder from the new folder** (#1406). VB6's
  Save As rewrites the paths in `Designer=`, `ResFile32=` and `Path32=` so that they still name the same files.
  HexIDE kept them as read, so from another folder they named files beside the new project file. A reference's
  relative library path follows too. `HelpFile=` stays as typed, as VB6 leaves it.

- **`Debug.Print` prints every item, as VB6's Immediate window does** (#1380). Only the first item reached the Immediate
  window, so `Debug.Print "x ="; x` showed `x =` alone, and a trailing `;` still ended the line. Now `Debug.Print` writes
  what `Print #` writes, which is what VB6 does, line for line, as measured in its IDE:
  - numbers have a space for the sign and one after;
  - a comma moves to the next 14-column zone;
  - a statement ending in `;` or `,` leaves its line open for the next, even in the next run.

  `Spc(n)` and `Tab(n)` now work in both, where `Print #` refused them.
- **`Debug.Print ,` and `Debug.Print ;` load and run** (#1409). A `Debug.Print` of separators alone was a syntax error,
  so a module holding one could not load at all. Now it prints as VB6 does: each comma moves to the next zone, and the
  line stays open. A call of an ordinary procedure with separators alone, `Foo ,`, is still a syntax error, as in VB6.

- **Save Project As to another folder no longer cuts off the members the project keeps only as a line** (#737). A
  form whose file is missing, one that failed to load, or a UserDocument is kept in the project file without being
  loaded, and its line was written back as it was read. From a new folder that line named a file beside the new
  project file, where there is none, and the next open lost the member. It now names the same file from wherever the
  project file is written, as do the original lines of carried files.

- **A quote inside a form's string property is read and written as VB6 does** (#218). VB6 writes a quote inside a
  caption, tag or text doubled, and reads the pair back as one. HexIDE kept both quotes on read, so a VB6 form's
  `"He said ""hi"""` showed as `He said ""hi""`. It wrote a lone quote single, which vb6.exe refuses: the whole form
  fails to load, and the build fails.

- **A Label's, an Image's, a Frame's and a PictureBox's Click needs the release over them** (#1373). A press on one,
  dragged off and released on the form or another control, still raised Click, so dragging off a control never
  cancelled its click as it does in VB6. Now Click comes only for a release over the control again, as vb6.exe
  measured; a TextBox and a ListBox, which VB6 lets click wherever the release lands, are unchanged.

- **A control can no longer be given a name already on its form** (#854). The designer checked a new name only
  against the controls it models, and mostly with case. A rename, a control drawn from the toolbox, or a paste could
  take the name of a control HexIDE keeps as preserved text, such as a Data or OLE control, or a sibling's name in
  another case. vb6.exe builds such a form without either control, and logs nothing a build would stop on. Every name
  on the form now counts, compared without regard to case, as vb6.exe compares them.

- **A list's `ListCount`, `List(i)`, `RemoveItem` and `AddItem`'s index work** (#821), on a ListBox and a ComboBox.
  `ListCount` and `List(i)` were "Method or data member not found", `RemoveItem` ended the run as not implemented, and
  `AddItem "x", 0` appended, leaving the list in another order than the program built. Each now does what vb6.exe
  does, in range and out: `List(i)` reads "" outside the list, a write at `ListCount` or -1 appends, an index out of
  range is 5 or 381, and the selection follows its item.

- **A ListBox raises Click where VB6 does** (#1374). It raised Click after MouseUp on every release, and never when
  code set `ListIndex` or an arrow key moved the selection. Now a left press on an item raises Click before MouseUp,
  the selection follows the pointer while the button is held, `ListIndex = n` and an arrow key raise it when the
  selection moves, and a right or middle click, or a press below the items, selects nothing and raises none, as
  vb6.exe does with real input.

- **MousePointer has all seventeen of VB6's values** (#120). Icon (4), Size (5), Arrow and Hourglass (13) and Arrow and
  Question (14) were missing. A form using one saved it without the name VB6 writes beside it, the Properties window
  showed a blank, and the control drew the default pointer. All four now carry their names and draw the pointers
  vb6.exe draws, as measured.

- **DblClick runs** (#1031). It was declared nowhere and raised by nothing, so a `List1_DblClick` or `Form_DblClick`
  never ran. Now a double click raises it on the form and on each control VB6 gives one, in vb6.exe's order with real
  input: MouseDown, MouseUp, Click, DblClick, MouseUp, with no MouseDown for the second press. An OptionButton raises
  MouseDown then DblClick there, and a CommandButton or CheckBox, which have none, two clicks.
- **A form's own Click runs** (#1364). A click on the form's area, over no control, ran `Form_MouseDown` and
  `Form_MouseUp` and never `Form_Click`. Now Click follows MouseUp, for the left, right and middle buttons, as
  vb6.exe does with real input. As in VB6, a press released over a control or outside the form gives no Click. A
  double click gives one Click, not two.

- **Collapsing a language server's fold no longer hides its closing line** (#1363). The editor folds a server's
  range by whole lines but never said so, so a server could end a fold part-way along its closing line. clangd
  ends each fold just before its closing brace, and collapsing the fold hid the brace. The client now declares
  `lineFoldingOnly`, and such a server ends the fold on the line before.

- **`FontSize`, `FontBold`, `FontItalic`, `FontUnderline` and `FontStrikethru`, and a TextBox's own Font** (#1343,
  #915). The five members stopped a run at the first read or write, and a TextBox had no Font of its own, so Notepad's
  Format > Font stopped at its first line. Now every control with a font, and the form, reads and writes them as
  vb6.exe measured: sizes snap to whole pixels, and GDI's bitmap fonts to the heights they have, turning into Arial past
  a size of their own; the Booleans coerce and refuse as VB6's do. A TextBox draws in its own font, and its Font block
  saves byte for byte.
- **The Font dialog's sample draws in the face chosen** (#1353). It always drew in the default face, because a family's
  name was bound where a FontFamily was wanted.

- **A form the Project Explorer adds is saved into the project** (#1359). Closing the IDE wrote the form's file and
  left the project file without it, so the next open had no such form, even after Yes to everything in the save
  prompt. A project holding a form or module that has never been saved now counts as changed, so closing saves its
  file listing them.
- **A project is not saved without its never-saved forms** (#497). With the project ticked in the save prompt and a
  never-saved form not, closing wrote a project file without the form. Where that was the startup form, vb6.exe
  built the file in silence into a program that starts at `Sub Main`. Now nothing is written, a warning names the
  files, and the project stays open.
- **Add Form and Add Module no longer write over a file already in the folder** (#738). A new member's file replaced
  any file of its name there, such as another project's `Module1.bas` in a shared folder. The Add commands now skip
  to a number whose file is free.
- **A new form or module has no file until the project is saved, as in VB6** (#500). Each Add wrote a file at once,
  and in a project never saved that went into a temporary folder the developer never chose. Its first Save Project
  then wrote the `.vbp` where the developer asked and left the members in that folder, named from the project file
  by a path into it, so the next temp clean-up lost them. Now Save Project asks where to put each new form and module,
  as VB6 does. A new document's code window still shows the header its first save will write. Additions that have
  never been saved no longer survive a crash in that folder: there is no crash recovery yet (#499).
- **A language server that waits to be told sends document symbols as a tree** (#463). HexIDE read the tree
  but never declared that it could, so a server that honours the declaration, clangd among them, sent the flat
  form and every outline from it lost its nesting.

- **Two code windows over one name are one document to a language server** (#721). One file shared by two projects
  of a group opens two windows that name it alike. Each kept its own version count, so a server was opened twice and
  discarded whichever count was behind, and closing either window closed the document for both. The windows now
  share it: opened by the first, one sequence of versions, closed by the last.

- **An edit made while a language server starts reaches it** (#719). It was dropped, and the server analysed the
  text from before the edit until the next edit or a save. With two servers on one language, the second was also
  opened twice, the second time at a lower version with the older text. A change made during a start is now
  recorded and carried by the open the server receives, which is sent once and before any change.
- **A font's size is drawn in points** (#910). It was drawn as pixels, so every VB6 font came out a quarter too small:
  a Label in 12-point Arial drew at 12 pixels instead of 16. The default font was held as 11, the pixels
  VB6's 8.25 points draw at, and the designer's Font dialog wrote that into a .frm as `Size = 11`. It also turned 8.25
  and 9.6 into 8 and 9, and reset the charset, underline, strikethrough and weight on OK. Now sizes are points
  throughout, the default is 8.25, and the dialog keeps what it has no say over. A control on the default font draws
  as it did. The dialog's sample now redraws as a size or a style is chosen; it kept the ones it opened with.
- **Missing VB6 global objects fail explicitly** (#871). Reading `Screen`, `Clipboard`, `Printer`, `Printers` or
  `Forms` no longer silently returns Empty without Option Explicit. Bare and member reads report an unsupported
  object, which On Error cannot swallow; declared variables and user functions still take precedence.

- **Multiple file numbers on one source line** (#1146). `Line Input #1, s: Print #2, s` and `Close #1, #2`
  now parse in both the interpreter and language server. The date-literal token no longer consumes the file statements.

- **FontName reads and sets at run time** (#1141), on a control or the form. `Label1.FontName = "Wingdings"` stopped
  the run with "Method or data member not found"; now it switches the font, with the charset that makes a symbol font
  draw its symbols. As vb6.exe measured, a family the machine doesn't have is 380, "Invalid property value", which a
  program can trap to fall back. On Linux and macOS, Windows' text fonts are taken and drawn in a substitute, but a
  missing symbol font is 380.
- **A caption in a symbol font draws the font's symbols** (#1133), where the font is installed. A Wingdings Label
  captioned `PMJ` drew those letters; now it draws a flag, a bomb and a smiling face, as vb6.exe does, and Marlett draws
  its ticks, cross and arrows. Labels, CommandButtons, CheckBoxes and OptionButtons are covered. The caption still reads
  back as the letters. On a machine without the font, as Linux and macOS are for Wingdings, the letters are drawn as
  before.
- **A menu's Click as it opens, and a shortcut's parents' Clicks** (#1344). A menu that holds items never raised its
  Click, so a program could not enable or disable the items before they showed: Notepad's Edit menu offered Cut with
  nothing selected. A shortcut raised its own item's Click alone, even for an item disabled or hidden. Now opening a menu
  raises its Click, and a shortcut raises each menu's from the top down to its item's, stopping at the first that is
  disabled or hidden, with each asked after the Clicks above it have run, as vb6.exe measured.
- **A program can use its menus** (#1126). Naming one in code stopped the run with "Variable not defined", so
  `mnuFile.Enabled = False` or a ticked level menu couldn't run, and choosing an element of a menu array called its
  Click without the Index. Now each menu has its name, a menu array works like a control array, Index on its Click
  included, and Caption, Checked, Enabled, Visible and Tag read and write with VB6's refusals. `Load` and `Unload`
  grow a menu array, as a recent-files list does. Choosing an item no longer ticks or unticks it, which is the
  program's to do. Every rule was measured on vb6.exe.
- **A form's fonts are drawn in the family they name** (#1132), when it is installed. Every VB6 font used to draw in one
  sans serif: Courier New wasn't monospaced, Times New Roman had no serifs. The family was looked up only in a bundled
  collection that holds no fonts; now the installed fonts come first. VB6's own default, MS Sans Serif, isn't shipped,
  so a form on it still draws in the fallback.
- **A Label with `BorderStyle = 1` draws its border** (#1077), at run time and in the designer. It drew none, so a
  grid of bordered Labels, such as the Battleship and Minesweeper demos' fields, was one block of colour. As vb6.exe
  draws it: a sunken edge two pixels deep when Appearance is 3D, and one pixel of the window-frame colour when Flat.
  `vbWindowFrame`, which had no colour, now has Windows 10's.
- **A form with a menu bar runs with its whole client area** (#1127). The bar sat inside the form's ClientHeight, so
  the bar's height was cut off the bottom of the form, and reading `ScaleHeight` stopped the run. As in VB6, the bar is
  now above the client area, 19 pixels high, and `ScaleHeight` is the area below it, so a form can fit itself to its
  content with `Height = (Height - ScaleHeight) + needed`.
- **A form holding a control HexIDE cannot create is refused, rather than run without it** (#857). Examples are a
  `VB.Data`, a `VB.OLE` and any ActiveX control. The form used to run with the control, and everything inside it, left
  out. Code naming it read Empty or wasn't defined, a call on it under `On Error Resume Next` was skipped with
  `Err.Number` 0, and a form whose code never named it ran as a different program. Now the run stops before the form
  is built, naming each control it can't create, and the program can't trap it. The designer still opens the form.
- **A run-time error nothing handles halts the program where it stands, as VB6 does** (#1011). The event procedure that
  met it used to be abandoned while the run carried on, so a Timer tick or a click still ran, on whatever state it had
  left half done. Now the dialog offers End and Debug, and nothing runs behind it. Debug breaks at the statement with the
  procedure still live, so Locals and the Immediate window work there, and Continue runs the statement again. A handler
  in the code that raised an event, `RaiseEvent` included, no longer catches the event's error, as in VB6.
- **`SetFocus` runs** (#1061). It stopped the run as not implemented, on every control. Measured on vb6.exe:
  - the control has the focus at once;
  - its LostFocus and GotFocus come after the handler that called SetFocus;
  - it is error 5 on a form not yet shown, or on a disabled or invisible control.

  A TextBox now raises GotFocus and LostFocus too.
- **A TextBox, Frame or scroll bar saved disabled runs disabled** (#1061). `Enabled = 0` in the form was dropped, and the
  control ran enabled.
- **Operators group as VB6 groups them** (#1074). Each had a precedence level of its own, so `10 - 2 + 3` was 5,
  `5 * 5 \ 2` was 10, `1 < 2 = True` was False and `Not False And False` was True, with no error. Measured on
  vb6.exe across the whole ladder: `*` and `/` share a level, then `\`, then `Mod`, then `+` and `-`, then every
  comparison, and operators of one level go left to right. A Boolean beside a number now compares as that number,
  True as -1, where it raised Type mismatch.
- **Formatting no longer changes a file's line endings.** The bundled language server joined its formatted
  text with bare line feeds, so a file VB6 wrote, with CRLF endings, was never already formatted: every
  save sent an edit covering the whole file, and applying it put LF endings into the code window.
- **Renaming a form now renames it in its file's `Attribute VB_Name` line as well as its `Begin` line.**
  Previously a renamed form was saved naming two different forms, one in each. The code window follows
  the rename as it happens, and Ctrl+Z there does not undo it.
- **Find with Use Pattern Matching and Find Whole Word Only no longer gives up at the first match that is
  not a whole word.** It reported the text as not found, however many whole-word matches came after it.
- **An open code window now follows a reload that changes whether its form can be saved.** Previously,
  when a form's file changed on disk so that HexIDE could now reproduce it, or could no longer reproduce
  it, the code window kept its old answer until it was closed and reopened. It stayed locked with the
  warning showing, or stayed typable with no warning. The designer already followed the reload.
  ([#475](https://github.com/hexide-io/HexIDE/issues/475))

- **A call written with a `$`, such as `Trim$(s)` or `Left$(s, 1)`, runs** (#1071). It stopped the run. The 23 library
  functions that have a `$` form answer as their plain form with the result made a String, so a Null is error 94, all
  measured on vb6.exe. A program's own String Function answers its `$` form. Any other `$` still stops the run,
  naming #742.
- **A control's `Move` runs, and a form's `ScaleWidth` and `ScaleHeight` can be read** (#1071). Both stopped the run.
  Move sets Left, Top, Width and Height as given, and checks before it moves, as vb6.exe was measured to: a negative
  size is error 5, and nothing moves.
- **Arithmetic on a numeric String works, as in VB6** (#1047). `Text1.Text * 2` used to stop the run with Type mismatch.
  - **The reading:** every operator now reads a String operand as `CDbl` does, in the program's locale, and the result
    type is the one a Double would give.
  - **`+`:** a String beside a String or Empty concatenates.
  - **`CDbl` and its relatives** read a thousands separator, so `CDbl("1,000")` is 1000 under en-GB (#770). They also
    read a trailing sign (`"6-"`), parentheses (`"(6)"`) and a `D` exponent (`"1D3"`), all measured on vb6.exe.
- **Two overflow edges now match VB6** (#234). Both were measured as p-code and in vb6.exe's IDE.
  - **`0 / 0` raises Overflow (6)**, not Division by zero (11), for every operand type except Decimal, which keeps 11.
  - **A Variant Single that overflows** widens to Double, as a Variant Integer widens to Long, instead of raising
    Overflow. Two typed Singles still raise.
- **`Unload Me` unloads the startup form, as in VB6** (#973). It used to stop the run as not implemented. Measured on
  vb6.exe:
  - **The events:** `Form_QueryUnload` (UnloadMode 1 from code, 0 from the close box), then `Form_Unload`, each with a
    Cancel that keeps the form loaded.
  - **What comes after:** the rest of the handler still runs. Then `Form_Terminate`, the form's fields are released,
    and the run ends.
  - **The close box** asks the same way, and a refusal keeps the window open.
  - **`Unload Me` in `Form_Load`** ends the run without showing the form. A second Unload, or one from inside
    QueryUnload or Unload, does nothing.
- **MouseDown, MouseUp and MouseMove are raised** (#974) on the form and on every control that has them in VB6:
  CommandButton, Label, TextBox, PictureBox, Frame, CheckBox, OptionButton, Image and ListBox. Before, no handler for
  them ever ran. Measured on vb6.exe:
  - **Order:** a CommandButton and a CheckBox raise Click between MouseDown and MouseUp, and the others after MouseUp.
  - **Arguments:** Button is 1, 2 or 4; Shift is 1, 2 and 4 for Shift, Ctrl and Alt; a control array's Index comes first.
  - **X and Y** are twips from the control's client area, even on a pixel form, and the form's follow its own ScaleMode.
  - **Image:** an Image takes the mouse, and Click, across its whole rectangle, with or without a picture (#861).
  - **No passing up:** an event a control doesn't handle is not passed to its container, as in VB6.
- **A running program's event handlers run one at a time, as in VB6** (#766). Under the debugger, a handler that gave up
  the thread at its time slice used to let any other event start and finish first, and let the statement that raised
  it run on. Measured on vb6.exe:
  - **What waits:** nothing runs inside a handler unless it calls `DoEvents`. An event that comes meanwhile waits its
    turn.
  - **Nested events:** a handler a statement raises (`Text1.Text = "x"` raising `Text1_Change`) finishes before the
    raiser goes on.
  - **`DoEvents`:** it now runs what is waiting, inside the caller, so a `Do: DoEvents: Loop Until clicked` loop sees
    the click.
  - **Timers:** a Timer delivers one tick, not several, once it is free, and never inside its own handler.
- **A control's Left, Top, Width and Height are twips at run time** (#933), as VB6 has them, measured on vb6.exe:
  - **What changed:** a program read and wrote them in pixels, as a Double. A .frm Left of 120 read 8, and
    `Text1.Left = 1200` moved the control 1200 pixels, fifteen times too far. They are now twips, as a Single.
  - **ScaleMode:** they are read in the container's ScaleMode: the form's, a PictureBox's for the controls inside it,
    and twips inside a Frame. A form's own Width and Height are twips whatever its ScaleMode.
  - **Rounding:** an assignment is rounded to whole twips, half to even, so `Left = 1.5` reads back 2 (#791).
  - **Labels:** a Label is at least a pixel wide and high.
  - **Not yet:** a User, centimetre or millimetre ScaleMode is refused (#990). The form's own size is its client
    size, without the frame (#852).
- **A module's Public variables and Consts are visible bare from every other module** (#880), as VB6 makes them,
  measured on vb6.exe:
  - **What changed:** `Debug.Print M`, where Module2 has `Public Const M = 3`, is 3, and `G = 7` stores into Module2's
    `Public G`, from a module, a class or a form. Before, both made a new variable of their own: a read gave Empty,
    `For i = 1 To M` ran no times, and under Option Explicit both were "Variable not defined".
  - **Order:** the module's own names come first, a procedure's local shadows them, and in a form the form's members
    come first too. They are found before a built-in constant of the same name.
  - **Clashes:** a name two modules export is "Ambiguous name detected" where it is used bare, and so is one module's
    variable beside another module's Public Sub or Function of that name.
  - **Private:** a Private variable, a module-level `Dim` and a `Private Const` stay invisible from other modules.
  - **Consts:** a module-level Const or array bound reads another module's Public Const bare, where it was refused, and
    a store into one is "Assignment to constant not permitted".
- **A bare name in a form's code is the form's member** (#995), as VB6 resolves it, measured on vb6.exe:
  - **The common case:** `Caption = "Ready"` sets the form's caption, and `If Width > 3000` reads its width. Before,
    the first made a new variable and the second read Empty, or both were "Variable not defined" under Option
    Explicit.
  - **Order:** the form's members come after the procedure's locals and the form's own variables and controls, and
    before a module's `Public` of the same name.
  - **Members HexIDE lacks:** one VB6's Form has and HexIDE doesn't, such as `CurrentX`, `ScaleMode` or `Cls`, is
    refused as not implemented rather than made a variable. `Me.ScaleMode` says the same, where it raised 438.
  - **Read-only members:** assigning one, such as `hWnd` or `Count`, bare or through `Me`, is VB6's own compile error.
  - **Calls with arguments:** a property called with arguments is VBA's function only for `Left("abc", 1)`, and is
    never a project procedure of the same name.
  - **The member table** is read out of VB6.OLB by a new `scripts/dump-typelib-members.ps1`, not written by hand.
- **A running form is an object, with a real `Me`** (#822, first slice). A form's code ran as a standard module, with
  `Me` and the form's name bound to its window. The form is now an instance of its module, as VB6 has it, measured on
  vb6.exe:
  - **`Me` is the form:** `TypeName(Me)` is `Form1` and `Me Is Form1` is True. `Me.Caption` and `Me.Hide` still reach the
    window, after the form's own procedures, variables and controls.
  - **A module reaches the form through its name:** `Form1.Caption`, `Form1.Score` and `Form1.Text1.Text` work from a
    standard module.
  - **A form's Public Subs aren't globals:** called unqualified from a module, one is "Sub or Function not defined", as
    in VB6, and a module's Sub of the same name is no longer "Ambiguous name detected".
  - **Declarations and events:** a form's declarations run before `Form_Initialize`, so an array sized by a Const is
    sized (#256, #760), and a module's Public Const reads its value from `Form_Load`. `Form_Initialize` is raised, and
    `Form_Load` runs before the window is shown and before `Form_Resize` (#994).
  - **`WithEvents` in a form** binds, so the form's handlers run (#972).
- **A store into a Const is refused, as VB6 refuses it** (#1003). `MK = 2` after `Const MK = 1` ran and overwrote the
  constant, so every later read gave 2. It is now VB6's compile error "Assignment to constant not permitted", raised
  as the statement runs. VB6 gives other messages for other statements, and so does HexIDE now, for a Const and an
  Enum member alike: a For counter, a For Each variable or a Mid target is "Variable required - can't assign to this
  expression", and ReDim or Erase of one is "Expected array". Measured on vb6.exe, native and p-code.
- **Select Case compares as VB6 does, and arithmetic overflows where VB6's does** (#987). VB6 treats a value as typed or
  as a Variant by where it came from, and both decide the result. Measured on vb6.exe, native and p-code:
  - **A typed selector** converts each Case value into its type, so a declared 2 is no longer `Case Is < 2.4`, and a
    declared Boolean True is `Case 3 To 6`.
  - **A Variant selector** compares as VB6 compares Variants: a Variant 5 is below `"10"` as text, and a Variant 2 is
    not `Case 1.7`. True is below False.
  - **A typed Function's result, a conversion function, a typed array element or Type field, and the typed intrinsics**
    (`Asc`, `Sgn`, `UBound`, `Len` of a typed argument and others) now overflow past their type's ceiling, as a
    declared variable does: `F() * 7000` with `F` an Integer returning 5 raises Overflow, where it gave 35000.
  - **A Variant array element, a Variant Type field, a late-bound member and the Variant intrinsics** (`Hour`, `Day`,
    `Mid`, `Left` and the rest) widen, as a Variant does: `w(0) * 7000` with `w(0)` holding 5 is 35000, where it
    raised Overflow.
  - **A Const, an Enum member, and an Enum parameter, return or Type field** are typed, as in VB6: `K * m` with
    `Const K = 5` and `m As Integer` 7000 raises Overflow, where it gave 35000. A Const declared `As Variant` is a
    Variant.
  - **A parameter or return declared `As Object`** is late-bound, as a Variant is, so its members' results widen.
- **A ByRef `As Variant` parameter writes back to its caller** (#1001). `Sub S(v As Variant): v = 5` left a caller's
  Variant, or a caller's `Integer`, as it was, because the parameter got a copy of anything but an array. It now
  shares the caller's variable, as an untyped parameter does. Along with it, an untyped or Variant parameter given a
  typed variable is a Variant in arithmetic, as in VB6: `v * 7000` with an `Integer` 5 is 35000, where it overflowed.
  And a constant passed ByRef goes by value, as VB6 passes it: a Const given to a parameter that writes it is
  unchanged, where it was overwritten, and an Enum member no longer raises "Assignment to constant not permitted".
- **An array assignment copies the array** (#970). `d = f` shared one array between the two names, so a write through
  either reached the other, with no error. Measured on vb6.exe, VB6 copies wherever it stores an array: into a
  variable, an element, a ByVal parameter and a For Each variable, and so the row-buffer idiom, `rows(i) = row`, keeps
  each row. Along with it:
  - **A ByRef `As Variant` parameter given an array shares it**, as an untyped one does, so a `ReDim` through it reaches
    the caller's array, and is VB6's 10 for a fixed one.
  - **An untyped or Variant parameter's `ReDim`** follows VB6's Variant rule even when the caller's array is declared:
    `ReDim v(-1)` raises 9 and keeps the caller's array, where it erased it.
  - **A copied array shares its objects, and each holder keeps them alive.** A local object array's objects now
    terminate at `End Sub`, as in VB6; they never terminated at all, and an object could terminate while another array
    still held it.
  - **A fixed array can't be assigned an array:** VB6's "Can't assign to array", or 13 through a parameter, where the
    fixed array was replaced.
  - **A For Each variable is Empty once the loop runs out**, as in VB6, even when there was nothing to walk; it kept
    the last element. `Exit For` still leaves it holding the element it reached.
  - **`End Sub` releases a procedure's scalar locals before its arrays**, each in declaration order, as VB6 does.
- **A Function declared to return a typed array takes only an array of its type** (#986). `F = Array(1, 2)` in a
  Function `As Integer()` returned a Variant array with no error, and `F = 5` in one `As Long()` returned an Integer.
  A mismatch now raises Type mismatch at the store, as VB6 does, or stops the run with VB6's compile error "Can't assign
  to array" where VB6 would not have compiled the program. A String stored into a Function declared `As Byte()`, which
  VB6 converts into its bytes, stops the run as not implemented (#998). Before, it was returned as a String.
- **Under On Error Resume Next, a block whose condition or header raises now runs, as VB6's does** (#839). HexIDE skipped
  the whole statement, so the program carried on down a path VB6 would not take, with no error. VB6 goes on at the
  first statement inside the block. Measured on vb6.exe, as native code, as p-code and in the IDE:
  - an If or ElseIf runs the branch whose condition raised;
  - a Case test runs its own Case;
  - Do While, Do Until and While run the body, asking again each time round, and a Loop While or Until ends the loop;
  - With runs its body with no object;
  - For and For Each run the body once, and then carry on as the IDE does.
- **For Each over something it cannot walk raises VB6's error** (#839). An unallocated array ran no passes and said nothing;
  it now raises 92. Nothing raises 424 and any other non-object value 13. Over an object, which HexIDE cannot walk yet,
  it now says so rather than raising an error On Error Resume Next stepped over. A For Each whose collection itself
  raises now stops the run unless the collection is a call of one of the project's own Functions (#969), where before
  it ran on.
- **A For converts its start, limit and step into its counter's type** (#839), as VB6 does. A Byte counter's
  `Step -1` is an Overflow, and so is any bound its type cannot hold, raised at the For statement. A fractional bound
  rounds half to even into an Integer or Long counter, so `For i = 1 To 2.5` runs to 2. Each was read as a Double, and
  a fractional one raised a trappable Type mismatch that skipped the loop under On Error Resume Next. A bound still
  fractional for its counter, a Single, Double, Currency, Date or Variant one, now stops the run as not implemented
  (#983), where it skipped the loop without a word.
- **A typed parameter keeps its type** (#839), as a variable declared with it does. `Optional i As Long = 7` holds a
  Long, a store of 2.5 into a `ByVal i As Long` gives 2, and a store of 300 into a `ByVal b As Byte` raises Overflow.
  The parameter's slot recorded no type, so each held whatever was stored into it. The parameter is now a ceiling in
  arithmetic too, as a declared variable is: with a `ByVal i As Integer` holding 5, `i * 7000` raises Overflow, where it
  widened to 35000. For the numeric types only; a String, Boolean or Date parameter is still not converted (#874).
- **A Function declared to return an array returns it** (#975). `Function F() As Long()` returned a Long 0 with no
  error, because its return was read as the element type, so `d = F()` left `d` a scalar and the next `d(1)` stopped
  the run. It now returns the array, and one that never assigns its name returns an empty one, as VB6 does. A Property
  Get declared the same way is fixed with it.
- **Calling a procedure that carries an `Attribute` line no longer stops the run.** VB6 writes these inside a
  procedure for a default member (`VB_UserMemId`), a description from Tools → Procedure Attributes
  (`VB_Description`), a property category (`VB_ProcData`) and more, and after a module-level variable for its
  description. Each stopped the run with "Attribute not implemented". They are metadata, and now run as nothing,
  as in VB6. The debugger treats them as blank lines: a step passes over them, and Set Next Statement refuses one.
  A default member they declare is not read yet, so a use of the object as a value is refused naming #174.

- **A member call inside `While...Wend` runs** (#882). `Debug.Print x`, `Err.Clear` or `rs.MoveNext` in a
  `While` body stopped the run with "Sub or Function not defined", naming the object, so the common
  `While Not rs.EOF ... rs.MoveNext ... Wend` loop could not run at all. `Do While` was unaffected.

- **A condition is read as VB6 reads it** (#847). A block `If` or `ElseIf` refused anything but a Boolean with an
  error numbered 0, so under On Error Resume Next it skipped its body with nothing in Err. A one-line `If` raised 13
  for anything but a Boolean, and the loops raised 13 for a Long, a Double, Empty or most strings. So
  `If Len(s) Then`, `If InStr(s, "x") Then`, `If flags And 4 Then` and `Do While n` with a Long `n` stopped the run.
  Every form now reads its condition as `CBool` does: a number holds when it is not 0, a string when it reads as True
  or as such a number, and Null and Empty do not. An object in a condition raises VB6's 438 and Nothing 91, where
  each was a trappable 13, or in a block `If` or `ElseIf` the error numbered 0. `If Err Then` reads Err's Number
  (#840), and a class with a default member and a control are refused until #174 and #790.

- **A subscript, a control-array index or an array bound may be any number** (#849). Only an Integer, a Byte or
  an integral string was accepted, so `a(i)` with `i` a Long, `a(UBound(a))` and `ReDim b(n)` stopped the run.
  Each is now coerced as VB6 coerces it. A subscript or a bound is coerced as `CLng` does: `a(2.5)` is `a(2)`, Null
  raises 94, `"x"` 13, and an omitted `Optional` 13. A control-array index is coerced as `CInt` does, so one outside
  an Integer raises 6 and a negative one 341, and an omitted `Optional` is 13 there too. `UBound`'s and `LBound`'s
  dimension is coerced as `CInt` does as well, and an omitted `Optional` one is 13, where it was read as dimension 1.
- **`ReDim` follows VB6 at its edges** (#849). An upper bound below its lower raises 9 and erases a variable declared
  an array, or an array parameter, keeping its type. A Variant keeps its array when any dimension's upper bound is
  one below its lower, and is emptied with 7 otherwise. `ReDim b(2147483647)` raises 7, Out of memory, where it
  raised 9. A Variant that never held an array can be `ReDim`med at all; it stopped with an internal error.
- **A typed array parameter shares its caller's array** (#849). `Sub P(b() As Long)` took `b` for a Long, so an array
  passed to it was copied rather than shared, and narrowed as if it were a scalar.
- **A fixed array can't be resized through a parameter** (#873). `ReDim b(10)` in a callee given a caller's
  `Dim buf(3)` raises VB6's 10, "This array is fixed or temporarily locked", and leaves `buf` as it was, whether `b` is
  an array parameter or an untyped one; named directly, `ReDim` of a fixed array is VB6's "Array already dimensioned".

- **A module-level `Const` is checked as VB6 checks it** (#760). Its value may read only other constants: a Const
  declared below it or the Const itself, a variable, a user function and any function call are VB6's "Constant
  expression required", where they ran from whatever HexIDE made of them. Another module's Public Const is read, bare
  (#880) or qualified, once that module's declarations have run, and refused before (#893), rather than read as
  Empty. A module naming itself is "Circular dependencies between modules".
- **A `Const` holds its value as its `As` type** (#873), at module and procedure level: `Const C As Integer = 2.5` is
  2, and `Const HALF As Long = GRID / 2` rounds as a store into a Long does. A value the type can't hold is VB6's
  compile error: `Const C As Byte = 300` is "Overflow", `Const C As Integer = "x"` "Type mismatch", and
  `Const C As Integer = Null` "Invalid use of Null". The As clause was ignored, so a module array sized from such a
  Const had the wrong bounds. A String given to a `Const … As Date` is refused, until HexIDE reads a date string as
  VB6 does (#967).
- **A module-level array sized by a `Const` loads** (#760). `Private mGrid(0 To GRID_MAX)` made the whole module
  fail to load; so did a typed literal such as `Dim d(2&)`. Its bounds are read where it is allocated, by VB6's
  rules: a Const or Enum declared below, a variable, a user function, and the built-ins VB6 refuses there are its
  "Constant expression required". A constant qualified by its library, container, module, Enum or the project is read
  (`VBA.vbCrLf`, `KeyCodeConstants.vbKeyA`, `Module2.Cols.colMax`), and `Len` sizes only from a String: of a number
  it is VB6's "Variable required". A dimension with no values, such as `Dim d(-1)` or `Dim d(5 To 2)`, is VB6's
  "Range has no values", in a module, a class or a procedure, where it built an empty array or raised 9. Another module's Public Const before that module has run
  (#893), and its Enum member read unqualified (#889) are refused, rather than sized from Empty. A form's run refuses
  such an array, naming it, because it does not run the module's declarations yet (#256). A procedure's `Const`s are declared before its `Dim`s, so
  `Dim a(P)` inside a procedure sees `P` too.

- **A method called from `Class_Initialize` no longer terminates the object** (#850). The call fired
  `Class_Terminate` in the middle of `New`, and the real `Class_Terminate` never ran afterwards.

- **An object used as a value no longer gives a wrong value.** A class with no default member raises VB6's 438
  wherever a value is wanted, where HexIDE raised 13, printed its CLR type name (`"v=" & k`, `CStr(k)`,
  `Debug.Print k`), read it as 0 (`Val(k)`, a ByVal Long argument), or matched nothing in `Select Case`. That covers
  every operator, a Let, a ByVal argument for a typed parameter, every condition, bound and Case, `Randomize`,
  `Err.Raise`, `Error`, `ChDir`, `ChDrive`, the Mid statement, and every built-in function's value arguments.
  `TypeName` and `IsObject` still take the object, and `VarType` and the Is functions answer about it. A class
  with a default member, which VB6 reads in all those places (bar a few, measured, where a Function default member
  gives 450: `Format`, `Abs` and `Not` through a Variant, and in the IDE a Case value against an Empty selector), stops
  the run with a message saying class default members are not implemented yet (#174),
  rather than an error `On Error Resume Next` would step over.
- **`Err` used as a value is its `Number`**, as in VB6: `"Error " & Err`, `x = Err`, `Err + 1`. It was refused. App
  used as a value raises VB6's 438, where it printed a .NET type name (VB6 also empties a Variant `v` in `v = App`
  first, which is #878). A control still gives its .NET type name in `"v=" & Text1`, `CStr(Text1)` and
  `Debug.Print Text1`, until #790.
- **`TypeName(Err)` is "ErrObject" and `TypeName(App)` is "App"**, as in VB6. They were HexIDE's own class names.
- **`Join` and `Filter` of something that is not an array raise 13**, as in VB6, where they raised 5. Of an array
  never allocated, `Join` gives `""` and `Filter` an unallocated String array, where both stopped the run with an error no
  `On Error` could trap.
- **`Filter` always gives a String array**, as in VB6, where it gave a Variant array for any allocated input. A Null
  match, switch or compare is 94, even for an array never allocated, and even beside something that is not an array.
  The switch reads as `CBool` does, so an Empty one no longer raises 13. The compare is 0 for binary and 1 for text;
  2 and negative values raise 5, where every value but 1 was binary; and 3 and above, which VB6's answers are
  consistent with reading as a Windows locale identifier, are refused (#881). A Nothing compare is 91, where it read as
  0, a binary compare. `Filter` converts every element first, and checks its compare only when it compares an element
  with the match: of an array with no element it gives an unallocated String array, and an empty match keeps every
  element, so `Filter(list, "", True, 2)` is the whole list where it raised 5. An object among its match, switch and
  compare is read only as its turn comes, so `Filter(d, k, "x")` is the switch's 13 where it was k's 438.
- **`Join` and `Filter` convert each element as a store into a String does**, as in VB6: a Null element is 94 and an
  array 13, and Nothing 91, where they read as `""`, the CLR type name and `""`. `Join` of an array with no element
  gives `""` without reading its delimiter; with one, a Null delimiter is 94 and a Nothing one 91, where both read as
  `""`. A Nothing match in `Filter` is 91 too.
- **The Immediate window's `? obj` no longer prints the class's name.** A class with no default member is 438, as
  `Debug.Print` of one is in VB6, and one with a default member says that reading it is not available in break mode.
- **A syntax error when a program starts, or a compile error while it runs, is reported like a run-time error.**
  Each was a message box nothing recorded, so a program that never started was reported to automation as having run
  and ended. Both now appear in the run-time error dialog and are kept for `get_last_runtime_error`, and a syntax
  error at the start makes `run_project` answer that nothing is running. That answer now starts its own paragraph
  rather than running on from the error's last word.
- **Every start that never becomes a run is reported as one.** A project with no startup form, and a Sub Main project
  with no usable `Main` or with two, were a message box, or a run that ended, and `run_project` answered success.
  Each is now a failed start, in VB6's words, recorded for `get_last_runtime_error`.
- **A syntax error names the module it is in.** One in a `.bas` or `.cls` was blamed on the startup form.
- **A declaration HexIDE cannot load is described the same way whichever startup object the project has.** The form
  path gave the raw exception after the form's name.
- **Run To Cursor from design mode no longer leaves its target behind when the start fails.** After fixing the error,
  a plain F5 paused at that line as though at a breakpoint.
- **A message box shows the buttons and icon it was asked for.** `MsgBox "Sure?", vbYesNo + vbQuestion` showed
  OK alone with no icon, because every in-box constant is a Long and the style was read only as an Integer, so a
  Yes branch could never run. The answer is a Long, as in VB6. A style VB6 does not accept, such as 6 or 12, is a
  plain OK box, as in VB6.
- **Closing a message box answers as VB6's does.** It answered OK whatever the buttons, so closing an OK/Cancel
  box took the program's OK branch. A box with a Cancel button now answers Cancel. A Yes/No or Abort/Retry/Ignore
  box can no longer be closed without an answer, which is Windows' own rule for those two.
- **`CInt`, `CLng` and the other numeric conversions no longer read an object or an array as 0.** `Nothing`
  raises 91, an array 13 and an object 438, as in VB6, and so do `RGB`, `QBColor` and a message box's style. A
  control, which VB6 reads through its default member, stops the run with a message saying default members are not
  implemented yet (#790), and so does a class with a default member (#174). An omitted `Optional` argument converts to
  448, as in VB6, where it read as 0.
- **A message box stays answerable when its form hides.** `Me.Visible = False` while a box was open made the box
  disappear and answer Cancel, or stopped the code waiting on a Yes/No box, and a box opened from a form already
  hidden ended the run as Internal error 51. The box now waits for its answer, shown on its own.
- **Restart with a message box open no longer runs the old program on.** The box closed, and the code waiting on it
  carried on beside the new run with a Cancel nobody pressed, or stopped the new run. It now ends with its run.
- **A name in a different case is the same name, as in VB6.** `abc = 5` after `Dim Abc` used to make a new
  variable and leave `Abc` as it was, and `foo = 7` inside `Function Foo` returned 0. Variables, constants,
  parameters, a Function's return value, controls, properties and `Debug.Print` now match in any case, and so do
  property names in a `.frm`, a form's own included, and the fields of its Font block.
- **A `Const` inside a procedure no longer overwrites a module variable or `Const` of the same name.** It is the
  procedure's own, as in VB6, and the module's value is unchanged after the call.
- **A Label's background colour set by a program now shows.** `Label1.BackColor = vbRed` read back red but left
  the label as it was; now it paints, for a label in a control array too. A program can make a transparent Label
  opaque with `BackStyle = 1`. A transparent Label ignores a `BackColor` set while it is transparent, as VB6 does.
- **Every control's colour reads back as VB6's number**, `255` rather than `&H000000FF&`, so `If Text1.BackColor
  = vbRed` is True and `Debug.Print` shows what VB6 shows. A Label's `ForeColor` and a TextBox's colours from the
  form read back at all, where they used to read as black; a TextBox now keeps the colours a form gives it. A
  ListBox's and ComboBox's text colour defaults to the window text colour, as in VB6.
- **A form keeps a property value HexIDE cannot read yet**, such as a palette colour, and saves it back as it was
  written. It used to be dropped from the file on the next save.
- **A running program writes and reads dates and numbers in the user's regional settings**, as VB6 does. The IDE
  ran every program in the invariant culture, so `CStr(#1/2/2003#)` showed `01/02/2003` on a UK machine, where VB6
  shows `02/01/2003`, and `CDate("1/2/2003")` was 2 January rather than 1 February. `CStr`, `Format`, the month and
  day names, `CDate`, `CDbl`, `IsDate`, `IsNumeric` and a two-digit year in `DateSerial` now follow the user's
  separators, date order and names, so text a program wrote reads back as the same value. Two things stay VB6's own
  whatever the locale: a date is Gregorian, so a Thai, Persian or Saudi machine still counts 2003 as 2003, and a minus
  sign is a plain `-`. A date the locale's order cannot make is read the other way round, as in VB6: `CDate("1/13/2003")`
  is 13 January on a UK machine. The IDE's own language changes none of this. The numbers written in the source
  itself are a separate matter, still read in the machine's culture in a made EXE (#781).
- **`s = Text1` no longer stores a .NET type name.** In VB6 a control where a value is wanted stands for
  its default property, so `s = Text1` reads its text. HexIDE does not implement that yet, and the assignment
  stored `HexIDE.Runtime.BuiltinControls.VBTextBox` in the String, or the control itself in a Variant, without a
  word. It now stops the program and says so, until default properties land (#790). `Set`, `For Each` and
  passing a control to a procedure are unaffected.
- **Numbers and dates turn into the text VB6 makes of them.** `CStr`, `&`, a String variable, `MsgBox` and
  `Format` with no mask wrote .NET's text: `CSng(1) / 3` came out as `0.33333334` and `0.1 + 0.2` as
  `0.30000000000000004`, where VB6 writes `0.3333333` and `0.3`. A date came out with a midnight time attached.
  Now a Single has seven significant digits and a Double fifteen, with E notation where VB6 uses it, and a date
  leaves out a midnight time or the zero date. A time written on its own, `#10:30:00 AM#`, is now that time on
  VB6's zero date rather than on today's date.

- **`End` ends the program.** It used to stop the program with an error saying HexIDE did not implement it, so a
  `Sub Main` that finished with `End` showed that error. Now the program stops at `End`, as in VB6: nothing after
  it runs, its forms close without their unload events, and no `Class_Terminate` runs.

- **A program that reaches something HexIDE cannot run yet now says so.** A statement, function or control
  method the interpreter does not implement used to stop the program without a word: a click handler ended
  part way while the program carried on, and a `Sub Main` project opened nothing at all. The run now ends,
  and the runtime-error dialog says HexIDE does not implement it, naming it in most cases; a few still carry no
  name (#181). An error handler does not swallow it, because carrying on past a statement that never ran would
  give a wrong answer. An error that ends `Sub Main` now appears in the same dialog as a form's.

- **`Label1.Caption = 5` sets the caption to "5".** A value of another type assigned to a control property is
  converted to the property's type, as VB6 does, instead of stopping the program. That covers a number into a
  caption or text, a string into a position, `Timer.Interval`, a scroll bar's `Value` or a list's `ListIndex`, a
  number into a check box's `Value`, a string into a colour, and a colour copied from one control to another. A
  value VB6 refuses raises VB6's own error, which an error handler can trap: Type mismatch for text that is not a
  number, Invalid use of Null, Overflow, and Invalid property value for one outside the property's range
  (`Check1.Value = 3`, `HScroll1.Value = 150`, `List1.ListIndex = 3` on a three-item list). `Tag` takes `Empty`
  as `""`, and reads `""` before anything is put in it. A date into a caption is written in the user's date
  format, as `CStr` writes it. Where HexIDE cannot give VB6's answer yet, the program stops and says so rather than
  carry on with a wrong one: a palette colour; a scroll bar whose `Min` is above its `Max`; a control on the right of any
  property, `Tag` and `Enabled` included.
- **`Command1.Enabled = Empty` disables the button**, as `CBool(Empty)` is False. It raised Type mismatch.
  `CDbl("NaN")`, `CDbl("Infinity")` and `CBool("NaN")` raise Type mismatch, and `CDbl("1E+400")` raises
  Overflow; .NET's spellings of those used to get through as numbers, so `Enabled = "NaN"` enabled the button.
  `CBool("&H10")` is True, as in VB6; it raised Type mismatch.

- **A language server that orders changes by version no longer ignores the first edit to a file.** That edit repeated the version the file was opened at, so such a server kept analysing the text
  from before it until the next edit.
- **Bookmarks and breakpoints are no longer lost on the way to their file.** A bookmark set just before
  closing the project, or HexIDE, was not saved, and nor was one set in a project of a group while another
  project changed or closed. A save that failed, because another program held the file, is now made again
  when the project closes.
- **The per-project file they live in (`<project>.user.hexproj`) keeps what it does not know.** Anything a
  newer HexIDE wrote into it is kept, even when both had the project open at once. It goes with the project
  when the project is saved somewhere else, is not created by a save with nothing to record, and is left
  untouched when it cannot be read rather than overwritten.
- **Saving a VB6 source file no longer changes text you did not edit.** A file whose accented characters
  happened to read as valid UTF-8 was decoded that way and written back changed, so one ASCII edit could alter
  an unrelated comment or string. A file now keeps the encoding it was read in, a UTF-8 byte-order mark
  included. A file an earlier HexIDE saved as UTF-8 still opens as UTF-8. A file the project only carries, such
  as a README, is not covered yet: its editor still rewrites any byte that is not valid UTF-8 (#745).
- **On Windows a source file is read in the machine's own code page, as VB6 reads it.** A file without a
  byte-order mark was shown as Latin-1, so a Western file's curly quotes and euro sign appeared as control
  characters, and a Japanese file on a Japanese machine as mojibake. A file that code page cannot read still
  opens, read byte for byte, and HexIDE now says which files it read that way. Each saves back unchanged. On
  macOS and Linux, which have no such code page, a file is read as Windows-1252, so curly quotes show there too.
- **An edit a file's code page cannot hold is refused, and nothing is written.** Such an edit used to be written
  anyway, in bytes VB6 on that machine reads differently. A character beyond Latin-1 turned the whole file into
  UTF-8, and one within it became its Latin-1 byte. Now a warning names the file, its code page, the
  character, and the line it is in, which matters when the character is in a property or a file name rather than
  the code just typed. A save of several files checks every one before it writes the first, so one such character
  leaves them all as they were. That covers Save Project, Save All, the save offered when a project closes, Make
  Project Group, and writing a new project to its folder. Make refuses before it asks where to put the program. A
  new form or module whose name the code page cannot hold is refused before anything is created.
- **Dismissing a file picker part-way through a save leaves every file as it was.** Saving a project with two
  new files asked where to put each in turn and wrote as it went, so cancelling the second left the first
  written. Every picker an operation needs is now answered before anything is written, Make Project Group's
  included.
- **A form or module that fails to load keeps its line in the project file.** The next Save Project removed the
  line from the `.vbp`, so the file dropped out of the project in VB6 too.
- **A save HexIDE refuses no longer leaves an automation tool waiting.** `set_file_content`,
  `set_control_property` and `add_control` waited for someone to close a dialog. They now reply at once with
  the refusal, and the change stays in the IDE.

## [0.2.0] — 2026-09-24

Most of this release is about not losing work. A save now gives back the file it read, and a form HexIDE
cannot give back is refused rather than quietly damaged. Running real code gets a long way further too,
and a language server that goes wrong can now be seen going wrong.

### Added

- **Frames and PictureBoxes hold controls**, in the designer and at run time, positioned relative to their
  container as in VB6. Forms that nest controls can now be opened, edited and saved.
- **The Image control.**
- **More of the language runs:** `Implements` and interface-typed variables; code without
  `Option Explicit`, with variables created on first use; the `App` object; `IsMissing`, with VB6's rules
  for omitted `Optional` arguments; line numbers as `GoTo` targets; and some 700 built-in constants
  (`vbRed`, `vbKeyReturn` and the rest) with their correct values and types, qualified names included.
- **`Sub Main` as the startup object**, so a code-only project with no forms runs. Project Properties
  offers it.
- **Files a project carries but does not compile** (a README, a data file) are kept byte for byte on save,
  appear in the Project Explorer and open in the code editor. **Project → Add File** now works, and
  double-clicking the project node opens a live overview of its type, startup object and members.
- **Attach any language server by editing `lsp-servers.json`**, with no rebuild, over stdio, WebSocket or a
  named pipe. A document goes to every server that claims its language, including files the project only
  carries. [How to configure one](docs/language-servers.md).
- **A Protocol Inspector** (Tools menu) showing the whole conversation with every language server on one
  timeline, with failures marked and every message viewable, and a connection list saying which servers are
  attached and how far a failed one got. A conversation can be exported with paths and names
  pseudonymised, so it is safe to attach to a bug report.
- **More from language servers:** Go to Declaration (Ctrl+F12), workspace-wide symbol search in the Object
  Browser, code actions, folding for carried files, and servers that only report errors when asked. A
  diagnostic now shows its rule code, its documentation link and which server raised it, and a
  server's messages about itself reach the status bar and the log.
- **Command-line options:** `--help` (also `/?` and `-h`); `--user-data-dir`, which keeps a session's
  settings, layout and server configuration apart from your own; and `--capture-lsp`, which records
  server conversations from the first handshake. [All of them](docs/command-line.md).

### Changed

- **Forms are written exactly the way VB6 writes them.** Of the 22 form and control files VB6 ships in its
  own `Template` folder, 21 now survive open-then-save byte for byte. Project files, standard modules and
  class modules round-trip too.
- **A form HexIDE cannot reproduce opens read-only**, with a banner saying so, instead of being saved
  lossily. That covers a form opened without its `.frx` and binary content HexIDE does not model. The one
  VB6 template still refused, `Web Browser.frm`, keeps its pictures on an ActiveX ImageList. Save As is
  refused before the file picker opens, and a form's `.frm` and `.frx` are written together or not at all.
- **Calling a built-in function HexIDE does not implement yet raises an error**, instead of silently
  returning nothing.
- **The Properties window names enum values the way VB6 does** (`0 - None`), and Enter commits a value.
- **Add-ins can ship their own versions of shared libraries**, instead of getting whichever version the IDE
  happened to load first.

### Fixed

#### Losing work

- **Undo in a freshly opened code window could empty it**, and the next save wrote the module with no
  code. Undo now stops at the code as it was loaded.
- **A UserControl's code could go missing** when it was opened from both the designer and the Project
  Explorer.
- **Saving a form rewrote its size and position**, so it reopened in VB6 with the wrong frame and scale.
- **Make EXE and saving a project to a folder left modules, classes and UserControls behind**, with the
  project file pointing outside the package.
- **Unsaved projects shared one scratch folder**, so a new project could overwrite, or inherit, files from
  an earlier session.
- **A save dropped** menus' submenu structure, controls' membership of their Frame, fonts, `Tag`,
  ListBox and ComboBox `List` data and other `.frx`-backed properties.
- **An untouched project reported itself modified**, because its `.vbp` did not round-trip.

#### Running code

- **In a single-line `If`, statements after a colon ran even when the condition was false.**
- **Starting from a form did not load the project's modules and classes**, so a call into a `.bas`, or
  `New` on a class, failed under F5.
- **Variant arithmetic raised Overflow** where VB6 widens to `Long` or `Double`. Declared `Integer` and
  `Long` still overflow where VB6's do, and arithmetic no longer produces Infinity or NaN.
- **Runaway recursion crashed the IDE.** It now raises error 28, *Out of stack space*.
- **A skipped argument (`Foo 1, , 3`) shifted the ones after it.**
- **A form's menu bar was missing at run time**, `MsgBox` ignored its title, and `OptionButton.Value`
  raised error 461 when set from code.
- Member chains such as `a.b.c.d` stopped after the first dot, doubled quotes in string literals stayed
  doubled, `Select Case` needed identical types, and a variable declared `As` a type did not coerce what it
  was given.
- Colon-separated statements, `Rem` in every form VB6 allows, a label on the same line as a statement, and
  line continuations aligned with tabs were misparsed, some badly enough that the module would not load.

#### Debugging

- **F5 silently did nothing when the startup form could not be built**, and the IDE believed a program was
  running. It now says why.
- End on the runtime-error dialog ends the run, and the dialog offers only the buttons that work. An
  intermittent crash when stepping from a breakpoint is gone.
- Breakpoints and bookmarks follow a document through a rename, a first save and Save As, and two
  projects in a group can each have a `Module1` without their marks colliding.

#### Language servers

- **A new, unsaved project had no language server**, so there were no error underlines, go-to-definition or
  rename until it was saved.
- **A third-party server could silently switch off every language feature**, by describing its features
  with option objects rather than true/false, or by never answering at startup. One failed request no
  longer kills a connection.
- Diagnostics from servers that normalise paths were discarded or shown twice, underlines vanished when a
  code window moved dock or after Make EXE with the real VB6 compiler, and the first module opened never
  folded.
- Servers are shut down as the protocol specifies, so they exit cleanly instead of reporting a crash.
- A pipe name too long for the platform, typically 43 characters on macOS, is refused when the configuration
  is read, with the reason, instead of failing later with an unrelated socket error.

#### Everything else

- Screen readers announce real names for designer controls, New Project templates, Properties rows,
  toolbar buttons, tool windows and Project Explorer nodes, instead of internal type names, and read
  captions without the access-key underscore. Nineteen Standard toolbar buttons gained their tooltips.
- A crash writes its stack trace to the IDE log on every platform, and the log rolls over at its size
  limit instead of stopping.
- Renaming a control to a name VB6 does not accept is refused, instead of producing a `.frm` VB6 cannot
  load.
- On Linux, settings, add-in consent and revocations are stored in your home config folder, not wherever
  HexIDE was launched from.
- Locking the controls on a never-saved form no longer opens Save As.

## [0.1.0] — 2026-08-16

The first versioned build. Before this, nothing in the tree carried a version at all, so a shipped
binary could not be identified.

### Added

- **A cross-platform Visual Basic 6 workbench** — form designer, toolbox, project explorer, properties
  window, menu editor and code editor, running natively on Windows, macOS and Linux.
- **Native VB6 file format support.** Reads and writes `.vbp`, `.vbg`, `.frm`, `.cls`, `.bas`, `.ctl`,
  `.pag` and their binary companions. Content HexIDE does not recognise is carried through verbatim, so
  a project opened here still opens in VB6. Saves are atomic, so a crash cannot truncate your work.
- **A VB6 interpreter** for running code in the IDE — classes, `Property Get`/`Let`/`Set`, `WithEvents`,
  user-defined types, `Enum`, object arrays, error handling, and around eighty intrinsics including the
  full `Format` mask language. Its behaviour is checked against the real 1998 compiler rather than
  against assumptions about it. It is a demonstrator with a deliberate ceiling — see the Scope page.
- **Language tooling** over an out-of-process LSP server: syntax diagnostics, document symbols, and
  keyword and declared-name completion.
- **Thirty languages**, four of them right to left, covering the whole interface.
- **A signed add-in system** with offline verification, per-add-in load contexts and a first-load
  consent gate, plus a bundled AI Chat add-in (bring your own key).
- **A bridge to the real VB6 compiler on Windows**, so Run and Make produce genuine native executables
  when VB6 is installed.

### Fixed

- **Every VB6 option button crashed the IDE on render.** `Classic.Avalonia.Theme 11.3.0.3` is compiled
  against Avalonia 11 and called a `StreamGeometryContext.ArcTo` overload that Avalonia 12 replaced, so
  drawing a radio bevel threw on the render thread and took the process down — in the designer and at
  runtime alike, with nothing in the log.
- **Every VB6 check box rendered ticked**, whatever its value, because the tick's visibility rules
  targeted a part name the template does not use.
- **Dark themes made the code editor unreadable.** Syntax colours were hardcoded for a light background,
  leaving keywords at roughly 1.1:1 contrast on both shipped dark packs.
- **Release builds contained the wrong platforms.** Publishing without a runtime identifier bundled
  native payloads for every platform SkiaSharp ships, so the Windows archive carried Linux binaries and
  the download was six times larger than it needed to be.

[Unreleased]: https://github.com/hexide-io/HexIDE/compare/v0.12.0...HEAD
[0.12.0]: https://github.com/hexide-io/HexIDE/compare/v0.11.0...v0.12.0
[0.11.0]: https://github.com/hexide-io/HexIDE/compare/v0.10.0...v0.11.0
[0.10.0]: https://github.com/hexide-io/HexIDE/compare/v0.9.0...v0.10.0
[0.9.0]: https://github.com/hexide-io/HexIDE/compare/v0.8.0...v0.9.0
[0.8.0]: https://github.com/hexide-io/HexIDE/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/hexide-io/HexIDE/compare/v0.6.2...v0.7.0
[0.6.2]: https://github.com/hexide-io/HexIDE/compare/v0.6.1...v0.6.2
[0.6.1]: https://github.com/hexide-io/HexIDE/compare/v0.6.0...v0.6.1
[0.6.0]: https://github.com/hexide-io/HexIDE/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/hexide-io/HexIDE/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/hexide-io/HexIDE/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/hexide-io/HexIDE/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/hexide-io/HexIDE/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/hexide-io/HexIDE/releases/tag/v0.1.0
