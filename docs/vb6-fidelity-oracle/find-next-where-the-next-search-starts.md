## Find Next: where the next search starts (2026-11-21, #704, design-time, IDE, SP6)

**The question.** After Find selects a match, where does Find Next start looking? HexIDE starts one character past
the caret, and a forward find leaves the caret at the end of the match. So HexIDE never finds a match that starts right
after the one selected: `ab` in `abab` goes back to offset 0 (#704). Does VB6 find that match? And does it find an
overlapping one, `aa` in `aaa` at offset 1?

**The obvious guess was that it starts one character past the start of the match, as some editors do. It starts at
the end of the match.** So it finds a match that starts right after the selected one, but never one that overlaps it.

### The probe

VB6's IDE, SP6 (VB6.EXE 6.00.9782), in the console session of a clone of the oracle guest, driven through the agent
with SendKeys. Each case started a fresh vb6.exe on a Standard EXE project whose only module was this, with `TEXT`
replaced by the case's text:

```vb
Attribute VB_Name = "Module1"
Option Explicit

Sub Main()
    Dim s As String
    s = "TEXT"
End Sub
```

1. The caret started at column 1 of the `Dim` line.
2. Ctrl+F opened Find with its defaults, as a screenshot shows them: Search *Current Module*, Direction *All*, and no
   box ticked.
3. The search text was typed into Find What, and Enter pressed, which is Find Next.
4. Then came either Enter again, with the dialog still open, or Esc and F3.

**How the result was read.** After the keys under test, `Q` was typed. It replaces the selection, so the line shows
where the selection was. Home, Shift+End and Ctrl+C then copied the line.

| Text | Find What | Keys after the first Find Next | The line read back | The second search |
|---|---|---|---|---|
| `aaa` | `aa` | none, the control | `s = "Qa"` | none; the first match is at offset 0 |
| `abab` | `ab` | Enter | `s = "abQ"` | found offset 2 |
| `abab` | `ab` | Esc, F3 | `s = "abQ"` | found offset 2 |
| `aaaa` | `aa` | Esc, F3 | `s = "aaQ"` | found offset 2, not 1 |
| `aaa` | `aa` | Enter | a message box over Find | found nothing |
| `aaa` | `aa` | Esc, F3 | a message box | found nothing |
| `aaa` | `aa` | Esc, F3, OK on the box | `s = "Qa"` | found nothing; the first match stayed selected |
| `aaa` | `aa` | Esc, F3, OK, F3 | `s = "Qa"` | no second box, and the same selection |

The message box is titled "Microsoft Visual Basic" and says "The specified region has been searched."

### Readings

- **Find Next starts at the end of the selection.** A match starting right after it is found (`abab`). One
  overlapping it is not: `aaaa` gives offset 2, not 1, and `aaa` gives no second match.
- **Enter in the open dialog and F3 after closing it agree.**
- **With Direction *All*, the search wraps round the module and stops where it began.** In `aaa` the search began on
  the `Dim` line, above the match. So it wrapped back to there without reaching offset 0 again, and said the region had
  been searched, instead of selecting the same match a second time.

**Not measured:**
- Direction *Down* or *Up*;
- *Use Pattern Matching*, *Find Whole Word Only* and *Match Case*;
- Replace and Replace All.

**In HexIDE.** With a selection, `FindReplaceViewModel.FindNext` starts a Down search at `startOffset + 1`
(`IDE/HexIDE/Forms/ViewModels/FindReplaceViewModel.cs:541`), and `FindNextRegex` does the same (`:615`). That is read
from main `3f3ad5742`, not run. #704 tracks the fix.

### Direction Down, and Use Pattern Matching (2026-11-21, #704, SP6)

Two of the *Not measured* items above, measured the same way on the oracle guest with VB6.EXE 6.00.9782 (SP6). Direction
was set with Alt+D and the key D, and pattern matching with Alt+U, using the access keys "Find and Replace: their access
keys" records. Alt+F then went back to Find What before Enter.

| Text | Find What | Options | Keys after the first Find Next | The line read back | The second search |
|---|---|---|---|---|---|
| `abab` | `ab` | Direction Down | Enter | `s = "abQ"` | found offset 2 |
| `aaaa` | `aa` | Direction Down | Esc, F3 | `s = "aaQ"` | found offset 2, not 1 |
| `aaa` | `aa` | Direction Down | Esc, F3 | a message box, then a second one | found nothing |
| `aaa` | `a` | Use Pattern Matching | Esc, F3 | `s = "aQa"` | found offset 1 |
| `aaaa` | `a?` | Use Pattern Matching | Esc, F3 | `s = "aaQ"` | found offset 2, not 1 |

- **With Direction Down,** F3 past the last match first asks "End of search scope has been reached; do you want to
  continue from the beginning?", with Yes, No and Help, and Yes the default. Enter on Yes then gave "The specified
  region has been searched." A screenshot shows the first box, with the match at offset 0 still selected.
- **The pattern rows started with the caret on the `s =` line.** Two first attempts started on the `Dim` line, as the
  rows above do. With Match Case off, `a` matched the `A` of `As` there, and `a?` matched `As`. So those attempts read
  the wrong match, and they're not counted.

**Readings:** Direction Down agrees with All, and pattern matching agrees with plain text. The next search starts at
the end of the selection: a one-character match finds its neighbour (`aaa`, offset 1), and a two-character match never
overlaps the last (`aaaa`, offset 2).

**Still not measured:** Direction Up, Find Whole Word Only, Match Case, and Replace.

### Direction Up (2026-11-22, #704, SP6)

One more of the items above, measured the same way with VB6.EXE 6.00.9782 (SP6), in a clone of the oracle guest. The
Search scope was the dialog's default, Current Module. Each case started with the caret at the end of the line
`s = "..."`, Ln 5, Col 14 for `aaa`. Direction was set with Alt+D and the key U.

| Text | Find What | Keys after the first Find Next | The line read back | Found |
|---|---|---|---|---|
| `abab` | `ab` | Esc | `s = "abQ"` | offset 2 |
| `abab` | `ab` | Enter, then Esc | `s = "Qab"` | offset 2, then 0 |
| `aaaa` | `aa` | Esc | `s = "aaQ"` | offset 2 |
| `aaaa` | `aa` | Esc, F3 | `s = "Qaa"` | offset 2, then **0, not 1** |
| `aaa` | `aa` | Esc | `s = "aQ"` | offset 1 |
| `aaa` | `aa` | Esc, F3 | a message box | offset 1, then none |

- **With Direction Up, F3 past the first match** asked "Beginning of search scope has been reached; do you want to
  continue from the end?", with Yes, No and Help.
- **Enter on that box** gave "The specified region has been searched.", with OK and Help, as Direction Down does.

**Readings:**
- **Up searches back from the caret,** and the first match is the last one before it.
- **The next Up search starts at the selection's start,** and takes only a match that ends there or before it. So
  matches never overlap, as with Down, where the next search starts at the selection's end.

**Still not measured:** Find Whole Word Only, Match Case, Replace, and the Yes of either prompt when another match lies
before the starting point.

### The wrap prompt's Yes and No (2026-11-22, #5307, SP6)

Measured the same way with VB6.EXE 6.00.9782 (SP6), in a clone of the oracle guest: scope Current Module, Direction
Down, Find What `ab`. The line was `s = "abab"`, and each case started with the caret before the second `ab`, at
string offset 2, by End and three Lefts.

| Keys after the first Find Next | The line read back, or the message | Found |
|---|---|---|
| Esc | `s = "abQ"` | offset 2, the match at the caret |
| Esc, F3 | "End of search scope has been reached; do you want to continue from the beginning?" | |
| Esc, F3, Yes | `s = "Qab"` | **offset 0**, before where the search began |
| Esc, F3, Yes, F3 | "The specified region has been searched." | **not offset 2 again** |
| Esc, F3, No | `s = "abQ"` | the selection unchanged, and no message |

**Readings:**
- **Yes wraps to the scope's start and finds a match before the starting point.**
- **The next F3 stops where the search began,** with "The specified region has been searched.", rather than finding
  the first match again.
- **No leaves the selection as it was.**

The caret's starting point and the first match were both at offset 2, so which of the two the search stops at isn't
told apart.

**Two other scopes,** with Direction Down and a screenshot of the dialog confirming each:
- **Current Procedure,** `aaa` and `aa`, from the line above: F3 past the first match gave the same "End of search
  scope has been reached; do you want to continue from the beginning?"
- **Current Project,** two modules, each with one `"ab"`, starting in Module2's procedure: Find Next found Module2's,
  F3 switched to Module1 and found its one, and the next F3 gave **"The specified region has been searched."**, with no
  prompt before it. So a project search goes on through the other modules without asking, and stops where it began.

**Still not measured:** Selected Text, and a project search that started with matches before the caret. Both were
measured later, in the next section.

### The wrap, continued (2026-11-23 and 2026-11-30, #5307, SP6)

Measured in the IDE as above, in clones of the oracle guest. Rows 1 to 35 are from 2026-11-23, and the lettered
rows from 2026-11-30. Each subsection keeps the "not measured" list it ended with; a later one answers it.

#### What goes on with a search, and what starts a new one (2026-11-23)

These rows settle what the table above left open, except Current Project with Direction Up.

**The probe.**
- **Setup:** VB6.EXE 6.00.9782, in a clone of the oracle guest, driven on its console as above.
- **The text:** the module line was `s = "abab"`, unless a row says otherwise. Find What was `ab`, with the scope Current Module and Direction Down, unless a row says otherwise.
- **How results were read:**
  - typing `Q` over the selection and reading the line back;
  - copying a message box's text;
  - a screenshot, where a row says so.

**"Then" below means: Find Next selected offset 2; Esc; F3 gave the "End of search scope" prompt; Yes selected offset 0.**

| # | Start, and keys | Result |
|---|---|---|
| 1 | Caret **inside the first match**, at string offset 1. Find Next, Esc, F3, Yes | F3 asked at once, and Yes selected **offset 0**: the match the caret was inside |
| 2 | Row 1, then F3 | "The specified region has been searched." |
| 3 | Caret at offset 2, **Direction Up**. Find Next (offset 0, as row 5 reads), Esc, F3, Yes | "Beginning of search scope" prompt, then Yes selected **offset 2** |
| 4 | Row 3, then F3 | "The specified region has been searched." |
| 5 | Row 3's keys, with **No** in place of Yes | no message; offset 0 stayed selected |
| 6 | Caret at 2. Find Next (2), Esc, **Home** (the caret to the line's start), F3 | offset 0 |
| 7 | Row 6, then F3 | offset 2, with no message |
| 8 | Row 7, then F3, Yes | the "End of search scope" prompt, then **offset 0** |
| 9 | Find Next (2), **the dialog's Find Next** again, Yes, the dialog's Find Next again | the prompt; offset 0; then "searched". The dialog's own button acts as F3 does |
| 10 | Then **Ctrl+F**, Find Next, with Find What unchanged | offset 2, with no message |
| 11 | Then F3 ("searched"), OK, F3 | offset 2, with no message |
| 12 | Then Ctrl+F, Find What **`b`**, Find Next | offset 3, with no message |
| 13 | As row 9 up to Yes, then, with Find still open, Find What **`b`** and Find Next | offset 3, with no message |
| 14 | **Use Pattern Matching** ticked: Find Next (2), Esc, F3 | the same "End of search scope" prompt |
| 15 | **The Replace dialog** (Ctrl+H): Find Next (2), Find Next | the same prompt |
| 16 | **Current Procedure**, in a module with `Sub Main` holding `s = "abab"` and `Sub Other` holding `t = "ab"`: Find Next (2), Esc, F3, Yes, F3 | the prompt; Yes selected offset 0 in `Main` (screenshot); then "searched". `Other`'s match was never selected |
| 17 | **Selected Text:** two lines, `s = "abab"` and `s = "ab"`, selected top to bottom, so the caret was at the selection's end. Ctrl+F chose Selected Text itself (screenshot). Find Next, then F3 three times | no message for Find Next or the first two F3s, the second of which selected the second line's `ab` (screenshot). The third F3 gave "searched", **with no prompt** |

**Icons, from screenshots:**
- **Both prompts** show the question icon, with Yes the default.
- **"The specified region has been searched."** shows the exclamation icon.

**Readings:**
- **After Yes:**
  - **Down** goes on from the scope's start, and takes each match that **starts before** where the search began (rows 1, 16, and the table above).
  - **Up** goes on from the scope's end, and takes each match that **ends after** it (row 3).
  - The press after the last of those gives "searched" (rows 2, 4).
- **Where the search began is the caret at the search's first Find Next.** No row tells that apart from "the first match found". They can't differ: with Down, the first match is the first starting at or after the caret, so no match starts between the two. Up is the mirror case.
  - Moving the caret doesn't change it (row 8).
  - Before Yes, a press passes it without stopping (row 7).
- **What goes on with a search:** F3, and the dialog's Find Next pressed again (rows 7, 9).
- **What starts a new search:**
  - opening Find again (rows 10, 12);
  - the "searched" message (row 11);
  - changing Find What (row 13).
- **Selected Text doesn't ask.** It searched from the selection's start, with the caret at its end, and stopped with "searched" (row 17, Down).
- **Current Procedure** keeps to its procedure through the wrap (row 16).
- **Pattern matching and the Replace dialog** ask as plain Find does (rows 14, 15).

**Still not measured:**
- Selected Text with Up;
- Current Project with Up;
- a change to the scope, the direction or an option while Find is open;
- what the Replace button and Replace All do at the scope's end.

The case files and screenshots are kept outside the repository.

#### The edges a build has to decide (2026-11-23)

The setup is the same as rows 1 to 17. Each result was read by typing `Q` over the selection, by copying a message box's text, or from a screenshot.

**"Then" means:** Find Next selected offset 2, Find Next again gave the "End of search scope" prompt, and Yes selected offset 0. The Find dialog stayed open throughout.

| # | Start, and keys | Result |
|---|---|---|
| 18 | Caret **after the last match**, at the end of the `s = "abab"` line. The first Find Next | the "End of search scope" prompt at once (screenshot) |
| 19 | Row 18, then Yes | offset 0 |
| 20 | Row 19, then F3 | offset 2 |
| 21 | Row 20, then F3 | "The specified region has been searched." |
| 22 | Find What `zz`, **in the module nowhere**. The first Find Next | the "End of search scope" prompt |
| 23 | Row 22, then Yes | **"Search text is not found"**, with OK and Help and the exclamation icon (screenshot) |
| 24 | Row 22, then No | no message |
| 25 | Then, with Find open, **Direction changed to Up**, then Find Next | "Beginning of search scope has been reached; do you want to continue from the end?" |
| 26 | Then, with Find open, **the scope changed to Current Procedure**, then Find Next | offset 2, with no message (screenshot) |
| 27 | Then, with Find open, **Match Case ticked**, then Find Next | offset 2, with no message (screenshot) |
| 28 | Find Next (2), Esc, F3, Yes (0); then **Ctrl+H**, then Find Next | offset 2, with no message (screenshot) |
| 29 | The Replace dialog, Replace With `X`: Find Next (2), then **the Replace button** | the "End of search scope" prompt |
| 30 | Two modules, each holding `s = "abab"`, starting in Module2. Find Next (2), Esc, F3, Yes (0). Then **Module1's code window** opened through the Project Explorer, its caret on line 1, and F3 three times | offset 0, offset 2 (screenshots), then the "End of search scope" prompt |

**Readings:**
- **The prompt comes whenever nothing lies between where a press resumes and the scope's end,** the first Find Next included (rows 18, 22, 29).
- **After Yes with nothing to take, the message is "Search text is not found"** when nothing matches anywhere (row 23), and "The specified region has been searched." otherwise (the table above).
- **A new search also begins** when:
  - the direction changes (row 25);
  - the scope changes (row 26);
  - an option changes (row 27);
  - Replace is opened (row 28);
  - F3 is pressed in another code window (row 30). That search starts at that window's caret.
- **The Replace button** finds its next match as Find Next does, and asks at the scope's end (row 29).

**Not measured:** what Replace All does at the scope's end, and Current Project or Selected Text with Up.

A note on reading these runs: the driver's `tops` step lists the windows open after its wait. It sometimes runs before a message box has been drawn. So every result here comes from the line read back, a box's copied text, or a screenshot, not from `tops` alone.

#### Three more (2026-11-23)

The setup and "Then" are as in rows 18 to 30: Find Next (2), Find Next again (the prompt), and Yes (0), with Find open.

| # | Start, and keys | Result |
|---|---|---|
| 31 | Then **Find Whole Word Only** ticked, and Find Next | the "End of search scope" prompt. `ab` is no whole word in `abab`, so a new search found nothing. A search going on would have said "searched" |
| 32 | Then **Use Pattern Matching** ticked, and Find Next | offset 2, with no message (screenshot) |
| 33 | Caret inside the first match, at offset 1. Find Next, Esc, F3 (the prompt), **No**, F3 (the prompt again), Yes, F3 | Yes selected offset 0 (screenshot), and the last F3 gave "The specified region has been searched." |

**Readings:**
- **Changing any of the three check boxes starts a new search** (rows 27, 31, 32).
- **No keeps the search's start point.** Had No started a new search at the caret, which was then at offset 4, the last F3 would have selected offset 2.

#### Current Procedure with Direction Up (2026-11-23)

The module is row 16's: `Sub Main` holds `s = "abab"`, and `Sub Other` holds `t = "ab"`. The caret was at offset 2 in `Main`'s string, and Direction Up.

| # | Keys | Result |
|---|---|---|
| 34 | Find Next (offset 0), Esc, F3, Yes | the "Beginning of search scope" prompt (screenshot), then Yes selected **offset 2 in `Main`**: `s = "abQ"`. `Other`'s match wasn't selected |
| 35 | Row 34, then F3 | "The specified region has been searched." |

**Reading:** Up keeps to the procedure through the wrap, as Down does (row 16).

#### Replace All at the scope's end, Selected Text with Up, and Current Project in both directions (2026-11-30)

**The probe.**
- **Setup:** VB6.EXE 6.00.9782, in a clone of the oracle guest (Win10-B), driven on its console as before, with a fresh vb6.exe for each case.
- **Confirmed by screenshot:** the dialog's scope and direction in each case.
- **Read back:** each message box's text was copied from the box. The code line was read after every box and the dialog had closed, because **the code window doesn't repaint while a message box is up**: the screenshots taken under a box still show `"abab"`.

##### Replace

The Replace dialog: Find What `ab`, Replace With `X`, scope Current Module (its default), and the line `s = "abab"`. "At 2" means the caret before the second `ab`, at string offset 2.

| # | Start, and keys | The prompt | Then | The line after |
|---|---|---|---|---|
| R1 | At 2, Down, **Replace All** | "End of search scope has been reached; do you want to continue from the beginning?" | Yes: "The specified region has been searched. 2 replacements were made." | `s = "XX"` |
| R2 | R1, with **No** | the same | "The specified region has been searched. **1 replacement was made.**" | `s = "abX"` |
| R3 | The caret at the line's start, Down, Replace All | the same | Yes: "… 2 replacements were made." | not read |
| R4 | The caret at the **module's start** (Ctrl+Home), Down, Replace All | the same | Yes: "… 2 replacements were made." | `s = "XX"` |
| R5 | R4, with **No** | the same | "… **2** replacements were made." | `s = "XX"` |
| R6 | At 2, **Up**, Replace All | "Beginning of search scope has been reached; do you want to continue from the end?" | Yes: "… 2 replacements were made." | not read |
| R7 | At 2, Down, Find Next (offset 2), the **Replace** button | the "End of search scope" prompt, as on 11-23 | Yes: no message, and offset 0 selected | `s = "abX"` |
| R8 | R7, with **No** | the same | no message | `s = "abX"` |

**Readings:**
- **Replace All works from the caret to the scope's end, then asks.** In R2, No left the match before the caret unreplaced, and the count says 1. Yes goes on from the scope's start and replaces what lies before the caret (R1).
  - With Up it works towards the start, and asks to continue from the end (R6).
  - **It always ends with "The specified region has been searched. N replacements were made."**, singular for one ("1 replacement was made.").
- **It asks even when it began at the module's start** (R4, R5), where nothing lies before the caret. By then both were replaced, so No made no difference.
- **The Replace button replaces the selected match before it searches on,** so the prompt comes after the replacement, and No keeps it (R8).
  - After Yes, the button has selected the match before the start, and hasn't replaced it yet (R7).
  - Neither answer gives a message.

##### Selected Text with Up

The lines `s = "abab"` and `s = "ab"`, both selected. Ctrl+F chose Selected Text itself, as in row 17. Direction Up.

| # | The selection | Find Next | F3 | F3 | F3 |
|---|---|---|---|---|---|
| U1 | Made top to bottom: the caret at its **end** (Ln 6, Col 13) | line 6's `ab` | line 5, offset 2 | line 5, offset 0 | "The specified region has been searched." |
| U2 | Made bottom to top: the caret at its **start** (Ln 5, Col 5) | line 6's `ab` | line 5, offset 2 | line 5, offset 0 | the same |

**Reading:** Selected Text with Up searches from the **selection's end**, wherever the caret is, and doesn't ask. It's the mirror of row 17, where Down searched from the selection's start. (discriminating: U2; rules out "Up searches from the caret", which would have found nothing above Ln 5, Col 5 inside the selection.)

##### Current Project

Three modules, listed in the `.vbp` as Module1, Module2, Module3, and in that order in Project Explorer. The search starts in Module3, which holds `s = "abab"`, at 2. Module1 holds `t = "ab"` and Module2 holds `u = "ab"`.

| # | Direction | Find Next | F3 | F3 | F3 | F3 |
|---|---|---|---|---|---|---|
| P1 | Down | Module3, offset 2 | **Module1** | Module2 | Module3, offset 0 | "The specified region has been searched." |
| P2 | Up | Module3, offset 0 | **Module2** | Module1 | Module3, offset 2 | the same |

Two-module runs agreed, in both directions: Module2's first match in that direction, then Module1's, then Module2's other match, then "searched".

**Readings:**
- **Current Project never asks,** in either direction.
- **Down goes on to the next module, wrapping from the last to the first. Up goes to the previous one.** (discriminating: P1 and P2's first F3; rules out a fixed module order for both directions, which the two-module runs couldn't tell apart.)
- **After the other modules,** it takes the start module's matches on the far side of where the search began, then "searched".

**Not told apart:** whether "next" follows the `.vbp`'s order or Project Explorer's, since they were the same here.

**Still not measured** on 11-30, and all three measured on 2026-12-02 in the next section:
- Replace All with Up and No;
- Replace All under Selected Text or Current Project;
- the "0 replacements" wording.

The case files and screenshots are kept outside the repository.

#### Replace All in the other scopes, and its edges (2026-12-02, #6167, SP6)

**The probe.**
- **Setup:** VB6.EXE 6.00.9782, in a clone of the oracle guest (Win10-C), with a fresh vb6.exe for each case. The Replace dialog had Find What `ab` and Replace With `X` unless a row says otherwise.
- **Read back as text:**
  - the scope, from the dialog's checked option button (`BM_GETCHECK`);
  - each message box's title, text and buttons, copied from the box;
  - the code, copied after the dialog had closed.
- **Replace All was pressed** with a posted `BM_CLICK`.
- **One screenshot,** cropped to the box, gave the final message's icon (B1).

##### Selected Text and Current Project

Selected Text used U1's two lines, `s = "abab"` and `s = "ab"`, both selected. Current Project used P1's three modules: Module3 holds `s = "abab"`, with the caret at 2, Module1 holds `t = "ab"`, and Module2 holds `u = "ab"`.

| # | Scope, start and direction | Message boxes | The code after |
|---|---|---|---|
| A1 | Selected Text, made top to bottom (the caret at its end), Down | only "The specified region has been searched. 3 replacements were made." | `s = "XX"` and `s = "X"` |
| A2 | Selected Text, made bottom to top (the caret at its start), **Up** | the same | the same |
| A3 | Current Project, Module3 at 2, Down | only "… 4 replacements were made." | Module3: `s = "XX"` |
| A4 | Current Project, Module3 at 2, **Up** | only "… **3** replacements were made." | Module3: `s = "Xab"` |
| A5 | A4, with Replace With **`cd`**, as long as `ab` | only "… 4 replacements were made." | Module3: `s = "cdcd"` |

Module1 and Module2 weren't read back. That each lost its match is reasoned from the counts.

**Readings:**
- **Neither scope asks, in either direction.** Current Project doesn't confirm before changing several modules either. Both end with Current Module's message (R1).
- **Selected Text replaces every match in the selection,** wherever the caret is (A1, A2).
- **Current Project with Up left Module3's second `ab` when the replacement was shorter (A4), and replaced it when the replacement was as long (A5).** (discriminating: A5; rules out "Up never returns to the start module's far side".)
  - **A candidate, not proven:** VB6 keeps where the search began as a fixed offset.
    - `X` replacing the first `ab` moved the second from offset 2 to 1, before that point.
    - The last leg, Up, then took only matches at or after it.
    - Find Next's P2 took the same `ab` at offset 2, with nothing replaced before it.
  - **It reads as a defect:** a Replace All that leaves a match in its scope.

##### Current Module and Current Procedure: the edges

Current Module and the line `s = "abab"`, with "at 2" as in R1.

| # | Start, and keys | The prompt, then the answer | The line after |
|---|---|---|---|
| B1 | At 2, **Up**, Replace All, **No** | "Beginning of search scope…", No: "The specified region has been searched. 1 replacement was made." | `s = "Xab"` |
| B2 | The caret after the last match, at the line's end. Down, Replace All, No | "End of search scope…", No: **no message** | `s = "abab"` |
| B3 | Find What `zz`, **nowhere in the module**. At 2, Down, Replace All, Yes | "End of search scope…", Yes: "Search text is not found" | `s = "abab"` |
| B4 | B3, with **No** | the same prompt, No: no message | `s = "abab"` |
| B5 | At 2, Down: **Find Next**, which selects offset 2 (`:226`) and gave no box here. Then Replace All, No | "End of search scope…" at once, No: no message | `s = "abab"` |
| B6 | The `ab` at 2 selected from its end to its start, the **caret at 2**. Down, Replace All, No | the same | `s = "abab"` |
| B7 | **Current Procedure**, row 16's module: `Sub Main` holds `s = "abab"` and `Sub Other` holds `t = "ab"`. At 2 in `Main`, Down, Replace All, Yes | "End of search scope…", Yes: "… 2 replacements were made." | `Main`: `s = "XX"`. `Other`: `t = "ab"` |

**The final box** is titled "Microsoft Visual Basic", with OK and Help and the **information icon** (the crop of B1). Find Next's "The specified region has been searched." shows the exclamation icon (`:195`), and so does row 23's "Search text is not found".

**Readings:**
- **With nothing replaced, No gives no message** (B2, B4, B5, B6). There is no "0 replacements" wording: the count appears only when something was replaced (R2, R5, B1).
- **With nothing in the scope matching,** Replace All still asks first, as Find Next does (row 22). Yes then gives "Search text is not found" (B3), as row 23 did.
- **A selected match isn't replaced before the prompt.** Replace All with Down starts past the selection, whichever end holds the caret (B5, B6). (discriminating: B6; rules out "from the caret", which would have replaced the `ab` at 2 and reported 1.)
- **Current Procedure follows R1 inside the procedure,** through the wrap (B7), as Find Next does (row 16).

**In HexIDE,** read on `ecd222a16` and not run:
- **`ExecuteReplaceAllAsync`** (`IDE/HexIDE/Forms/ViewModels/FindReplaceViewModel.cs:548`) replaces every match in any scope without asking.
- **Before changing more than one document,** it asks "Replace all matches across multiple files?" (`IDE/HexIDE/Localization/Packs/en.json:1124`). VB6 doesn't ask (A3).
- **Its count message** is "{0} replacement(s) made." (`:1133`), in a box titled "Replace".

#6167 gave the other scopes VB6's count message, in a box titled with the IDE's name. It kept the confirmation across files and replacing every match (A4) as chosen divergences.

**Still not measured** on 12-02 (#6190), and all three measured on 2026-12-03 in the next section:
- Up with a selected match;
- Yes after B5 or B6;
- Selected Text or Current Project with nothing matching.

The case files are kept outside the repository.

#### Replace All's last edges, and a new selection under Selected Text (2026-12-03, #6190 and #6199, SP6)

**The probe.**
- **Setup:** VB6.EXE 6.00.9782, in another clone of the oracle guest (Win10-D), with a fresh vb6.exe for each case.
- **Read back as text,** as in the 12-02 section: the scope, each message box's title, text and buttons, and the code.
- **One screenshot,** cropped to the box, gave N1's icon.

##### Replace All: Up with a selected match, and Yes after B5 and B6

Current Module and the line `s = "abab"`, with Find What `ab` and Replace With `X`, as in B1 to B6.

| # | Start, and keys | The prompt, then the answer | The line after |
|---|---|---|---|
| C1 | The caret at 4, after the line's last match. **Up**: Find Next, then Replace All, No | "Beginning of search scope has been reached; do you want to continue from the end?", No: "The specified region has been searched. 1 replacement was made." | `s = "Xab"` |
| C2 | C1, with **Yes** | the same prompt, Yes: "… 2 replacements were made." | `s = "XX"` |
| C3 | The `ab` at 2 selected from its start to its end, so the **caret at 4**. Up, Replace All, No | as C1 | `s = "Xab"` |
| C4 | B5, with **Yes** | "End of search scope…", Yes: "… 2 replacements were made." | `s = "XX"` |
| C5 | B6, with **Yes** | the same | `s = "XX"` |

C1's Find Next wasn't read back. That it selected the `ab` at 2 is reasoned: Up from 4 meets that match first.

**Readings:**
- **Up mirrors Down. A selected match isn't replaced before the prompt:** Up starts before the selection, whichever end holds the caret (C1, C3). (discriminating: C3; rules out "from the caret", which would have taken the `ab` ending at the caret, as B1 shows, and replaced both before the prompt.)
- **Yes takes the selected match on the wrap,** in either direction (C2, C4, C5).

##### Nothing matching, in Selected Text and Current Project

Find What `zz`, Direction Down. Selected Text used A1's two lines, made top to bottom. Current Project used A3's three modules, starting in Module3 at 2.

Each of N1 and N2 was run twice, once sending Y and once sending N to the first box. Both runs gave the same.

| # | Scope, and keys | Message boxes | The code after |
|---|---|---|---|
| N1 | Selected Text, Replace All | only "Search text is not found", titled "Microsoft Visual Basic", with OK and Help and the **exclamation icon** (the crop) | unchanged |
| N2 | Current Project, Replace All | only "Search text is not found", titled "Microsoft Visual Basic", with OK and Help | Module3 unchanged |
| F1 | Current Module, at 2. **Find**, Direction **All** (the dialog's default), Find Next | only "Search text is not found", titled "Microsoft Visual Basic", with OK and Help | unchanged |

**Readings:**
- **Neither Selected Text nor Current Project asks when nothing matches.** Each goes straight to "Search text is not found" (N1, N2), the message Current Module gives after Yes (B3). Neither asks when something matches either (A1 to A5).
- **The box is the one Find Next gives,** with the same icon (row 23) and the IDE's name for a title (F1).
- **Direction All doesn't ask** (F1), where Down asked first (row 22).

##### A new selection under Selected Text (#6199)

Module1's `Sub Main` held four lines: `s = "ab"`, `s = "Ab"`, `s = "aB"` and `s = "AB"`. Find What was `ab`, with Match Case off and Direction All.
- **The first selection** ran from the `s` that starts the `"ab"` line to the `s` that starts the `"aB"` line.
- **The second** ran from that `s` to just before `Sub` in `End Sub`. It was made by keys in the code window, and the dialog was then brought back to the front.
- **Opening Find or Replace over either selection chose Selected Text itself,** read from the option buttons each time.
- **Each match was read back** by copying the code window's selection, so its case says which line it was on.

| # | Steps | VB6 |
|---|---|---|
| S1 | Find over the first selection, Find Next. **With Find still open,** make the second selection, then press the dialog's Find Next twice | `ab`, then **`aB`**, then `AB`, with no message |
| S2 | As S1, but **Cancel** after the first Find Next, make the second selection, and open Find again | `ab`, then **`aB`**, then `AB`, with no message |
| S3 | Replace over the first selection, Replace With `cd`, Replace All. **With Replace still open,** make the second selection, then Replace All again | "The specified region has been searched. 2 replacements were made." **both times**. All four lines read `s = "cd"` |

**Readings:**
- **A selection made in the code window becomes the region,** with the dialog left open (S1, S3) or opened again (S2). (discriminating: S1's second find; rules out "the first selection stays the region until the scope changes", which finds `Ab` there.)
- **After Replace All, the region stayed selected:** both `s = "cd"` lines, read before the second selection was made (S3).

**In HexIDE,** read on `5b908e763` and not run:
- **C1 to C5:** Replace All with Up starts before a selection (`IDE/HexIDE/Forms/ViewModels/FindReplaceViewModel.cs:620-623`), and the wrap takes the matches on the near side of where the search began (`:467-468`). Both follow these rows.
- **N1, N2 and F1:** the not-found box reads "The search text '{0}' was not found." (`IDE/HexIDE/Localization/Packs/en.json:1133`), with the information icon. It comes from Replace All (`:655`) and from Find Next (`:509-519`), whose box is titled "Find". HexIDE's Find has no Direction All (`:50-54`).
- **S1 to S3:** the first selection stays the region until the scope changes (#6199).

**Still not measured:**
- a caret moved with nothing selected while the dialog is open;
- opening the dialog again with the search's last match still selected.

The case files and the crop are kept outside the repository.

### Use Pattern Matching: the syntax, and what a match covers (2026-11-23, #5312, SP6)

**The question.** The rows above showed `a?` matching two characters, so the pattern isn't a regular expression. #5312
asks what the syntax is, so that HexIDE can translate it: `?`, `*` and `#`, the bracket forms, whether a match can
cross a line, and what an unclosed `[` does.

**The probe.**
- **Setup:** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle guest, driven on its console, with a fresh vb6.exe per run.
- **The module** held one line per test, each a string literal with a distinct token, such as `s = "zqxzq1"`, plus a
  comment line `' zkxzk1` and a declaration `Dim zmxzm1 As Long`.
- **Each search** began with Ctrl+Home, Ctrl+F, the pattern typed into Find What, and Enter.
- **The read-back:** Esc closed the dialog with the match still selected. `Q` was typed over the match, the line was
  read back, and Ctrl+Z undid the `Q`.
- **The options:** the first search's dialog set Use Pattern Matching (Alt+U), then went back to Find What (Alt+F) for
  the search. Screenshots of later dialogs show it still ticked, with Match Case greyed and the scope Current Module.
- **One run used Direction Down, and one Direction All,** where a search that finds nothing gives an OK box rather
  than Down's wrap prompt.

**Find, with Use Pattern Matching ticked:**

| Find What | The line | Matched (`Q` typed over it) |
|---|---|---|
| `zq?` | `s = "zqxzq1"` | `zqx`: `s = "Qzq1"` |
| `zt#` | `s = "ztxzt5"` | `zt5` |
| `zu[abc]` | `s = "zudzub"` | `zub` |
| `zu[B]` | `s = "zudzub"` | `zub` |
| `zv[a-c]` | `s = "zvdzvb"` | `zvb` |
| `zw[!a]` | `s = "zwazwb"` | `zwb` |
| `zf[0-9]` | `s = "zfzzf9"` | `zf9` |
| `za[?]` | `s = "za1za?"` | `za?` |
| `zj[[]` | `s = "zj[1"` | `zj[` |
| `zx.y` | `s = "zxqyzx.y"` | `zx.y`, not `zxqy` |
| `zy(1)` | `s = "zy1zy(1)"` | `zy(1)`, not `zy1` |
| `zd+e` | `s = "zdezddezd+e"` | `zd+e` |
| `ZZCASE` | `s = "zzcase"` | `zzcase` |
| `zh*1` | `s = "zh1zh21"` | `zh1`: `s = "Qzh21"` |
| `zr*s` | `s = "zr1s22s"` | `zr1s`: `s = "Q22s"` |
| `zq*x` | `s = "zqxzq1"` | `zqx` |
| `zg*` | `s = "zgab"` | `zgab"`, to the end of the line: `s = "Q` |
| `zc*` | `s = "zcab": s = "x"` | `zcab": s = "x"`, to the end of the line: `s = "Q` |
| `zn?*` | `s = "zn1zn2zn3"` | to the end of the line |
| `*zqx` | `    s = "zqxzq1"` | from the line's first column, indent included, to `zqx`: `Qzq1"` |
| `?zqx` | `s = "zqxzq1"` | `"zqx`: `s = Qzq1"` |
| `*`, from Ctrl+Home | `Option Explicit` | the whole first line |
| `zk?` | the comment `' zkxzk1` | `zkx` |
| `zk*` | the comment `' zkxzk1` | to the end of the line: `' Q` |
| `zm?` | `Dim zmxzm1 As Long` | `zmx` |
| `zbend*zbstart` | `s = "zbend"`, with `s = "zbstart"` on the next line | not found. Down's wrap prompt, then "Search text is not found" |
| `zbend"?` | `s = "zbend"` | not found: "Search text is not found" |
| `zv[c-a]` | — | a box, with OK and Help: **"Invalid pattern string"** |
| `zq[` | — | a box, with OK and Help: **"Unmatched brackets in search string"** |

**Replace All, with Use Pattern Matching ticked,** Ctrl+H on a fresh module, each row in turn in the same dialog:

| Find What | Replace With | The line before | After | VB6's message |
|---|---|---|---|---|
| `zq?` | `R` | `s = "zqxzq1"` | `s = "RR"` | "The specified region has been searched. 2 replacements were made." |
| `zh*1` | `R` | `s = "zh1zh21"` | `s = "RR"` | the same, 2 |
| `zc*` | `R` | `s = "zcab": s = "x"` | `s = "R` | "... 1 replacement was made." |
| `zr[0-9]` | `$0` | `s = "zr1zr2"` | `s = "$0$0"` | 2 |
| `zs?` | `a?b` | `s = "zsx"` | `s = "a?b"` | 1 |
| `ZT?` | `r` | `s = "ztx"` | `s = "r"` | 1 |

**Readings:**
- **The syntax is `Like`'s:** `?` is any one character, `*` any run, and `#` a digit. `[list]`, `[a-c]` and `[!list]`
  match one character, and `[?]` and `[[]` match the character inside. Every other character stands for itself,
  `.`, `(`, `)`, `+` and `"` included.
- **Case is ignored,** in brackets too, and Match Case is greyed while the box is ticked.
- **A match stays on one line.** `*` doesn't run past the line's end, and `?` doesn't match the line break.
- **The earliest start wins:** the first position from the caret where the pattern can match. So a leading `*` starts
  at the line's first column.
- **From that start, `*` takes the shortest run that lets the rest of the pattern match.** A `*` at the end of the
  pattern takes the rest of the line. The two together are measured, and no single rule I'd defend covers both.
- **Comments, string literals and code** are all searched.
- **Replace With is literal.** `$0` and `?` were written as typed. Replace All finds each match as Find does, and
  carries on after it.
- **A malformed pattern** is refused in a box before anything is searched: "Invalid pattern string" for a backwards
  range, and "Unmatched brackets in search string" for an unclosed `[`.

**Overturned, ours:** three earlier runs set the box and then pressed Esc to close the dialog before searching.
- **What they showed:** every wildcard pattern came back "Search text is not found", and every literal one was found.
  That reads like "pattern matching skips comments".
- **The cause:** Esc is the dialog's Cancel. One of those runs searched the same module as the run in the table, with
  the same keys, except that it ticked the box and pressed Esc before its first search. Every wildcard came back not
  found there, and matched here.
- **So a tick doesn't survive Cancel.** It held for the rest of the session once a search had run from the dialog that
  set it. That's measured only this far.

**Not measured:** Direction Up with a pattern; Find Whole Word Only with a pattern; a pattern under Selected Text; the
single Replace button.

### Find Whole Word Only (2026-12-24, SP6)

One of the items still open above. VB6.EXE 6.00.9782 (SP6), in the console session of a clone of the oracle guest, at code page 1252.

**The question.** With Find Whole Word Only ticked, which characters beside a match make it part of a longer word?

**The probe.** One module held the word `cat` beside a different neighbour on each of 54 comment lines, and in four lines of code:

```vb
Public my_cat As Long, cat As Long, cat9 As Long, cat_my As Long
Public Sub cat_Click()
    cat = my_cat + cat9 + cat_my
End Sub
' n00 cat e
' n01 my_cat e
```

Ctrl+Home, then Ctrl+H, Find What, Replace With `dog`, Current Module, and Replace All. Match Case was off. The whole module was then
copied back, so each line shows whether its match counted. The same was run with the box not ticked, as a control: every `cat` was
replaced, on every line.

**The obvious guess was that an underscore is part of a word, as it is part of a VB6 name. It isn't:** Replace All made `my_cat` into
`my_dog`, and `cat_Click` into `dog_Click`.

| Beside `cat` | Written in the module | Replaced? |
|---|---|---|
| an underscore, on either side | `my_cat`, `cat_my`, `_cat`, `cat_` | yes |
| a digit, on either side | `cat9`, `9cat` | no |
| a letter, on either side | `catx`, `xcat` | no |
| a type character after it | `cat$`, `cat%`, `cat&`, `cat!`, `cat#`, `cat@` | yes |
| one of these before it | `$cat`, `%cat`, `&cat`, `#cat` | yes |
| an accented letter, on either side | `caté`, `écat` | no |
| other letters after it | `catß`, `catþ`, `catÿ`, `catª`, `catº`, `catµ`, `catŠ`, `catŸ`, `catƒ` | no |
| a raised digit or a fraction | `cat²`, `cat¹`, `cat½` | no |
| **a sign that is no letter** | `cat×`, `cat÷`, `cat£`, `cat€` | **no** |
| **a tilde or a bar** | `cat~x`, `cat\|x` | **no** |
| a no-break space | `cat`, then byte A0, then `x` | yes |
| other punctuation | `cat.x`, `x.cat`, `cat(1)`, `"cat"`, `cat-x`, `cat'x`, `[cat]`, `cat,cat`, `cat?`, `cat^2`, `cat\x`, `cat{x}` | yes |
| a tab, where the copy had spaces in every run | `cat`, a tab, `x` | yes |
| nothing, in capitals | `CAT` | yes |

Two more runs had the box ticked and other text in Find What:

| Find What | What was replaced |
|---|---|
| `cat$` | `cat$`, and nothing else |
| `my_cat` | `my_cat` in the code and in its comment line, and nothing else |

**Readings:**
- **ASCII letters and digits make a longer word, and so do `~` and `|`.** The other ASCII characters tried end one, the underscore and
  `{` among them.
- **Every character tried from 80 to FF makes a longer word, but for A0,** the no-break space. 18 of the 128 were tried, so
  the rest of the range isn't known.
- **The text searched for can hold characters that end a word.** Only what stands on each side of the match counts.

**No rule I'd defend covers `~` and `|`.** `{` stands before `|` in the character set, and it ends a word.

**Not measured:** Find Next with the box ticked; most of these characters before the match, as only the underscore, `9`, `x`, `$`, `%`, `&`,
`#`, `é`, `.`, `"`, `[` and `,` were tried there; the box together with a pattern; and any other code page.
