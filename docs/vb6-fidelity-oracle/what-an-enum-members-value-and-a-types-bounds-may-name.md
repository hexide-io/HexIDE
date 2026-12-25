## What an Enum member's value and a Type's array bounds may name (2026-11-18, #4594, #4595, SP6)

**The question.** A module-level Const and a module-level array's bounds may name in-box constants, the module's own
Consts and other modules' Public ones (the oracle's "What a module-level array's bound may name"). Does an Enum member's
value follow the same rules? And can an array field inside a `Type` take its bounds from a Const or an Enum member, as
`Dim` can?

**The probe.** One project per row, each a `Sub Main` in `Module1` that writes its results to a file, under
`On Error Resume Next`. Rows that name another module add `Module2`, holding `Public Const PC As Long = 40` and
`Public PV As Long` unless the row says otherwise. Every project was built with `VB6.EXE /make` as native code and as
p-code, on the Win10 guest. **Native and p-code agreed on every row,** in what they compiled and in what they printed.
A compile error is quoted as `/make` wrote it to its log, without the file's path.

### An Enum member's value

| Member, in `Enum E` in `Module1` | Result |
|---|---|
| `M = VBA.vbBinaryCompare` | 0, a Long |
| `M = vbObjectError Or 127` | -2147221377, a Long |
| `M = vbRed` | 255, a Long |
| `M = VBRUN.vbRed` | 255, a Long |
| `M = VBA.vbRed` | **"Method or data member not found"**, a compile error |
| `M = K + 1`, with `Const K As Long = 5` above the Enum | 6, a Long |
| `M = K`, with that Const below the Enum | "Constant expression required" |
| `M = Module2.PC + 1` | 41 |
| `M = PC * 2`, bare | 80 |

For comparison, a module-level `Const C As Long = VBA.vbRed` is the same compile error, "Method or data member not
found".

**When the project also declares the name.** `M = vbRed` again, with a declaration of `vbRed` somewhere in the project:

| The project's `vbRed` | Result |
|---|---|
| `Public Const vbRed As Long = 3` in `Module2` | **3** |
| `Const vbRed As Long = 3` above the Enum | **3** |
| `Const vbRed As Long = 3` **below** the Enum | **"Constant expression required"** |
| `Dim vbRed As Long` above the Enum | "Constant expression required" |
| `Public vbRed As Long` in `Module2`, read as `vbRed + 0` | "Constant expression required" |

**What it shows:**
- **An Enum member's value follows a module-level Const's rules,** in every row the two share: in-box constants bare or
  qualified by their own library, Consts above it, and other modules' Public Consts bare or qualified.
- **A qualifier must name the library that defines the constant.** `vbRed` is VBRUN's: `VBRUN.vbRed` is 255 and
  `VBA.vbRed` doesn't compile, in an Enum and in a Const alike.
- **The project's name beats the library's, even where the project's can't be read.** The obvious guess for a Const
  `vbRed` below the Enum was that the forward reference would fall back to the library's 255. It doesn't: the name is
  the project's, it isn't a constant yet, and the Enum doesn't compile. A variable of that name is refused the same
  way.

#4594 also records `VBA.VbCompareMethod.vbDatabaseCompare` in an Enum member as 2, measured separately.

#### A nonnumeric constant, or a member a container lacks (2026-11-18, #4745)

VB6 SP6, `/make`, native code and p-code, which agreed on every row. Each row is `Enum E` / `M = …` in a project of
its own, because a compile error stops the build. Sub Main logs `CStr(M) & "|" & TypeName(M)`.

| Member's value | VB6 | The same as a module-level `Const M = …` |
|---|---|---|
| `vbCrLf` | "Type mismatch" | a String, CR LF |
| `VBA.vbCrLf` | "Type mismatch" | a String, CR LF |
| `vbNullString` | "Type mismatch" | not measured |
| `vbTab` | "Type mismatch" | not measured |
| `VbCompareMethod.vbRed` | "Method or data member not found" | "Method or data member not found" |
| `VBA.VbCompareMethod.vbRed` | "Method or data member not found" | "Method or data member not found" |
| `VBA.ColorConstants.vbRed`, a container of another library | "Method or data member not found" | "Method or data member not found" |
| `VBRUN.VbCompareMethod.vbBinaryCompare`, the same | "Method or data member not found" | "Method or data member not found" |
| `VBRUN.ColorConstants.vbRed` (control) | 255, a Long | 255, a Long |
| `VBA.NoSuch.vbRed`, no such name | "Method or data member not found" | "Method or data member not found" |
| `VBA.vbRed.Other`, another library's constant | "Method or data member not found" | "Method or data member not found" |
| `VBA.vbBinaryCompare.Other`, the library's own constant | **"Invalid qualifier"** | **"Invalid qualifier"** |

**What it shows:** an Enum member must be numeric, so a String constant that a Const takes is "Type mismatch" in an
Enum. In `Library.Middle.Member`, the middle must be a container of that library holding the member. When the middle
is a constant of that library, the error is "Invalid qualifier"; anything else that doesn't resolve is "Method or data
member not found": a container of another library, a container without the member, another library's constant, or no
such name. An Enum and a Const agree on every row.

### An Enum member naming a library constant the project also declares (2026-11-18, #4762)

**The probe.**
- **Build:** vb6.exe 6.00.9782 with MSVBVM60 6.00.9848, `/make` native and p-code in session 0. The two builds gave identical results in all seven projects.
- **One project per row,** since a row may be a compile error.
- **`Module1`** holds `Enum E` with `M = …`, above every procedure. Its `Sub Main` logs `M` and `TypeName(M)`.
- **The logger** is in a module of its own.
- **The row's other declaration** sits where the row says.

| `M = …` | The project also has | VB6 |
|---|---|---|
| `VBA.vbBinaryCompare` | a module named `VBA` | the project won't load: "Name conflicts with existing module, project, or object library", with no file or line |
| `VBRUN.vbRed` | `Public Enum VBRUN` in `Module2` | "Name conflicts with existing module, project, or object library", `Module2` line 1 |
| `VbCompareMethod.vbDatabaseCompare` | a module named `VbCompareMethod` | "Method or data member not found", `Module1` line 2: the qualifier names the module |
| `vbRed` | `Sub vbRed()` in `Module1` | "Expected Function or variable" |
| `vbRed` | `Public Sub vbRed()` in `Module2` | "Expected Function or variable" |
| `vbRed` | `Public Declare Sub vbRed Lib "x" ()` in `Module2` | "Expected Function or variable" |
| `vbRed` | `Public Enum O` with `vbRed = 3` in `Module2` | **builds: `M` is 3, a Long** |

- **A project can't name a module or an Enum `VBA` or `VBRUN`:** those are library names. So an Enum member qualified by one always means the library.
- **A module may be named after a library Enum,** such as `VbCompareMethod`. A qualifier of that name then means the module, not the library's Enum.
- **The project's name hides the library's constant.** A Sub or a Declare of that name is "Expected Function or variable", in the Enum's own module or another. Another module's Enum member of that name gives that member's value.
- **The obvious guess was that a name the project declares as a Sub would be passed over,** so the library's 255 would be used. It isn't: the project's Sub is found and refused.

**Not measured:** `Sub vbRed` declared `Private` in another module; another Enum's member `vbRed` in the Enum's own module.
The next section measures both (#4914).

### The collisions #4762 left: classes and forms, other names, other qualifiers (2026-12-08, #4914)

**The probe.**
- **Build:** the same as #4762's. Every project was built with vb6.exe 6.00.9782 `/make`, as native code and as p-code, in session 0 on the Win10 guest, and each EXE was run. **Native and p-code agreed on every row.**
- **One project per row.**
- **The Enum:** `Enum E` with `M = …`, above every procedure, in the module the row names. A standard module's `Sub Main` logs `M` and `TypeName(M)`. Where the Enum is in `Class1` or `Form1`, a `Report` method there logs them, and `Sub Main` calls it.
- **The logger** is in a module of its own.
- **Cross-checks:** two of #4762's rows were repeated first. `M = vbRed` alone gave 255, and with `Public Enum O` holding `vbRed = 3` in `Module2` it gave 3, as #4762 found.
- **Every value below is a Long.** `/make` reported each compile error at the line of `Enum E`, not the member's.

**Another Enum's member named `vbRed`, set to 3:**

| Where that Enum is | Where `Enum E` is | VB6 |
|---|---|---|
| `Enum O`, above `Enum E` | the same standard module | 3 |
| `Private Enum O`, above `Enum E` | the same standard module | 3 |
| `Enum O`, below `Enum E` | the same standard module | "Constant expression required" |
| `Private Enum O`, in `Module2` | `Module1` | **255: the library's** |
| `Public Enum O`, in `Module2` | `Class1` | 3 |

**A project Const `vbRed = 3`, read by a class's or a form's Enum:**

| Where the Const is | Where `Enum E` is | VB6 |
|---|---|---|
| `Private Const`, above the Enum | `Class1` | 3 |
| `Public Const`, in `Module2` | `Class1` | 3 |
| `Public Const`, in `Module2` | `Form1` | 3 |

**Other things the project names `vbRed`:**

| The project has | Where `Enum E` is | VB6 |
|---|---|---|
| `Function vbRed() As Long`, in the Enum's module | `Module1` | "Constant expression required" |
| `Public Function vbRed() As Long`, in `Module2` | `Module1` | "Constant expression required" |
| `Public Property Get vbRed() As Long`, in `Module2` | `Module1` | "Constant expression required" |
| `Private Declare Function vbRed Lib … () As Long`, in the Enum's module | `Module1` | "Constant expression required" |
| `Private Declare Sub vbRed Lib … ()`, in the Enum's module | `Module1` | "Expected Function or variable" |
| `Private Declare Sub vbRed Lib … (ByVal ms As Long)`, in the Enum's module | `Module1` | **"Argument not optional"** |
| `Private Declare Sub vbRed Lib … ()`, in the Enum's module | `Class1` | "Expected Function or variable" |
| `Public Sub vbRed()`, in `Module2` | `Class1` | "Expected Function or variable" |
| `Private Sub vbRed()`, in `Module2` | `Module1` | **255: the library's** |
| `Public Type vbRed`, in `Module2` | `Module1` | **255: the library's** |
| `Private Type vbRed`, in the Enum's module | `Module1` | **255: the library's** |
| `Public Function vbRed() As Long`, in the Enum's module | `Class1` | **"Circular dependencies between modules"** |
| `Public Sub vbRed()`, in the Enum's module | `Class1` | **"Circular dependencies between modules"** |
| `Public Function`, `Public Sub` or `Private Function vbRed`, in the Enum's module, with `Private Enum E` | `Class1` | **"Circular dependencies between modules"** |
| `Public Function vbRed() As Long`, in the Enum's module | `Form1` | **"Circular dependencies between modules"** |

**Qualified names:**

| `M = …` | The project also has | Where `Enum E` is | VB6 |
|---|---|---|---|
| `VbCompareMethod.vbDatabaseCompare` | a module named `VbCompareMethod`, without that member | `Class1` | "Method or data member not found", as in a standard module (#4762) |
| `VbCompareMethod.vbDatabaseCompare` | a module named `VbCompareMethod` holding `Public Const vbDatabaseCompare = 7` | `Module1` | **7** |
| `VbCompareMethod.vbDatabaseCompare` | `Public Enum VbCompareMethod` with `vbDatabaseCompare = 9`, in `Module2` | `Module1` | **9** |
| `VbCompareMethod.vbDatabaseCompare` | the same Enum | `Class1` | **9** |
| `ColorConstants.vbRed` | `Public Enum ColorConstants` with `vbRed = 4`, in `Module2` | `Module1` | **4** |
| `VBRUN.vbRed` | a module named `VBRUN` | `Module1` | the project won't load: "Name conflicts with existing module, project, or object library", with no file or line |
| `Module2.vbRed` | `Public Const vbRed = 3`, in `Module2` | `Module1` | 3 |
| `Module2.vbRed` | the same Const | `Class1` | 3 |

**What the rows say:**
- **A class's or a form's Enum reads the project's names as a standard module's does,** with one exception: its own module's procedures. Consts, other modules' Enum members and qualified names give the same answers.
- **Only a name the Enum can see hides the library's constant.** Another module's `Private` Enum or `Private Sub` leaves `vbRed` as the library's 255. A Type of that name never hides it, `Public` or `Private`, in the Enum's own module or not: a Type's name doesn't compete with a constant's.
- **An Enum member above `Enum E` in the same module gives its value, `Private` or not. One below is "Constant expression required"**, as a Const below is (#4594).
- **How a hiding name fails depends on its kind.** A Function, a Property Get or a Declare Function is "Constant expression required", and a Sub or a Declare Sub is "Expected Function or variable", as #4762 found for a Sub. A Declare Sub that takes an argument is "Argument not optional". So VB6 checks the call's arguments before it decides the name isn't a constant. All of these procedures took no arguments except that Declare Sub. The later rows below show that a required parameter decides first, for any procedure.
- **A project module or Enum named like a library container is what the qualifier means.** `VbCompareMethod.vbDatabaseCompare` gives the module's Const (7) or the project Enum's member (9), and `ColorConstants.vbRed` the project Enum's 4. Where the module lacks the member, it's "Method or data member not found" (#4762), never a fall back to the library.
- **A module can't be named `VBRUN`,** any more than `VBA` (#4762).
- **The obvious guess for a class's own Function was "Constant expression required", as in a standard module. It's "Circular dependencies between modules":** for a Function or a Sub, `Public` or `Private`, under a `Public` or a `Private` Enum, in a class and in a form. A Declare Sub in the class's own module is still "Expected Function or variable", like a standard module's. This was measured, but I have no rule I'd defend for why an object module's own procedure, and only that, gives this error.

#### Later rows: parameters, more qualifiers, forms, and plain names in a class (2026-12-08, #4914, #6510)

The probe was the same as above: one project per row, built native and p-code and run. Each of the two rounds included the cross-check `M = vbRed` alone, which gave 255 both times. **Native and p-code agreed on every row.** Every value is a Long.

**A procedure named `vbRed` that takes a parameter, with `Enum E` (`M = vbRed`) in `Module1`:**

| The project has | VB6 |
|---|---|
| `Function vbRed(ByVal x As Long) As Long`, in `Module1` | **"Argument not optional"** |
| `Public Function vbRed(ByVal x As Long) As Long`, in `Module2` | **"Argument not optional"** |
| `Sub vbRed(ByVal x As Long)`, in `Module1` | **"Argument not optional"** |
| `Public Sub vbRed(ByVal x As Long)`, in `Module2` | **"Argument not optional"** |
| `Function vbRed(Optional ByVal x As Long) As Long`, in `Module1` | "Constant expression required" |

**More qualifiers, `M = VbCompareMethod.vbDatabaseCompare` in `Module1`:**

| The project also has | VB6 |
|---|---|
| a module named `VbCompareMethod` with `Public Function vbDatabaseCompare() As Long` | "Constant expression required" |
| a module named `VbCompareMethod` with `Public Sub vbDatabaseCompare()` | "Expected Function or variable" |
| a module named `VbCompareMethod` with `Private Const vbDatabaseCompare = 7`, and nothing public of that name | **"Method or data member not found"** |
| `Public Enum VbCompareMethod` with only `Other = 1`, in `Module2` | "Method or data member not found" |

**`Enum E` (`M = vbRed`) in `Form1`:**

| The project also has | VB6 |
|---|---|
| `Private Const vbRed = 3`, above the Enum, in `Form1` | 3 |
| `Public Sub vbRed()`, in `Form1` | "Circular dependencies between modules" |
| `Private Declare Sub vbRed Lib … ()`, in `Form1` | "Expected Function or variable" |
| `Public Enum O` with `vbRed = 3`, in `Module2` | 3 |

**Plain names, not a library's, read by `Enum E` in `Class1`:**

| `M = …` | The project has | VB6 |
|---|---|---|
| `K` | `Private Const K = 5`, above the Enum, in `Class1` | 5 |
| `Module2.K` | `Public Const K = 5`, in `Module2` | 5 |
| `K` | the same | 5 |
| `O.K` | `Public Enum O` with `K = 5`, in `Module2` | 5 |

**What the rows say:**
- **A required parameter decides the error first.** A Function or a Sub with one gives "Argument not optional", in the Enum's own module or another, and so does a Declare Sub in the Enum's own module (above). With only `Optional` parameters, a Function is "Constant expression required", as one with none is.
- **A qualifier module's member must be `Public`.** A `Private` Const there is "Method or data member not found", the same answer as no member at all. A project Enum named like the qualifier that lacks the member gives the same error. A Function there is "Constant expression required", and a Sub "Expected Function or variable", as they are unqualified.
- **A form answers as a class does** in every row measured in both.
- **A class's Enum takes a member's value from a project Const or another module's Enum member, bare or qualified, whatever the name.** The `vbRed` rows above weren't special. In HexIDE at `9bfb43d86`, all four plain-name rows were the compile error "Constant expression required", which VB6 doesn't give (#6510).

**Not measured:** a Property Get or a Declare Function that takes a parameter; another module's Declare Sub that takes one; a parameterised procedure in a class's or a form's own module; a PropertyPage. A UserControl is measured [below](#a-usercontrols-enum-naming-its-own-private-const-2026-12-15-7130).

#### Another module reading a class's or a form's Enum (2026-12-08, #6510)

The probe was the same, with the cross-check `M = vbRed` alone again giving 255. **Native and p-code agreed on every row.** `Class1` has `Enum E` with `M = K`, and `Module2` has `Public Const K = 5`. `Module1`'s `Sub Main` reads the member, and no `Class1` is made unless the row says so. Every value is a Long.

| What `Module1` does | VB6 |
|---|---|
| reads `M` | 5 |
| reads `E.M` | 5 |
| declares `Const C = M + 1` at module level, then reads `C` | 6 |
| declares `Dim d(M) As Long` at module level | `d` is 0 To 5 |
| reads `M`, with `Enum E` in `Form1` instead, and `Form1` never loaded | 5 |
| reads `M`, with `Class1`'s member `M = vbRed` and `Module2`'s `Public Const vbRed = 3` | 3 |
| makes two `Class1`s, has each read `M` in a method, then reads `M` itself | 5, 5, 5 |

**What the rows say:** the member is a constant of the project, not of an instance. Another module reads the value the class itself reads, before any instance exists, in a procedure and in a module-level `Const` or bound, and every instance reads the same value.

#### The same reads in a form, and a qualifier module's Const read from a class or a form (2026-12-08, #6510)

The probe was the same, with the cross-check `M = vbRed` alone again giving 255. **Native and p-code agreed on every row.** Every value is a Long.

**`Enum E` in `Form1`, read in a method of `Form1`:**

| `M = …` | The project has | VB6 |
|---|---|---|
| `K` | `Private Const K = 5`, above the Enum, in `Form1` | 5 |
| `Module2.K` | `Public Const K = 5`, in `Module2` | 5 |
| `K` | the same | 5 |
| `O.K` | `Public Enum O` with `K = 5`, in `Module2` | 5 |
| `Module2.vbRed` | `Public Const vbRed = 3`, in `Module2` | 3 |
| `VbCompareMethod.vbDatabaseCompare` | `Public Enum VbCompareMethod` with `vbDatabaseCompare = 9`, in `Module2` | 9 |

**`Form1` has `Enum E` with `M = K`, and `Module2` has `Public Const K = 5`. `Module1` reads the member, and `Form1` is never loaded:**

| What `Module1` does | VB6 |
|---|---|
| reads `E.M` | 5 |
| declares `Const C = M + 1` at module level, then reads `C` | 6 |
| declares `Dim d(M) As Long` at module level | `d` is 0 To 5 |

**A module named like a library Enum, read through that name.** `M = VbCompareMethod.vbDatabaseCompare`, and a standard module named `VbCompareMethod` has `Public Const vbDatabaseCompare = 7`:

| `Enum E` in | VB6 |
|---|---|
| `Class1` | 7 |
| `Form1` | 7 |

**What the rows say:**
- **A form's Enum answers as a class's does** in every row here. Counting the earlier sections, that is 17 rows measured in both, with the same answer each time.
- **The reader's module doesn't change the last read.** A standard module's Enum gives the same 7 (the `Public Const vbDatabaseCompare = 7` row in #4914's section above).

#### A UserControl's Enum naming its own Private Const (2026-12-15, #7130)

**The question.** In hexide-res's corpus, 8 Enums in UserControls stopped HexIDE with "Constant expression required" when the project ran. Seven name the control's own `Private Const`s. The eighth, a `Private Enum`, declares its members in square brackets and names two of them bare in a third. The rows above measured classes and forms, not a UserControl.

**The probe.** VB6 SP6 `/make`, native code and p-code, run on the guest's console. **Native and p-code logged the same lines.** Each project is a Standard EXE with one UserControl, `UserCtl1`, placed on a form. A public method of the control returns its members' values, and `Sub Main` reads that through the placed control. Every value is a Long, `VarType` 3.

**`UserCtl1` declares `Private Const K1 = 4` and `Private Const K2 = 8`, then:**

| Member | VB6 |
|---|---|
| `eOne = K1`, in a `Public Enum` | 4 |
| `eBoth = K1 Or K2` | 12 |
| `eNext`, with no value, after `eBoth` | 13 |
| `pC = pA Or pB`, in a `Private Enum` with `pA = 1` and `pB = 2` above it | 3 |
| `pD = UcP.pA Or UcP.pB`, in the same Enum, `UcP` | 3 |

**A `Private Enum eWhen` whose members are declared in square brackets,** `[First] = 1` and `[Second] = 2`, each line ending in a comment, then:

| Member | VB6 |
|---|---|
| `[Both] = First Or Second` | 3, read as `Both` and as `eWhen.Both` |
| `[Both2] = [First] Or [Second]` | 3 |
| `[Both3] = eWhen.First Or eWhen.Second` | 3 |

**A member naming a `Private Const` declared below the Enum,** `eLater = K3` with `Private Const K3 = 16` after `End Enum`: `/make` failed, "Compile Error in File '…\UserCtl1.ctl', Line 2 : Constant expression required". The control's code is `Option Explicit`, `Public Enum UcE`, then the member. So line 2 is the Enum's line if VB6 counts from 1, and the member's if it counts from 0. Which it means isn't measured.

**What the rows say:**
- **A UserControl's Enum takes a value from the control's own earlier `Private Const`,** as a class's and a form's do, alone, in an `Or`, and for an implicit successor.
- **A member declared in square brackets is named bare as well as bracketed,** and qualified by its Enum.
- **A `Const` declared below the Enum is "Constant expression required"** when the project is made.

#### A UserControl's Enum naming a standard module's Public Const (2026-12-15, #7036)

**The question.** In hexide-res's after-run for #7036, three UserControl Enums still stopped HexIDE with "Constant
expression required":
- one names the control's own earlier `Private Const`, typed `As Long` with a hex literal;
- one does the same from a member declared in square brackets;
- one names a standard module's `Public Const`, which the rows above didn't measure.

**The probe.** qo, built and run as the rows above were: VB6 SP6 `/make`, native code and p-code, on the guest's console.
**Native and p-code logged the same lines,** and `Err.Number` was 0.
- `Module1` declares `Public Const KB As Long = &H8`.
- `UserCtl1` declares `Private Const K As Long = &H4`, then a `Private Enum E`.
- A public method of the control returns the members joined by spaces, and `Sub Main` reads that through the placed
  control.

| Member of `E` | VB6 |
|---|---|
| `eA = K` | 4 |
| `eB`, with no value | 5 |
| `[Br One] = K`, declared in square brackets | 4 |
| `[Br Two]`, with no value | 5 |
| `eC = KB`, `Module1`'s `Public Const` | 8 |
| `[Br Three] = KB` | 8 |

**What the rows say:** a UserControl's Enum takes a standard module's `Public Const` as it takes its own earlier
`Private Const`, bracketed or not. A `Const` typed `As Long` with a hex literal reads as an untyped one does. The values
were read as text, so their `VarType` wasn't logged here.

**HexIDE, on main at `079c1c09c` (2026-12-15),** in a `HexIDE.Runtime.Integration.Tests` probe on #7130's harness:
- the control's own `Private Const`, typed `As Long` with `&H0`, `&H4` or `&H10` or untyped, reads as VB6 does, bracketed
  or not;
- a member naming `Module1`'s `Public Const KB As Long = &H8` is the compile error "Constant expression required (Enum E,
  member 'eA': 'KB')", bracketed or not.

#### A UserControl's Enum naming another module's names qualified, and its Enum members (2026-12-16, #7208)

**The question.** #7208's first PR refused these reads in a UserControl's Enum, naming #4914, because nobody had measured
them for a UserControl. A class's and a form's Enum take each of them (the rows above). So the question was whether a
UserControl's Enum does too.

**The probe.** qp, built and run as qo was: VB6 SP6 `/make`, native code and p-code, on the guest's console.
**Native and p-code logged the same line,** and `Err.Number` was 0.
- `Module1` declares `Public Const KB As Long = &H8`, and `Public Enum OtherEnum` with `M2 = 2`.
- The project is named `qp`.
- `UserCtl1` declares `Private Const K As Long = &H4`, then a `Private Enum E` holding the members below, in this
  order, `eD` first.
- A public method of the control returns the members and `TypeName(eD)`, joined by spaces, and `Sub Main` reads that
  through the placed control.

| Member of `E` | VB6 |
|---|---|
| `eD = Module1.KB`, the Enum's first member | 8 |
| `eA = K` | 4 |
| `eE = qp.KB` | 8 |
| `eF = M2`, `Module1`'s `Public Enum` member | 2 |
| `eG = OtherEnum.M2` | 2 |
| `eH = Module1.M2` | 2 |
| `eI = qp.Module1.KB` | 8 |
| `eJ = Module1.KB Or K` | 12 |

`TypeName(eD)` was `Long`.

**What the rows say:** a UserControl's Enum reads another module's `Public Const` and `Public Enum` member as a class's
and a form's do: bare, or qualified by the module, the project or the Enum. Those names didn't need a UserControl of
their own to be measured. The class and form rows already gave the answer.

**HexIDE, on main at `c4dc13975` (2026-12-16),** on #7130's harness, whose project is named `P`. Each of the seven
members other than `eA` was tested alone, as the Enum's first member, and again after `eA = K`:
- **as the first member,** each of the seven is the compile error "Constant expression required";
- **after `eA = K`,** the Enum is valued in the declaration walk, and each of the seven reads as VB6 does.

#### A UserControl's Enum naming a library constant the project also declares (2026-12-16, #4914)

**The question.** #4914 measured an Enum member naming a library constant that the project also declares, in
standard modules, classes and forms (the rows above). A UserControl's Enum was left to the refusal naming #4914. Does
it take the project's value as a class's does?

**The probe.** Built and run as qp was: VB6 SP6 `/make`, native code and p-code, on the guest's console. **Native and
p-code logged the same lines,** and `Err.Number` was 0.
- Each project's control holds one `Private Enum E`.
- A public method of the control returns its members, joined by spaces, and `Sub Main` reads that through the placed
  control.
- u3 and u4 are u1 and u2 with the method returning each member's `TypeName` instead.

| Project | The project also has | Member of `E` | VB6 |
|---|---|---|---|
| u1 | `Private Const vbRed As Long = 3` in the control, above the Enum | `M = vbRed`, the first member | 3 |
| u1 | | `N = vbBlue` | 16711680, the library's |
| u2 | `Public Const vbRed As Long = 3` in `Module1` | `M = vbRed`, the first member | 3 |
| u2 | `Public Enum O` with `vbGreen = 5` in `Module2` | `G = vbGreen` | 5 |
| u2 | `Public Enum ColorConstants` with `vbBlue = 4` in `Module2` | `B = ColorConstants.vbBlue` | 4 |
| u2 | a standard module named `VbCompareMethod` with `Public Const vbDatabaseCompare As Long = 7` | `D = VbCompareMethod.vbDatabaseCompare` | 7 |

Each member's `TypeName` was `Long` (u3 and u4).

**What the rows say:** a UserControl's Enum takes the project's declaration over the library's, as a class's and a
form's do in #6510's rows above.

**HexIDE, on main at `5b219d149` (2026-12-16),** on #7130's harness, whose project is named `P`. Each of u1's and
u2's collisions was tested alone as the Enum's first member, and again after a member `eA = K` naming the control's
own `Private Const K`:
- **as the first member,** each is the refusal "project name '…' is not implemented (#4914)";
- **after `eA = K`,** each reads as VB6 does, a Long.

### A Type's array bounds

| Field, in `Type T` in `Module1` | `LBound`, `UBound` |
|---|---|
| `a(1 To N) As Long`, with `Const N = 3` above the Type | 1, 3, and `x.a(3) = 7` reads back 7 |
| `a(0 To MAXS) As Integer`, with `Enum S: MAXS = 4` above | 0, 4 |
| `a(N + 1) As Long` | 0, 4 |
| `a(1 To Module2.PC) As Long` | 1, 40 |
| `b(PC \ 10, 1 To 2) As Integer` | 0 to 4, then 1 to 2 |
| `g(PlayerGrid1 To PlayerGrid2) As Long`, members of `Module2`'s `Public Enum PG` (1 and 2) | 1, 2 |
| `g(Module2.PlayerGrid1 To PG.PlayerGrid2) As Long` | 1, 2 |
| `g(PlayerGrid1 To PlayerGrid2) As Long`, the Enum a class's `Public Enum` | 1, 2 |
| `a(1 To N) As Long`, with `Const N = 3` **below** the Type | "Constant expression required" |
| `a(1 To PV) As Long`, `PV` another module's Public variable | "Constant expression required" |

**In a class module.** `Class1` declares `Private Const N As Byte = 3`, `Private Enum CE` with `cMax = 5`, and then
`Private Type T` with `a(1 To N) As Long`, `b(0 To cMax) As Integer` and `c(1 To PC) As Long`, `PC` being `Module2`'s
`Public Const PC As Long = 40`. A module-level `Private this As T` and a method's local `Dim y As T` both use it:

| Read, in a method of `Class1` | Result |
|---|---|
| `LBound(this.a)`, `UBound(this.a)` | 1, 3 |
| `UBound(this.b)`, `UBound(this.c)` | 5, 40 |
| `UBound(y.a)`, the local | 3 |
| `this.a(3) = 7`, then `this.a(3)` | 7 |

The same class with its `Private Const N` below the `Private Type` is "Constant expression required".

**What it shows:** a Type's array bounds may name what a module-level `Dim`'s may, in a standard module and in a class,
and a Const below the Type is a forward reference, refused as it is for a `Dim`. In a class they read the class's own
Consts and Enums, which are the same for every instance.

### In HexIDE

At `86dcc6c50`, in `HexIDE.Runtime.Tests` probes:
- every Enum row is the compile error "Constant expression required (Enum E, member …)", the valid ones included. The
  pre-pass folds a member's value against Enum members only (#4594);
- every Type row is refused: "Nonliteral array bounds for field 'a' inside Type 'T' are not implemented (#178)" (#4595);
- a module-level Const reads `vbObjectError Or 127`, `VBA.vbBinaryCompare` and `VBRUN.vbRed` as VB6 does, and refuses
  `VBA.vbRed` as unread rather than giving VB6's compile error.

### A member after one that names a Const, read from another module (2026-11-18, #4614)

**The question.** The rows above value a member that names a Const. Does the member after it take its `+ 1`, and can
another module read the pair bare, qualified, in its own Consts and in an array's bounds?

**The probe.**
- **Build:** VB6 SP6, `/make`, native code and p-code, which logged the same.
- **The project:** `Module1` is listed first and holds Sub Main; `Module2` follows it. So `Module1`'s declarations
  read `Module2`'s Enum before `Module2`'s own declarations have run.

```vb
' Module2
Const K As Long = 5
Public Enum E
    M = K + 1
    N
End Enum

' Module1
Const C As Long = M + 1
Const D As Long = Module2.N + 10
Dim a(M) As Long
' Sub Main logs:
'   M, N, E.M, Module2.M, E.N
'   C, D, UBound(a), TypeName(M)
```

| Read | VB6 |
|---|---|
| `M`, `N`, `E.M`, `Module2.M`, `E.N` | `6 7 6 6 7` |
| `C`, `D`, `UBound(a)`, `TypeName(M)` | `7 17 6 Long` |

**Reading.** The member after `M` takes `M + 1`, as after any member. Another module reads both members as constants
of their value: bare, by Enum, by module, in its own Consts and in a bound. It does so even from declarations that run
before the owning module's own.

### A variable declared above its Type (2026-11-18, #4734)

**The probe.**
- **Build:** vb6.exe 6.00.9782 with MSVBVM60 6.00.9848, `/make` native and p-code in session 0. The two builds logged every row identically.
- **The project:** one project per row, since a compile error stops the build.
- **The declarations:** the rows' lines, in the order given, in `Module2` or `Class1`, before any procedure.
- **The read:** a procedure then logs `LBound(x.a)` and `UBound(x.a)`, sets `x.a(N) = 7` and reads it back. In a class, `Sub Main` makes a `New Class1` and calls it.

| Declarations, in order | Module | Class |
|---|---|---|
| `Private Const N As Byte = 3`, `Private x As T`, `Private Type T` with `a(1 To N) As Long` | builds; bounds 1 To 3, and `x.a(3)` reads back 7 | the same |
| `Private x As T`, `Private Const N As Byte = 3`, then the Type | builds; bounds 1 To 3, and `x.a(3)` reads back 7 | the same |
| `Private x As T`, the Type, then `Private Const N As Byte = 3` | "Constant expression required", line 3 as the build log numbers it | the same |

- **A variable may be declared above its Type,** and gets the Type's bounds.
- **What decides it is where the Const sits relative to the Type, not to the variable.** A Const above the Type works even when it's below the variable. A Const below the Type is the compile error recorded above, whether or not a variable comes first.
- **The obvious guess was that the variable's position mattered:** that the bounds are fixed where the variable is declared, so a Const between the variable and its Type would be a forward reference. It isn't.

**Not measured:** a variable of the Type in another module, declared above the Type's module in the project; and a Public Type. Both are measured in the next section.

### A Public Type, and a variable in another module (2026-11-20, #4907)

**The probe.**
- **Build:** vb6.exe 6.00.9782 with MSVBVM60 6.00.9848, `/make` native and p-code in session 0. The two builds gave
  the same result for every row: the same log, or the same compile error.
- **The project:** one project per row, since a compile error stops the build. `Module1` holds `Sub Main` and the
  logger, and comes first in the .vbp. The other modules follow in the order named.
- **The Type:** always `Public Type T` with one field, `a(1 To N) As Long`.
- **The read:** `Sub Main` logs `LBound(x.a)` and `UBound(x.a)`, sets `x.a(3) = 7` and reads it back. In X4,
  `Sub Main` makes a `New Class1` and calls a method of it that does the same with the class's own `x`.
- **The files:** each module is `Option Explicit`, a blank line, then the declarations in the order given.

| Row | Declarations, in order | Result |
|---|---|---|
| P1 | `Module2`: `Private Const N As Byte = 3`, `Public x As T`, the Type | builds; bounds 1 To 3, and `x.a(3)` reads back 7 |
| P2 | `Module2`: `Public x As T`, `Private Const N As Byte = 3`, the Type | builds; bounds 1 To 3, and `x.a(3)` reads back 7 |
| P3 | `Module2`: `Public x As T`, the Type, `Private Const N As Byte = 3` | "Constant expression required", `Module2.bas` line 4 |
| X1 | `Module2`: `Public x As T`. `Module3`: `Private Const N As Byte = 3`, the Type | builds; bounds 1 To 3, and `x.a(3)` reads back 7 |
| X3 | `Module2`: `Public Const N As Byte = 3`, `Public x As T`. `Module3`: the Type | "Circular dependencies between modules", `Module3.bas` line 3 |
| X4 | `Module3`: `Private Const N As Byte = 3`, the Type. `Class1`: `Private x As T` | builds; bounds 1 To 3, and `x.a(3)` reads back 7 |

- **A Public Type follows the Private one's rule** (P1 to P3): a variable may come above the Type, and what matters
  is whether the Const comes above the Type.
- **A variable in another module gets the Type's bounds,** however the modules are listed (X1). A class's variable
  does too (X4).
- **Bounds naming a Const in the variable's own module are a compile error** when that module also declares the
  variable (X3): "Circular dependencies between modules". The variable's module needs the Type's bounds, and they need
  that module's Const.
- **The line numbers** are the `Public Type T` line in both errors, counting `Option Explicit` as line 1. The build
  log appears not to count the `Attribute VB_Name` line. That is read from these two rows only.

**Not measured:** X3 with the Const in a third module; a Type whose bounds name a Public Const of a module listed
after it.

## A member of an earlier Enum whose own value names a Const (2026-12-24, #8398, `/make`, native and p-code, SP6)

**The question.** `Enum A: First = Base + 1: Second`, with `Const Base = 1024`. What may an Enum after it do with `Second`?

**The probe.** 32 projects. Each logged the values with their `TypeName`, which was Long in every row. Native and p-code agreed on every line.

| After `A`, in the same module | VB6 |
|---|---|
| `Enum B: X = A.Second`, then `Y` | 1026, 1027 |
| `Enum B: X = Second Or 1`; `X = -Second`; `X = &H10 Or (Second And &HFF)` | 1027; -1026; 18 |
| `Enum B: X = Second`, and in a third Enum `Z = X + 1` | `Z` is 1027 |
| `Const K = Second + 1`, and `X = K`; `Const K As Long = A.Second` | 1027 and 1027; 1026 |
| `N(First To Second)` in a Type; `G(Second)` | 1025 To 1026; 0 To 1026 |
| the same with `Private Enum A`, or all of it in a class | its value |
| `Base`, and another Const that `X` adds, in another module | their values |
| another module has a `Second` too, plain or built on a Const | this module's, 1026 |
| a second Enum here has a `Second` too | "Ambiguous name detected: Second"; `A.Second` and `A2.Second` are each their own |
| `Enum B: X = Module1.Second` or `Module1.A.Second`, inside Module1 | "Circular dependencies between modules" |

| In another order | VB6 |
|---|---|
| `Enum B`, naming `Second`, stands before `A`, whether or not `A` needs a Const | "Constant expression required" |
| `Const Base` comes after both | "Constant expression required" |
| two Enums that name each other's members; a member that names the next one; a Const and an Enum that name each other | "Constant expression required" |
| the same in a circle through two modules | "Circular dependencies between modules" |
| `Enum B` in another module than `A` | 1026 |
