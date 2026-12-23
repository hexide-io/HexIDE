## `Print` with no object, in a standard module and in a class (2026-12-22, #7583, `/make`, native and p-code, SP6)

**The question.** In a form's code, a bare `Print` prints on the form. What is it in a module that has nothing to print
on?

Each row was its own project (hexide-docs, on the Win10 guest).

| Where | Statement | VB6 |
|---|---|---|
| a standard module | `Print "x"`, `Print`, `? "x"` and `Print "x";` | compile error **"Method not valid without suitable object"** |
| a class module | `Print "x"` and `Print` | **builds, and raises 438** "Object doesn't support this property or method" when it runs |
| a standard module | `Debug.Print "x"` | runs |

So the same mistake is found by the compiler in one kind of module and by the run in the other. The likely guess was one
answer for both.

**Not measured:** a UserControl's code, where a bare `Print` has the control to print on; `PSet`, `Line` and the other
drawing statements with no object.
