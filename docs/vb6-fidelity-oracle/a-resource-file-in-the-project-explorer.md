## A project's resource file in the Project Explorer (2026-12-25, #7453, IDE, SP6)

**The question.** Where does VB6's Project Explorer show a project's `.res` file, what is it called there, and does it open out into the resources it holds?

**The probe.** VB6's IDE, SP6 (6.00.9782), a fresh vb6.exe for each case, in a Windows 10 guest's console session through the agent on 2026-12-25 (hexide-vb6), en-GB, 96 dpi. Four Standard EXE projects, each with `Form1` and `Module1`. `data.res`
held one string table and one custom resource, `notes.txt` was a text file, and the lines below were in the `.vbp`. The tree was read from a screenshot, with folders off, which is how this IDE was left. Two of them were read again after a click on *Toggle Folders*.

| In the `.vbp` | The tree, from the top |
|---|---|
| `ResFile32="data.res"` | `Project1 (Project1.vbp)`, `(data.res)`, `Form1 (Form1.frm)`, `Module1 (Module1.bas)` |
| the same, and `RelatedDoc=notes.txt` | `Project1 (Project1.vbp)`, `(data.res)`, `(notes.txt)`, `Form1 (Form1.frm)`, `Module1 (Module1.bas)` |
| `RelatedDoc=notes.txt` alone | `Project1 (Project1.vbp)`, `(notes.txt)`, `Form1 (Form1.frm)`, `Module1 (Module1.bas)` |
| `ResFile32="missing.res"`, no such file | `Project1 (Project1.vbp)`, `Form1 (Form1.frm)`, `Module1 (Module1.bas)` |

- **It's a leaf.** It has no plus sign, and nothing under it.
- **It's shown as its file name in brackets,** as a related document is, since neither has a name of its own. Each has its own icon.
- **It comes first,** before the related documents, the forms and the modules. (scope: the rows above)
- **A missing file** gives a box as the project opens, "File not found: 'missing.res''", with the odd quotation marks, and an OK button. Nothing is listed for it.
- **With folders on, it's in Related Documents,** first there too, before `(notes.txt)`. That folder is there for a `.res` alone, after Forms and Modules.
- **Nothing opens it from the tree.** With it selected, *View Code* and *View Object* were both disabled, and the Properties window was empty. Enter and a double click did nothing. The Resource Editor add-in wasn't loaded.

**Not measured:** a project of another type; a `.res` in another folder; the same with the Resource Editor loaded; the right-click menu.
