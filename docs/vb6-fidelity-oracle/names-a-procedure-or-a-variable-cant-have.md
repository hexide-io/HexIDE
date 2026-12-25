## Names a procedure or a variable can't have (2026-12-23)

**The question.** VB6 refuses `Public Function Len() As String`, which
[one earlier row](a-type-character-on-a-name-the-program-also-declares-left-beside-a-user-left.md) met by accident, and #4674
measured 16 names it refuses for a `Sub`. Are they refused for other declarations? Which other built-in names are?

**The probe.** VB6 SP6, `/make`, each row a standard module of its own with another Sub above the declaration, built as native
code and as p-code. The two gave the same answer on every row.

**#4674's 16 names,** `Close`, `Debug`, `End`, `Get`, `Input`, `Len`, `Lock`, `Open`, `Print`, `Put`, `Seek`, `Spc`, `Stop`,
`Tab`, `Unlock` and `Write`:

| Declaration | vb6.exe, for each of the 16 |
|---|---|
| `Public Function <name>() As String` | Syntax error |
| `Public Property Get <name>() As String` | Syntax error |
| `Sub P(ByVal <name> As String)` | Syntax error |
| `Private <name> As String`, at the top of the module | Expected: identifier |

**Other built-in names,** as `Public Function <name>() As String` and as `Public Sub <name>()`:

| Names | vb6.exe |
|---|---|
| `Abs`, `Array`, `CInt`, `Circle`, `Date`, `InputB`, `Int`, `LBound`, `LenB`, `LSet`, `PSet`, `RSet`, `Scale`, `String`, `UBound` | Syntax error, for both |
| `Beep`, `Error`, `InStr`, `Line`, `Load`, `Mid`, `MidB`, `Name`, `Reset`, `SavePicture`, `Time`, `Unload`, `Width` | compiles and runs, for both |

**Readings:**
- **There are two kinds of built-in name.** The refused ones are words of the language. The rest are names a library declares,
  or words the parser knows only where a statement needs them, so a program can take them. `Date` is refused and `Time` isn't,
  though both are a function and a statement.
- **The message depends on where the declaration is.** #4674 saw "Expected: identifier" for a `Sub`, and [`Static` in a
  parameter list](static.md) gives that at the top of a module and "Syntax error" further down. Every procedure here is further down.

**Not measured:** the other conversion functions and `Sgn`, `Fix` and `Sqr`; a local variable; a Type's field; an Enum's member; a class's own members,
where `Print`, `Line` and `Scale` are methods of a form.

**HexIDE** refuses #4674's 16 names for a `Sub`, and nothing else on this page. A program with a `Function Len` runs here and
doesn't compile in VB6 (#7923). No program that compiles in VB6 is affected.
