## Five constructs VB6 builds that HexIDE's grammars refused (2026-11-28, #5831 to #5835, SP6)

**The obvious guess, overturned five times:** that a construct HexIDE's grammars refuse is one VB6 refuses too. The
corpus pilot found each of these in real programs, and VB6 builds every one. HexIDE at `603e079ce` refused each in both of
its grammars, the interpreter's and the bundled language server's. That is the corpus pilot's measurement as each issue
records it, not repeated here.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-28. Each probe is a Standard EXE with
`Startup="Sub Main"` and a reference to OLE Automation. Its modules were written to the VM with CRLF line endings, and it
was built with `/make` twice: as native code (`CompilationType=0`) and as p-code (`CompilationType=-1`). The probes were
built, not run: the question is whether VB6 accepts the text. The corpus pilot had built each one natively, and these rows
repeat that and add p-code.

| Issue | Construct | Native | P-code |
|---|---|---|---|
| #5831 | An Enum member `[_Sentinel] = 2` | builds | builds |
| control | The same member unbracketed, `_Sentinel = 2` | **refused**: "Line 4 : Invalid character" | **refused**, the same |
| #5832 | Inside `With x`, `Module2.Foo .Objs(0).Value, 1` | builds | builds |
| #5832 | Inside `With x`, `Foo .Items(0), 1` | builds | builds |
| #5832 | Inside `With x`, `Module2.Foo .Items(0), 1` | builds | builds |
| #5832 | Inside `With x`, `Foo .Objs(0).Value, 1` | builds | builds |
| #5833 | An Enum member `[_] = 5` | builds | builds |
| #5833 | An Enum member `[_]`, with no value | builds | builds |
| #5834 | `Append s`, a call without parentheses to the class's own `Sub Append` | builds | builds |
| #5835 | `40` alone on the line before `End Sub` | builds | builds |

Every build that succeeded wrote "Build of 'p.exe' succeeded." to its `/out` log and left `p.exe`. A failed build
wrote "Compile Error in File '…\Module1.bas', Line 4 : Invalid character" and "Build of 'p.exe' failed.", and left
no `p.exe`. Its `Line 4` is the 0-based code-view count described in
[What `/make` writes to `/out`](what-make-writes-to-out-and-what-line-n-counts.md#what-make-writes-to-out-and-what-line-n-counts-2026-09-19):
the file's sixth line, `_Sentinel = 2`, with the one `Attribute` line left out.

### What each row shows

- **#5831:** the brackets are what make a name that starts with an underscore legal as an Enum member. The same
  line without them is "Invalid character", in both builds.
- **#5832:** VB6 builds the combination and each part on its own. HexIDE's grammars accept the three variants and
  refuse only the combination. That needs two parts together: a module-qualified call without parentheses
  (`Module2.Foo`), and a first argument that is a With-relative chain, indexed and then member-accessed
  (`.Objs(0).Value`).
- **#5833:** a lone underscore in brackets is a legal Enum member name, with a value and without one.
- **#5834:** `Append` is also the file-mode keyword of `Open … For Append`, and VB6 still builds `Append s` as a call
  to a class's own `Sub Append`.
- **#5835:** VB6 accepts a line holding only a line number as the last line of a procedure. The closing-line rows of
  [A line number on a closing or middle line of a block](a-line-number-on-a-closing-or-middle-line-of-a-block.md#a-line-number-on-a-closing-or-middle-line-of-a-block-2026-10-28-2529)
  numbered `End Sub` itself (`90 End Sub`). Here the number is on a line of its own, before it.

### The probes

The modules are each issue's example, verbatim. Where an issue describes the rest of its project rather than giving
it, these were written for the probe.

#5832's project, around its `ModD`. Each variant replaces the one call inside `With x`:

```vb
Attribute VB_Name = "Module2"
Option Explicit

Public Type T1
    Items(1) As Long
    Objs(1) As Class1
End Type

Public Sub Foo(ByVal a As Long, ByVal b As Long)
End Sub

Sub Main()
    Bar4
End Sub
```

```vb
VERSION 1.0 CLASS
BEGIN
  MultiUse = -1  'True
END
Attribute VB_Name = "Class1"
Attribute VB_GlobalNameSpace = False
Attribute VB_Creatable = False
Attribute VB_PredeclaredId = False
Attribute VB_Exposed = False
Option Explicit

Public Value As Long
```

#5833's project adds a `Module1` holding an empty `Sub Main`. #5834's `Module1` holds:

```vb
Sub Main()
    Dim o As New Class2
    o.Twice "x"
End Sub
```

## The single-argument and longer forms of #5832's call (2026-11-30, #5866, SP6)

**The question.** The table above measured `Module2.Foo .Objs(0).Value, 1`, with a comma after the chain. #5866 asks
whether VB6 also builds the call when the chain is the **only** argument, and when it's longer than one member. HexIDE's
interpreter refuses the single-argument form, and its language server reads the argument as part of the callee.

**Measured on vb6.exe 6.00.9782 (SP6)** in the oracle VM on 2026-11-30, as native code (`CompilationType=0`) and as
p-code (`CompilationType=-1`). Each row is a project of its own, and each build that succeeded was run. The called `Sub`
wrote the value it was passed. Every row gave the same answer both ways.

The setup, inside `Sub Bar4` in module `ModD`:
- `x` is a `T1`, a `Type` in `Module2` with `Items(1) As Long` and `Objs(1) As Class1`;
- `x.Items(0)` is 5;
- `x.Objs(0).Value` is 7, where `Value` is a `Public Long` on `Class1`;
- `x.Objs(0).Child.X` is 11, where `Child` is a `Public Class2` on `Class1` and `X` a `Public Long` on `Class2`.

`Module2.Bar` takes `ByVal a As Long`, and `Module2.Foo` takes `ByVal a As Long, ByVal b As Long`. The row's call is the
only statement inside `With x`.

| Inside `With x` | vb6.exe, native and p-code | It passed |
|---|---|---|
| `Module2.Bar .Objs(0).Value` (#5866's example) | builds | `Bar 7` |
| `Module2.Bar .Objs(0).Child.X` | builds | `Bar 11` |
| `Module2.Foo .Objs(0).Child.X, 1` | builds | `Foo 11, 1` |
| `Module2.Bar .Objs(0).Value ' a comment` | builds | `Bar 7` |
| `Module2.Bar .Objs(0).Value: Module2.Bar 9` | builds | `Bar 7`, then `Bar 9` |
| `Bar .Objs(0).Child.X` (unqualified) | builds | `Bar 11` |
| `Module2.Foo .Objs(0).Value, 1` (the row above, again) | builds | `Foo 7, 1` |
| `Module2.Bar .Items(0)` | builds | `Bar 5` |

So VB6 reads the whole With-relative chain as the argument, however it ends: a comma, the end of the line, a comment
or a colon. The callee is always `Module2.Bar` or `Module2.Foo`. Nothing in the chain becomes part of the call's name.

**Not measured:** a chain with a second index (`.Objs(0).Child.Items(1)`), a call to a method rather than a `Sub` in a
module, and `Call Module2.Bar(.Objs(0).Value)`. Measured on 2026-12-12, in
[the section below](#five-more-shapes-of-5832s-call-2026-12-12-5866-make-native-and-p-code-sp6).

## Five more shapes of #5832's call (2026-12-12, #5866, `/make`, native and p-code, SP6)

**The question.** The section above measured the single-argument form and chains longer than one member, and #6210
built them. That run kept five shapes as they were, none of them measured:
- a chain with a second index;
- something after the chain that isn't a statement end;
- `Call` with parentheses;
- a receiver with more than one dot;
- the statement outside a `With`.

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code, on a clone of the oracle VM. Each row is a
  project of its own, and each EXE ran in the guest's session 0.
- **The setup is the section above's,** with everything in `Module2`'s `Sub Main` rather than a separate `ModD`: `x` is
  a `T1`, `x.Items(0)` is 5, `x.Objs(0).Value` is 7, and `x.Objs(0).Child.X` is 11.
- **Added for these rows:**
  - `Class1` has `Function Fn(ByVal n As Long) As Long`, returning 100 + n, and `Sub M(ByVal a As Long)`;
  - `Class2` has `Function Items(ByVal i As Long) As Long`, returning 20 + i, and `Sub M(ByVal a As Long)`;
  - `y` is a `New Class1`, whose `Child` is a `New Class2`;
  - the project's name is `P`.
- **The row's statement is the only one inside `With x`,** except in the last row, which has no `With`. Every called
  `Sub` logged what it was passed.

**Every row gave the same answer in native code and p-code.**

| Statement | vb6.exe | It passed |
|---|---|---|
| `Module2.Bar .Objs(0).Child.Items(1)` | builds | `Bar 21` |
| `Module2.Foo .Objs(0).Child.Items(1), 1` | builds | `Foo 21, 1` |
| `Module2.Bar .Objs(0).Fn(2)` | builds | `Bar 102` |
| `Module2.Bar .Objs(0).Value + 1` | builds | `Bar 8` |
| `Module2.Bar .Objs(0).Value = 7` | builds | `Bar -1`, the comparison's True |
| `Module2.Bar (.Objs(0).Value)` | builds | `Bar 7` |
| `Call Module2.Bar(.Objs(0).Value)` | builds | `Bar 7` |
| `P.Module2.Bar .Objs(0).Value`, qualified by the project's name | builds | `Bar 7` |
| `y.M .Objs(0).Value`, a class's method | builds | `Class1.M 7` |
| `y.Child.M .Objs(0).Value`, a method two dots in | builds | `Class2.M 7` |
| `Module2.Bar .Objs(0).Value`, the section above's row again | builds | `Bar 7` |
| `Module2.Bar .Objs(0).Value`, with no `With` | **Compile error: "Invalid or unqualified reference"** | |

**So VB6 reads everything after the callee as its argument,** whatever the chain holds and whatever follows it:
- **A second index, or a method call with parentheses,** stays inside the argument.
- **An operator after the chain** makes the argument an expression. That includes `=`, which is a comparison there, not
  an assignment.
- **The callee is the whole dotted name before the space,** however many dots it has, and whether it names a module, a
  project and module, or an object's method.
- **Without a `With`,** a leading `.` is refused at compile time.

## A With-relative chain as the first thing Print prints (2026-12-12, #6921, `/make`, native and p-code, SP6)

**The question.** The sections above measured the space before a With-relative chain as the start of a call's argument.
#6921 asks the same of `Print`. Inside `With p`, HexIDE's interpreter stopped on `Debug.Print .In1.X` with "Method or
data member not found", reading `.In1` as more of `Debug.Print`, while `y = .In1.X` read the field.

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code, on a clone of the oracle VM. Each row is a
  project of its own, and each EXE that built ran in the guest's session 0.
- **`Module1`** declares `Public Type Inner`, with `X As Long`, and `Public Type Pt`, with `In1 As Inner` and
  `Arr(1 To 2) As Inner`.
- **`Sub Main`** sets `p.In1.X` and `p.Arr(2).X` to 7, then runs the row's statement inside `With p`, unless the row
  says there's no `With`.
- **A compiled program drops `Debug.Print`,** so for those rows the build is the answer. The two rows with no `With`
  tell the readings apart: "Invalid or unqualified reference" is the error for a With-relative reference with no `With`.
- **The PictureBox rows** use a form whose `Picture1` has `AutoRedraw` on. Inside `With p`, `Form_Load` prints the
  row's chain with a trailing `;`, reads `Picture1.CurrentX` and clears it. It then prints `7&;`, or `8&;` for the
  `+ 1` rows, and reads `CurrentX` again.
- **Rows h and i,** both with no space after `Print`, were added after the first run. The second run rebuilt every
  row, and the first run's rows gave the same answers again.

**Every row gave the same answer in native code and p-code, in both runs.**

| Statement | vb6.exe |
|---|---|
| `Debug.Print .In1.X` | builds, and runs |
| `Debug.Print .In1.X + 0` | builds, and runs |
| `Debug.Print .Arr(2).X` | builds, and runs |
| `Debug.Print .In1.X; .Arr(2).X` | builds, and runs |
| `Debug.Print.In1.X`, with no space after `Print` | builds, and runs |
| `Debug.Print .In1.X`, with no `With` | **Compile error: "Invalid or unqualified reference"** |
| `Debug.Print.In1.X`, with no `With` | **Compile error: "Invalid or unqualified reference"** |

| Inside `With p` | `CurrentX` after it | `CurrentX` after `7&;` or `8&;` |
|---|---|---|
| `Picture1.Print .In1.X;` | 180 | 180, after `7&;` |
| `Picture1.Print .Arr(2).X + 1;` | 180 | 180, after `8&;` |
| `Picture1.Print.In1.X;` | 180 | 180, after `7&;` |
| `Picture1.Print.Arr(2).X + 1;` | 180 | 180, after `8&;` |

**So VB6 reads everything after `Print` as its output list,** with or without a space after `Print`. A chain that
starts with a dot there is a With-relative item, and without a `With` it's refused at compile time.

**What was expected, and wasn't so.** `Debug.Print.In1.X`, with no space, was planned as a control that would read
`.In1` as a member of `Debug.Print` and fail to build. It built, and without a `With` it gave the same error as the
spaced form.

**What the PictureBox rows show, and what they don't.** The chain printed exactly as wide as the Long it holds, so
`Picture1.Print` took it as its item. In that font, though, `7` and `8` are equally wide, so the width can't tell
which digit was printed.

**Not measured:**
- the `Print` method of a form, of the `Printer`, or of an object from a type library;
- `Print #` to a file;
- what the IDE's Immediate window shows for these rows.

## What follows `Print` with no space, after a form, an object or `Me` (2026-12-14, #6926, `/make`, native and p-code, SP6)

**The question.** The section above found that `Debug.Print.In1.X` and `Picture1.Print.In1.X;` read `.In1.X` as the
first item of the output list, not as more of `Print`. It left the `Print` method of a form and of an object unmeasured.
HexIDE's grammars refuse a dot straight after `Print` for every receiver (#6926). Is VB6's reading the same whoever owns
the `Print`?

**The probe.**
- **Build:** VB6 SP6 (VB6.EXE 6.00.9782), `/make`, native code and p-code, in the oracle guest. Each row is a project of
  its own, and each EXE that built ran.
- **`Module1`** declares `Public Type Inner`, with `X As Long`, and `Public Type Pt`, with `In1 As Inner`.
- **`Form1`** holds `Picture1`, a PictureBox. `AutoRedraw` is off, and the form is loaded but never shown.
- **`Sub Main`** sets `p.In1.X` to 7 and loads `Form1`. It sets the receiver's `CurrentX` to 0, runs the row's statement
  inside `With p`, and reads `CurrentX`. It then sets it to 0 again, prints `7&;` through the same receiver, and reads it
  once more.
- **The `Me` and bare `Print` rows** run the same steps in a `Public Sub` of `Form1`, inside `With q`, a local `Pt`.
- **The two rows with no `With`** print `.Name` instead. If `.Name` were a member of what `Print` returns, the build
  would succeed or fail on that member. If it's an item of the output list, it's a With-relative reference with no
  `With`, which is "Invalid or unqualified reference".

**Every row gave the same answer in native code and p-code.**

| Inside `With p` | `CurrentX` after it | `CurrentX` after `7&;` |
|---|---|---|
| `Form1.Print.In1.X;` | 180 | 180 |
| `Form1.Picture1.Print.In1.X;`, as in the section above | 180 | 180 |
| `o.Print.In1.X;`, `o As Object` holding `Form1.Picture1` | 180 | 180 |
| `o.Print.In1.X;`, `o As Object` holding `Form1` | 180 | 180 |
| `Me.Print.In1.X;`, in `Form1`'s code, inside `With q` | 180 | 180 |
| `Print.In1.X;`, bare, in `Form1`'s code, inside `With q` | 180 | 180 |

| With no `With` | vb6.exe |
|---|---|
| `o.Print.Name`, `o As Object` holding `Form1.Picture1` | **Compile error: "Invalid or unqualified reference"**, on that line |
| `Form1.Print.Name` | **Compile error: "Invalid or unqualified reference"**, on that line |

**So VB6 reads everything after `Print` as its output list, whoever owns the `Print`.** That covers a form, a PictureBox,
either one held in an `Object`, `Me`, and `Print` alone in a form's code. Even through an `Object`, which VB6 binds only
at run time, the dot after `Print` is decided when the module is compiled. That's why `o.Print.Name` with no `With` is a
compile error, not a run-time 438.

**What the rows show, and what they don't.** As in the section above, the item printed exactly as wide as `7&;`, so
`Print` took it as its item. The width can't tell which digit was printed.

**Not measured:**
- the `Printer` object;
- an object from a type library whose own member is named `Print`. No such object was at hand in the guest. The
  `Object` rows, though, show the reading doesn't wait to see the object;
- `Print #` to a file.
