## The IDE's menus and dialogs while a program is stopped (2026-12-24, IDE, SP6)

**The question.** In HexIDE, while a program is stopped, File > New Project swaps the project under it, Project > Remove takes out the class
it's stopped in, Quick Watch ignores the selection, and F9 sets a breakpoint on a blank line. What does VB6's IDE do in each place?

**The probe.** VB6.EXE 6.00.9782 (SP6) on a clone of the oracle guest, in the console session, driven with `SendKeys`. Dialogs were read through
their window handles, menus from screenshots. One standard module, started at `Sub Main` and stopped on `n = v(1) + 2` with three F8s:

```vb
Option Explicit
Sub Main() 'L1
    Dim n As Long, v As Variant
    v = Array(10, 20, 30) 'L3
    n = v(1) + 2

    ' a comment
    If n > 5 Then
        n = n + 1
    Else
        n = 0
    End If
    Stop
    n = n + 100 'L13
    Debug.Print n 'L14
    Stop
End Sub
```

This is IDE behaviour, so there's no native or p-code build to compare.

**What's grey, and what isn't:**

| Menu | While stopped |
|---|---|
| File | everything is grey but Exit: New, Open, Add and Remove Project, all four Saves, Save Selection, Save Change Script, Print, Print Setup, Make, Make Project Group and the recent list |
| Project | everything is grey, from Add Form to the project's Properties |
| the toolbar | Add Project, Add Form, Menu Editor, Open and Save are grey |
| the code window's right-click menu | Cut, Copy, Paste, Toggle, Object Browser, Add Watch, Run To Cursor, Set Next Statement, Show Next Statement, Definition and Hide, all live |
| the Watches window's, with no watch in it | Add Watch, Continue, End, Dockable and Hide are live; Cut, Copy, Paste, Edit Watch, Delete Watch, Collapse Parent and Definition are grey |

**Quick Watch (Shift+F9) and Add Watch:**

| What was done | What opened |
|---|---|
| Quick Watch with `v(1) + 2` selected | the Quick Watch box: Context `PrjMenus.Module1.Main`, Expression `v(1) + 2`, Value `22`; buttons Add, Cancel and Help |
| Quick Watch with the caret just after `n`, nothing selected | the same box: Expression `n`, Value `0` |
| Quick Watch with the caret on the blank line | a message: "No watch expression selected" |
| Add Watch, nothing typed, Enter | a message box over Add Watch, which stays open. Its text wasn't read |
| Ctrl+W on a watch | Edit Watch: the same fields as Add Watch, with OK, **Delete**, Cancel and Help |
| Edit Watch, the expression changed, Enter, then Delete | the edited watch stayed selected, and Delete removed it |

**F9** on the blank line and on the comment line each opened "Breakpoint not allowed on this line", with OK and Help, as it does on a `Dim`.

**F9 before a run, on lines with a remark** (2026-12-25, the same guest and driver, each line copied first):

| The line | F9 |
|---|---|
| `Rem a note` | "Breakpoint not allowed on this line" |
| `Rem` alone | the same |
| `' a comment` | the same |
| `n = 2: Rem after` | taken: F5 stopped there |

**Not measured:** any of this in run mode, or the rest of it before a run; and the menus' items one by one.

## Set Next Statement from a Stop (2026-12-24, IDE, SP6)

**The question.** `Stop` pauses inside its own statement. Does a Set Next Statement made there take effect at once, and does it work when the
`Stop` is the procedure's last line?

**The probe.** The module above, run with F5. The caret was moved with the arrow keys, then Ctrl+F9. The caret's line was copied after each key.

| Stopped on | Next statement set to | Then | Result |
|---|---|---|---|
| the first `Stop` | `v = Array(10, 20, 30)`, above it | F8 | stopped on `n = v(1) + 2`, so the array line had run |
| | | F8 | stopped on `If n > 5 Then` |
| | | F5, F5 | the first `Stop` again, then the last one |
| the last `Stop`, the last line before `End Sub` | `Debug.Print n`, above it | F5 | stopped on the last `Stop` again; the Immediate window held `123` twice |

**It takes effect at once, on the last line too.** HexIDE drops the move when the `Stop` is the last line, and elsewhere F8 stops once on the wrong
line first (#8468).

**From a `Stop` in the middle of a one-line `If`** (2026-12-25): the `Stop` in `If n = 0 Then Stop: n = n + 10: m = 1`, with
`n = n + 100` and `n = n + 1000` on the lines below. The next statement was set to the `n + 1000` line.

| Then | Result |
|---|---|
| F8 | stopped on `Debug.Print "END"; n; m`, the line after `n + 1000` |
| F5, in a second run | ran to the next `Stop` |
| the Immediate window, both times | `END 1000  0` |

**So nothing that's left of the `If`'s line runs:** neither `n = n + 10` nor `m = 1` did. The line below it, `n = n + 100`, is passed over like any other.

**Not measured:** the same from `Debug.Assert`, from a break watch, or out of a loop.

## Locals: rows over F5, a value typed in place, and strings with line breaks (2026-12-24, IDE, SP6)

**The question.** HexIDE's Locals closes every opened row on F5 (#8475), has no way to change a value, and gives a string one line of its row for each
of its own. What does VB6's do?

**The probe.** The same guest and driver. The Locals window was undocked by a double-click on its title, and rows were opened by a click on their plus
sign. Read from screenshots.

**Rows.** `p(1 To 2) As TPoint`, a two-Long type, was opened inside `For i = 1 To 3`, with a `Stop` in the loop:

| After | `i` | `p` |
|---|---|---|
| opening `p` | 1 | open |
| F5 | 2 | open |
| F8 | 2 | open |
| F5 | 3 | open |

**After End they're closed** (2026-12-25). With `p` and `p(1)` opened, Run > End, then F5 to the same `Stop`: `p` stood closed.

**A value typed in place.** With `n` at 5, a click on its value put a caret in it. Typing `77` and Enter gave 577, and `? n` in the Immediate window
printed ` 577 `. So the click put the caret after the 5, and what's typed is added to the text rather than replacing it.

**Strings.** Three locals, side by side:

| The string | Its row in Locals |
|---|---|
| `"first" & vbCrLf & "second" & vbTab & "tabbed" & vbLf & "third"` | one row: `"first  secondtabb`, cut off at the column's edge |
| 300 letters, then `END` | one row, cut off |
| 3,000,000 letters | one row, cut off |

The line break shows as a gap and the tab as nothing. The first two were the same in Watches. `? s` in the Immediate window printed the first one
over three lines.

**What a class opens to,** in a project with a form that's never shown: `c As New Class1`, with `Public Value As Long` and `Private mName As String`,
opened to `mName` and `Value` only, and the module to its one `Public` variable. The form wasn't listed under either.

**Not measured:** a type the typed text doesn't fit, Escape while typing, and how much of a long string a wider column shows.
