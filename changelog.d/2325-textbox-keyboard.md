### Fixed

- **Running TextBoxes raise more of their measured keyboard events** (#2325). Punctuation sends
  KeyDown and KeyUp, and additional Ctrl+letter and Ctrl+punctuation chords send writable KeyPress.
  Ctrl+Enter sends KeyPress 10 before the line break in a multi-line TextBox, even when the form has a Default button.
  Shift+Enter and Shift+Esc raise their key events, and Ctrl+Tab raises KeyDown and KeyUp while
  keeping the TextBox focused, including on an SSTab page. [TextBox measurements](https://github.com/hexide-io/HexIDE/blob/main/docs/vb6-fidelity-oracle/key-events-keydown-keypress-and-keyup.md), [SSTab measurements](https://github.com/hexide-io/HexIDE/blob/main/docs/vb6-fidelity-oracle/in-box-controls-the-sstab.md#events-with-real-input)
