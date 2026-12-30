## What Ctrl+F4 and a window's × close in the IDE, and which window has the keyboard then (2026-12-30, #9251, SP6)

**The question.** Ctrl+F4 closes a window in VB6's IDE. Which one, when the keyboard is in the Immediate window or in the Project window? And after a window was closed, does a letter go into the next one at once?

**The probe.** VB6.EXE 6.00.9782 with real keys and clicks, in Windows 10. A project with Form1, Module1 and Module2, with Form1's designer and both code windows open. After each close the program read the active window's title, typed `q`, and took a picture. Eleven cases, each once in a fresh IDE.

| | Closes | The `q` goes into |
|---|---|---|
| Ctrl+F4 in Module2's code window | Module2's | Module1's code |
| once more | Module1's | the Properties window: the designer is in front now |
| once more | the designer. No window is left | |
| Ctrl+F4 in the designer, Module2's window behind it | the designer | Module2's code |
| **Ctrl+F4 with the keyboard in the Immediate window** | **Module2's, the code window in front.** The Immediate window stays | Module1's code |
| the same in the Project window, and in the Properties window | Module2's | Module1's code |
| The × of Module2's window, in front | it | Module1's code |
| The × of Module2's window, with the keyboard in the Project window | it | Module1's code |
| The × of Module1's window, behind Module2's | Module1's, without bringing it to the front | Module2's code |
| Maximized: the × at the end of the menu bar | Module2's | Module1's code, maximized too |

- **Ctrl+F4 closes the window in front in the middle of the IDE,** a code window or a designer, wherever the keyboard is. It never closes the Immediate, the Project or the Properties window.
- **The window that was used last before it comes to the front and has the keyboard,** also when the keyboard was in another part of the IDE before.
- **By use, not by the order of opening.** With three code windows A, B and C, opened in this order: back to A and Ctrl+F4 brings C, and then B. Back to A, then to C, and Ctrl+F4 brings A, though B is C's neighbour, and then B. (discriminating: the first rules out the neighbour B, the second the one opened before)
- **A letter typed with a designer in front goes into the Properties window,** into the property that is selected there, `(Name)` here.
- A code window that was changed closes without a question: its text stays in the project.

**Not measured:** the Object Browser, a floating Immediate window, and a running program.
