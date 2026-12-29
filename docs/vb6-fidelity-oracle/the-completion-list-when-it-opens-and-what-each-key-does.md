## The completion list: when it opens by itself, what each key does with it open, and the Immediate window (2026-12-27, #8317, #8707, design-time, IDE, SP6)

**The question.** Does VB6's list change a word that somebody has finished, as HexIDE's does (#8317)? Does it open beside a name that's being made up (#8707)? [Enter, Tab and Space](list-members-and-complete-word-enter-tab-and-space.md) and [a bare word](complete-word-a-bare-word-and-the-selected-item.md) were measured before. This adds the other keys, the places where the list opens by itself, the case of the letters, and the Immediate window.

**The probe.** An add-in in VB6's own IDE typed with real key events, about ten keys a second, into a form's code window. After each key it read the list box (its count, the selected item, the outlined one), and the caret, both without touching the text. At the end it read the lines. Every case began on an empty line of a Sub. The form had `Text1`, and the project an `Enum Colour` with Red, Redder and Green, `tint As Colour`, `flag As Boolean`, `zebra`, `zeta1` and `zeta2`. Auto List Members was on. 491 cases; 87 of them were run twice and came out the same.

### When it opens by itself

| Opens | At which key |
|---|---|
| `Text1.`, `Me.`, `Form1.`, `frm.`, `spot.` (a Type), `col.` (a Collection), `Colour.`, `Debug.`, `VBA.`, `App.`, `Err.`, `(Text1.`, `Debug.Print Text1.`, `Text1.Font.`, a `.` under `With` | the dot |
| `Dim q As `, `Dim q As New `, `Set col = New `, `If TypeOf Text1 Is ` | the space |
| `tint =`, `If tint =`, `If tint <`, `tint = Green +` | **the operator itself, before any space.** `tint = Red Or ` opens at the space |
| `flag =`, `If flag =`, `Text1.Enabled =`, `Text1.Visible =` | the `=`; the list has False and True |
| `Paint1 `, `Call Paint1(`, `Pick(`, with an Enum parameter | the space or the bracket |
| `MsgBox "a",` | the comma |
| `RaiseEvent ` | the space |

| Never opens |
|---|
| a bare word: `zeb`, `zeta1 = zeb`, `Call zeb` |
| **a name being made up: `Dim qq`, `Dim ze`, `Static ze`, `Const ze`, `Private Sub Neu`** |
| in a comment, after `Rem`, in a string: `'Text1.`, `x = "Text1.` |
| after `1.`, `x = 1.`, `zeta1.` (a Long), `late.` (As Object), an unknown name and a dot |
| `zeta1 = `, `zeta1 = zeta2 + `, `Text1.Text = `, `Set col = ` |
| **`Text1.Alignment = `, `Screen.MousePointer = `, `Me.Show `:** these are declared as numbers, not as an Enum |
| `Case ` under `Select Case tint`, `tint = IIf(flag, ` |
| `Exit `, `On Error `, `GoTo `, `Call `, `Load `, `ReDim `, `Declare `, `MsgBox `, `Text1!` |

`tint = Q` and `Text1.Zz` keep the list open with nothing selected.

### What each key does

The list after a dot, in four states. `|` is the caret, and `↵` a new line.

| Key | `Text1.Text`, whole | `Text1.Te`, half | `Text1.Zz`, none fits | `Text1.`, nothing typed |
|---|---|---|---|---|
| Enter, Shift+Enter | `Text1.Text↵` | `Text1.Text↵` | `Text1.Zz↵` | `Text1.↵`, and the syntax box |
| Tab, Ctrl+Enter | `Text1.Text` | `Text1.Text` | **`Text1.ZOrder`** | **`Text1.Alignment`** |
| Space `.` `(` `)` `=` `<` `>` `+` `-` `*` `/` `\` `^` `,` `:` `;` `!` | the word and the character | **`Text1.Text` and the character** | as typed | as typed |
| `"` `'` `]` `?` `~` | as typed | **as typed, `Text1.Te"`** | as typed | as typed |
| `_` a digit `&` `#` `@` `%` `$` | as typed; the list stays, nothing selected | the same | the same | the same |
| Esc | shut, as typed | the same | the same | the same |
| **Down, Enter** | **`Text1.ToolTipText↵`** | **`Text1.ToolTipText↵`** | `Text1.ZOrder↵` | `Text1.Alignment↵` |
| Up, Enter | `Text1.Tag↵` | `Text1.Tag↵` | `Text1.ZOrder↵` | `Text1.Alignment↵` |
| Esc, Down | shut, and **Down moves the caret in the code** | the same | | |
| PgDn | six items further | the same | the outlined item | the seventh item |
| Home | shut, caret to the start of the line | the same | the same | the same |
| End, Left within the word | the list stays | the same | the same | Left over the dot shuts it |
| Right at the end of the line | shut, caret to the next line | the same | the same | the same |
| Backspace | the list stays and follows; **over the dot it shuts** | the same | the same | shut |
| Delete | shut, and it deletes | the same | the same | the same |
| Ctrl+Space | shut, `Text1.Text` | shut, `Text1.Text` | the list stays | the list stays |
| a click elsewhere in the code | shut, as typed, caret there | the same | the same | the same |
| a click on an item | selects it; the text stays as typed | the same | the same | the same |
| a double click on an item | takes it | the same | the same | the same |

- **VB6 changes a finished word too, where the list is open:** `Text1.Text`, Down, Enter is `Text1.ToolTipText`. It's the same with `tint = red` (`Redder`), `Dim q As Long` (`MDIForm`) and `flag = f` (`True`). (discriminating: after Esc the same keys go to the next line)
- **It doesn't happen after a bare word, since no list is open there:** `Exit Sub`, Down, Enter leaves `Exit Sub` alone.
- **Punctuation takes the selected item, not only Space.** `tint = r+` is `tint = Red+`, and `If tint = r Then` is `If tint = Red Then`. Quotes don't.
- Characters that can belong to a name or end one (`_`, digits, `& # @ % $`) don't take it.
- **The case typed doesn't matter. Taking an item puts it in the item's own case:** `text1.TEXT`, Tab is `text1.Text`. After Esc the letters stay as typed, `text1.TEXT`; an object that's known gets its case when the line is left.
- With text after the caret the list goes by the whole word: a dot typed into `Text1|Text` selects `Text` at once, and `.Te` Tab before `xt = 1` gives `Text1.Text = 1`.

### Ctrl+Space

| Typed | |
|---|---|
| `zeb`, `ZEB`, `zebra`, `ZEBRA` | `zebra` at once, without a list, **in the declared case** |
| `ze` | the whole list, `zebra` selected; `t` goes on to `zeta1`; Enter takes it |
| `zq` | the whole list, nothing selected; Enter leaves `zq`, **Tab and Down take `zebra`** |
| nothing | the whole list from `Abs` on, nothing selected; Tab takes `Abs` |
| `Text1.Te`, `tint = Gre`, `Dim q As Lon` | completed at once from the list that's open |
| `tint = Re` | the Enum's list changes into the whole one |
| `Dim zeb` | **`Dim zebra`**: a name being made up is completed as well |
| `x = "zeb"`, with the caret behind the b | **`x = "zebra"`: it works in a string** |
| in a comment, after `Rem` | nothing |
| `ze|ta1`, `|zebra` | the whole word around the caret counts: the caret goes behind it |
| `zeb|xx` | the list, nothing selected |
| `Debu`, `MsgB`, `vbOKO`, `Tru`, `Nothin` | completed |
| `Privat`, `Exi`, `Lon` at the start of a statement | the list, nothing selected: **no keywords and no types there** |

### The Immediate window

**The same list and the same keys.** What it knows depends on the program:

| | At rest | In break mode, in the form's `Form_Load` |
|---|---|---|
| `Debug.`, `Form1.`, `Screen.`, `App.`, `?Err.`, `Dim q As `, `MsgBox "a",` | opens | opens |
| `Text1.`, `Me.`, `tint =`, `flag =`, `Paint1 `, `Pick(` | never | opens |
| `zeb` Ctrl+Space | the list, nothing selected | `zebra` |
| `?Err.Nu` Enter | `?Err.Number`, and it runs: 0 | the same |
| `?Err.Number`, Down, Enter | **`?Err.Raise`**, and it runs: "Argument not optional" | the same |
| `?Err.Nu`, Esc, Enter | runs as typed: error 438 | the same |
| `?zebra`, Down, Enter | the caret moves: no list is open | the same |
| in a comment or a string | never | never |

### Not measured

Auto List Members turned off. The list in a module's declarations. `Implements`, and the names VB6 offers in the Object and Procedure boxes. The items' names weren't read from the list, only seen when taken.
