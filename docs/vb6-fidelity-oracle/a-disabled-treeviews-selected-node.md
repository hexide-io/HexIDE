## A disabled TreeView's selected node (2026-12-26, `/make`, native and p-code, SP6)

**The question.** What does the selected node look like in a TreeView that's disabled: grey behind the text, grey text, or neither? And with `HideSelection` True and False?

**The probe.** Two TreeViews of three nodes, the second one selected, `HideSelection` True and False. The colours in each node's row were read from the screen. VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run on the Win10 guest's console, unelevated, 96 dpi, on 2026-12-26 (hexide-vb6). The two builds gave the same. Windows' own colours: `F0F0F0` is the button face, `6D6D6D` grey text, `0078D7` the highlight.

| The selected node | `HideSelection = True` | `HideSelection = False` |
|---|---|---|
| enabled, with the focus | white on `0078D7` | the same |
| enabled, the focus elsewhere | black, nothing behind it | black on `F0F0F0` |
| **disabled,** before or while it had the focus | **black, nothing behind it** | **`6D6D6D` on `F0F0F0`** |
| its form disabled instead | black, nothing behind it | black on `F0F0F0` |
| disabled, the node's `ForeColor` red | red, nothing behind it | `6D6D6D` on `F0F0F0` |

- **The other nodes don't change.** Their text stays black in a disabled TreeView, and a yellow `BackColor` stays yellow.
- **So a disabled TreeView with `HideSelection = True` looks like an enabled one without the focus.** (discriminating: the selected node's text is black there, and grey with `HideSelection = False`)

**Not measured:** check boxes, pictures and the plus signs; a TreeView whose `Appearance` is flat.
