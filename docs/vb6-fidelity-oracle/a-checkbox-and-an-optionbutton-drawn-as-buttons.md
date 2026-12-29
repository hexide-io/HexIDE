## A CheckBox and an OptionButton drawn as buttons, and Alignment 1 (2026-12-25, #8902)

**The question.** With `Style` 1 (Graphical) a CheckBox and an OptionButton are buttons that stay down while they're on. What does VB6 draw
for each state, and where does the caption stand? And where do the mark and the caption stand with `Alignment` 1?

**The probe:** one form with 48 controls, made with `/make` and run on the Windows 10 guest's console at 96 DPI. The window's picture was
read pixel by pixel. The ones that are held down got `BM_SETSTATE` in `Form_Load`.

**The button.** Two rings of one pixel, and the face inside them. In both rings the right and the bottom side have the corners they share.

| | Outer ring, left and top | Outer, right and bottom | Inner, left and top | Inner, right and bottom | Face |
|---|---|---|---|---|---|
| off, and a CheckBox with `Value` 2 | FFFFFF | 696969 | E3E3E3 | A0A0A0 | BackColor |
| held, while off | 696969 | FFFFFF | A0A0A0 | E3E3E3 | BackColor |
| on, held or not | 696969 | FFFFFF | A0A0A0 | E3E3E3 | BackColor, with every second pixel white |

- **The white pixels** are those where column + row is even, counted from the control's corner. They're white over any BackColor: yellow and
  dark blue were tried.
- **`Appearance` 0 changes nothing,** neither here nor on a CommandButton of either `Style`.
- **Disabled,** the caption is 6D6D6D, the system's grey text, without the white copy that an ordinary one has. The rest is as enabled.
- **With the focus** there's a black rectangle 4 pixels in from each side. It was seen on one that was on. Over the white pixels it has no
  gaps.

**The caption,** with *W* and *H* the control's size, *w* the caption's width and *T* the height of its line:

- It begins at `trunc((W − w) / 2)` and `trunc((H − T) / 2)`, and 1 pixel further right and down while the button is down. Heights of 12, 17,
  24, 25, 26, 33 and 40 pixels were tried, and widths of 60, 61 and 97.
- It's cut 4 pixels from the left and the right side.
- `Save the file now` is on two lines, `Save the` and `file now`, on a button 61 pixels wide. `WWWWWWWWWW` is on one line and cut at both
  sides.

**`Alignment` 1 with `Style` 0:** the caption begins 2 pixels in. A CheckBox's box takes the last 13 columns and an OptionButton's circle
the last 12. From top to bottom both stand as with `Alignment` 0. A long caption is broken at the same width, and never runs under the mark.

**While it's held, an ordinary box or circle is F0F0F0 inside** in place of white. A tick stays.

**In HexIDE:** all of this. The black rectangle has [a page of its own](the-dotted-line-of-the-control-with-the-focus.md).
