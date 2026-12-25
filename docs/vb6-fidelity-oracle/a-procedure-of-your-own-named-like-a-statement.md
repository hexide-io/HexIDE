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

**HexIDE** runs the built-in statement for a bare call (#8845).

**Not measured:** a Private procedure in another module; a variable with such a name; the same names on a UserControl.
