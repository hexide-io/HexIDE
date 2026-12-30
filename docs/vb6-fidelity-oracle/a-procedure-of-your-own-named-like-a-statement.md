## A procedure of your own named like a statement, such as `Kill` or `Load` (2026-12-25, #8845, `/make`, native and p-code, SP6)

**The question.** A program has its own `Sub Kill`, `Sub Load` or `Sub SendKeys`. Which one does a bare `Kill "x"` call?

**The probe.** VB6 SP6 `/make`, each EXE run on the Win10 guest on 2026-12-25 (hexide-vb6). 28 names, each as a `Public Sub` in four places: in the class, the module or the form that calls it, and in another module. 112 programs. Native code and p-code agree.

**The program's own procedure is called, in all four places,** for these names:

- statements: `AppActivate`, `Beep`, `ChDir`, `ChDrive`, `DeleteSetting`, `FileCopy`, `Kill`, `Load`, `MkDir`, `Randomize`, `Reset`, `RmDir`, `SavePicture`, `SaveSetting`, `SendKeys`, `SetAttr`, `Unload`
- functions called as statements: `Shell`, `MsgBox`, `Environ`

**VB6 won't compile a procedure or a call with these names,** in any of the four: `Erase`, `Stop`, `End`, `LSet`, `Mid`, `Let`, `Option`, `DoEvents`. For most the message is "Expected: identifier". Further names, each tried in a class alone:

| Name | VB6 |
|---|---|
| `Date`, `Seek`, `Lock`, `Close`, `Print`, `Write`, `Len`, `CStr` | "Expected: identifier" |
| `Name`, `Width` | the Sub may be declared, but `Name` or `Width 5` alone is "Syntax error". `Me.Name` calls it |
| `Error` | the Sub may be declared. `Error 5` raises error 5, and `Me.Error 5` calls it |
| `Left`, `Format`, `Trim`, `Now`, as Functions | the class's own is called |
| `Refresh`, `Show`, `Clear`, `Add` | called |

- **So `Kill`, `Load` and the others above aren't reserved words.** They are names in VB6's libraries, and the program's names come first. (discriminating: `Kill "zz.zz"` with no such file calls the Sub and raises nothing, where the library's raises 53)

**HexIDE** ran the built-in statement for a bare call, and calls the program's own since #8845.

### With other arguments, and what else may have the name (2026-12-26, `/make`, native and p-code, SP6)

**The probe.** 37 programs, native code and p-code alike. The first seven have all 17 statements' names as Subs with five `Optional` parameters.

- **The own Sub is called with any number of arguments,** also with one that VB6's statement couldn't have: `Load`, `Kill "zz.zz", 5`, `Reset 1, 2, 3, 4, 5`,
  `ChDir b:=2, a:=1` and `MkDir 1, , 3`, alone in a line and after `If True Then`.
- **They're ordinary calls:** a variable or an array's element is given ByRef, so the Sub can write to it, and `Kill (v)` gives a copy. A Function of the name may
  be called as a statement as well.
- **A module's own comes before another module's Public one.** Two Public ones in other modules are "Ambiguous name detected: Kill".
- **On a form and in a UserControl** its own is called, and another module's Public one if it has none. `Unload Me` beside an own `Sub Unload` calls that, and the
  form stays.
- **A `Declare` of the name counts as the program's own,** Private in the module or Public in another: `Kill "zz.zz"` with `Declare Sub Kill Lib "hxnodll"` is 53, "File not
  found: hxnodll". A Private one in another module doesn't count.

| What else has the name `Kill` | `Kill "zz.zz"` |
|---|---|
| a Private Sub, or a Private `Declare`, in another module | VB6's own: 53, "File not found" |
| an Event of the class, a Type, a class | VB6's own |
| a variable of the module, a Public one of another module or of the class, a Const, an Enum's member | "Expected procedure, not variable" |
| a local variable, a parameter | "Expected Sub, Function, or Property" |
| a Property, with Get or with Let alone | "Invalid use of property" |
| a module | "Expected variable or procedure, not module" |

All but the first two rows are compile errors.

### VB6's own by `VBA.` and by `Call`, and the names as labels (2026-12-26, `/make`, native and p-code, SP6)

**The probe.** 122 programs, native code and p-code alike. Those that change something looked at the file, the folder or the setting afterwards.

- **`VBA.Kill f`, `VBA.FileSystem.Kill f`, `Call Kill(f)`, `Call VBA.Kill(f)`: all do what `Kill f` does,** for the 14 names of the `VBA` library. So does the
  module alone, `FileSystem.Kill f`, `Math.Randomize 5`, `Interaction.Beep` and `Interaction.SaveSetting …`. `Strings.Kill f` is "Method or data member not found".
  So a wrapper works: `Sub Kill(ByVal f As String)` with `VBA.Kill f` in it is called for `Kill "a.txt"`, and the file is gone.
- **`Load`, `Unload` and `SavePicture` are the `VB` library's:** `VB.Load Form1`, `VB.Global.Load Form1` and `Call Load(Form1)` work, and so do they with a
  control array's element. `VBA.Load Form1` and `VB.SaveSetting …` are "Method or data member not found", and `Global.Load Form1` is "Syntax error".
- **They aren't functions:** `x = Kill("zz.zz")` and `x = SaveSetting(…)` without a Function of the name are "Expected Function or variable".
- **In brackets, an object is its value:** `Kill (v)` with an own `Sub Kill(x)` gives it the default member's value, and 450 for a Collection, as `Foo (v)` does.
- **A control of the name** on the form is "Invalid use of property": a button `Unload`, and `Unload Me`. So is a form of the name, for any module of the project.
- **A Public Enum of the name** in another module is "Expected variable or procedure, not enum type".
- **A class of the name isn't in the way,** but what stands beside it is: with a class `Kill` and `Dim Kill As String` it's "Expected procedure, not variable".
- **What this procedure can't see isn't in the way either:** another module's Private variable, constant, Enum's member or property of the name, another procedure's local
  variable, parameter or label, a Type's field, a class's Public member, a control on another form. VB6's own statement runs beside each of them.

| With another number of arguments, and no procedure of the name | VB6 |
|---|---|
| too few: `Load`, `VBA.Kill`, `Call Kill`, `FileCopy "a"`, `FileCopy , "b"`, `SaveSetting "a", "b", "c"` | "Argument not optional" |
| too many: `Kill "a", 5`, `Beep 1`, `Reset 5`, `Randomize 1, 2`, `Call Kill("a", 5)` | "Wrong number of arguments or invalid property assignment" |
| a comma at the end: `Kill ,`, `FileCopy "a",`, `Randomize ,` | "Syntax error" |
| a wrong type: `SavePicture 1`, `Load 1, 2`, `Unload 1, 2` | "Type mismatch" |
| `DeleteSetting "a", , "k"` | builds, and raises 5 |

**At a line's start and with a colon, 16 of the 17 are labels,** also beside an own procedure of the name: `MkDir:` can be reached by `GoTo MkDir` and
`On Error GoTo MkDir`, and `Unload: x = 1` calls nothing. **`Randomize:` isn't:** it's the statement, or a call of the own `Sub Randomize`, and `GoTo Randomize` is
"Label not defined".

**HexIDE** has all of this since #8845, but for these: a wrong type is "Argument not optional" or "Wrong number of arguments" there, `DeleteSetting "a", , "k"` is refused, and named arguments,
`Kill PathName:=f`, are too (#7723). `x = SaveSetting(…)`, which VB6 doesn't build, saves the setting.

## A name of your own in front of a member of VBA's modules: `FileSystem.Kill`, `Math.Randomize` (2026-12-30, `/make`, native and p-code, SP6)

**The question.** `FileSystem.Kill f` deletes a file, with the name of VBA's module in front. What does it do in a program that has a `FileSystem` of its own, such as a Function that returns an object with a `Kill`?

**The probe:** VB6 SP6 (6.00.9782), 62 small programs, 223 rows, native and p-code alike. A class `Disk` had `Kill`, `MkDir`, `GetAttr`, `Beep`, `Randomize`, `Sqr`, `UCase`, `Year` and `Environ`, each writing down that it ran. Each program had one thing called `FileSystem`, `Math`, `Interaction`, `Strings` or `DateTime`. A row wrote a file, ran one statement, and looked whether the file was still there.

| What the program calls `FileSystem` | `FileSystem.Kill f` |
|---|---|
| nothing | the library's: the file is gone |
| a Function or Property Get `As Disk`, in the same module or another one; one `As Object`; one with an Optional argument | **the class's: the file stays** |
| a Public variable, in the same module or another one; a Private one of the same module; a local variable; a parameter | the class's |
| a standard module or a form with a `Public Sub Kill` | that one's |
| a Private Function in another module | the library's |
| **a class, or a `Type`** | **the library's** |
| a class, and a Public variable of the same name | the variable's |
| a module without a `Kill`; a Function whose class has none; an `Enum` | doesn't compile: "Method or data member not found" |
| a Function `As Object`, whose class has none | error 438, and the file stays |
| a Function `As Long`, a variable `As Long`, a `Const` | doesn't compile: "Invalid qualifier" |
| a Sub | doesn't compile: "Expected Function or variable" |

- **`VBA.FileSystem.Kill f` is the library's in every one of them.**
- `Call FileSystem.Kill(f)`, `FileSystem.MkDir p` and `x = FileSystem.GetAttr(f)` did as `Kill` did in each kind. `With FileSystem` compiles where the name is an object, and gives its member.
- **`Math.Randomize`, `Math.Randomize 5`, `Math.Sqr(4)`, `Interaction.Beep`, `Interaction.Environ(…)`, `Strings.UCase(…)` and `DateTime.Year(…)`** did the same with nothing of the name, a Function here and elsewhere, a Property Get, a variable, a class and a module. A form and a module without the member were asked of Interaction, Strings and DateTime.

**The rule that fits all of them:** any name of the program's that can be seen at the statement hides VBA's module, except the name of a type. Having no such member doesn't bring the library's back. (discriminating: the module without a `Kill`, which doesn't compile; rules out that VB6 looks for the member in one after the other)

**HexIDE** on main at `b85f8368a` runs the library's `Kill` and `MkDir` with a Function of that name in the program, and the file is gone.
