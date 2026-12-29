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

## What a child may do in its own events, a minimized neighbour, and an unload (2026-12-22, #7744, #7748, `/make`, native and p-code, SP6)

**The questions.** The section on hiding a child left these open: `Hide` and `Visible` inside the child's own events, hiding
the last visible child beside a minimized one, and unloading a child whose `Deactivate` is still waiting.

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on
2026-12-22 (hexide-int). The two builds logged the same lines. One project for each row, from `Sub Main`, with two
`DoEvents` after each statement unless the row says otherwise. No child holds a control. "Then" lists what ran at the
`DoEvents`, after the statement returned.

**Inside its own event, a child may hide or show itself, and nothing raises an error:**

| `Form1`'s event | Statement in it | What ran |
|---|---|---|
| Load, from `Form1.Show` | `Me.Hide`, or `Me.Visible = False` | nothing for it; `Show` carries on, and `Form1` ends visible and active |
| Load | `Me.Visible = True` | `Form1` Resize inside the assignment, and none later |
| Resize, from the first `Show` | `Me.Hide`, or `Me.Visible = False` | **`Form1` ends visible,** with a second Resize during `Show`. Then `Form1` is activated, `Form2`, and `Form1` again, each with its Deactivate and focus events |
| Resize | `Me.Visible = True` | nothing |
| Activate | `Me.Hide`, or `Me.Visible = False` | `Form1` GotFocus, LostFocus, Deactivate; `Form2` Activate, GotFocus. `Form1` ends hidden |
| Activate | `Me.Visible = True` | nothing |
| Deactivate, as `Form2` is shown | `Me.Hide`, or `Me.Visible = False` | `Form1` ends hidden; `Form2` Activate, GotFocus as usual |
| Deactivate, after `Form1.Hide` | `Me.Visible = True` | `Form1` Resize inside the assignment. Then `Form2` Activate, GotFocus, LostFocus, Deactivate; `Form1` Activate, GotFocus. `Form1` ends visible and active |

**Hiding the last visible child beside a minimized one makes the minimized one active:**

| Statement | Then | `ActiveForm` |
|---|---|---|
| `Form2.Hide`, with `Form1` minimized | `Form2` LostFocus, Deactivate; **`Form1` Activate, and no GotFocus** | `Form1` |
| `Form2.Show` | `Form2` Resize during it; `Form1` Deactivate, with no LostFocus; `Form2` Activate, GotFocus | `Form2` |
| `Form2.Hide`, then `Form1.WindowState = vbNormal` | `Form1` Resize during the assignment, then `Form1` GotFocus | `Form1` |
| `Form3.Hide`, with `Form1` minimized first and `Form2` second | `Form3` LostFocus, Deactivate; **`Form1`** Activate | `Form1` |

- **Of several minimized children, the one minimized first is activated.** Four projects agreed. Minimized in the order 1, 2,
  hiding `Form3` activated `Form1`; in the order 2, 1, `Form2`. In the order 3, 1, 2, hiding the active child each time
  activated `Form3`, then `Form1`, then `Form2`.
- **It isn't the one active most recently** (discriminating: `Form2` was active after `Form1`, and `Form1` was still
  chosen). Among children that aren't minimized, the most recent one is, as in the section above.

**An unload drops the waiting `Deactivate`:**

| Steps | What ran |
|---|---|
| `Form1` hidden, the only child; `Unload Form1`; `Form2.Show` | `Form1` QueryUnload, Unload; `Form2` Activate, GotFocus. **No `Form1` Deactivate** |
| `Form1` and `Form2` hidden, `Form2` last; `Unload Form1`; `Form1.Show` | `Form2` Deactivate; `Form1` Activate, GotFocus |
| `Form1` hidden, the only child; `Unload MDIForm1` | `MDIForm1` QueryUnload, mode 1; `Form1` QueryUnload, mode 4, Unload; `MDIForm1` Unload. No Deactivate |
| the same, by `WM_CLOSE` | the same, with `MDIForm1` QueryUnload, mode 0 |

**An unload also drops a `Deactivate` that is only queued** (#7748). `Form1` was active; then, with no `DoEvents` between them:

| Statements | What ran at the `DoEvents` |
|---|---|
| `Form2.Show`, `Unload Form1` | `Form2` Activate, GotFocus |
| `Form2.Show`, `Unload Form1`, `Form1.Show`, `Form1.Caption = "fresh"` | `Form2` Activate, GotFocus, LostFocus, Deactivate; `Form1` Activate, GotFocus. The caption stayed "fresh" |

- Both gave the same with **two ordinary forms,** and with `Form1` hidden first.
- So `Form1`'s LostFocus and Deactivate never ran, in the old form or the reloaded one.

## A child's place, size and state (2026-12-22, `/make`, native and p-code, SP6)

**The probe.** As above. The MDI form has no menu, and reads `ScaleWidth` 8940 and `ScaleHeight` 5940. A child is
sizable, and first shows at 0, 0, 6990 by 3990.

**`Left`, `Top`, `Width`, `Height` and `Move` work on a child as on an ordinary form,** measured from the workspace's corner:

| Statement | Reads after | Resize |
|---|---|---|
| `Left = 300`, `Top = 200` | 300, 200 | none |
| `Left = 307` | 307 | none |
| `Width = 3000` | 3000; `ScaleWidth` 2760 | one, during it |
| `Height = 2400` | 2400; `ScaleHeight` 1815 | one, during it |
| `Move 100, 150`; `Move 500` | 100, 150; then 500, 150's `Top` kept | none |
| `Move 60, 75, 2000, 1800` | 60, 75, **2040**, 1800 | one, during it |
| `Move 0, 0, 2620, 1905` | 0, 0, 2620, 1905; scale 2385 by 1320 | one, during it |
| `Width = 100` | **2040** | one |
| `Height = 100` | **585**; `ScaleHeight` 0 | one |
| `Width = -10` | error 380 | none |

- **Hidden, the same.** `Left = 300` and `Width = 2500` on a hidden child took effect, and `Width` raised Resize.
- **A child past the workspace's edge brings a scroll bar,** and the MDI form's scale loses 255: `Left = 8000` or
  `Left = -500` gave `ScaleHeight` 5685, and `Top = 5000` gave `ScaleWidth` 8685. The MDI form raised no Resize.
- **Minimized or maximized, each of them is error 384,** "A form can't be moved or sized while minimized or maximized".
- **In the child's own Load,** `Left` and `Top` took effect with no event. `Move` with a size raised one Resize there, and
  `Width` then `Height` raised two. The Show's own Resize followed.

**Minimized,** the child read 0, 5520, 2400 by 420, with a scale of 0 by 0, and raised one Resize each way.

**Maximized** (`WindowState = vbMaximized`):

| | |
|---|---|
| the events, during the assignment | child Resize, MDI form Resize, child Resize |
| the child | `WindowState` 2; -120, -465, 9180 by 6225; scale 8940 by 5640 |
| the MDI form | `ScaleHeight` 5640, 300 less, though it has no menu; `Caption` reads **"MDIForm1 - [Form1]"** |
| back to `vbNormal` | MDI form Resize, child Resize; the old place, size and caption |

**With a menu, the MDI form's scale doesn't change.** With a menu on the MDI form, or on both it and the child, the same MDI
form read a `ScaleHeight` of 5640 before and after, and maximizing the child raised only the child's Resize.

**The MDI form's `Caption`** while its child is maximized:

| Statement | `MDIForm1.Caption` reads |
|---|---|
| `MDIForm1.Caption = "Main"` | "Main - [Form1]" |
| `Form1.Caption = ""` | "Main" |
| `Form1.Caption = "Doc"` | "Main - [Doc]" |
| the child restored, hidden or unloaded | "Main" |

- **Hiding the only child while it's maximized** raised its Resize during the statement, then its LostFocus, and no Deactivate. It
  read 0, 0 and its normal size while hidden. `Show` maximized it again.

**While one child is maximized, whichever child is active is the maximized one:**

| Statement, `Form2` maximized and `Form1` normal | During it | Then |
|---|---|---|
| `Form1.SetFocus` | `Form2` Resize, `Form1` Resize | `Form2` LostFocus, Deactivate; `Form1` Activate, GotFocus. `Form1` reads `WindowState` 2 and `Form2` 0 |
| `Form2.Hide`, `Form2` active | `Form2` Resize, `Form1` Resize | the same order |
| `Form2.Show`, hidden | `Form1` Resize, `Form2` Resize | `Form1` LostFocus, Deactivate; `Form2` Activate, GotFocus |
| `Unload Form2`, `Form2` active | QueryUnload, Unload, `Form1` Resize | `Form1` Activate, GotFocus |
| `Form2.Show`, not loaded | `Form2` Load, `Form1` Resize, `Form2` Resize | as above |
| `Form1.WindowState = vbMinimized`, not active | `Form1` Resize | `Form2` stays maximized |

- **A child first shown while another is maximized** took 7380 by 4080 when it was restored later, not 6990 by 3990.
- **Resizing the MDI form** with a child maximized raised the child's Resize first, then the MDI form's.
- **`WindowState` assigned in the child's Load,** or saved in its file, takes effect at Show. Saved or assigned as
  minimized, the child is activated with no GotFocus.

**`Show vbModal` on a child is error 404,** "MDI child forms cannot be shown modally". The child was shown all the same.

**A child saved with `StartUpPosition` 1, 2 or 3 doesn't load in VB6:** "Property StartUpPosition in Form1 could not be
set". With 0 it does.

## `Arrange` (2026-12-22, `/make`, native and p-code, SP6)

Three children, `Form3` active, in a workspace of 8940 by 5940. All events ran during the statement, and `ActiveForm`
didn't change.

| Statement | `Form1` | `Form2` | `Form3` | Resize order |
|---|---|---|---|---|
| shown | 0, 0, 6990 by 3990 | 390, 390 | 780, 780 | |
| `Arrange vbTileHorizontal` (1) | 0, 3960, 8940 by 1980 | 0, 1980 | 0, 0 | 3, 2, 1 |
| `Arrange vbTileVertical` (2) | 5940, 0, 2970 by 5940 | 2970, 0 | 0, 0 | 3, 2, 1 |
| `Arrange vbCascade` (0) | 0, 0, 6990 by 3990 | 390, 390 | 780, 780 | 1, 2, 3 |

**With `Form1` minimized,** it kept its place at 0, 5520, and the other two shared what was above it:

| Statement | `Form2` | `Form3` | Resize order |
|---|---|---|---|
| `Arrange vbArrangeIcons` (3) | unchanged | unchanged | none |
| 1 | 0, 2760, 8940 by 2760 | 0, 0 | 3, 2 |
| 2 | 4470, 0, 4470 by 5520 | 0, 0 | 3, 2 |
| 0 | 0, 0, 7380 by 3960 | 390, 390 | 2, 3 |
| 4, or -1 | error 5 | | |

- **Tiling puts the active child first,** at the top or on the left, and the one before it next.

## A child that cancels the MDI form's unload (2026-12-22, `/make`, native and p-code, SP6)

`Form1` and `Form2` are loaded, in that order. `Unload MDIForm1` and `WM_CLOSE` gave the same events, with
`MDIForm1` QueryUnload in mode 1 and 0.

| Who sets `Cancel` | What ran | Still loaded |
|---|---|---|
| `Form1` QueryUnload | `MDIForm1` QueryUnload, `Form1` QueryUnload | all three |
| `Form2` QueryUnload | those, then `Form2` QueryUnload | all three |
| `Form1` Unload | all three QueryUnloads, `Form1` Unload | all three |
| `Form2` Unload | those, then `Form2` Unload | `MDIForm1` and `Form2`; **`Form1` is gone** |
| `MDIForm1` QueryUnload | only that | both |
| `MDIForm1` Unload | every event, `Form1` Unload included | **only `MDIForm1`** |

- **None of them raised an error,** and a second unload ran in full.
- **`Unload Form1` cancelled by `Form1` itself,** in either event, left it loaded and active.

### Move on a child with odd or bad arguments (2026-12-23, #7839, `/make`, native and p-code, SP6)

**The question.** Do `Move`'s argument errors on an MDI child match an ordinary form's ([A form's Move](a-forms-move.md))?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-23 (hexide-int). The two builds logged the same lines. Before each statement the child was put at 300, 300, 4500 by 3000. Every statement ran on `Form1` and on `o`, an Object holding it, with the child shown, hidden and minimized. **Hidden gave the same as shown in every row.** An error left the child where it was, with no Resize.

| Statement | `Form1.` | `o.`, where it differs | Left, Top, Width by Height | Resizes | Minimized, `Form1.` | Minimized, `o.` |
|---|---|---|---|---|---|---|
| `Move 600` | none |  | 600, 300, 4500 by 3000 | 0 | 384 |  |
| `Move 600, 900` | none |  | 600, 900, 4500 by 3000 | 0 | 384 |  |
| `Move 600, 900, 3000, 2400` | none |  | 600, 900, 3000 by 2400 | 1 | 384 |  |
| `Move 600, 900, -10, 2400` | 5 |  | 300, 300, 4500 by 3000 | 0 | 384 |  |
| `Move 600, 900, 3000, -10` | 5 |  | 300, 300, 4500 by 3000 | 0 | 384 |  |
| `Move 600, 900, 0, 0` | none |  | 600, 900, 2040 by 585 | 1 | 384 |  |
| `Move 600.5, 900.5, 3000.5, 2400.5` | none |  | 600, 900, 3000 by 2400 | 1 | 384 |  |
| `Move "600", "900"` | none |  | 600, 900, 4500 by 3000 | 0 | 384 |  |
| `Move "x"` | 13 |  | 300, 300, 4500 by 3000 | 0 | 13 |  |
| `Move 3E+9` | 6 |  | 300, 300, 4500 by 3000 | 0 | 384 |  |
| `Move 600, 900, 3E+9` | 6 |  | 300, 300, 4500 by 3000 | 0 | 384 |  |
| `Move Null` | 94 | 13 | 300, 300, 4500 by 3000 | 0 | 94 | 13 |
| `Move 600, Null` | 13 |  | 300, 300, 4500 by 3000 | 0 | -2147352571 | 13 |
| `Move Empty` | none |  | 0, 300, 4500 by 3000 | 0 | 384 |  |
| `Move True, 900` | none |  | -1, 900, 4500 by 3000 | 0 | 384 |  |
| `Move 600, , 3000` | 448 |  | 300, 300, 4500 by 3000 | 0 | -2147352572 | 448 |
| `Move 600, 900, , 2400` | 448 |  | 300, 300, 4500 by 3000 | 0 | -2147352572 | 448 |
| `Move -600, -900` | none |  | -600, -900, 4500 by 3000 | 0 | 384 |  |
| `Move 600, 900, 4500, 3000` | none |  | 600, 900, 4500 by 3000 | 0 | 384 |  |
| `Move Left:=600, Top:=900` | none |  | 600, 900, 4500 by 3000 | 0 | 384 |  |
| `Left = Null` | 94 |  | 300, 300, 4500 by 3000 | 0 | 94 |  |
| `Width = -10` | 380 |  | 300, 300, 4500 by 3000 | 0 | 384 |  |
| `Left = 3E+9` | 6 |  | 300, 300, 4500 by 3000 | 0 | 6 |  |
| `Left = "x"` | 13 |  | 300, 300, 4500 by 3000 | 0 | 13 |  |

Through the Object, `o.Move` with nothing and with five arguments are both error 450, minimized too.

Built alone, `Form1.Move`, `Form1.Move , 900` and `Form1.Move Width:=3000` are the compile error "Argument not optional", and `Form1.Move 1, 2, 3, 4, 5` is "Wrong number of arguments or invalid property assignment".

- **The errors are an ordinary form's:** 5 for a negative size, 6 past a Long, 13 and 94 for a wrong type, 448 for a gap.
- **`Move Null` is 94 on `Form1` and 13 through an Object.**
- **Minimized, a wrong type comes before 384, and a bad size or a value past a Long doesn't.** `Left = 3E+9` is 6 even so.
- **Minimized and early-bound, `Move 600, Null` and the two with a gap give raw numbers,** -2147352571 and -2147352572, with 384's text left over from before. Through an Object they are 13 and 448.

## An MDI child of each BorderStyle, sized from code (2026-12-23, #7839, `/make`, native and p-code, SP6)

**The question.** Does an MDI child with a fixed border, or none, have the sizable one's frame and smallest size? When does a size count as changed, and when does a child bring scroll bars?

**The probe.** VB6 SP6 `/make`, as native code and as p-code, each EXE run unelevated on the Win10 guest's console on 2026-12-23 (hexide-int). The two builds logged the same lines. An MDI form with a scale of 8940 by 5940, and six children, one of each `BorderStyle`, each saved with `ClientWidth` 4500 and `ClientHeight` 3000.

| Statement | None (0) | Fixed (1, 3 and 4) | Sizable (2) | Sizable ToolWindow (5) |
|---|---|---|---|---|
| as shown | 4500 x 3000, scale 4500 x 3000, Resize | 4590 x 3435, scale 4500 x 3000, Resize | 6990 x 3990, scale 6750 x 3405, Resize | 6990 x 3990, scale 6750 x 3405, Resize |
| `Width = 3000` | 3000 x 3000, scale 3000 x 3000, Resize | 3000 x 3435, scale 2910 x 3000, Resize | 3000 x 3990, scale 2760 x 3405, Resize | 3000 x 3990, scale 2760 x 3405, Resize |
| `Height = 2400` | 3000 x 2400, scale 3000 x 2400, Resize | 3000 x 2400, scale 2910 x 1965, Resize | 3000 x 2400, scale 2760 x 1815, Resize | 3000 x 2400, scale 2760 x 1815, Resize |
| `Width = 100` | 100 x 2400, scale 105 x 2400, Resize | 100 x 2400, scale 15 x 1965, Resize | 2040 x 2400, scale 1800 x 1815, Resize | 630 x 2400, scale 390 x 1815, Resize |
| `Height = 100` | 100 x 100, scale 105 x 105, Resize | 100 x 100, scale 15 x 0, Resize | 2040 x 585, scale 1800 x 0, Resize | 630 x 585, scale 390 x 0, Resize |
| `Move 0, 0, 3000, 2400` | 3000 x 2400, scale 3000 x 2400, Resize | 3000 x 2400, scale 2910 x 1965, Resize | 3000 x 2400, scale 2760 x 1815, Resize | 3000 x 2400, scale 2760 x 1815, Resize |
| `Move 0, 0, 100, 100` | 100 x 100, scale 105 x 105, Resize | 100 x 100, scale 15 x 0, Resize | 2040 x 585, scale 1800 x 0, Resize | 630 x 585, scale 390 x 0, Resize |
| `Move 0, 0, 0, 0` | 0 x 0, scale 0 x 0, Resize | 0 x 0, scale 0 x 0, Resize | 2040 x 585, scale 1800 x 0 | 630 x 585, scale 390 x 0 |
| `Move 0, 0, 2620, 1905` | 2620 x 1905, scale 2625 x 1905, Resize | 2620 x 1905, scale 2535 x 1470, Resize | 2620 x 1905, scale 2385 x 1320, Resize | 2620 x 1905, scale 2385 x 1320, Resize |
| `Move 0, 0, 2627, 1907` | 2627 x 1907, scale 2625 x 1905 | 2627 x 1907, scale 2535 x 1470 | 2627 x 1907, scale 2385 x 1320 | 2627 x 1907, scale 2385 x 1320 |
| hidden, Move 0, 0, 100, 100 | 100 x 100, scale 105 x 105, Resize | 100 x 100, scale 15 x 0, Resize | 2040 x 585, scale 1800 x 0, Resize | 630 x 585, scale 390 x 0, Resize |
| hidden, Move 0, 0, 3000, 2400 | 3000 x 2400, scale 3000 x 2400, Resize | 3000 x 2400, scale 2910 x 1965, Resize | 3000 x 2400, scale 2760 x 1815, Resize | 3000 x 2400, scale 2760 x 1815, Resize |

- **The frame** adds nothing with no border, 90 by 435 twips with a fixed one, and 240 by 585 with a sizable one.
- **Only the sizable ones open at the MDI form's size.** The others keep the size they were saved with.
- **Only the sizable ones have a smallest size:** 2040 by 585, and 630 by 585 for the tool window.
- **A size counts in whole pixels.** 2627 by 1907 after 2620 by 1905 read back as assigned, and raised no Resize. `Width = Width`, `Height = Height` and a Move to the place and size it has raised none on any of the six.

**A child that just fits.** `Move 0, 0, MDIForm1.ScaleWidth, MDIForm1.ScaleHeight` brought no scroll bar, nor did a width 7 twips greater. 8 twips greater did, and so did a `Left` of -8, where -7 didn't. The MDI form's scale changed only after the next `DoEvents`.

**An MDI form saved with a client of 9010 by 6010 twips** read a scale of 8955 by 5955, so its client was 601 by 401 pixels. Its sizable children opened at 7005 by 4005, with a scale of 6765 by 3420, and the just-fits rows gave the same as above.

**Null in `Move`:** as a second, third or fourth argument it's error 13, early-bound and through an Object, shown and minimized. As the first it's 94 early-bound, and 13 through an Object.

**Measured, but no rule I'd defend:** each child was shown, hidden and unloaded before the next, and the six opened at 0, 780, 1560, 0, 780 and 1560, two steps of the usual 390 apart.

## Tab in a child (2026-12-28, #9142, `/make`, native, SP6)

**The probe.** An MDI form and a child with three controls, in one program three text boxes and in another a text box, a button and a list. Real keys from outside, on the Win10 guest's
desktop (sw63): a letter, then Tab or Shift+Tab, five letters in all. The events of all controls are written to a file.

| Keys | The control that hears each letter |
|---|---|
| Tab between the letters | 1st, 2nd, 3rd, **1st**, 2nd |
| Shift+Tab between the letters | 1st, 3rd, 2nd, **1st**, 3rd |

- **Tab goes round inside the child,** as it does in a form that isn't one. The other children and the MDI form's own controls aren't in its order.
- **In a child whose only control is a text box,** Tab leaves the focus there and raises KeyDown 9 and KeyPress 9, with no KeyUp. That was measured with a second child open.

## A child's later `Resize`, and an unload beside a minimized child (2026-12-25, #7744, `/make`, native and p-code, SP6)

**The questions.** The section above has `Hide` in the `Resize` of a child's first `Show`. What of a later `Resize`, and `Visible = True` in the `Resize` of a child that is hidden? And who becomes active when the last visible child is unloaded, not hidden, beside a
minimized one?

**The probe.** VB6 SP6 (6.00.9782), `/make` as native code and as p-code, each EXE run unelevated on a Windows 10 guest's console on
2026-12-25 (hexide-vb6), en-GB, one project for each row, from `Sub Main`, with two `DoEvents` after each statement. `Form1` and `Form2` are
children of one MDI form, with no controls. Native and p-code logged the same lines.

| Steps | What ran |
|---|---|
| `Form1` active beside `Form2`; `Form1.Width = 2500`, with `Me.Hide` or `Me.Visible = False` in its `Resize` | **`Form1` is hidden, for good.** `Form1` LostFocus, Deactivate; `Form2` Activate, GotFocus |
| `Form1` hidden beside `Form2`; `Form1.Width = 2500`, with `Me.Visible = True` in its `Resize` | a second `Form1` Resize inside the assignment. Then `Form2` LostFocus, Deactivate; `Form1` Activate, GotFocus. `Form1` ends visible and active |
| `Form1` minimized, `Form2` active; `Unload Form2` | `Form2` Unload; **`Form1` Activate, and no GotFocus.** `ActiveForm` is `Form1` |
| then `Form1.WindowState = 0` | `Form1` Resize, GotFocus |
| `Form1` minimized first, then `Form2`; `Form3` active; `Unload Form3` | `Form3` Unload; **`Form1`** Activate |

- **A later `Resize` isn't like the first `Show`'s.** There the child ended visible. Here the hide holds. (discriminating: the first row beside the section above's third)
- **Unloading the last visible child goes as hiding it does:** the child minimized first is activated, and has no GotFocus until it's restored. The unloaded one had no Deactivate.

**Not measured:** the same with `Form_Resize` run by the person dragging an edge; a maximized child.
