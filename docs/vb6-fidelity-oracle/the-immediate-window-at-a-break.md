## The Immediate window at a break, idle and at a statement (2026-12-24, IDE, SP6)

**The question.** What does the Immediate window answer when an idle program is paused, with no procedure running? And what does it do with a name nobody declared, and with two statements on a
line?

**The probe.** VB6.EXE's IDE (6.00.9782) on Win10-C, driven with keys. Form1 has a TextBox holding `hello`, a CommandButton, `Private m` 5 and `Public p` 6. Module1 has `Public g` 7 and `Private h`.
Neither module has `Option Explicit`. The window's whole text was copied at the end, so these are its own lines.

**Paused with Ctrl+Break while the program waited for input:**

| Typed | Printed |
|---|---|
| `?Form1.Text1.Text` | `hello` |
| `?Form1.p` | ` 6 ` |
| `?g` | ` 7 ` |
| `?m`, private to Form1 | ` 5 ` |
| `?h`, private to Module1 | an empty line |
| `?qq`, declared nowhere | an empty line |
| `?1 + 1` | ` 2 ` |
| `Form1.Command1.Enabled = False`, then `?Form1.Command1.Enabled` | `False` |
| `Form1.p = 60: g = 70`, then `?Form1.p; g` | ` 60  70 ` |
| `a = 1: b = 2: ?a + b` | ` 3 ` |
| `?a` | ` 1 ` |

**Stopped at the first statement of Form1's Form_Load,** stepped to with F8:

| Typed | Printed |
|---|---|
| `?n`, `?zz` and `?qq`, which this module doesn't declare | an empty line each |
| `?h`, private to Module1 | an empty line |
| `?g`, `?Form1.p` | ` 0 `, ` 0 ` |
| `zz = 3`, then `?zz` | ` 3 ` |
| `n = 10: zz = 20`, then `?n; zz` | ` 10  20 ` |
| `qq = 9`, then `?qq` | ` 9 ` |

- **An idle break has a scope:** the form's own, private variables included. Which form that is when several are open wasn't asked.
- **An undeclared name is an empty variable,** and it lasts from one line to the next.
- **A line can hold several statements,** a `?` among them.

**In HexIDE** the Immediate window answers nothing at an idle break: "Evaluation is only available in break mode." At a statement, an undeclared name is "Variable not defined", and two statements on
a line are a syntax error.
