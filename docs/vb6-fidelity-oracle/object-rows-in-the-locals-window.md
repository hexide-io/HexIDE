## Object rows in the Locals window (2026-10-28, #2700)

**The question.** "What a Timer has at run time" and "Me in the Locals window" found object rows typed as two names with a
slash, such as `Object/Timer`. What does the Type column say for a class instance held as its class, as `Object` and in a
`Variant`; for `Nothing` in each; and for an array of objects? Asked for #2700.

**The probe.** VB6's IDE, SP6 (6.00.9782). A Standard EXE starting from `Sub Main` in Module1, which has no variables of
its own. Class1 has `Public Value As Long`, `Private mName As String` set to `"c1"` in `Class_Initialize`, and
`Public Property Get Name() As String` returning `mName`. `Sub Main` declares, in this order:

```vb
Dim objC As Class1
Dim objO As Object
Dim varO As Variant
Dim nilC As Class1
Dim nilO As Object
Dim nilV As Variant
Dim empV As Variant
Dim arrC(1 To 2) As Class1
Dim arrO(1 To 2) As Object
Dim colC As Collection
Dim colO As Object
```

It then sets `objC`, `objO` and `varO` each to a `New Class1`, with `objC.Value = 3`. It sets `nilV` to `Nothing` and
`arrC(1)` and `arrO(1)` to `objC`, and sets `colC` to a `New Collection` holding `objC`, with `colO` the same Collection.
Then it reaches `Stop`, with `empV` and the other `nil` variables never assigned. Paused there, the Locals window was
widened and `Module1`, `objC`, `varO`, `arrC`, `arrO` and `colC` expanded.

**What the window showed**, Expression, Value and Type exactly as written, in the window's order. A node with an
expander is marked "+", and an indented row is a child of the node above it.

| Expression | Value | Type |
|---|---|---|
| `Module1` + | | `Module1/Module1` |
| (one child, with no Expression) | `<No Variables>` | |
| `objC` + | | `Class1/Class1` |
| `mName`, under `objC` | `"c1"` | `String` |
| `Name`, under `objC` | `"c1"` | `String` |
| `Value`, under `objC` | `3` | `Long` |
| `objO` + | | `Object/Class1` |
| `varO` + | | `Variant/Object/Class1` |
| `mName`, `Name`, `Value`, under `varO` | `"c1"`, `"c1"`, `0` | `String`, `String`, `Long` |
| `nilC` | `Nothing` | `Class1` |
| `nilO` | `Nothing` | `Object` |
| `nilV` | `Nothing` | `Variant/Object` |
| `empV` | `Empty` | `Variant/Empty` |
| `arrC` + | | `Class1(1 to 2)` |
| `arrC(1)` +, under `arrC` | | `Class1/Class1` |
| `arrC(2)`, under `arrC` | `Nothing` | `Class1` |
| `arrO` + | | `Object(1 to 2)` |
| `arrO(1)` +, under `arrO` | | `Object/Class1` |
| `arrO(2)`, under `arrO` | `Nothing` | `Object` |
| `colC` + | | `Collection/Collection` |
| `Item 1` +, under `colC` | | `Variant/Object/Class1` |
| `colO` + | | `Object/Collection` |

So:

- **A live object is typed as its declared type, a slash, then its class**: `Class1/Class1`, `Object/Class1`,
  `Collection/Collection`, `Object/Collection`. A `Variant` holding one adds `Variant/` in front, as `Item n` does:
  `Variant/Object/Class1`.
- **`Nothing` is typed as the declared type alone**, with Value `Nothing` and no expander: `Class1` and `Object`. A
  `Variant` set to `Nothing` reads `Variant/Object`. An unassigned `Variant` reads `Empty`, typed `Variant/Empty`.
- **An array is typed as its element type and bounds**, as `Grid` was: `Class1(1 to 2)` and `Object(1 to 2)`. Each
  element follows the rules above, so `arrC(1)` is `Class1/Class1` and `arrC(2)` is `Nothing`, typed `Class1`.
- **A class instance expands to its variables and properties, sorted by name with case ignored**: the `Private`
  variable `mName`, the `Property Get` `Name` and the `Public` variable `Value`. A Collection expands to its `Item n`
  rows alone.
- **A procedure's own locals keep their declaration order**: `objC` to `colO` above are not sorted, unlike the members
  under `Me`. The procedure's module comes first, typed `Module1/Module1`, and with no variables it holds the single row
  `<No Variables>`.

## A Font in the Locals and Watches windows (2026-12-22, #7571, IDE, SP6)

**The question.** `Me`'s `Font` row has an expander and the Type `Font/Font` ([Me in the Locals window](me-in-the-locals-window.md)).
Which rows does a Font open to, with what Value and Type, and in what order? Does a `New StdFont` open the same way?

**The probe:**
- **The IDE:** VB6.EXE 6.00.9782 (SP6), in a logged-on console session.
- **The program:** a Standard EXE whose form holds Label1, saved with Arial 12, Weight 700 and Italic, so that its rows
  can't be a default font's. `Form_Load`:
  ```vb
  Dim oFont As Object
  Dim sFont As StdFont
  Dim gFont As Font
  Dim vFont As Variant
  Dim nFont As StdFont
  Dim zFont As StdFont
  Dim lbl As Label
  Set oFont = Label1.Font
  Set sFont = Label1.Font
  Set gFont = Label1.Font
  Set vFont = Label1.Font
  Set nFont = New StdFont
  nFont.Name = "Courier New"
  nFont.Size = 9.75
  nFont.Underline = True
  Set lbl = Label1
  Stop
  ```
- **What was read** at the `Stop`: Locals with every Font open, and with `lbl` and its `Font` open; then watches on
  `Label1.Font`, `nFont` and `oFont`, all open. Rows were copied with Ctrl+C and checked against screenshots.

**Every Font opened to the same eight rows, in this order,** in both windows, with no `[_Default]` row:

| Expression | Type | `Label1.Font`, through any variable | `nFont` |
|---|---|---|---|
| `Bold` | `Boolean` | `True` | `False` |
| `Charset` | `Integer` | `0` | `0` |
| `Italic` | `Boolean` | `True` | `False` |
| `Name` | `String` | `"Arial"` | `"Courier New"` |
| `Size` | `Currency` | `12` | `9.75` |
| `Strikethrough` | `Boolean` | `False` | `False` |
| `Underline` | `Boolean` | `False` | `True` |
| `Weight` | `Integer` | `700` | `400` |

**The Font's own row.** A node with an expander is marked "+". A dash is a row that wasn't read.

| Expression | Type | Value in Locals | Value in Watches |
|---|---|---|---|
| `oFont` + | `Object/Font` | | `"Arial"` |
| `sFont` + | `StdFont/Font` | | – |
| `gFont` + | `Font/Font` | | – |
| `vFont` + | `Variant/Object/Font` | | – |
| `nFont` + | `StdFont/Font` | | `"Courier New"` |
| `zFont` | `StdFont` | `Nothing` | – |
| `Font` +, under `lbl` | `Font/Font` | | – |
| `Label1.Font` +, a watch | `Object/Font` | not a local | `"Arial"` |

After `Font`, `lbl` went on with `FontBold` (`True`, `Boolean`), `FontItalic` (`True`, `Boolean`) and `FontName`
(`"Arial"`, `String`). The rows after that weren't read.

**Readings:**
- **A Font lists its members sorted by name,** as `Me` and a class instance do, not in the order its interface declares
  them (Name, Size, Bold and on).
- **The Type column follows the rule above:** the declared type, a slash, then the class, which is `Font` for a
  `New StdFont` too. `Nothing` reads as the declared type alone.
- **A watch's row takes its declared type as well.** `nFont` read `StdFont/Font` and `oFont` read `Object/Font`. The
  expression `Label1.Font` read `Object/Font`, where the same member under `lbl` in Locals read `Font/Font`.
- **Watches gives an open Font a Value, its name,** where Locals leaves the cell empty. The name is a Font's
  [default member](a-controls-font-object.md). It was drawn in grey in the one screenshot read, with the rows open.

**In HexIDE,** run with the same program on 2026-12-22, every Font in Locals is a row with no expander, its Value reads `Font`, and
`sFont`, `gFont` and `nFont` have the Type `Font`, without what they were declared as. `zFont`'s Type is `Nothing` (#7571, D7 in
`docs/debugger-vb6-divergences.md`).

**Not measured:** a watch on any other kind of object; the `Font` rows of a control other than a Label; the `Printer`'s
Font; and a Font as a class's or a Type's member.

## Arrays of a user-defined type, fixed strings and Enums in the Locals window (2026-12-24, IDE, SP6)

**The question.** What are the Value and Type of an array whose elements aren't a plain type or a class?

**The probe.** VB6.EXE's IDE on Win10-B, driven with keys in the console session. One `Sub Main` in a standard module, stopped at a `Stop`, with Locals open and a picture taken with each row
selected in turn. `TPoint` has a Long and a `String * 5`, `TBox` an array of two `TPoint` and a Long, and `Colour` is an Enum with `Red = 1`. This is IDE behaviour, so there's no native or p-code
build to compare.

| Declared as | Expression | Value | Type |
|---|---|---|---|
| `p(1 To 3) As TPoint` | `p` + | | `TPoint(1 to 3)` |
| `q() As TPoint`, never dimensioned | `q` | | `TPoint()` |
| `m As TPoint` | `m` + | | `TPoint` |
| `b As TBox` | `b` + | | `TBox` |
| `s(1 To 2) As String * 5` | `s` + | | `String * 5(1 to 2)` |
| `f As String * 5`, never assigned | `f` | five characters that can't be shown, in quotes | `String * 5` |
| `e As Colour`, set to `Red` | `e` | `Red` | `Colour` |
| `ea(1 To 2) As Colour` | `ea` + | | `Colour(1 to 2)` |
| `v As Variant`, set to `Array(1, 2)` | `v` + | | `Variant/Variant(0 to 1)` |
| `w(1 To 2, 0 To 3) As Integer` | `w` + | | `Integer(1 to 2, 0 to 3)` |

- **An array is typed as its element type and bounds here too,** and a fixed string keeps its length in both places.
- **An Enum variable shows its member's name,** not the number, with the Enum as its type. What it shows for a number with no member wasn't asked.
- The rows are in the order they're declared, after `Module1`, which is typed `Module1/Module1`.

What's inside a `TPoint` or a `TBox` wasn't read.
