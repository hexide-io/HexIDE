## A name and a colon at the start of a line: a label or a statement? (2026-12-28, #9121, `/make`, native and p-code, SP6)

**The question.** `DoEvents: Sleep 10` runs `DoEvents`, while `Beep: x = 1` makes a label `Beep` and is silent. Which names go which way?

**The probe.** Two procedures for each of 331 names: `Name: r = r + 1`, and the same with `GoTo Name` before it. Where `Name:` isn't a label, VB6 refuses the `GoTo`. The names are all functions and statements of the VBA library, VB's own global names, the reserved words, and things the program declares itself. 209 more rows ask seven of the names in 27 other places, and some other shapes. 107 rows stand in a form's own code. Native and p-code gave the same.

### The rule

**It's a label, whatever else the name means, unless the name is a reserved word. `DoEvents` is one.** What runs at the start of a line:

| At the start of a line | |
|---|---|
| `DoEvents:`, `Randomize:`, `Close:` | the statement runs. It may stand there any number of times |
| `Date:` | "Invalid use of property" |
| `Resume:`, `Return:`, and `Else:`, `Do:`, `Loop:`, `Next:`, `Wend:` | the statement. `Rem:` is a remark |
| `Print:`, `Scale:` | the form's method in a form's code. In a standard module "Method not valid without suitable object" |

`GoTo DoEvents`, `GoSub DoEvents` and `On Error GoTo DoEvents` are syntax errors. With `Randomize` they're "Label not defined".

**These are labels, and nothing is called:**

- **`Beep:`, `Now:`, `Timer:`, `Time:`, `Err:`, `Reset:`, `Error:`, `Load:`, `Unload:`, `MsgBox:`, `Shell:`, `Dir:`, `Command:`** and every other function of the library that isn't in the list of reserved words below.
- **The program's own `Sub Foo`:** `Foo: r = r + 1` doesn't call it, whether it's in the same module or in another one, Private, with an argument or without. The same for a Function, a Property, a Declare, a variable, a constant, an Enum's member and a Type.
- **A form's methods and properties in the form's own code:** `Cls:`, `Refresh:`, `Show:`, `Hide:`, `SetFocus:`, `Move:`, `Caption:`, also a control's name and `Form_Load`. With `CurrentX` at 500, `Cls: x = CurrentX` reads 500, and `y = 1: Cls: x = CurrentX` reads 0.
- `VBA:`, `App:`, `Screen:`, the module's own name and the project's.

**Reserved, and a syntax error before a colon:** `CBool` `CByte` `CCur` `CDate` `CDbl` `CInt` `CLng` `CSng` `CStr` `CVar` `CVErr` `Abs` `Fix` `Int` `Sgn` `Len` `LenB` `Seek` `String` `Array` `Input` `InputB` `LBound` `UBound` `Tab` `Spc` `Global` `Debug` `Me` `Circle` `PSet` `Local` `Shared` `Decimal`, and the words of the language: `And` `Any` `As` `Boolean` `ByRef` `Byte` `ByVal` `Call` `Case` `Const` `Currency` `Declare` `DefInt` `Dim` `Double` `Each` `Empty` `Enum` `Eqv` `Erase` `Event` `Exit` `False` `For` `Friend` `Function` `Get` `GoSub` `GoTo` `If` `Imp` `Implements` `In` `Integer` `Is` `Let` `Like` `Lock` `Long` `LSet` `Mod` `New` `Not` `Nothing` `Null` `On` `Open` `Option` `Optional` `Or` `ParamArray` `Preserve` `Private` `Public` `Put` `RaiseEvent` `ReDim` `RSet` `Select` `Set` `Single` `Static` `Sub` `Then` `To` `True` `Type` `Unlock` `Until` `Variant` `While` `With` `WithEvents` `Write` `Xor`. `CDec:` is "Argument not optional".

**Not reserved, and labels:** `Access` `Alias` `Append` `Assert` `Base` `Begin` `Binary` `Class` `Collection` `Compare` `Explicit` `Lib` `Line` `Module` `Name` `Object` `Output` `Property` `Random` `Read` `Step` `Text` `Version` `Width`.

`End:` and `Stop:` weren't asked here.

### Other places

| | `DoEvents` | own `Foo` | `Beep` | `Now` | `Zz`, declared nowhere |
|---|---|---|---|---|---|
| `X: r = 1` | runs | label | label | label | label |
| `X : r = 1`, with a blank before the colon | runs | label | label | label | label |
| `X:` alone on its line, `X:: r = 1`, `X: ' remark` | runs | label | label | label | label |
| `10 X: r = 1`, after a line number | runs | label | label | label | label |
| the first thing in a block `If` | runs | label | label | label | label |
| two such lines in a procedure, also in other case | both run | "Duplicate declaration in current scope" | the same | the same | the same |
| **`10: X: r = 1`, `Lab: X: r = 1`, `X: X: r = 1`** | runs | **called** | **the statement** | "Invalid use of property" | "Sub or Function not defined" |
| `r = 0: X: r = 1`, further along | runs | called | the statement | "Invalid use of property" | "Sub or Function not defined" |
| `If r = 0 Then X: r = 1` | runs | called | the statement | "Invalid use of property" | "Sub or Function not defined" |
| `[X]: r = 1`, in brackets | label | label | label | label | label |

- **Only the first name on a line can be a label.** After a number without a colon it still can, after a number with one it can't.
- **In brackets every name is a label,** `[DoEvents]` too, and `GoTo [DoEvents]` finds it. `GoTo Foo` finds `[Foo]:`. `[Randomize]:` builds, but no `GoTo` finds it. I have no rule for that one.
- **A name with a dot is always a statement:** `VBA.DoEvents:`, `VBA.Interaction.DoEvents:`, `VBA.Beep:`, `Module1.Foo:`, `Err.Clear:`. `Foo 1:` is one too.
- `DoEvents():`, `Now():` and `Call DoEvents:` are syntax errors.
- `Error$:` and `Zz%:` build and run, `Date$:` is "Invalid use of property".

[Which keywords may name a label](enums.md#which-keywords-may-name-a-label--measured-word-by-word-because-it-is-not-derivable) has the first 33 of these words. All of them came out the same.

### Beside a block's lines, and as a jump's target (2026-12-28, `/make`, p-code, SP6)

Thirty-two more rows, each a procedure of its own with `r` and `i` as module variables, both 0 at first. The first 21 stand in one program, the
last 11 in one each.

| Lines | VB6 |
|---|---|
| `Do`, `r = r + 1`, `DoEvents: Loop While r < 3`; the same with `17 DoEvents: Loop …`, with `DoEvents: Next` and with `DoEvents: Wend` | 3 |
| `DoEvents: End If`, `DoEvents: End With`, `DoEvents: Case 1` | build and run |
| `DoEvents: Else: r = 2` in a block `If` | "Syntax error" |
| `If i = 2 Then GoTo Foo` in a loop of 3 that ends `[Foo]: Next`; the same with `Output: Next` and `Step: Loop` | the jump goes there: 2 |
| `GoSub Read`, `On Error GoTo Object`, `Resume Binary`, `On i GoTo Lib, Random`, `GoTo Class` | each finds its label |
| `GoTo [foo]` with `FOO:`, `GoTo Foo` with `10 [Foo]:` | found |
| `Foo: r = 1` and `[Foo]: r = 2` in one procedure | "Duplicate declaration in current scope" |
| `Lab: [Foo]: r = 1` | "Sub or Function not defined": after another label it's a call |
| `[End]:`, `[Loop]:`, `[my label]:`, `[2nd one]:`, each with a `GoTo` | labels |
| `Append: Append 5` | "Sub or Function not defined" for the second |

HexIDE has them in `IDE/HexIDE.Runtime.Tests/TestData/LineLabels`, with the rows above. What it does otherwise is in `apart.txt` there.
