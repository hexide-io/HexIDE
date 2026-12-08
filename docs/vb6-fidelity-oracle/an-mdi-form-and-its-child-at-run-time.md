## An MDI form and its child at run time (2026-12-08, #5313, `/make`, native and p-code, SP6)

**The question.** What does an MDI form do when a program loads it, shows it and unloads it? And what happens when a
program loads or shows an MDI child, with the MDI form loaded and without it? #5313 runs MDI forms. Its first slice only
loaded and saved them.

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code. Each EXE ran on the guest's console, Windows
  10 at 96 dpi. **Native and p-code logged the same lines in both projects.**
- **`MDIForm1`** is the file VB6's IDE writes for a new MDI form, recorded on #5313:
  - `BackColor = &H8000000C&`;
  - `ClientWidth = 4560` and `ClientHeight = 3015`;
  - `StartUpPosition = 3`.

  It has no controls or menus. Each of its events logs its name: Initialize, Load, Activate, Deactivate, Resize,
  QueryUnload, Unload and Terminate. Load also logs `Me.Visible`, Resize logs `ScaleWidth` and `ScaleHeight`, and
  QueryUnload logs `UnloadMode`.
- **`Form1`** is an MDI child: `MDIChild = -1`, `ClientWidth = 3000`, `ClientHeight = 2000`, and no `StartUpPosition`
  line. Its events log the same way.
- **Project L** runs `Sub Main`, which logs each statement before and after it, under `On Error Resume Next`. Every
  `Err.Number` it logged was 0. Its reads are:
  - `Forms.Count` and each form's `Name`, by `For Each`;
  - the MDI form's `Visible`, `Caption`, `Width`, `Height`, `ScaleWidth`, `ScaleHeight`, `BackColor`, `WindowState`,
    `TypeName` and `AutoShowChildren`;
  - the child's `Visible`, `Left`, `Top`, `Width`, `Height` and `MDIChild`.
- **Project S** has `MDIForm1` as its startup object and no `Sub Main`. Its Activate runs `Unload Me`.

### The MDI form on its own (project L, part A)

| Step | Logged, in order |
|---|---|
| `Load MDIForm1` | MDI Initialize; MDI Load, with `Me.Visible` False |
| read after it | `Forms`: 1, MDIForm1. Visible False, Caption "MDIForm1", Width 4800, Height 3600, ScaleWidth 4500, ScaleHeight 2955, BackColor `&H8000000C`, WindowState 0, `TypeName` "MDIForm1", AutoShowChildren True. `ActiveForm Is Nothing` True |
| `MDIForm1.Show` | MDI Resize, ScaleWidth 4500 and ScaleHeight 2955, during the statement; then MDI Activate, after it returned, at `DoEvents` |
| read after it | Visible True. Every other read is as before |

### An MDI child with the MDI form shown (part A, continued)

| Step | Logged, in order |
|---|---|
| `Load Form1` | F1 Initialize, F1 Load, F1 Resize, during the statement; then F1 Activate, after it returned |
| read after it | `Forms`: 2, MDIForm1 then Form1. Form1 Visible True, Left 0, Top 0, Width 3720, Height 2175, MDIChild True. `MDIForm1.ActiveForm.Name` "Form1" |
| `Unload MDIForm1`, with Form1 loaded | MDI QueryUnload, UnloadMode 1; **F1 QueryUnload, UnloadMode 4**; F1 Unload; MDI Unload. Then `Forms`: 0 |
| `Set MDIForm1 = Nothing`, then `Set Form1 = Nothing` | MDI Terminate; F1 Terminate |

### An MDI child shown or loaded before the MDI form (parts B and C)

| Step | Logged, in order |
|---|---|
| `Form1.Show`, with MDIForm1 not loaded (B) | **F1 Initialize; MDI Initialize; MDI Load, Visible False; F1 Load; MDI Resize; F1 Resize**, during the statement. Then MDI Activate and F1 Activate, after it returned |
| read after it | `Forms`: 2, MDIForm1 then Form1. MDIForm1 Visible True, and every other read as in part A. Form1 Visible True, Left 0, Top 0, Width 3720, Height 2175 |
| `Unload Form1` | F1 QueryUnload, UnloadMode 1; F1 Unload. `Forms`: 1, MDIForm1, still loaded |
| `Unload MDIForm1` | MDI QueryUnload, UnloadMode 1; MDI Unload |
| `Load Form1`, with MDIForm1 not loaded (C) | the same six events as B's `Show`, in the same order |
| read after it, with no `DoEvents` | `Forms`: 2. MDIForm1 Visible True, Form1 Visible True, at Left 0, Top 0, 3720 by 2175 |

In part C the program unloaded both forms before any `DoEvents`, and no Activate was logged in that part.

### An MDI form as the startup object (project S)

MDI Initialize; MDI Load, with `Me.Visible` False; MDI Resize; MDI Activate, with `Me.Visible` True. `Unload Me` in
Activate gave MDI QueryUnload, UnloadMode 1, and MDI Unload. Then the line after `Unload Me` ran, and last MDI
Terminate.

**What the rows show:**
- **An MDI form loads as a form does:** Initialize, then Load, hidden. `Show` raises Resize during the statement, and
  Activate once it has returned. As the startup object it loads and shows the same way.
- **Its size.** Width and Height are 240 and 585 twips more than its ClientWidth and ClientHeight. ScaleWidth and
  ScaleHeight are 60 less: 4500 by 2955 from 4560 by 3015. #4946's MDI form, with a client area of 7500 by 4500 and no
  menu bar, read ScaleHeight 4440, also 60 less ([An MDI child's menu bar](menus-at-run-time-and-the-menu-bar.md#an-mdi-childs-menu-bar-2026-11-21-4946-sp6)).
  (scope: these two sizes, at 96 dpi)
- **Loading or showing a child loads and shows the MDI form,** if it isn't loaded already. The child's Initialize comes
  first, then the MDI form's Initialize and Load. The child's Load follows, then the MDI form's Resize and the child's
  Resize, then Activate for each once the statement has returned.
- **A child is shown when it's loaded,** with AutoShowChildren True, its default.
- **Unloading the MDI form unloads its children first,** with UnloadMode 4. Each child's QueryUnload and Unload come
  after the MDI form's own QueryUnload and before its Unload.
- **`Forms` lists the MDI form first,** even in B, where the child's Initialize ran before the MDI form's.
- **ActiveForm** is Nothing with no child loaded, and the child once one is.
- **Measured, but no rule I'd defend: the child's default size.** It ignored its own ClientWidth and ClientHeight and
  took 3720 by 2175 at Left 0 and Top 0, in an MDI client area of 4500 by 2955. #4946's child, in a larger area, read
  other sizes. Two sizes don't give the rule Windows uses.

**Not measured:**
- an MDI form with menus or controls, beyond #4946's menu bar rows;
- `Arrange`, `WindowList`, a child's `StartUpPosition`, and `AutoShowChildren` False;
- `Hide` of a child, and a child's QueryUnload setting Cancel during the MDI form's unload;
- Deactivate, which nothing here logged;
- `End`, and a child unloading its MDI form from its own code.

**HexIDE, on main at `6f34358b6` (2026-12-08).** A run that reaches an MDI form refuses as not implemented (#5313). An
MDI child loads and shows as a form of its own, without loading the MDI form. A throwaway headless test of `Load Form1`
and `Form1.Show` printed the child's Load and nothing of the MDI form's.
