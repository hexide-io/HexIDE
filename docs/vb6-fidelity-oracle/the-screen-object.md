## The Screen object (2026-10-28, #2431)

**The question.** HexIDE refuses `Screen` as a built-in object it does not implement (#871). Real programs reach it
early: they centre a form with `(Screen.Width - Me.Width) / 2`, and they set `Screen.MousePointer = vbHourglass` around
slow work. What does each member give, of what type, and when? What does a write do?

**The probe.** A Sub Main program and four one-statement projects, built native and p-code, run in the guest's console
session on a 1024 x 768 desktop at 96 dpi. Form1 holds Text1 (TabIndex 0) and Command1 (1). The program reads every
member before Form1 is loaded, after `Load`, after `Show`, and after `Unload`. Each read is under
`On Error Resume Next`, logging `TypeName` and the value or the error. Native and p-code logged the same lines. The
probe runner's session, which has no interactive desktop, gave the same values except for ActiveForm and ActiveControl,
which only the console can answer.

| Member | vb6.exe |
|---|---|
| `TypeName(Screen)` | "Screen" |
| `Width`, `Height` | Single 15360 and 11520: the screen in twips |
| `TwipsPerPixelX`, `TwipsPerPixelY` | Single 15 each |
| `MousePointer` | Integer 0 |
| `MouseIcon` | an object, TypeName "Picture", with no icon set |
| `ActiveForm` before a form is shown, after `Load` alone, and after `Unload` | **Nothing**, no error |
| `ActiveControl` with no form in the project at all | **Nothing**, no error |
| `ActiveForm` once Form1 is shown | Form1 |
| `ActiveControl` once Form1 is shown; after `Command1.SetFocus` | Text1; Command1 |
| `ActiveControl` with a form shown that holds only a Label | **Nothing**, no error; `Form1.ActiveControl` too |
| `FontCount` | **Integer**, 154 on this guest |
| `Fonts(0)`, `Fonts(FontCount - 1)` | a String each: "System" first |
| `Fonts(FontCount)`, `Fonts(-1)` | **""**, no error |
| `Fonts(1.5)`, `Fonts(2.5)`; `Fonts("1")` | `Fonts(2)` both, rounded to even; `Fonts(1)` |
| `Fonts(40000)`, `Fonts("abc")`, `Fonts(Null)` | 6, 13, 94 |
| `MouseIcon.Handle` | 0 |
| `Dim s As Screen: Set s = Screen` | compiles and runs: `s.Width` 15360 |

**MousePointer**, each write under `On Error Resume Next`, then a read:

| Written | Err | Reads |
|---|---|---|
| 11, 0, 1, 15, 99 | 0 | the value written |
| 16, -1, 100 | **380** | unchanged |
| 1.6, 2.5, 3.5 | 0 | 2, 2, 4: rounded to even |
| "11", a String | 0 | 11 |
| True | **380**, as -1 | unchanged |
| "abc" | 13 | unchanged |
| Null | not logged: the log line's own `IIf` evaluated `CStr(Null)`, which raised 94 | |
| 32768, 1E+100 | **6** | unchanged |

Throughout, `Form1.MousePointer` read 0: setting the Screen's does not set the form's. A value set stays after the
last form unloads: `Screen.MousePointer = 11`, `Unload Form1`, then a read gives 11.

An active form with nothing that can take the focus gives Nothing for `ActiveControl`, as the form's own
`ActiveControl` does. That was a second probe, the form holding only a Label, run on the console, native and p-code
agreeing.

**Overturned by a third probe, and the first probe's fault.** This entry first said `ActiveControl` is 91 when no form
is active. A third probe, a Sub Main project with no form at all, read `TypeName(Screen.ActiveControl)` right after
`Err.Clear` and got "Nothing" with Err 0. The first probe logged each object read as
`L ... & IIf(o Is Nothing, "", " " & o.Name)`. `IIf` evaluates both arms, so with `o` Nothing, `o.Name` raised 91 and
`On Error Resume Next` skipped the line. The stale 91 was then logged against the read that came next, which was
`ActiveControl`'s. So the missing `ActiveForm` lines are what show `ActiveForm` was Nothing at those three points.
`ActiveControl` after `Load` alone and after `Unload` was not read cleanly, and the third probe's no-form case is the
only clean reading of it with no form active. In the probe runner's session the same defect made the shown-form
`ActiveForm.Caption` row read 91; that row reads "Form1" on the console. The third probe also gave the `FontCount` type,
the index and pointer conversions, and `MouseIcon.Handle`, native and p-code agreeing.

**Writes to the read-only members:**

| Statement | vb6.exe |
|---|---|
| `Screen.Width = 100`, `Screen.FontCount = 1` | compile error **"Can't assign to read-only property"** |
| the same through `Set s = Screen`: `s.Width = 100`, `s.FontCount = 1` | **382** "'Width' property cannot be set at run time", and FontCount's |
| `s.TwipsPerPixelX = 1` | **383** "'TwipsPerPixelX' property is read-only" |
| `Set s.ActiveForm = Nothing` | 382 |
| `s.NoSuch = 1`, `v = s.NoSuch` | 438 |
| `Set Screen = Nothing` | the build wrote no log line, success or failure; not measured further |

### Which fonts `Screen.Fonts` lists, and in what order (2026-12-12, #6818, `/make`, native and p-code, SP6)

**The question.** The first table on this page measured `FontCount` 154 on this guest. Which fonts are those, and in
what order? HexIDE gives 3, so a program that fills a list from `Screen.Fonts` and then sets `ListIndex = 5` stops
with 380. The count depends on the machine, so what can a test compare against?

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, run on the guest's console. Both builds logged every row
  identically.
- **The form:** one ComboBox with Style 2, Dropdown List. The form is the startup object, and its `Form_Load` ran each
  row under `On Error Resume Next`.
- **The enumeration:** Module1 declares `EnumFontFamiliesA`, `GetDC` and `ReleaseDC`. Its callback counts each call,
  sorts it by the `FontType` bits for raster (1) and TrueType (4), and copies the name from the `lfFaceName` of the
  `ENUMLOGFONT` it is passed. `Form_Load` calls `EnumFontFamilies(GetDC(0), vbNullString, AddressOf FamProc, 0)`, then
  compares each `Screen.Fonts(i)` with the i-th name.

| Row | VB6 |
|---|---|
| `Screen.FontCount` | 154 |
| `Combo1.ListCount` after `Combo1.AddItem Screen.Fonts(i)` for each i | 154 |
| `Combo1.ListIndex = 5`, read back | 5 |
| `EnumFontFamilies` with no family name, on the screen's DC: calls | 154: 7 raster, 144 TrueType, 3 with neither bit |
| `Screen.Fonts(i)` compared with the i-th name the enumeration gave | **equal for all 154** |
| sorted, comparing each name with the next by `StrComp`, text and binary | **no** under both: "System", "Terminal" and "Fixedsys" come first |
| names equal to the next under text comparison | 0 |
| names starting "@" | 26 |
| `Screen.Fonts(FontCount)`, `Screen.Fonts(-1)` | "", no error, as the first table found |
| `Printer.FontCount`, on the guest's default printer | 147 |

So on this guest, `Screen.Fonts` is the list `EnumFontFamilies` gives for the screen's DC with no family name: one name
per family, raster and TrueType alike, including the "@" names, in enumeration order and not sorted (scope: the rows
above). A test of HexIDE's list can compare against the host's own font families rather than a fixed count.

**Not measured:** a font installed or removed while the program runs; whether the list is read once or on each
access; `Printer.Fonts` against the printer's DC.
