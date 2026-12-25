## A program's forms when Windows shuts down (2026-12-25, #8606, `/make`, native, SP6, on Windows 11)

**The question.** Windows restarts while a VB6 program is running. Which forms does the program ask, in what order, with which
`UnloadMode`, and what happens when one refuses?

**The probe:**
- **EndQ:** Form1, the startup form, shows Form2. Each logs its QueryUnload (with `UnloadMode`), Unload and Terminate. Form1's Timer
  logs a line each second, so a program that goes on shows it. The command line chooses the row.
- **EndM:** `Sub Main` loads Hidden1 without showing it, then shows an MDI form, its two children and a plain form.
- **The run:** compiled by SP6, run on a Windows 11 guest, which has VB6's runtime. Each row is a real restart, by
  `shutdown /r /t 0`, which doesn't force programs to close.

| At the restart | The log | What Windows did |
|---|---|---|
| Form2 refuses in QueryUnload | Form1 QueryUnload 2, Form2 QueryUnload 2. Nothing more, and the Timer goes on | Listed the program as the one that prevents the restart. After Cancel both forms were there |
| Nothing refuses, and Form1 has a modal form showing | Form1, Form2 and the modal form: QueryUnload 2 each. Then Unload for each, in the same order. **No Terminate**, and the line after `Show vbModal` never ran | Restarted |
| Form1 sets Cancel in Unload | Form1 QueryUnload 2, Form2 QueryUnload 2, Form1 Unload, Form2 Unload: **the Cancel is ignored** | Restarted |
| Form1 has a `MsgBox` showing, from its Timer | **No form is asked.** VB6 puts up a box of its own, "Cannot quit." | Listed the program |
| Form1's QueryUnload shows a Yes/No `MsgBox` | Form1 QueryUnload 2. The box stays after Cancel in Windows. Answered Yes then: Form2 QueryUnload 2, and **nothing unloads** | Listed the program |
| EndM, nothing refuses | Hidden1, Mdi1, Child1, Child2, Plain1: QueryUnload 2 each. Then Unload for each, in the same order | Restarted |

**What it shows:**
- **Every loaded form is asked, in `Forms` order, before any unloads.** A form that's loaded and hidden is asked too.
- **An MDI form's children are asked like any other form,** with 2. `Unload MDIForm1` asks them with 4
  ([the MDI page](an-mdi-form-and-its-child-at-run-time.md)).
- **Unload is raised for the program's last work,** such as saving settings, but comes too late to refuse.

**What HexIDE does differently in a made program:**
- **Answered Yes after the restart was called off, the program ends.** VB6's stays. The runner isn't told that Windows gave up.
- **There's no "Cannot quit." box.** The program refuses in silence, and Windows names it.
- **A program with no QueryUnload or Unload code is never held up,** even while a `MsgBox` shows.
- **Quit on a Mac asks the same way.** VB6 has nothing to compare it with.

**Not measured:** an error in QueryUnload at a restart, a common dialog or InputBox showing, sign-out rather than restart, and p-code.
