## The VB6 IDE's own windows: the designer's Tab, dialog keys and run mode (2026-11-16, IDE, SP6)

Six questions about VB6's IDE itself rather than about a program's output, asked for the chrome-polish line (#3293).
They were all read in one session on vb6.exe SP6's IDE, in the oracle guest's console session.

**How they were read.** The guest's logon agent ran each step in the console session. Keys went in with
`SendKeys`, and only where the step named a window was it brought forward first. After each step:
- the visible top-level windows were listed in z-order, with owner, class and enabled state, and the foreground window
  named;
- a dialog's controls were read through Win32 as raw window text, so an `&` survives, in creation (tab) order, with
  each one's tab-stop style and a check box's state from `BM_GETCHECK`;
- the keyboard focus was read by attaching to the IDE's input thread;
- list and combo rows were read with `LB_GETTEXT` and `CB_GETLBTEXT`;
- the designer's selection was read from screenshots of the Properties window's object box and the toolbar's
  position and size.

UI Automation names, which drop the `&`, weren't used for keys.

### Tab in the form designer (2026-11-16, #3399, design-time, IDE, SP6)

**The setup:** a form with three controls whose TabIndex differs from their creation order (the order of their blocks
in the `.frm`): Command1 created first with TabIndex 2, Text1 second with 0, Check1 third with 1. The designer was
opened from the Project Explorer with Shift+F7, with the form selected.

| From | Key | Selected |
|---|---|---|
| the form (no control selected) | Tab | **Text1**, TabIndex 0 |
| Text1 | Tab | Check1 (1) |
| Check1 | Tab | Command1 (2) |
| Command1 | Tab | **Text1**: it wraps, and the form isn't in the cycle |
| Text1 | Shift+Tab | **Command1**: it wraps backwards |
| Command1 | Shift+Tab | Check1 |
| Check1 | Shift+Tab | Text1 |
| a control | Esc | the form |
| the form | Shift+Tab | **Command1**, the highest TabIndex |

- **Order:** TabIndex, not creation order. Command1, created first, came last.
- **The keyboard focus never left the designer.** The foreground window stayed the IDE's, and the focused element stayed
  the designer's form window (`ThunderForm`). Nothing on the designer's title bar is a stop.
- **Not measured:** TabStop False, invisible or disabled controls, controls inside a Frame or PictureBox, and a
  multiple selection.

### Find and Replace: their access keys (2026-11-16, #2738, IDE, SP6)

Edit → Find (Ctrl+F) and Edit → Replace (Ctrl+H), opened from a code window. Where a caption's key moves the focus,
that was checked by sending Alt+key and reading which control then held the focus.

| Control, in tab order | Find | Replace |
|---|---|---|
| label, then combo | `&Find What:` (F focuses the combo's edit) | the same |
| label, then combo | | `Replace &With:` (W focuses its combo's edit) |
| group, with options | `Search`, with `Current &Procedure`, `Current &Module` (the tab stop), `&Current Project`, `Selected &Text` (disabled with no selection) | the same |
| label, then combo | `&Direction:` (D focuses the combo, which reads All) | the same |
| check boxes | `Find Whole Word &Only`, `Match Ca&se`, `&Use Pattern Matching` | the same |
| buttons | `Find &Next` (default, disabled until Find What has text), `Cancel`, `&Replace...`, `&Help` | `Find &Next`, `Cancel`, `&Replace`, `Replace &All` (both disabled until Find What has text), `&Help` |

- **No key is used twice in either dialog.**
- **An Alt+key on a check box** both focuses it and toggles it.
- **Cancel has no key;** Esc closes both dialogs.
- **Not measured:** the dialogs with a selection in the code window, and Alt+key on a disabled button.

### The References dialog's title (2026-11-16, #1468, IDE, SP6)

| Project | Its Name | Title |
|---|---|---|
| a new Standard EXE, never saved | Project1 | `References - Project1` |
| the same, Name changed in the Properties window, still unsaved | Renamed | `References - Renamed` |
| the same project, saved as `Other.vbp` | Renamed | `References - Other.vbp` |

**The rule:** the project file's name, with its extension, once the project has been saved, and the project's Name
until then. The `Other.vbp` row is the one that tells this apart from "Name + .vbp".

- **The main window** shows the Name both ways: "Renamed - Microsoft Visual Basic [design]".
- **OLE Automation's details** read `Language: Standard`.
- **Not measured:** the Language line for a library registered under a non-English LCID. None is registered on this
  VM: every `TypeLib\{guid}\<version>\<lcid>` key under HKCR and the WOW6432Node classes is 0, 9 or 409. A registry
  stand-in wouldn't tell whether VB6 reads the key or the library's own `LIBATTR.lcid`.

### The Menu Editor: its blank item, Next and the Shortcut list (2026-11-16, #4141, design-time, IDE, SP6)

Tools → Menu Editor (Ctrl+E) on a new form with no menus. Indent shows in the item list as four U+00B7 (middle dot)
per level, written `····` here.

- **Empty:**
  - the list holds one blank row, and it's selected;
  - the Caption box has the focus;
  - Enabled and Visible are checked, and Checked and WindowList aren't;
  - all four arrow buttons are enabled.
- **Typing a Caption** makes that row an item, and a new blank row appears below it straight away.

| Step | Rows afterwards | Selected |
|---|---|---|
| typed `&File` | `&File`, `''` | 0 |
| Next | the same: no row added | 1, the blank row |
| → (Alt+R) | `&File`, `····` | 1; the focus moves to the → button |
| Alt+P, typed `&Open` | `&File`, `····&Open`, `''` | 1 |
| Next | `&File`, `····&Open`, `····` | 2: **the blank row takes the indent of the item Next left** |
| typed `&Save`, then Next | …, `····&Save`, `····` | 3 |
| Next, on that blank row | unchanged | **0**: it wraps to the first item, and no row is added |

So the editor keeps exactly one blank row after the last item. Next moves onto it and gives it the indent of the item
it came from.

- **The Shortcut list** has 76 entries:
  - `(None)` first, which a new item selects;
  - `Ctrl+A` to `Ctrl+Z`;
  - `F1` to `F9`, `F11` and `F12`, with **no F10**;
  - the same eleven with `Ctrl+`, then with `Shift+`, then with `Shift+Ctrl+`;
  - last, `Ctrl+Ins`, `Shift+Ins`, `Del`, `Shift+Del` and `Alt+Bksp`.
- **NegotiatePosition** holds `0 - None`, `1 - Left`, `2 - Middle` and `3 - Right`.
- **Esc does nothing:** the dialog stays open. Its Cancel button's control ID is 4522, not IDCANCEL (2), which is
  likely why (reasoned, not checked).
- **Alt+F4 closes it and discards the edits, as Cancel does.** Reopened, it was empty again.

### The Menu Editor's access keys and Tab order (2026-11-16, #4142, design-time, IDE, SP6)

The Tab order comes from 21 presses of Tab from the Caption box. Each label's key was checked with Alt+key.

| Tab order | Control | Caption | Key |
|---|---|---|---|
| 1 | edit | `Ca&ption:` | P focuses it |
| 2 | edit | `Na&me:` | M |
| 3 | edit | `Inde&x:` | X |
| 4 | combo | `&Shortcut:` | S |
| 5 | edit | `&HelpContextID:` | H |
| 6 | combo | `Neg&otiatePosition:` | O |
| 7 to 10 | check boxes | `&Checked`, `&Enabled`, `&Visible`, `&WindowList` | C, E, V, W |
| 11 to 14 | ← → ↑ ↓ (owner-drawn) | `&L`, `&R`, `&U`, `&B` | L, R, U, **B**, since T is Delete's |
| 15 to 17 | buttons | `&Next` (default), `&Insert`, `Dele&te` | N, I, T |
| 18 | the item list | | |
| 19, 20 | buttons | `OK`, `Cancel` | none |
| 21 | back to Caption | | |

- **Every control is a tab stop except the six labels,** including the arrow buttons and the item list.
- **No key is used twice.**

### Which window an IDE dialog belongs to while a program runs (2026-11-16, #1297, IDE, SP6)

**The setup:** a Standard EXE whose one form starts a Timer that raises `Error 5`, run with F5 so the form is shown
and active. The IDE was maximised.

- **A run-time error with the form active.**
  - The error dialog ("Run-time error '5': …", with Continue disabled and Debug as the default) is **owned by the
    running form**. It's the foreground, and on top.
  - **The IDE isn't brought forward.** Top to bottom: the dialog, the form, the program's hidden `ThunderMain`, then the
    IDE's windows.
  - While the dialog is up, the form, `ThunderMain`, the IDE's main window and its owner are all **disabled**.
- **Debug:** the IDE comes forward in [break] and is the foreground. The form stays shown behind it, and enabled.
- **Ctrl+Break with the form active:** the IDE comes forward in [break], with no dialog. The form stays shown behind
  it.
- **F5 (Continue) from break:** the form is the foreground again.
- **Ctrl+F and Ctrl+G with the form active did nothing.** No dialog opened, the IDE stayed behind, and the form kept
  the foreground. Of the keys tried, only Ctrl+Break reached the IDE from the running form.
- **Not measured:**
  - the IDE not maximised;
  - a modal form shown by the program;
  - the error raised while the IDE was active;
  - other shortcuts.

**What these overturn.** Each of the six issues had HexIDE's behaviour and an expectation "as remembered", with no
measurement. Two of the expectations held: Tab in TabIndex order inside the form (#3399), and VB6 using each access
key once (#2738). The rest is new rather than overturned:
- a saved project titles References by its file, an unsaved one by its Name;
- the Menu Editor keeps one trailing blank row, and Next wraps from it;
- Esc does nothing in the Menu Editor;
- a run-time error's dialog belongs to the running form, not the IDE.

### The Menu Editor's checks on a Name (2026-11-21, #853, design-time, IDE, SP6)

**The probe.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM, on its console, with a form that had no menus.
1. Ctrl+E, then Caption `&File`, Name `mnuFile`, Next.
2. Caption `Open`, given each Name below in turn, then OK.

Every message box was titled "Microsoft Visual Basic", with the critical (red) icon and the buttons OK and Help.

| The second item's Name | Next | OK |
|---|---|---|
| `mnuFile`, neither item with an Index | **no message** | `Menu control array element must have an index`; the editor stays open, with the first item selected |
| `1abc` | | `Not a legal object name: '1abc'` |
| `a b` | | `Not a legal object name: 'a b'` |
| empty | | `Menu control must have a name` |
| `Print` | | **accepted**: the editor closed, and the save wrote `Begin VB.Menu Print` |
| `mnuFile`, with Index 0 on the first and 1 on the second | | accepted: two `Begin VB.Menu mnuFile` blocks, with `Index = 0` and `Index = 1` |

- **The Menu Editor checks names when OK is pressed, not on Next.**
- **A duplicate name is read as a control array,** so the complaint is a missing Index, not the duplicate itself. Both
  items with an Index is a menu array.
- **The name check is the designer's own.** The Properties window gives the same `Not a legal object name: '…'` text,
  for example for a form renamed `0`.
- **A name that is also a method's, `Print`, is accepted.** Whether such a project compiles wasn't checked.

### Not measured

- **A menu name that a control on the form already has,** and one that is a keyword, such as `If`.
- **A duplicate where only one item has an Index.**
- **Help.**

### Menu names the first probe left open (2026-11-23, #853, design-time, IDE, SP6)

**The question.** Three of the cases the section above left unmeasured: a menu given the name of a control already on
the form, a keyword as a name, and a duplicate where only one item has an Index. Two equal indexes were added. #853 needs
these before HexIDE refuses anything in those cases.

**The probe.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM, driven on its console. A Standard EXE whose Form1
held one CommandButton, `Command1`, and no menus. Each run opened Form1's designer, then Ctrl+E:
1. Caption `File`, Name `mnuFile`, with an Index in some runs, then Alt+N (Next).
2. Caption `Open`, the Name and Index below, then a click on OK.

Every message box was titled "Microsoft Visual Basic", with the buttons OK and Help, as in the section above. After each
one, the editor stayed open.

| First item | Second item | OK | Selected after the message |
|---|---|---|---|
| `mnuFile`, Index 0 | `mnuFile`, no Index | `Menu control array element must have an index` | the second |
| `mnuFile`, no Index | `mnuFile`, Index 0 | `Menu control array element must have an index` | the first |
| `mnuFile`, Index 0 | `mnuFile`, Index 0 | `Menu control array indexes must be in ascending order` | the second |
| `mnuFile` | `Command1` | `'Command1' is a control name` | the second |
| `mnuFile` | `If` | **accepted**: the editor closed, and Ctrl+S saved `Begin VB.Menu If` | |

- **The item left selected is the one at fault:** whichever item lacks its Index, the second of two equal indexes, and the
  menu given a control's name.
- **Two equal indexes aren't reported as a duplicate.** The message is about order.
- **A control's name is refused with a message of its own.** It isn't read as the start of a control array.
- **A keyword passed the check.** `If` was accepted and saved as a menu's name. Whether such a project compiles wasn't
  checked.
- **Enter in the Menu Editor is Next, not OK.** In a first run, Enter after the Name moved to a new blank item and the
  editor stayed open, so the runs above clicked OK. HexIDE's Menu Editor already makes Next its default button.

### Not measured

- **Indexes that differ but descend,** such as 1 then 0.
- **A keyword other than `If`,** and whether a project with a menu named `If` compiles or runs.
- **A menu given a name another menu's submenu item already has,** at a different level.
- **Help.**

### A form's designer while a run is paused (2026-11-21, #870, IDE, SP6)

**The question.** Can a control be added to a form, or a property changed in the designer, while a run is paused in
break mode? #870 needs the answer to choose how HexIDE treats a designer change during a run.

**The probe.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM, driven on its console. A one-form Standard EXE:
Form1 held one CommandButton, and its `Form_Load` was `Stop` followed by `Debug.Print Me.Controls.Count`. F5 stopped
on the `Stop`, which is break mode, with the title bar reading `[break]`.
1. **Started with no designer open.**
2. **Started again with Form1's designer open,** after Run > End.

**In break mode:**
- **The Toolbox, the Properties window and the Form Layout window were gone from the screen.** They came back at Run >
  End.
- **The View menu** had Object (Shift+F7), Properties Window, Form Layout Window, Property Pages and Toolbox greyed.
  Code, the Immediate, Locals and Watch windows, the Call Stack and the Project Explorer were enabled.
- **Shift+F7** with Form1 selected in the Project Explorer opened nothing.
- **The Project Explorer's context menu on Form1** had View Object, Properties, Save, Save As, Remove and Print greyed.
  View Code was enabled. Add was not greyed; its submenu wasn't opened.
- **A designer open when the run started was closed.** The Window menu listed only `Pbrk - Form1 (Code)`. At Run >
  End the designer came back, behind the code window.

So VB6 offers no way to reach a form's designer while a run is paused. No control can be added or moved and no
design-time property set until the run ends.

### Not measured

- **The same while the program runs** rather than paused. The Toolbox and Properties window were seen only in break
  mode.
- **A UserControl's designer** during a run of a project that uses it.
- **Project > Add Form, or Add's submenu,** in break mode.

### The same while the program runs (2026-11-21, #870, IDE, SP6)

**The question.** Above, the designer was measured in break mode only. Does a program that is running, and not
paused, leave the designer available?

**The probe.** A one-form Standard EXE whose form shows a DriveListBox, a DirListBox and a FileListBox, run with F5 and
left running, with the title bar reading `[run]`.

**What the IDE showed:**
- **The Toolbox, the Properties window and the Form Layout window were gone,** as in break mode.
- **The View menu,** opened by a click on the IDE's menu bar while the form ran, had the same items greyed:
  - Object (Shift+F7);
  - Properties Window, Form Layout Window and Property Pages;
  - Toolbox.
  Call Stack was greyed too. Code, Definition, Object Browser, the Immediate, Locals and Watch windows and the Project
  Explorer were enabled.

So a running program shuts the designer out just as a paused one does.

### Where the keyboard is after a run ends (2026-12-24, #8308, IDE, SP6)

**The question.** A program ends, in one of the ways a program can. Which of the IDE's windows has the keyboard, and where is the caret?
Asked because in HexIDE what was typed next went nowhere, or to the Properties window.

**The probe.** A form whose `Form_Load` calls `Test` in Module1, whose code window was open. The caret was put at the end of a line in `Test`, F5
pressed, and the run ended as below. Then `'q` was typed with no click, and the module copied. A fresh `vb6.exe` for each row, with real keys.

| What had the keyboard before F5 | How the run ended | Where `'q` went |
|---|---|---|
| the code | End, in a run-time error's box | the code, where the caret was |
| the code | Debug, in the same box: break mode | the start of the line that failed |
| the code | OK, in a compile error's box: break mode | over the text VB6 had selected, `n As String` in a second `Dim n` |
| the code | Alt+F4 on the form | the code, where the caret was |
| the code | an `End` statement | the code, where the caret was |
| the code | Run > End, by its access keys | the code, where the caret was |
| the Properties window | Alt+F4 on the form | **the code,** where the caret was |
| the Locals window | Alt+F4 on the form | **the code,** where the caret was |
| the Immediate window | Alt+F4 on the form | the Immediate window |
| the Project window | Alt+F4 on the form | the Project window: the code didn't change |
| the form's designer, over the code window | Alt+F4 on the form | **the code,** which was then in front, with no designer showing |

**The rule.** The Immediate and Project windows keep the keyboard through a run. From anywhere else it goes to the code window, with the caret where
it was. (discriminating: Properties; rules out giving it back to whatever had it)

**Not measured:** the form's close box, the toolbar's End button, the reset prompt, a designer with no code window open, and the Watch, Object
Browser and Call Stack windows.

## Where the keyboard is after a form is opened from the Project window (2026-12-24, #8390, IDE, SP6)

**The question.** A form is opened from the Project window, or brought back from there. Does the form have the keyboard, or does the Project
window keep it?

**The probe.** SP6's IDE (6.00.9782) on the oracle VM (Windows 10), one fresh vb6.exe per case, driven with real keys and clicks and read
from screenshots. The project had one form, with its code window open behind. Ctrl+E tells the two apart: it opens the Menu Editor when a
form has the keyboard.

| Step | Ctrl+E |
|---|---|
| Select the form in the Project window and press Enter. Its designer wasn't open. | opens the Menu Editor |
| Click the form's row once, with its designer open and in front | nothing |
| Then double-click the row | opens the Menu Editor |

A double-click with the designer not open yet showed it with an active title bar. Ctrl+E wasn't tried straight after that one.

**What the rows say:** opening a form gives it the keyboard, and so does bringing back one that's open. One click in the tree takes the keyboard
to the tree, and the Menu Editor isn't available from there, though the form is in front.

**Seen on the way:** Ctrl+Z after a form's edge was dragged didn't undo it. The keyboard went to the Properties window, with the value of
(Name) selected.

**Not measured:** the View Object button, Shift+F7, a UserControl, and a form with a control selected.
