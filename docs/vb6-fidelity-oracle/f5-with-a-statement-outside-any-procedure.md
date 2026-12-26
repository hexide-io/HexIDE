## F5 with a statement outside any procedure (2026-12-26, #8702, the VB6 IDE, SP6)

**The question.** `/make` refuses `x = 1` outside a procedure. [For a stray `End If`](what-make-says-for-a-syntax-error-or-an-unbalanced-block.md) F5 depends on the place. Is it the same for a statement that would be fine inside a procedure?

**The probe.** VB6.EXE 6.00.9782 on the Win10 guest on 2026-12-26 (hexide-vb6), its options as installed. 22 projects of one stray line each: `x = 1`, `Lg "stray"`, `Beep`, `If True Then Beep`, a label, `Cb.Caption = "x"`, and `End If` to compare, in a module, a form and a class. Each program writes to a file what it has run. F5 or Ctrl+F5 was pressed, and the message, the title bar and the selected text were read.

**It's the same:**

| Where the line is | F5 | The IDE |
|---|---|---|
| in the declarations section | "Invalid outside procedure"; nothing has run | [design] |
| after a procedure that gets called | the program runs up to that call, then "Only comments may appear after End Sub, End Function, or End Property" | [break] |
| after a procedure nobody calls, the last one | nothing: the program runs to its end | |
| Ctrl+F5, after a procedure that's called | the same message at once; nothing has run | [design] |

- **In a form, after `Form_Load`,** the message comes as the form loads, before anything in `Form_Load` has run.
- **In a class,** `New` still works, and the message comes at the first call of the method above the line.
- **After OK a part of the line is selected:** the `1` of `x = 1`, the `"stray"` of `Lg "stray"`, the `"x"` of `Cb.Caption = "x"`, the `True` of `If True Then Beep`, and the whole of `Beep`, `here:` and `End If`.

**Not measured:** the same with *Compile On Demand* switched off.
