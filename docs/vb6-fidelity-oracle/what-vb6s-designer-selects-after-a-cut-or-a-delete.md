## What VB6's designer selects after a cut or a Delete (2026-12-01, #6059, design-time, IDE, SP6)

**The question.** After a cut or a Delete, VB6's designer selects another control, not the form. Oracle PR #6058 saw this
in two cuts, on a form where several rules gave the same answer. Which control does it pick?

**The probe.** VB6.EXE 6.00.9782 (SP6) in a clone of the oracle VM at 96 dpi, with Align Controls to Grid off. The driver
read `AlignToGrid` as 0 from the registry in every case. Each case opened a hand-written form in a fresh vb6.exe,
clicked a control, and cut it with Ctrl+X or deleted it with Delete. Then it pressed Ctrl+Right and saved with Ctrl+S.

- **How the selection was read:** with the grid off, Ctrl+Right moves whatever is selected 15 twips to the right, and
  moves nothing when the form is selected. So the saved `.frm` names the selected control: it's the one whose `Left`,
  or a Line's `X1` and `X2`, went up by 15.
- **A screenshot after each cut** showed the same control named in the Properties window's title, in every case.
- **The control case:** C3 below clicked, with nothing cut, then Ctrl+Right moved C3 from `Left` 2520 to 2535.

**The eight-button form.** C1 to C8 are CommandButtons with TabIndex 0 to 7, on a 4 × 2 grid: C1 to C4 along the top,
C5 to C8 under them. The file lists them C5, C6, C3, C7, C1, C2, C4, C8. That's also their z-order, top first: the
designer's child windows enumerate in that order. So when C3 goes, each rule one might guess picks a different button:

| Rule | Picks |
|---|---|
| the lowest TabIndex | C1 |
| the next TabIndex, or the one before | C4, or C2 |
| the top of the z-order, or the bottom | C5, or C8 |
| the next in the z-order below C3, or above it | C7, or C6 |
| the nearest, centre to centre | C7, 720 twips below |

| Action | Selected afterwards |
|---|---|
| C3 cut | C1 |
| C3 deleted | C1 |
| C3, then C6 by Ctrl+click, cut together | C1 |

**Other forms:**

| Form | Cut | Selected afterwards |
|---|---|---|
| Command1 (TabIndex 0) and Command2 (5) on the form, and Frame1 (1) holding Check1, Check2 and Check3 (2 to 4) | Check2, from inside the Frame | Command1, on the form |
| Frame1 (1) holding Check1 (0), and Command1 (2) and Command2 (3) on the form | Command2 | Check1, inside the Frame |
| Command1 alone | Command1 | the form |
| Command1 (0), Label1 (1) and Line1 | Command1 | Label1 |
| Command1 (0) and Line1 | Command1 | Line1 |
| Command1 (0), with Line1, Shape1 and Image1 written in that order | Command1 | Image1 |
| Command1 (0), with Image1, Shape1 and Line1 written in that order | Command1 | Line1 |

- **VB6 selects the control with the lowest TabIndex left on the form,** wherever it is: on the form or inside a Frame,
  whatever its place in the z-order. Cut and Delete agree, and so does a cut of two controls.
  - The saved TabIndexes close the gap: after C3 went, C4 to C8 each read one less. So the control selected has
    TabIndex 0 once the cut is done.
  - A Label has a TabIndex, so it's chosen over a Line.
- **With no control left that has a TabIndex,** VB6 selects the one written last in the file: Image1 in one order and
  Line1 in the other.
- **With no control left at all,** the form is selected.

**What this explains.** Oracle PR #6058's two cuts selected Command1, after Check1 went from inside Frame1, and
Command2, after Command1 went. Each was the control with the lowest TabIndex left.

### Not measured

- a control inside an SSTab, on a page that isn't showing;
- a control array element;
- what Undo of the cut selects.
