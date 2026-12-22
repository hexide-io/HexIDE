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
  other sizes. Two sizes don't give the rule Windows uses. *(2026-12-14: a rule recalled from Windows' MDI placement
  now fits these sizes and #4946's, and two cascade positions measured since. See
  [Where a child opens](#where-a-child-opens-fitted-2026-12-14-to-three-measured-sizes-and-tested-on-two-positions)
  below.)*

**Not measured:**
- an MDI form with menus or controls, beyond #4946's menu bar rows;
- `Arrange`, `WindowList`, a child's `StartUpPosition`, and `AutoShowChildren` False (measured since, [below](#a-child-as-the-startup-object-autoshowchildren-false-and-a-child-loaded-under-a-hidden-mdi-form-2026-12-15-5313-make-native-and-p-code-sp6));
- `Hide` of a child, and a child's QueryUnload setting Cancel during the MDI form's unload;
- Deactivate, which nothing here logged;
- `End`, and a child unloading its MDI form from its own code.

**HexIDE, on main at `6f34358b6` (2026-12-08).** A run that reaches an MDI form refuses as not implemented (#5313). An
MDI child loads and shows as a form of its own, without loading the MDI form. A throwaway headless test of `Load Form1`
and `Form1.Show` printed the child's Load and nothing of the MDI form's.

## Two MDI children: activation, minimising, maximising and the close box (2026-12-14, #5313, `/make`, native and p-code, SP6)

**The question.** The section above measured one child. #5313's third slice hosts children inside the MDI form, so it
needs the rest. When a program has two children, what happens as it moves between them, minimises, maximises and restores
one, and closes one with its close box? And where does a second child open?

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code. The EXE ran on the guest's console, Windows 10 at 96 dpi.
  **Native and p-code logged the same lines.**
- **Forms:** the section above's `MDIForm1` and `Form1`, and a `Form2` that copies `Form1` but logs as F2. Both
  children's `.frm` files hold the lines VB6's IDE writes for a new form: `ClientLeft = 60`, `ClientTop = 345`,
  `ClientWidth = 3000`, `ClientHeight = 2000`, `ScaleWidth = 3000`, `ScaleHeight = 2000` and `MDIChild = -1`, with no
  `StartUpPosition`, `Left` or `Top` line.
- **`Sub Main`:** logs before and after each statement, under `On Error Resume Next`. Every `Err.Number` it logged
  was 0.
- **Reads after each step,** following a `DoEvents`:
  - `Forms`, by `For Each`;
  - `MDIForm1.ActiveForm.Name`;
  - `MDIForm1.Caption`;
  - for a child: `Visible`, `WindowState`, `Left`, `Top`, `Width`, `Height`, `ScaleWidth` and `ScaleHeight`.
- **The close box** is `SendMessage Form2.hWnd, WM_SYSCOMMAND, SC_CLOSE, 0`, which is the message a click on it sends.

| Step | During the statement | After it returned | Reads |
|---|---|---|---|
| 1. `Form1.Show` | F1 Initialize; MDI Initialize; MDI Load; F1 Load; MDI Resize; F1 Resize | MDI Activate; F1 Activate | `Forms` MDIForm1, Form1. ActiveForm Form1. Form1 at Left 0, Top 0, 3720 by 2175, ScaleWidth 3480, ScaleHeight 1590 |
| 2. `Form2.Show` | F2 Initialize; F2 Load; F2 Resize | F1 Deactivate; F2 Activate | `Forms` MDIForm1, Form1, Form2. ActiveForm Form2. **Form2 at Left 390, Top 390**, 3720 by 2175. Form1 unchanged |
| 3. `Form1.SetFocus` | nothing | F2 Deactivate; F1 Activate | ActiveForm Form1 |
| 4. `Form1.WindowState = vbMinimized` | F1 Resize | F1 Deactivate; F2 Activate | ActiveForm **Form2**. Form1: WindowState 1, **Left 0, Top 2535, 2400 by 420**, ScaleWidth 0, ScaleHeight 0, Visible True |
| 5. `Form1.WindowState = vbNormal` | F1 Resize | F2 Deactivate; F1 Activate | ActiveForm Form1. Form1 back at 0, 0, 3720 by 2175 |
| 6. `Form1.WindowState = vbMaximized` | F1 Resize; **MDI Resize, ScaleHeight 2655**; F1 Resize | nothing | ActiveForm Form1. **`MDIForm1.Caption` "MDIForm1 - [Form1]"**. Form1: WindowState 2, Left −120, Top −465, 4740 by 3240, ScaleWidth 4500, ScaleHeight 2655 |
| 7. `Form1.WindowState = vbNormal` | MDI Resize, ScaleHeight 2955; F1 Resize | nothing | ActiveForm Form1. `MDIForm1.Caption` "MDIForm1" |
| 8. Form2's close box, Form2 not active | F2 QueryUnload, **UnloadMode 0**; F2 Unload | nothing | `Forms` MDIForm1, Form1. ActiveForm Form1 |
| 9. `Form2.Show` again | F2 Load; F2 Resize | F1 Deactivate; F2 Activate | ActiveForm Form2. **Form2 at Left 780, Top 780**, 3720 by 2175 |
| 10. `Unload MDIForm1`, Form2 on top | MDI QueryUnload, UnloadMode 1; **F1 QueryUnload, UnloadMode 4; F2 QueryUnload, UnloadMode 4; F1 Unload; F2 Unload**; MDI Unload | | Then, after `Sub Main` returned: MDI Terminate, F1 Terminate, F2 Terminate |

The MDI form logged no Activate or Deactivate after step 1.

**What the rows show:**
- **Activating a child deactivates the one before it,** once the statement has returned: the old child's Deactivate,
  then the new one's Activate. The MDI form isn't told. Showing a second child activates it.
- **Minimising the active child activates the next one,** and restoring it activates it again. A minimised child
  reads 2400 by 420 (160 by 28 pixels) at the bottom left of the client area: Top 2535 is the client's 2955 less 420.
  Its ScaleWidth and ScaleHeight read 0.
- **Maximising a child adds a menu bar to the MDI form,** even though neither form has a menu: the MDI form's
  ScaleHeight loses 300 twips, the bar. The child fills the client area, its frame and caption outside it: Left −120
  and Top −465, with Width and Height 240 and 585 more than its ScaleWidth and ScaleHeight. **`MDIForm1.Caption` then
  reads "MDIForm1 - [Form1]",** the window's text and not the caption the program set. Restoring the child removes the
  bar and the suffix.
- **The close box gives UnloadMode 0** (vbFormControlMenu), as on an ordinary form. Closing a child that isn't
  active activates nothing.
- **Unloading the MDI form asks every child's QueryUnload before any child unloads,** in `Forms` order: Form1 before
  Form2, although Form2 was on top. The section above's one-child row agrees.
- **A shown-again child is a new window:** no Initialize, since the instance survived, but a new cascade position.
- **A child's saved client lines don't place or size it, at the values VB6's IDE writes.** Form2 had the same four
  `Client` lines as Form1 and opened at 390, 390, not where Form1 did. Both read ScaleWidth 3480 and ScaleHeight 1590,
  not the saved 3000 and 2000. Other values, and a `StartUpPosition`, `Left` or `Top` line, are unmeasured (below).

### Where a child opens (fitted 2026-12-14 to three measured sizes, and tested on two positions)

The section above recorded the child's default size as "measured, but no rule I'd defend". **A rule now fits every
measured row.** It came from recalling how Windows' MDI client places a child created with the default position and
size, as Wine reimplements it, and was then checked against the measurements. It wasn't derived from them.

- **The spacing,** in pixels, is a window caption's height plus its sizing frame, less 1: 23 + 4 − 1 = 26 on Windows
  10 at 96 dpi. Those two metrics are reasoned, not read.
- **k** is the client area's height divided by 3 × 26 = 78, rounded down.
- **A child's size** is the client area less k × 26 in each dimension.
- **The nth child created** opens at (n mod (k + 1)) × 26 pixels across and down, counting from 0.

| Measured | Client area | k | Rule | Read |
|---|---|---:|---|---|
| Project L, above | 300 by 197 px | 2 | 248 by 145 px | 3720 by 2175 twips ✓ |
| #4946, project b ([An MDI child's menu bar](menus-at-run-time-and-the-menu-bar.md#an-mdi-childs-menu-bar-2026-11-21-4946-sp6)) | 296 px high | 3 | 218 px high | Height 3270 ✓ |
| #4946, project a, with a menu bar | 276 px high | 3 | 198 px high | Height 2970 ✓ |
| Step 2, the second child created | 300 by 197 px | 2 | at 26, 26 | Left 390, Top 390 ✓ |
| Step 9, the third | 300 by 197 px | 2 | at 52, 52 | Left 780, Top 780 ✓ |

**Not measured:**
- the wrap back to 0, 0, at the fourth child here;
- a client area tall enough for k > 3;
- other dpi;
- a child whose `.frm` has a `StartUpPosition`, `Left` or `Top` line, or `Client` lines other than the new-form values
  above;
- `Arrange`, `WindowList` and `AutoShowChildren` False, still (`AutoShowChildren` False is measured since, [below](#a-child-as-the-startup-object-autoshowchildren-false-and-a-child-loaded-under-a-hidden-mdi-form-2026-12-15-5313-make-native-and-p-code-sp6));
- a child's menus with a child maximised;
- a click on a child, as distinct from `SetFocus`;
- a child closing its MDI form from its own code.

**HexIDE, on main at `05739a80b` (2026-12-14).** A run that reaches an MDI child refuses, "Running an MDI child form is
not implemented (#5313)" (`IDE/HexIDE.Runtime/VBLoader.cs:527-528`). #5313's third slice is to host children inside the
MDI form.

## A child as the startup object, AutoShowChildren False, and a child loaded under a hidden MDI form (2026-12-15, #5313, `/make`, native and p-code, SP6)

**The question.** HexIDE refuses three things a real MDI program does: start on a child form, set `AutoShowChildren =
False` in the MDI form's `.frm`, and load a child while the MDI form is loaded and hidden. The sections above load
children only from `Sub Main`, with `AutoShowChildren` True. What does VB6 do in each case?

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code. Each EXE ran on the guest's console, Windows
  10 at 96 dpi. **Native and p-code logged the same lines,** apart from the MDI form's place on the desktop, which
  Windows' default placement moved from run to run. Every `Err.Number` logged was 0.
- **Forms:** part A's `MDIForm1`, with no controls or menus, and the children `Form1`, `Form2` and `Form3`, each as
  part A's `Form1`. Every event of each form logs its name. Load also logs `Me.Visible`, Resize logs `ScaleWidth` and
  `ScaleHeight`, and QueryUnload logs `UnloadMode`.
- **Reads after each step** follow a `DoEvents`. They are `Forms` with each form's `Visible`, then
  `MDIForm1.ActiveForm.Name`, then the forms' `Left`, `Top`, `Width` and `Height`.
- **Nine projects.** qh to qk were built and run after the others, the same way:
  - **qa** has `Startup="Form1"`, the child, and no `Sub Main`. A Timer on Form1 reads once, then unloads MDIForm1.
  - **qb** is qa with `AutoShowChildren = 0 'False` in MDIForm1's `.frm`.
  - **qc** runs `Sub Main`, with `AutoShowChildren = 0` in the `.frm`.
  - **qd** runs `Sub Main`, with `AutoShowChildren` True in the `.frm`, and assigns it with the MDI form shown.
  - **qe** runs `Sub Main`. It loads a child while MDIForm1 is loaded and was never shown, and another while MDIForm1
    is hidden after `Show`.
  - **qh** has MDIForm1 as its startup object, with `AutoShowChildren = 0`. MDIForm1's Load runs `Load Form1`, and a
    Timer on MDIForm1 reads once, shows Form1, then unloads MDIForm1.
  - **qi** runs `Sub Main`, with `AutoShowChildren = 0`. It shows MDIForm1 over a hidden child, hides a child, and
    assigns the property before unloading MDIForm1 and loading it again.
  - **qj** has MDIForm1 as its startup object, with `AutoShowChildren` True. MDIForm1's Load runs `Form1.Show`, then
    `Load Form2`, and a Timer on MDIForm1 reads once, then unloads MDIForm1.
  - **qk** runs `Sub Main`, with `AutoShowChildren` True. MDIForm1's Load runs `Form1.Show` on the first pass and
    `Load Form2` on the second.

### A child as the startup object (qa, qb)

| | Logged, in order |
|---|---|
| qa, at start | **F1 Initialize; MDI Initialize; MDI Load, Visible False; F1 Load, Visible False; MDI Resize, 4500 by 2955; F1 Resize, 3480 by 1590; MDI Activate; F1 Activate** |
| read at the Timer | `Forms`: MDIForm1 then Form1, both visible. ActiveForm Form1. Form1 at 0, 0, 3720 by 2175 |
| `Unload MDIForm1` in the Timer | MDI QueryUnload, UnloadMode 1; F1 QueryUnload, UnloadMode 4; F1 Unload; MDI Unload. After the Timer returned: MDI Terminate, F1 Terminate |
| qb, `AutoShowChildren = 0` | **the same lines.** `MDIForm1.AutoShowChildren` read False |

### AutoShowChildren False in the `.frm` (qc)

| Step | During the statement | After it returned | Reads |
|---|---|---|---|
| 1. `Load Form1`, MDIForm1 not loaded | F1 Initialize; MDI Initialize; MDI Load, Visible False; F1 Load, Visible False | nothing | **MDIForm1 and Form1 both hidden.** ActiveForm Nothing: reading its `Name` raised 91. Form1 at 0, 0, 3720 by 2175. AutoShowChildren False |
| 2. `Form1.Show` | MDI Resize; F1 Resize | MDI Activate; F1 Activate | both visible. ActiveForm Form1 |
| 3. `Load Form2` | F2 Initialize; F2 Load, Visible False | nothing | **Form2 hidden, at 390, 390**, 3720 by 2175. ActiveForm still Form1 |
| 4. `Form2.Visible = True` | F2 Resize | F1 Deactivate; F2 Activate | Form2 visible, still at 390, 390. ActiveForm Form2 |
| 5. `MDIForm1.AutoShowChildren = True` | nothing | nothing | no error. AutoShowChildren True |
| 6. `Load Form3` | F3 Initialize; F3 Load, Visible False; F3 Resize | F2 Deactivate; F3 Activate | Form3 visible, at 780, 780 |
| 7. `Unload MDIForm1` | MDI QueryUnload, UnloadMode 1; F1, F2 and F3 QueryUnload, UnloadMode 4; F1, F2 and F3 Unload; MDI Unload | | `Forms`: 0 |

### AutoShowChildren assigned at run time (qd)

`MDIForm1.Show` first raised MDI Initialize, Load and Resize, then MDI Activate.

| Step | During the statement | After it returned | Reads |
|---|---|---|---|
| 2. `MDIForm1.AutoShowChildren = False` | nothing | nothing | no error. AutoShowChildren False |
| 3. `Load Form1` | F1 Initialize; F1 Load, Visible False | nothing | **Form1 hidden**, at 0, 0, 3720 by 2175. ActiveForm Nothing |
| 4. `MDIForm1.AutoShowChildren = True` | nothing | nothing | AutoShowChildren True |
| 5. `Load Form2` | F2 Initialize; F2 Load, Visible False; F2 Resize | F2 Activate | Form2 visible, at 390, 390. **Form1 still hidden** |
| 6. `Unload MDIForm1` | MDI QueryUnload, UnloadMode 1; F1 QueryUnload, UnloadMode 4; F2 QueryUnload, UnloadMode 4; F1 Unload; F2 Unload; MDI Unload | | `Forms`: 0 |

### A child loaded under a hidden MDI form (qe)

| Step | During the statement | After it returned | Reads |
|---|---|---|---|
| 1. `Load MDIForm1` | MDI Initialize; MDI Load, Visible False | | MDIForm1 hidden |
| 2. `Load Form1` | F1 Initialize; F1 Load, Visible False; **MDI Resize; F1 Resize** | MDI Activate; F1 Activate | **MDIForm1 and Form1 both visible.** ActiveForm Form1. Form1 at 0, 0, 3720 by 2175 |
| 3. `Unload MDIForm1` | MDI QueryUnload, UnloadMode 1; F1 QueryUnload, UnloadMode 4; F1 Unload; MDI Unload | | `Forms`: 0 |
| 4. `MDIForm1.Show` | MDI Load, Visible False (no Initialize); MDI Resize | MDI Activate | MDIForm1 visible |
| 5. `MDIForm1.Hide` | nothing | nothing | MDIForm1 hidden |
| 6. `Form2.Show` | F2 Initialize; F2 Load, Visible False; F2 Resize | F2 Activate | **MDIForm1 visible again, with no MDI Resize or Activate.** Form2 at 0, 0, 3720 by 2175 |
| 7. `Unload MDIForm1` | MDI QueryUnload, UnloadMode 1; F2 QueryUnload, UnloadMode 4; F2 Unload; MDI Unload | | |

After `Sub Main` returned: MDI Terminate, F1 Terminate, F2 Terminate.

### A child shown or loaded in the MDI form's own Load (qj, qk)

| | Logged, in order |
|---|---|
| qj, at start | MDI Initialize; MDI Load, Visible False; and inside that Load, at `Form1.Show`: **F1 Initialize; F1 Load, Visible False; MDI Resize; F1 Resize**; then at `Load Form2`: **F2 Initialize; F2 Load, Visible False; F2 Resize**. After the Load: MDI Activate; F1 Activate; F1 Deactivate; F2 Activate. **No second MDI Resize** |
| read at the Timer | all three visible. ActiveForm Form2. Form1 at 0, 0 and Form2 at 390, 390 |
| qk, `MDIForm1.Show`, its Load running `Form1.Show` | MDI Initialize; MDI Load, Visible False; inside it F1 Initialize; F1 Load; MDI Resize; F1 Resize. After the statement: MDI Activate; F1 Activate. No second MDI Resize |
| qk, `Load MDIForm1` after an unload, its Load running `Load Form2` | MDI Load, Visible False; inside it **F2 Initialize; F2 Load; MDI Resize; F2 Resize**. After the statement: MDI Activate; F2 Activate. **MDIForm1 read visible after `Load MDIForm1`** |
| qk, `MDIForm1.Show` then | nothing |

### An MDI form shown over a hidden child, and `Hide` (qh, qi)

**qh, the MDI form as the startup object, its Load loading Form1:** MDI Initialize; MDI Load, Visible False, and inside
it **F1 Initialize; F1 Load, Visible False**; then MDI Resize and MDI Activate. At the Timer, **Form1 was still hidden**, at
0, 0, 3720 by 2175, and ActiveForm was Nothing. `Form1.Show` then raised F1 Resize during the statement and F1 Activate
after it, with nothing from the MDI form. `Unload MDIForm1` gave MDI QueryUnload, 1; F1 QueryUnload, 4; F1 Unload; MDI
Unload.

**qi:**

| Step | During the statement | After it returned | Reads |
|---|---|---|---|
| 1. `Load Form1`, MDIForm1 not loaded | F1 Initialize; MDI Initialize; MDI Load, Visible False; F1 Load, Visible False | nothing | both hidden |
| 2. `MDIForm1.Show` | MDI Resize | MDI Activate | MDIForm1 visible. **Form1 still hidden.** ActiveForm Nothing |
| 3. `Form1.Show` | F1 Resize | F1 Activate | Form1 visible. ActiveForm Form1 |
| 4. `Form1.Hide` | nothing | nothing | **Form1 hidden, still at 0, 0, 3720 by 2175. ActiveForm Nothing** |
| 5. `Form1.Show` | F1 Resize | **nothing** | Form1 visible. ActiveForm Form1 |
| 6. `MDIForm1.AutoShowChildren = True` | nothing | nothing | |
| 7. `Unload MDIForm1` | MDI QueryUnload, 1; F1 QueryUnload, 4; F1 Unload; MDI Unload | | `Forms`: 0 |
| 8. `Load MDIForm1` | MDI Load, Visible False (no Initialize) | | **AutoShowChildren False**, the `.frm`'s value |
| 9. `Load Form2` | F2 Initialize; F2 Load, Visible False | nothing | **Form2 hidden**, at 0, 0. MDIForm1 hidden |
| 10. `Unload MDIForm1` | MDI QueryUnload, 1; F2 QueryUnload, 4; F2 Unload; MDI Unload | | |

**What the rows show:**
- **A child as the startup object starts as `Form1.Show` does** from `Sub Main` with the MDI form not loaded (part B
  above). Its Initialize comes first, then the MDI form's Initialize and Load, then its own Load, then the two Resizes
  during the start and the two Activates after it. **`AutoShowChildren` False doesn't change that:** the startup child
  is shown.
- **With `AutoShowChildren` False, `Load` doesn't show a child.** It raises the child's Initialize and Load and nothing
  more: no Resize and no Activate, and the child stays hidden. If the MDI form wasn't loaded, it loads hidden too, with
  its Initialize and Load and no Resize. Showing the child then shows both forms. It raises the MDI form's Resize and
  the child's during the statement, and each Activate after it.
- **A hidden child already has its place.** Form1 read 0, 0, 3720 by 2175 while hidden. Form2, the second child
  created, read 390, 390 while hidden, which is the second cascade position in
  [Where a child opens](#where-a-child-opens-fitted-2026-12-14-to-three-measured-sizes-and-tested-on-two-positions),
  and kept it when shown.
- **`Visible = True` on a hidden child** raised its Resize during the statement, then the old active child's
  Deactivate and its Activate.
- **`AutoShowChildren` can be assigned at run time,** False or True, with no error. Each `Load` follows the value at
  that moment. A child loaded while it was False stayed hidden after it went back to True.
- **A hidden child unloads with the MDI form** as a visible one does: QueryUnload with UnloadMode 4, then Unload.
- **Loading a child shows a loaded MDI form that was never shown.** The MDI form's Resize comes after the child's Load
  and before the child's Resize, then each Activate. That is part B's order, less the MDI form's Initialize and Load,
  which had already run.
- **Showing a child shows an MDI form hidden after `Show`,** but raises neither the MDI form's Resize nor its Activate.
  Only the child's events were logged.
- **Showing the MDI form doesn't show a hidden child,** whether the MDI form is the startup object and loaded the child
  in its own Load (qh) or `Sub Main` showed it (qi). Only the MDI form's Resize and Activate were raised. The child then
  needs its own `Show`.
- **`Hide` of a child** raised nothing, left it in its place, and left ActiveForm Nothing, with no other child loaded.
- **Measured, but no rule I'd defend: showing a child again after `Hide`** raised its Resize, as its first `Show` had,
  but no Activate, though ActiveForm read it afterwards. Only one child was loaded.
- **A child shown or loaded in the MDI form's own Load shows the MDI form there,** with `AutoShowChildren` True. The
  MDI form's Resize comes inside its Load, after the child's Load and before the child's Resize, as in part B. The
  MDI form isn't shown again when its Load returns: no second Resize, whether it was the startup object or `Sub Main`
  showed it. A plain `Load MDIForm1` whose Load loads a child leaves the MDI form shown, and a later `MDIForm1.Show`
  raises nothing. The Activates all wait until the Load has returned.
- **An assigned `AutoShowChildren` doesn't survive the MDI form's unload.** Loaded again, the same instance read the
  `.frm`'s False after the program had set True.

**Not measured:**
- `Hide` of a child while another child is shown, and which child is activated then;
- a startup child whose own Load hides or unloads it, or whose MDI form's Load shows another child;
- a child shown in the MDI form's Load that then unloads the MDI form;
- a startup child in a project type other than Standard EXE.

**HexIDE, on main at `0ce7ba785` (2026-12-15).** Each case here is refused, naming #5313:
- **A child as the startup object** refuses before anything runs: "Running an MDI child form is not implemented"
  (`IDE/HexIDE.Runtime/VBLoader.cs:550-551`, called from `IDE/HexIDE.Runtime/VBProgram.cs:136`).
- **`AutoShowChildren = 0` in the `.frm`** is flagged at load (`IDE/HexIDE.Runtime/Serialization/FormDeserializer.cs:1367-1370`)
  and refused when the MDI form runs (`VBLoader.cs:555-556`). Any assignment is refused, True included
  (`IDE/HexIDE.Runtime/Interpreter/FormMembers.cs:164-165`), and a read gives True (`FormMembers.cs:90-91`).
- **A child loaded while the MDI form is loaded and hidden** is refused at the statement (`VBProgram.cs:361-362`).
- **`Hide` of a child** is refused at the statement (`VBProgram.cs:428`).
- **A child shown or loaded in the MDI form's own Load** meets the hidden-parent refusal too. That's read from the code,
  not run: the MDI form counts as loaded before its Load event is raised (`IDE/HexIDE.Runtime/VBWindowContext.cs:654-662`).

### Hiding one of several children, `Visible`, and a minimized child: which child is activated, and the events (2026-12-22, #7256, `/make`, native and p-code, SP6)

**The probe.** h7256, VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-22 (hexide-int). The two builds logged the same lines. Three children under one MDI form, shown in turn from `Sub Main`, with `DoEvents`
after each statement. `Form2` holds a TextBox, so it raises no GotFocus or LostFocus of its own. Each child logs
Activate, Deactivate, Resize, GotFocus and LostFocus. In the table, everything but Resize came after the statement had
returned.

| Statement | Events | `ActiveForm` after |
|---|---|---|
| `Form1.Show`, `Form2.Show`, `Form3.Show` | each its own Resize, then the old one's Deactivate and the new one's Activate | `Form3` |
| **`Form3.Hide`**, active | `Form3` LostFocus, Deactivate; `Form2` Activate | **`Form2`** |
| `Form3.Show` | `Form3` Resize; `Form2` Deactivate; `Form3` Activate, GotFocus | `Form3` |
| **`Form1.Hide`**, not active | none | `Form3` |
| `Form1.Visible = True` | `Form1` Resize; `Form3` LostFocus, Deactivate; `Form1` Activate, GotFocus | `Form1` |
| `Form2.SetFocus` | `Form1` LostFocus, Deactivate; `Form2` Activate | `Form2` |
| `Form2.Visible = False`, active | `Form2` Deactivate; `Form1` Activate, GotFocus | **`Form1`** |
| `Form2.Visible = True` | `Form2` Resize; `Form1` LostFocus, Deactivate; `Form2` Activate | `Form2` |
| `Form1.WindowState = vbMinimized`, not active | `Form1` Resize | `Form2` |
| `Form1.Hide`, minimized | none | `Form2` |
| **`Form1.Show`**, minimized | `Form1` Resize | **`Form2`** still |
| `Form1.WindowState = vbNormal` | `Form1` Resize; `Form2` Deactivate; `Form1` Activate, GotFocus | `Form1` |
| `Form1.Hide`, active | `Form1` LostFocus, Deactivate; `Form2` Activate | `Form2` |
| `Form2.Hide`, active | `Form2` Deactivate; `Form3` Activate, GotFocus | `Form3` |
| **`Form3.Hide`**, the last one visible | `Form3` LostFocus, **and no Deactivate** | Nothing |
| `Form2.SetFocus`, hidden | error 5 | Nothing |
| `Form2.Show` | `Form2` Resize; **`Form3` Deactivate**; `Form2` Activate | `Form2` |

A hidden child kept its `Top` and `WindowState`, and the MDI form's never changed.

**What it shows:**
- **`Visible = False` does what `Hide` does, and `Visible = True` what `Show` does** (scope: the rows above).
- **The child activated was the visible one that had been active most recently** (discriminating:
  `Form2.Visible = False`, active; rules out the last one in load order, which was `Form3`).
- **When no child is left to activate, the hidden one's Deactivate waits** until another child is shown.
- **Showing a minimized child doesn't activate it.** Restoring it does.
