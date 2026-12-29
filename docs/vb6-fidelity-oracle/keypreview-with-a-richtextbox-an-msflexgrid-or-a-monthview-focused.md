## KeyPreview with a RichTextBox, an MSFlexGrid or a MonthView focused (2026-12-25, #8178, `/make`, native and p-code, SP6)

**The questions.** With `KeyPreview` True, does the form see a key before one of these three controls does? And what does setting
`KeyCode` or `KeyAscii` do, from the form's handler and from the control's?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB. RICHTX32.OCX, MSFLXGRD.OCX and MSCOMCT2.OCX were all 6.01.9782. One program for each control:
- `Form1` holds the control, focused, then a TextBox and a CommandButton.
- Before each key the control was set back: `abc`, a new line and `def` with the caret after `ab`; row 2 and column 2; 15 June 2001.
- The keys were real, sent with `keybd_event`, and the form held the foreground for every one.
- Each cell below is what was raised, in order, then what changed. **Form** marks the form's own events. Shift is given when it isn't 0.

Native and p-code logged the same lines for all three. With `KeyPreview` False, all 14 keys raised the control's own events exactly as
in the first column here, without the form's.

### The rule

- **An MSFlexGrid and a MonthView: the form first, then the control,** for each of the three events, as with a TextBox.
- **A RichTextBox raises its own KeyDown and KeyUp before the form's,** and its KeyPress after the form's.
  (discriminating: `k`; rules out the form coming first for every control)
- **What the form's KeyDown sets holds for all three.** 0 stops the letter and its KeyPress. 65 makes the key an A, whose KeyPress is 97.
- **What the control's own KeyDown sets holds for a RichTextBox only.** 0 stops the key, and the form's KeyDown then comes with 0. An
  MSFlexGrid ignores it. A MonthView ignores it too, except for Right, Down, Home and Page Down, which it stops.
- **The form's `KeyAscii = 0` keeps the KeyPress from the control,** and the letter out of a RichTextBox.
  The RichTextBox's own `KeyAscii = 0` keeps the letter out too.
- **Some keys never reach the form's KeyDown,** because the control keeps them:

| Control | Keys the form's KeyDown never saw | Of those, the control's own KeyDown |
|---|---|---|
| RichTextBox | Right, Down, Home, Page Down, Delete, Backspace, Enter, Tab | came for each |
| MSFlexGrid | Right, Down, Home, Page Down, Tab | didn't come |
| MonthView | Right, Down, Home, Page Down, Tab | came for each but Tab |

- **So the form can't stop those keys,** whatever its KeyDown sets. In a RichTextBox the control's own KeyDown can, and once it sets 0 the
  form's KeyDown does come, with 0, even for these keys.
- **Backspace in a RichTextBox deletes before its KeyPress,** so `KeyAscii = 0` is too late, from the form or the control. The form sees that
  KeyPress, and not the KeyDown or the KeyUp.
- **Enter in a RichTextBox is the control's alone:** its KeyDown, KeyPress and KeyUp, and nothing on the form. Its own `KeyAscii = 0` keeps the
  new line out. With a Default button on the form, Enter still went to the RichTextBox. From an MSFlexGrid or a MonthView it clicked the button
  and raised no key event anywhere.

### RichTextBox, KeyPreview True

| Key | No handler changes anything | The form's KeyDown sets 0 | The control's own KeyDown sets 0 |
|---|---|---|---|
| k | own KeyDown 75, **Form** KeyDown 75, **Form** KeyPress 107, own KeyPress 107, Change, own KeyUp 75, **Form** KeyUp 75 → `abkc/def`, caret 3 | own KeyDown 75, **Form** KeyDown 75, own KeyUp 75, **Form** KeyUp 75 | own KeyDown 75, **Form** KeyDown 0, own KeyUp 75, **Form** KeyUp 75 |
| Shift+K | own KeyDown 16 1, **Form** KeyDown 16 1, own KeyDown 75 1, **Form** KeyDown 75 1, **Form** KeyPress 75, own KeyPress 75, Change, own KeyUp 75 1, **Form** KeyUp 75 1, own KeyUp 16, **Form** KeyUp 16 → `abKc/def`, caret 3 | own KeyDown 16 1, **Form** KeyDown 16 1, own KeyDown 75 1, **Form** KeyDown 75 1, own KeyUp 75 1, **Form** KeyUp 75 1, own KeyUp 16, **Form** KeyUp 16 | own KeyDown 16 1, **Form** KeyDown 0 1, own KeyDown 75 1, **Form** KeyDown 0 1, own KeyUp 75 1, **Form** KeyUp 75 1, own KeyUp 16, **Form** KeyUp 16 |
| Ctrl+K | own KeyDown 17 2, **Form** KeyDown 17 2, own KeyDown 75 2, **Form** KeyDown 75 2, **Form** KeyPress 11, own KeyPress 11, own KeyUp 75 2, **Form** KeyUp 75 2, own KeyUp 17, **Form** KeyUp 17 | own KeyDown 17 2, **Form** KeyDown 17 2, own KeyDown 75 2, **Form** KeyDown 75 2, own KeyUp 75 2, **Form** KeyUp 75 2, own KeyUp 17, **Form** KeyUp 17 | own KeyDown 17 2, **Form** KeyDown 0 2, own KeyDown 75 2, **Form** KeyDown 0 2, own KeyUp 75 2, **Form** KeyUp 75 2, own KeyUp 17, **Form** KeyUp 17 |
| Right | own KeyDown 39, own KeyUp 39 → `abc/def`, caret 3 | the same | own KeyDown 39, **Form** KeyDown 0, own KeyUp 39 |
| Down | own KeyDown 40, own KeyUp 40 → `abc/def`, caret 7 | the same | own KeyDown 40, **Form** KeyDown 0, own KeyUp 40 |
| Home | own KeyDown 36, own KeyUp 36 → `abc/def`, caret 0 | the same | own KeyDown 36, **Form** KeyDown 0, own KeyUp 36 |
| Page Down | own KeyDown 34, own KeyUp 34 → `abc/def`, caret 8 | the same | own KeyDown 34, **Form** KeyDown 0, own KeyUp 34 |
| Delete | own KeyDown 46, Change, own KeyUp 46 → `ab/def`, caret 2 | the same | own KeyDown 46, **Form** KeyDown 0, own KeyUp 46 |
| Backspace | own KeyDown 8, Change, **Form** KeyPress 8, own KeyPress 8, own KeyUp 8 → `ac/def`, caret 1 | the same | own KeyDown 8, **Form** KeyDown 0, own KeyUp 8 |
| Enter | own KeyDown 13, own KeyPress 13, Change, own KeyUp 13 → `ab/c/def`, caret 4 | the same | own KeyDown 13, **Form** KeyDown 0, own KeyUp 13 |
| Esc | own KeyDown 27, **Form** KeyDown 27, **Form** KeyPress 27, own KeyPress 27, own KeyUp 27, **Form** KeyUp 27 | own KeyDown 27, **Form** KeyDown 27, own KeyUp 27, **Form** KeyUp 27 | own KeyDown 27, **Form** KeyDown 0, own KeyUp 27, **Form** KeyUp 27 |
| Tab | own KeyDown 9, the next control's GotFocus | the same | own KeyDown 9, **Form** KeyDown 0, own KeyUp 9 |
| Ctrl+Tab | own KeyDown 17 2, **Form** KeyDown 17 2, own KeyDown 9 2, **Form** KeyDown 9 2, Change, own KeyUp 9 2, **Form** KeyUp 9 2, own KeyUp 17, **Form** KeyUp 17 → `ab⇥c/def`, caret 3 | own KeyDown 17 2, **Form** KeyDown 17 2, own KeyDown 9 2, **Form** KeyDown 9 2, own KeyUp 9 2, **Form** KeyUp 9 2, own KeyUp 17, **Form** KeyUp 17 | own KeyDown 17 2, **Form** KeyDown 0 2, own KeyDown 9 2, **Form** KeyDown 0 2, own KeyUp 9 2, **Form** KeyUp 9 2, own KeyUp 17, **Form** KeyUp 17 |
| F2 | own KeyDown 113, **Form** KeyDown 113, own KeyUp 113, **Form** KeyUp 113 | the same | own KeyDown 113, **Form** KeyDown 0, own KeyUp 113, **Form** KeyUp 113 |

### MSFlexGrid, KeyPreview True

| Key | No handler changes anything | The form's KeyDown sets 0 | The control's own KeyDown sets 0 |
|---|---|---|---|
| k | **Form** KeyDown 75, own KeyDown 75, **Form** KeyPress 107, own KeyPress 107, **Form** KeyUp 75, own KeyUp 75 | **Form** KeyDown 75, **Form** KeyUp 75, own KeyUp 75 | the same |
| Shift+K | **Form** KeyDown 16 1, own KeyDown 16 1, **Form** KeyDown 75 1, own KeyDown 75 1, **Form** KeyPress 75, own KeyPress 75, **Form** KeyUp 75 1, own KeyUp 75 1, **Form** KeyUp 16, own KeyUp 16 | **Form** KeyDown 16 1, **Form** KeyDown 75 1, **Form** KeyUp 75 1, own KeyUp 75 1, **Form** KeyUp 16, own KeyUp 16 | the same |
| Ctrl+K | **Form** KeyDown 17 2, own KeyDown 17 2, **Form** KeyDown 75 2, own KeyDown 75 2, **Form** KeyPress 11, own KeyPress 11, **Form** KeyUp 75 2, own KeyUp 75 2, **Form** KeyUp 17, own KeyUp 17 | **Form** KeyDown 17 2, **Form** KeyDown 75 2, **Form** KeyUp 75 2, own KeyUp 75 2, **Form** KeyUp 17, own KeyUp 17 | the same |
| Right | RowColChange → row 2 col 3 | the same | the same |
| Down | RowColChange → row 3 col 2 | the same | the same |
| Home | RowColChange, **Form** KeyUp 36, own KeyUp 36 → row 2 col 1 | the same | the same |
| Page Down | RowColChange, **Form** KeyUp 34, own KeyUp 34 → row 5 col 2 | the same | the same |
| Delete | **Form** KeyDown 46, own KeyDown 46, **Form** KeyUp 46, own KeyUp 46 | **Form** KeyDown 46, **Form** KeyUp 46, own KeyUp 46 | the same |
| Backspace | **Form** KeyDown 8, own KeyDown 8, **Form** KeyPress 8, own KeyPress 8, **Form** KeyUp 8, own KeyUp 8 | **Form** KeyDown 8, **Form** KeyUp 8, own KeyUp 8 | the same |
| Enter | **Form** KeyDown 13, own KeyDown 13, **Form** KeyPress 13, own KeyPress 13, **Form** KeyUp 13, own KeyUp 13 | **Form** KeyDown 13, **Form** KeyUp 13, own KeyUp 13 | the same |
| Esc | **Form** KeyDown 27, own KeyDown 27, **Form** KeyPress 27, own KeyPress 27, **Form** KeyUp 27, own KeyUp 27 | **Form** KeyDown 27, **Form** KeyUp 27, own KeyUp 27 | the same |
| Tab | the next control's GotFocus | the same | the same |
| Ctrl+Tab | **Form** KeyDown 17 2, own KeyDown 17 2, **Form** KeyDown 9 2, own KeyDown 9 2, **Form** KeyUp 9 2, own KeyUp 9 2, **Form** KeyUp 17, own KeyUp 17 | **Form** KeyDown 17 2, **Form** KeyDown 9 2, **Form** KeyUp 9 2, own KeyUp 9 2, **Form** KeyUp 17, own KeyUp 17 | the same |
| F2 | **Form** KeyDown 113, own KeyDown 113, **Form** KeyUp 113, own KeyUp 113 | **Form** KeyDown 113, **Form** KeyUp 113, own KeyUp 113 | the same |

### MonthView, KeyPreview True

| Key | No handler changes anything | The form's KeyDown sets 0 | The control's own KeyDown sets 0 |
|---|---|---|---|
| k | **Form** KeyDown 75, own KeyDown 75, **Form** KeyPress 107, own KeyPress 107, **Form** KeyUp 75, own KeyUp 75 | **Form** KeyDown 75, **Form** KeyUp 75, own KeyUp 75 | the same |
| Shift+K | **Form** KeyDown 16 1, own KeyDown 16 1, **Form** KeyDown 75 1, own KeyDown 75 1, **Form** KeyPress 75, own KeyPress 75, **Form** KeyUp 75 1, own KeyUp 75 1, **Form** KeyUp 16, own KeyUp 16 | **Form** KeyDown 16 1, **Form** KeyDown 75 1, **Form** KeyUp 75 1, own KeyUp 75 1, **Form** KeyUp 16, own KeyUp 16 | the same |
| Ctrl+K | **Form** KeyDown 17 2, own KeyDown 17 2, **Form** KeyDown 75 2, own KeyDown 75 2, **Form** KeyPress 11, own KeyPress 11, **Form** KeyUp 75 2, own KeyUp 75 2, **Form** KeyUp 17, own KeyUp 17 | **Form** KeyDown 17 2, **Form** KeyDown 75 2, **Form** KeyUp 75 2, own KeyUp 75 2, **Form** KeyUp 17, own KeyUp 17 | the same |
| Right | own KeyDown 39, SelChange, own KeyUp 39 → 06-16 | the same | own KeyDown 39, own KeyUp 39 |
| Down | own KeyDown 40, SelChange, own KeyUp 40 → 06-22 | the same | own KeyDown 40, own KeyUp 40 |
| Home | own KeyDown 36, SelChange, own KeyUp 36 → 06-01 | the same | own KeyDown 36, own KeyUp 36 |
| Page Down | own KeyDown 34, SelChange, own KeyUp 34 → 07-15 | the same | own KeyDown 34, own KeyUp 34 |
| Delete | **Form** KeyDown 46, own KeyDown 46, **Form** KeyUp 46, own KeyUp 46 | **Form** KeyDown 46, **Form** KeyUp 46, own KeyUp 46 | the same |
| Backspace | **Form** KeyDown 8, own KeyDown 8, **Form** KeyPress 8, own KeyPress 8, **Form** KeyUp 8, own KeyUp 8 | **Form** KeyDown 8, **Form** KeyUp 8, own KeyUp 8 | the same |
| Enter | **Form** KeyDown 13, own KeyDown 13, **Form** KeyPress 13, own KeyPress 13, **Form** KeyUp 13, own KeyUp 13 | **Form** KeyDown 13, **Form** KeyUp 13, own KeyUp 13 | the same |
| Esc | **Form** KeyDown 27, own KeyDown 27, **Form** KeyPress 27, own KeyPress 27, **Form** KeyUp 27, own KeyUp 27 | **Form** KeyDown 27, **Form** KeyUp 27, own KeyUp 27 | the same |
| Tab | the next control's GotFocus | the same | the same |
| Ctrl+Tab | **Form** KeyDown 17 2, own KeyDown 17 2, **Form** KeyDown 9 2, own KeyDown 9 2, **Form** KeyUp 9 2, own KeyUp 9 2, **Form** KeyUp 17, own KeyUp 17 | **Form** KeyDown 17 2, **Form** KeyDown 9 2, **Form** KeyUp 9 2, own KeyUp 9 2, **Form** KeyUp 17, own KeyUp 17 | the same |
| F2 | **Form** KeyDown 113, own KeyDown 113, **Form** KeyUp 113, own KeyUp 113 | **Form** KeyDown 113, **Form** KeyUp 113, own KeyUp 113 | the same |

### `k`, with one argument changed, KeyPreview True

| What a handler does | RichTextBox | MSFlexGrid | MonthView |
|---|---|---|---|
| the form's KeyDown sets 65 | own KeyDown 75, **Form** KeyDown 75, **Form** KeyPress 97, own KeyPress 97, Change, own KeyUp 75, **Form** KeyUp 75 → `abac/def`, caret 3 | **Form** KeyDown 75, own KeyDown 65, **Form** KeyPress 97, own KeyPress 97, **Form** KeyUp 75, own KeyUp 75 | **Form** KeyDown 75, own KeyDown 65, **Form** KeyPress 97, own KeyPress 97, **Form** KeyUp 75, own KeyUp 75 |
| the control's KeyDown sets 65 | own KeyDown 75, **Form** KeyDown 65, **Form** KeyPress 97, own KeyPress 97, Change, own KeyUp 75, **Form** KeyUp 75 → `abac/def`, caret 3 | as with no change | as with no change |
| the form's KeyPress sets 0 | own KeyDown 75, **Form** KeyDown 75, **Form** KeyPress 107, own KeyUp 75, **Form** KeyUp 75 → `abc/def`, caret 2 | **Form** KeyDown 75, own KeyDown 75, **Form** KeyPress 107, **Form** KeyUp 75, own KeyUp 75 | **Form** KeyDown 75, own KeyDown 75, **Form** KeyPress 107, **Form** KeyUp 75, own KeyUp 75 |
| the control's KeyPress sets 0 | own KeyDown 75, **Form** KeyDown 75, **Form** KeyPress 107, own KeyPress 107, own KeyUp 75, **Form** KeyUp 75 → `abc/def`, caret 2 | as with no change | as with no change |
| the form's KeyPress sets 120 | own KeyDown 75, **Form** KeyDown 75, **Form** KeyPress 107, own KeyPress 120, Change, own KeyUp 75, **Form** KeyUp 75 → `abxc/def`, caret 3 | **Form** KeyDown 75, own KeyDown 75, **Form** KeyPress 107, own KeyPress 120, **Form** KeyUp 75, own KeyUp 75 | **Form** KeyDown 75, own KeyDown 75, **Form** KeyPress 107, own KeyPress 120, **Form** KeyUp 75, own KeyUp 75 |
| the control's KeyPress sets 120 | own KeyDown 75, **Form** KeyDown 75, **Form** KeyPress 107, own KeyPress 107, Change, own KeyUp 75, **Form** KeyUp 75 → `abxc/def`, caret 3 | as with no change | as with no change |
| the form's KeyUp sets 0 | as with no change | **Form** KeyDown 75, own KeyDown 75, **Form** KeyPress 107, own KeyPress 107, **Form** KeyUp 75 | **Form** KeyDown 75, own KeyDown 75, **Form** KeyPress 107, own KeyPress 107, **Form** KeyUp 75 |
| the control's KeyUp sets 0 | own KeyDown 75, **Form** KeyDown 75, **Form** KeyPress 107, own KeyPress 107, Change, own KeyUp 75, **Form** KeyUp 0 → `abkc/def`, caret 3 | as with no change | as with no change |

Enter and Backspace, with the KeyPress set to 0:

| Key | What sets it | RichTextBox | MSFlexGrid | MonthView |
|---|---|---|---|---|
| Enter | the form | as with no change | **Form** KeyDown 13, own KeyDown 13, **Form** KeyPress 13, **Form** KeyUp 13, own KeyUp 13 | **Form** KeyDown 13, own KeyDown 13, **Form** KeyPress 13, **Form** KeyUp 13, own KeyUp 13 |
| Enter | the control | own KeyDown 13, own KeyPress 13, own KeyUp 13 → `abc/def`, caret 2 | as with no change | as with no change |
| Backspace | the form | own KeyDown 8, Change, **Form** KeyPress 8, own KeyUp 8 → `ac/def`, caret 1 | **Form** KeyDown 8, own KeyDown 8, **Form** KeyPress 8, **Form** KeyUp 8, own KeyUp 8 | **Form** KeyDown 8, own KeyDown 8, **Form** KeyPress 8, **Form** KeyUp 8, own KeyUp 8 |
| Backspace | the control | as with no change | as with no change | as with no change |

**What was overturned.** The obvious guess, and #8178's, is that the form's events come first for every control. For a RichTextBox two of the
three don't.

**Not measured:** keys held down; the arrows with Shift or Ctrl; a Cancel button with Esc; one of these controls inside a UserControl with
`KeyPreview`; a RichTextBox with `Locked` or `DisableNoScroll`; other ActiveX controls.

**In HexIDE,** by #8178, read in the code on 2026-12-23: these three raise their key events by themselves, so the form's never run and what a
handler sets is lost.
