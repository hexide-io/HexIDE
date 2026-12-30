## Which words can be names, and for what (2026-12-28, #9148, #9149, `/make`, p-code, SP6)

**The question.** VB6 lets a Sub be called `Read` and not `Open`, and a Type's field be called either. Which words are names, and does it depend on the use?

**The probe.** VB6 SP6 `/make` as p-code on the Win10 guest, one small program for each word and use, and each EXE that came out was run. A program counts as working when it wrote what it should. 210 words: those that
VB6's language, HexIDE's grammar or the libraries know. Fourteen uses, 2,940 programs:

- a Sub called bare, called bare with an argument, and with `Call`; a Function read in an expression
- a local variable written and read, a parameter (also as `Pp Alias:=6`), a local `Const`, a label with a `GoTo`
- in a class, called or read from outside: a Sub, a `Property Get`, a `Public` variable
- a member of an Enum, bare and as `E1.Alias`, and a field of a `Type`

Native code wasn't built. The refusals are compile errors, which come before VB6 generates any code.

**A word is a name for everything, or it's a name for nothing but a Type's field.** That's so for 193 of the 210.

**Names for everything,** 63 words:

`Access`, `Alias`, `App`, `AppActivate`, `Append`, `Asc`, `Assert`, `Base`, `Beep`, `Begin`, `BeginProperty`, `Binary`, `ChDir`, `ChDrive`, `Chr`, `Class`, `Clipboard`, `Cls`,
`Collection`, `Command`, `Compare`, `Control`, `CVDate`, `DefLngLng`, `DefLngPtr`, `DeleteSetting`, `Dir`, `EndProperty`, `EOF`, `Explicit`, `FileCopy`, `Form`, `Forms`,
`FreeFile`, `Kill`, `Left`, `Lib`, `Load`, `Loc`, `LOF`, `MkDir`, `Module`, `Object`, `Output`, `Point`, `Printer`, `PtrSafe`, `Random`, `Read`, `Reset`, `Right`, `RmDir`,
`Rnd`, `SavePicture`, `SaveSetting`, `Screen`, `SendKeys`, `SetAttr`, `Step`, `Text`, `Time`, `Unload`, `Version`.

- **So most statements and functions of VB6's libraries are no more than names.** A program's own `Kill` comes before VB6's (#8845).
- **`Time` is one too,** though `Time = x` is a statement. With a variable, a parameter, an array, a `Property Let` or a Function of that name, `Time = x` assigns to it, and `Let Time = x` as well. With none, it sets the clock:
  `Time = 5` is 13.

**A Type's field, and nothing else,** 130 words:

`Abs`, `AddressOf`, `And`, `Any`, `Array`, `As`, `Attribute`, `Boolean`, `ByRef`, `Byte`, `ByVal`, `Call`, `Case`, `CBool`, `CByte`, `CCur`, `CDate`, `CDbl`, `CInt`, `CLng`,
`Close`, `Const`, `CSng`, `CStr`, `Currency`, `CVar`, `CVErr`, `Debug`, `Decimal`, `Declare`, `DefBool`, `DefByte`, `DefCur`, `DefDate`, `DefDbl`, `DefDec`, `DefInt`,
`DefLng`, `DefObj`, `DefSng`, `DefStr`, `DefVar`, `Dim`, `Do`, `Double`, `Each`, `Else`, `ElseIf`, `Empty`, `End`, `Enum`, `Eqv`, `Erase`, `Event`, `Exit`, `False`, `Fix`,
`For`, `Friend`, `Function`, `Get`, `Global`, `GoSub`, `GoTo`, `If`, `Imp`, `Implements`, `In`, `Input`, `InputB`, `Int`, `Integer`, `Is`, `LBound`, `Len`, `LenB`, `Let`,
`Like`, `Lock`, `Long`, `Loop`, `LSet`, `Mod`, `New`, `Next`, `Not`, `Nothing`, `Null`, `On`, `Open`, `Option`, `Optional`, `Or`, `ParamArray`, `Preserve`, `Private`,
`Public`, `Put`, `RaiseEvent`, `ReDim`, `Resume`, `Return`, `RSet`, `Seek`, `Select`, `Set`, `Sgn`, `Shared`, `Single`, `Spc`, `Static`, `Stop`, `String`, `Sub`, `Tab`,
`Then`, `To`, `True`, `Type`, `TypeOf`, `UBound`, `Unlock`, `Until`, `Variant`, `Wend`, `While`, `With`, `WithEvents`, `Write`, `Xor`.

- **`Date` and `CDec` can be Enum members as well,** bare and qualified, and nothing else.
- **Not even a field:** `Circle`, `Me`, `Print`, `PSet`, `Rem` and `Scale`.

**Nine words depend on the use:**

| Word | Works as | Doesn't |
|---|---|---|
| `Mid`, `MidB`, `Name`, `Width` | everything else | a bare call, which is the statement or needs its `(`. `Call Mid` calls the Sub |
| `Error` | everything else | a bare call. `Error 5` raises error 5 |
| `Line` | everything else | a bare call, and a method, `c.Line` |
| `Property` | everything else | a bare call, and `Public Property As Long` in a class |
| `Randomize` | everything else | a label. `Randomize:` is the statement |
| `InStr` | a Sub in all three calls, a label, a member of a class, `E1.InStr`, a field, and a variable that's only written | whatever reads it bare: a variable, a parameter, a constant, an Enum member, a Function |

**What VB6 says:** for a declaration in a class or an Enum mostly "Expected: identifier", and elsewhere "Syntax error" in the first line that has the word.

**Labels** were asked for 33 words before, in [Which keywords may name a label](enums.md#which-keywords-may-name-a-label--measured-word-by-word-because-it-is-not-derivable). The answers are the same here.

**What was overturned:** the thought that a label, a variable and a Sub would each have a list of their own. They share one, but for the nine words in the table.

**HexIDE** 0.12.0 takes far more words as names than VB6, which does no harm. Of the 63 it refuses 17 as a bare call and 32 as a label, and of the fields `Currency` and `Return` (#9149), and `Time = x` with a `Time` of the program's own (#9148).

**Not measured:** a control's or a form's name, a `Declare`, an Event, an argument's name in a call to a library, the names in brackets, and words that only another library knows.
